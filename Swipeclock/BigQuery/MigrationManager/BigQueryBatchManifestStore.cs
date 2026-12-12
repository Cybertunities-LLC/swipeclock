using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

public sealed class BigQueryBatchManifestStore
{
    private readonly string _manifestDirectory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = false
    };

    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public BigQueryBatchManifestStore(string manifestDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            manifestDirectory);

        _manifestDirectory =
            Path.GetFullPath(manifestDirectory);
    }

    // =========================================================
    // GET MANIFEST PATH
    // =========================================================

    public string GetManifestPath(
        Guid runId,
        Guid batchId)
    {
        ValidateIdentifiers(runId, batchId);

        string runDirectory = Path.Combine(
            _manifestDirectory,
            runId.ToString("N"));

        string fileName =
            $"{batchId:N}.manifest.json";

        return Path.Combine(
            runDirectory,
            fileName);
    }

    // =========================================================
    // SAVE NEW MANIFEST
    // =========================================================

    public async Task<string> SaveAsync(
        BigQueryBatchManifest manifest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        ValidateManifest(manifest);

        cancellationToken.ThrowIfCancellationRequested();

        string manifestPath = GetManifestPath(
            manifest.RunId,
            manifest.BatchId);

        string directory =
            Path.GetDirectoryName(manifestPath)
            ?? throw new InvalidOperationException(
                "Unable to determine manifest directory.");

        Directory.CreateDirectory(directory);

        // Verify the payload before persisting its manifest.
        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

        string json = JsonSerializer.Serialize(
            manifest,
            JsonOptions);

        byte[] bytes = new UTF8Encoding(false).GetBytes(json);

        // If the manifest already exists, do not overwrite it.
        if (File.Exists(manifestPath))
        {
            await VerifyExistingManifestAsync(
                manifestPath,
                manifest,
                cancellationToken);

            return manifestPath;
        }

        // Write to a unique temporary file in the same
        // directory so the final rename is atomic on
        // supported local filesystems.
        string temporaryPath =
            manifestPath +
            "." +
            Guid.NewGuid().ToString("N") +
            ".tmp";

        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             bufferSize: 81920,
                             options: FileOptions.Asynchronous |
                                      FileOptions.WriteThrough))
            {
                await stream.WriteAsync(
                    bytes,
                    cancellationToken);

                await stream.FlushAsync(
                    cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();

            // Never overwrite an existing manifest.
            try
            {
                File.Move(
                    temporaryPath,
                    manifestPath,
                    overwrite: false);
            }
            catch (IOException) when (File.Exists(manifestPath))
            {
                // Another writer may have persisted the
                // manifest concurrently.
                //
                // Accept only identical manifest contents.

                await VerifyExistingManifestAsync(
                    manifestPath,
                    manifest,
                    cancellationToken);
            }

            return manifestPath;
        }
        finally
        {
            // Remove an abandoned temporary file.
            // Never delete the final manifest.
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    // =========================================================
    // LOAD MANIFEST
    // =========================================================

    public async Task<BigQueryBatchManifest?> LoadAsync(
        Guid runId,
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        ValidateIdentifiers(runId, batchId);

        string manifestPath =
            GetManifestPath(runId, batchId);

        if (!File.Exists(manifestPath))
        {
            return null;
        }

        string json = await File.ReadAllTextAsync(
            manifestPath,
            cancellationToken);

        BigQueryBatchManifest manifest =
            JsonSerializer.Deserialize<BigQueryBatchManifest>(
                json,
                JsonOptions)
            ?? throw new InvalidOperationException(
                "Manifest deserialization returned null: " +
                manifestPath);

        ValidateManifest(manifest);

        // Verify that the file contents match the identity
        // requested by the caller.
        if (manifest.RunId != runId ||
            manifest.BatchId != batchId)
        {
            throw new InvalidOperationException(
                "Manifest identity does not match its path: " +
                manifestPath);
        }

        return manifest;
    }

    // =========================================================
    // LOAD AND VERIFY MANIFEST
    // =========================================================

    public async Task<BigQueryBatchManifest?>
        LoadAndVerifyAsync(
            Guid runId,
            Guid batchId,
            CancellationToken cancellationToken = default)
    {
        BigQueryBatchManifest? manifest =
            await LoadAsync(
                runId,
                batchId,
                cancellationToken);

        if (manifest == null)
        {
            return null;
        }

        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

        return manifest;
    }

    // =========================================================
    // LOAD ALL MANIFESTS FOR A RUN
    // =========================================================

    public async Task<IReadOnlyList<BigQueryBatchManifest>>
        LoadRunAsync(
            Guid runId,
            CancellationToken cancellationToken = default)
    {
        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        string runDirectory = Path.Combine(
            _manifestDirectory,
            runId.ToString("N"));

        if (!Directory.Exists(runDirectory))
        {
            return Array.Empty<BigQueryBatchManifest>();
        }

        var manifests =
            new List<BigQueryBatchManifest>();

        string[] files = Directory.GetFiles(
            runDirectory,
            "*.manifest.json",
            SearchOption.TopDirectoryOnly);

        Array.Sort(
            files,
            StringComparer.Ordinal);

        foreach (string file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string fileName =
                Path.GetFileName(file);

            const string suffix = ".manifest.json";

            string batchIdText = fileName[
                ..^suffix.Length];

            if (!Guid.TryParseExact(
                    batchIdText,
                    "N",
                    out Guid batchId))
            {
                throw new InvalidOperationException(
                    "Invalid manifest filename: " +
                    fileName);
            }

            BigQueryBatchManifest? manifest =
                await LoadAsync(
                    runId,
                    batchId,
                    cancellationToken);

            if (manifest == null)
            {
                throw new FileNotFoundException(
                    "Manifest disappeared during enumeration.",
                    file);
            }

            manifests.Add(manifest);
        }

        return manifests;
    }

    // =========================================================
    // LOAD AND VERIFY ALL MANIFESTS FOR A RUN
    // =========================================================

    public async Task<IReadOnlyList<BigQueryBatchManifest>>
        LoadAndVerifyRunAsync(
            Guid runId,
            CancellationToken cancellationToken = default)
    {
        IReadOnlyList<BigQueryBatchManifest> manifests =
            await LoadRunAsync(
                runId,
                cancellationToken);

        foreach (BigQueryBatchManifest manifest in manifests)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
                manifest,
                cancellationToken);
        }

        return manifests;
    }

    // =========================================================
    // CHECK WHETHER MANIFEST EXISTS
    // =========================================================

    public bool Exists(
        Guid runId,
        Guid batchId)
    {
        string manifestPath =
            GetManifestPath(runId, batchId);

        return File.Exists(manifestPath);
    }

    // =========================================================
    // REPLACE LOCAL CACHE FROM AUTHORITATIVE CLOUD STATE
    // =========================================================

    public async Task<string> ReplaceAsync(
        BigQueryBatchManifest manifest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ValidateManifest(manifest);

        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

        string manifestPath = GetManifestPath(
            manifest.RunId,
            manifest.BatchId);

        string directory = Path.GetDirectoryName(manifestPath) ??
            throw new InvalidOperationException(
                "Unable to determine manifest directory.");

        Directory.CreateDirectory(directory);

        string temporaryPath = manifestPath + "." +
            Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            string json = JsonSerializer.Serialize(manifest, JsonOptions);
            await File.WriteAllTextAsync(
                temporaryPath,
                json,
                new UTF8Encoding(false),
                cancellationToken);

            File.Move(temporaryPath, manifestPath, overwrite: true);
            return manifestPath;
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    // =========================================================
    // VERIFY EXISTING MANIFEST
    // =========================================================

    private static async Task VerifyExistingManifestAsync(
        string manifestPath,
        BigQueryBatchManifest expected,
        CancellationToken cancellationToken)
    {
        string existingJson =
            await File.ReadAllTextAsync(
                manifestPath,
                cancellationToken);

        BigQueryBatchManifest existing =
            JsonSerializer.Deserialize<BigQueryBatchManifest>(
                existingJson,
                JsonOptions)
            ?? throw new InvalidOperationException(
                "Existing manifest is invalid: " +
                manifestPath);

        ValidateManifest(existing);

        // Compare canonical JSON representations.
        //
        // This prevents an existing batch identity from
        // silently acquiring different payload metadata,
        // job identifiers, or tracking information.

        string expectedJson =
            JsonSerializer.Serialize(
                expected,
                JsonOptions);

        string actualJson =
            JsonSerializer.Serialize(
                existing,
                JsonOptions);

        if (!string.Equals(
                expectedJson,
                actualJson,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "A different manifest already exists " +
                "for this batch. Refusing to overwrite: " +
                manifestPath);
        }

        // Existing manifest is identical.
        // Verify its associated payload as well.

        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            existing,
            cancellationToken);
    }

    // =========================================================
    // VALIDATE IDENTIFIERS
    // =========================================================

    private static void ValidateIdentifiers(
        Guid runId,
        Guid batchId)
    {
        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        if (batchId == Guid.Empty)
        {
            throw new ArgumentException(
                "BatchId cannot be empty.",
                nameof(batchId));
        }
    }

    // =========================================================
    // VALIDATE MANIFEST
    // =========================================================

    private static void ValidateManifest(
        BigQueryBatchManifest manifest)
    {
        ValidateIdentifiers(
            manifest.RunId,
            manifest.BatchId);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            manifest.TableId);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            manifest.PayloadHash);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            manifest.PayloadLocation);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            manifest.BigQueryJobId);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            manifest.BigQueryJobProjectId);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            manifest.BigQueryJobLocation);

        if (manifest.UploadAttemptNumber <= 0)
        {
            throw new InvalidOperationException(
                "Manifest upload attempt number must be positive.");
        }

        if (manifest.ExpectedRecordCount <= 0)
        {
            throw new InvalidOperationException(
                "Manifest expected record count must be positive.");
        }

        if (manifest.PayloadSizeBytes <= 0)
        {
            throw new InvalidOperationException(
                "Manifest payload size must be positive.");
        }

        if (manifest.SiteRecordCounts == null ||
            manifest.SiteRecordCounts.Count == 0)
        {
            throw new InvalidOperationException(
                "Manifest must contain site record counts.");
        }

        if (manifest.SiteRecordCounts.Any(
                entry =>
                    string.IsNullOrWhiteSpace(entry.Key) ||
                    entry.Value <= 0))
        {
            throw new InvalidOperationException(
                "Manifest contains invalid site record counts.");
        }

        long siteRecordTotal = 0;

        foreach (long count in manifest.SiteRecordCounts.Values)
        {
            siteRecordTotal = checked(siteRecordTotal + count);
        }

        if (siteRecordTotal != manifest.ExpectedRecordCount)
        {
            throw new InvalidOperationException(
                "Manifest expected record count does not " +
                "match the sum of site record counts.");
        }

        if (manifest.UploadedRecordCount.HasValue &&
            (manifest.UploadedRecordCount.Value < 0 ||
             manifest.UploadedRecordCount.Value >
             manifest.ExpectedRecordCount))
        {
            throw new InvalidOperationException(
                "Manifest uploaded record count is invalid.");
        }

        string expectedJobId =
            BigQueryBatchJobIdHelper.CreateUploadJobId(
                manifest.RunId,
                manifest.BatchId,
                manifest.TableId,
                manifest.UploadAttemptNumber);

        if (!string.Equals(
                manifest.BigQueryJobId,
                expectedJobId,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Manifest BigQuery job ID does not match " +
                "its deterministic identity.");
        }

        if (!string.Equals(
                manifest.BigQueryJobProjectId,
                BigQueryHelper.ProjectId,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Manifest BigQuery project ID is incorrect.");
        }

        if (manifest.CreatedAtUtc == default ||
            manifest.UpdatedAtUtc == default)
        {
            throw new InvalidOperationException(
                "Manifest timestamps are missing.");
        }
    }
}
