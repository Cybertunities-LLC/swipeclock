using Google;
using Google.Cloud.Storage.V1;
using System.Net;
using System.Security.Cryptography;
using System.Text;

public sealed class BigQueryCloudRecoveryStore
{
    private readonly StorageClient _client;

    public const string BucketName = GoogleCloudStorageHelper.BucketName;

    public BigQueryCloudRecoveryStore(StorageClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public static string GetPayloadObjectName(Guid runId, Guid batchId) =>
        $"runs/{Validate(runId, nameof(runId)):N}/payloads/{Validate(batchId, nameof(batchId)):N}.ndjson";

    public static string GetManifestObjectName(Guid runId, Guid batchId) =>
        $"runs/{Validate(runId, nameof(runId)):N}/manifests/{Validate(batchId, nameof(batchId)):N}.manifest.json";


    // Cloud location for a site's completed preparation checkpoint.
// Each checkpoint belongs to one migration run and site.
    public static string GetSiteCheckpointObjectName(
        Guid runId,
        string siteId)
    {
        if (runId == Guid.Empty)
            throw new ArgumentException(
                "RunId cannot be empty.", nameof(runId));

        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);

        // Site IDs must be numeric to prevent invalid GCS paths.
        if (!siteId.All(char.IsAsciiDigit))
            throw new ArgumentException(
                "SiteId must contain only ASCII digits.",
                nameof(siteId));

        return $"runs/{runId:N}/sites/{siteId}/prepared.json";
    }


    // Persist a completed site's preparation checkpoint to GCS.
// The object is immutable and scoped to its migration RunId.
// Call only after all records for the site are durably persisted.
    public async Task SaveSiteCheckpointAsync(
        PreparedSiteCheckpoint checkpoint,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);

        string objectName = GetSiteCheckpointObjectName(
            checkpoint.RunId,
            checkpoint.SiteId);

        // Validate checkpoint metadata before persistence.
        if (checkpoint.PreparedAtUtc == default ||
            checkpoint.CapturedAtUtc == default ||
            checkpoint.ExpectedRecordCounts == null ||
            checkpoint.TableStartedAtUtc == null)
        {
            throw new InvalidOperationException(
                "Site preparation checkpoint is incomplete.");
        }

        string temporaryPath = Path.Combine(
            Path.GetTempPath(),
            $"swipeclock-checkpoint-{Guid.NewGuid():N}.json");

        try
        {
            // Serialize the checkpoint without modifying its contents.
            string json = System.Text.Json.JsonSerializer.Serialize(
                checkpoint);

            await File.WriteAllTextAsync(
                temporaryPath,
                json,
                cancellationToken);

            string hash = await ComputeSha256Async(
                temporaryPath,
                cancellationToken);

            // Existing immutable upload logic verifies content integrity.
            await EnsureImmutableAsync(
                temporaryPath,
                objectName,
                "application/json",
                hash,
                cancellationToken);
        }
        finally
        {
            // Remove only our temporary serialization file.
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }


    // Read a previously completed site's preparation checkpoint.
// Returns null when no checkpoint exists.
    public async Task<PreparedSiteCheckpoint?> LoadSiteCheckpointAsync(
        Guid runId,
        string siteId,
        CancellationToken cancellationToken = default)
    {
        string objectName = GetSiteCheckpointObjectName(
            runId, siteId);

        try
        {
            var (json, _) = await DownloadJsonAsync(
                objectName,
                cancellationToken);

            var checkpoint =
                System.Text.Json.JsonSerializer.Deserialize<
                    PreparedSiteCheckpoint>(json)
                ?? throw new InvalidOperationException(
                    "Invalid site preparation checkpoint.");

            // Never accept a checkpoint belonging to another run or site.
            if (checkpoint.RunId != runId ||
                checkpoint.SiteId != siteId ||
                checkpoint.PreparedAtUtc == default)
            {
                throw new InvalidOperationException(
                    "Site preparation checkpoint identity mismatch.");
            }

            return checkpoint;
        }
        catch (Google.GoogleApiException ex)
            when (ex.HttpStatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }
    }


    public async Task<CloudObjectWriteResult> EnsureImmutableAsync(
        string localPath,
        string objectName,
        string contentType,
        string expectedSha256,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ValidateSha256(expectedSha256);

        await VerifyLocalFileAsync(localPath, expectedSha256, cancellationToken);

        try
        {
            await using var stream = OpenRead(localPath);
            var uploaded = await _client.UploadObjectAsync(
                BucketName,
                objectName,
                contentType,
                stream,
                new UploadObjectOptions { IfGenerationMatch = 0 },
                cancellationToken: cancellationToken);

            return new CloudObjectWriteResult(
                objectName,
                uploaded.Generation ?? throw new InvalidOperationException(
                    "GCS did not return an object generation."),
                Created: true);
        }
        catch (GoogleApiException ex) when (
            ex.HttpStatusCode == HttpStatusCode.PreconditionFailed ||
            ex.HttpStatusCode == HttpStatusCode.Conflict)
        {
            var existing = await _client.GetObjectAsync(
                BucketName,
                objectName,
                cancellationToken: cancellationToken);

            long generation = existing.Generation ??
                              throw new InvalidOperationException(
                                  "Existing GCS object has no generation.");

            string verificationPath = Path.Combine(
                Path.GetTempPath(),
                $"swipeclock-gcs-{Guid.NewGuid():N}.verify");

            try
            {
                await DownloadAndVerifyAsync(
                    objectName,
                    verificationPath,
                    expectedSha256,
                    generation,
                    cancellationToken);
            }
            finally
            {
                if (File.Exists(verificationPath))
                    File.Delete(verificationPath);
            }

            return new CloudObjectWriteResult(
                objectName,
                generation,
                Created: false);
        }
    }

    public async Task DownloadAndVerifyAsync(
        string objectName,
        string localPath,
        string expectedSha256,
        long expectedGeneration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
        ValidateSha256(expectedSha256);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedGeneration);

        string fullPath = Path.GetFullPath(localPath);
        string directory = Path.GetDirectoryName(fullPath) ??
                           throw new InvalidOperationException("Invalid destination directory.");
        Directory.CreateDirectory(directory);

        if (File.Exists(fullPath))
        {
            await VerifyLocalFileAsync(fullPath, expectedSha256, cancellationToken);
            return;
        }

        string temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             81920,
                             FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await _client.DownloadObjectAsync(
                    BucketName,
                    objectName,
                    stream,
                    new DownloadObjectOptions { Generation = expectedGeneration },
                    cancellationToken: cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

// Verify the downloaded payload before making it available locally.
            await VerifyLocalFileAsync(
                temporaryPath,
                expectedSha256,
                cancellationToken);

            try
            {
                // Publish the verified file without overwriting another recovery task.
                File.Move(temporaryPath, fullPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(fullPath))
            {
                // Another recovery task may have published the same batch first.
                // Accept that file only if its contents match the expected SHA-256.
                await VerifyLocalFileAsync(
                    fullPath,
                    expectedSha256,
                    cancellationToken);
            }
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public async Task<(string Json, long Generation)> DownloadJsonAsync(
        string objectName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);

        var metadata = await _client.GetObjectAsync(
            BucketName,
            objectName,
            cancellationToken: cancellationToken);

        long generation = metadata.Generation ??
                          throw new InvalidOperationException("GCS object has no generation.");

        await using var stream = new MemoryStream();
        await _client.DownloadObjectAsync(
            BucketName,
            objectName,
            stream,
            new DownloadObjectOptions { Generation = generation },
            cancellationToken: cancellationToken);

        return (Encoding.UTF8.GetString(stream.ToArray()), generation);
    }

    public async Task<long> UpdateJsonAsync(
        string objectName,
        string json,
        long expectedGeneration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentNullException.ThrowIfNull(json);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedGeneration);

        byte[] bytes = new UTF8Encoding(false).GetBytes(json);
        await using var stream = new MemoryStream(bytes, writable: false);

        var updated = await _client.UploadObjectAsync(
            BucketName,
            objectName,
            "application/json",
            stream,
            new UploadObjectOptions { IfGenerationMatch = expectedGeneration },
            cancellationToken: cancellationToken);

        return updated.Generation ?? throw new InvalidOperationException(
            "GCS did not return the updated generation.");
    }

    // Discover persisted manifests belonging to an existing migration.
// Read-only: does not modify GCS objects or migration state.
    public async Task<IReadOnlyList<Guid>> ListManifestBatchIdsAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        string prefix = $"runs/{runId:N}/manifests/";

        var batchIds = new HashSet<Guid>();

        var objects = _client.ListObjectsAsync(
            BucketName,
            prefix: prefix);

        await foreach (var item in objects.WithCancellation(
                           cancellationToken))
        {
            string fileName = Path.GetFileName(item.Name);

            const string suffix = ".manifest.json";

            if (!fileName.EndsWith(
                    suffix,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Unexpected object in manifest directory: {item.Name}");
            }

            string batchIdText = fileName[..^suffix.Length];

            if (!Guid.TryParseExact(
                    batchIdText,
                    "N",
                    out Guid batchId))
            {
                throw new InvalidOperationException(
                    $"Invalid manifest batch ID: {item.Name}");
            }

            if (!batchIds.Add(batchId))
            {
                throw new InvalidOperationException(
                    $"Duplicate manifest batch ID: {batchId}");
            }
        }

        return batchIds.OrderBy(id => id).ToArray();
    }


    public async Task<long> GetGenerationAsync(
        string objectName,
        CancellationToken cancellationToken = default)
    {
        var metadata = await _client.GetObjectAsync(
            BucketName,
            objectName,
            cancellationToken: cancellationToken);

        return metadata.Generation ?? throw new InvalidOperationException(
            "GCS object has no generation.");
    }

    public static async Task<string> ComputeSha256Async(
        string path,
        CancellationToken cancellationToken = default)
    {
        await using var stream = OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static async Task VerifyLocalFileAsync(
        string path,
        string expectedSha256,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Recovery file is missing.", path);

        string actual = await ComputeSha256Async(path, cancellationToken);
        if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"SHA-256 verification failed for '{path}'.");
    }

    private static FileStream OpenRead(string path) => new(
        path,
        FileMode.Open,
        FileAccess.Read,
        FileShare.Read,
        81920,
        FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static void ValidateSha256(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        if (value.Length != 64 || !value.All(Uri.IsHexDigit))
            throw new ArgumentException("Expected a 64-character SHA-256 value.", nameof(value));
    }

    private static Guid Validate(Guid value, string parameterName)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("Identifier cannot be empty.", parameterName);
        return value;
    }
}