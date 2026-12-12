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

            await VerifyLocalFileAsync(temporaryPath, expectedSha256, cancellationToken);
            File.Move(temporaryPath, fullPath, overwrite: false);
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
