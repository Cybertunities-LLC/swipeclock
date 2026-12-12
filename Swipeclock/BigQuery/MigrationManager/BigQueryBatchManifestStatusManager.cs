using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

public sealed class BigQueryBatchManifestStatusManager
{
    private readonly BigQueryBatchManifestStore _store;

    private readonly BigQueryCloudRecoveryStore _cloudStore;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = false
    };

    private static readonly TimeSpan LockRetryInterval =
        TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan LockTimeout =
        TimeSpan.FromSeconds(30);

    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public BigQueryBatchManifestStatusManager(
        BigQueryBatchManifestStore store,
        BigQueryCloudRecoveryStore cloudStore)
    {
        _store = store ??
                 throw new ArgumentNullException(nameof(store));

        _cloudStore = cloudStore ??
                      throw new ArgumentNullException(nameof(cloudStore));
    }

    // =========================================================
    // UPDATE STATUS
    // =========================================================

    public async Task<BigQueryBatchManifest> TransitionAsync(
        Guid runId,
        Guid batchId,
        BigQueryBatchStatus expectedStatus,
        BigQueryBatchStatus newStatus,
        long? uploadedRecordCount = null,
        string? errorMessage = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string manifestPath =
            _store.GetManifestPath(runId, batchId);

        // Serialize updates across cooperating processes.
        await using FileStream lockStream =
            await AcquireLockAsync(
                manifestPath + ".lock",
                cancellationToken);

        BigQueryBatchManifest current =
            await _store.LoadAsync(
                runId,
                batchId,
                cancellationToken)
            ?? throw new FileNotFoundException(
                "Batch manifest does not exist.",
                manifestPath);

        // =====================================================
        // OPTIMISTIC STATUS VALIDATION
        // =====================================================

        if (current.Status != expectedStatus)
        {
            throw new InvalidOperationException(
                $"Batch {batchId} has status " +
                $"{current.Status}, but {expectedStatus} " +
                "was expected.");
        }

        ValidateTransition(
            current.Status,
            newStatus);

        ValidateRecordCount(
            current,
            newStatus,
            uploadedRecordCount);

        ValidateErrorMessage(
            newStatus,
            errorMessage);

        // Verify the original payload before advancing.
        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            current,
            cancellationToken);

        DateTimeOffset now = DateTimeOffset.UtcNow;

        // =====================================================
        // PRESERVE LIFECYCLE TIMESTAMPS
        // =====================================================

        DateTimeOffset? submittedAt =
            current.SubmittedAtUtc;

        DateTimeOffset? completedAt =
            current.CompletedAtUtc;

        DateTimeOffset? verifiedAt =
            current.VerifiedAtUtc;

        switch (newStatus)
        {
            case BigQueryBatchStatus.Submitted:
                submittedAt ??= now;
                break;

            case BigQueryBatchStatus.Committed:
                submittedAt ??= now;
                completedAt ??= now;
                break;

            case BigQueryBatchStatus.Verified:
                submittedAt ??= now;
                completedAt ??= now;
                verifiedAt ??= now;
                break;
        }

        // =====================================================
        // DETERMINE UPLOADED RECORD COUNT
        // =====================================================

        long? finalUploadedCount =
            uploadedRecordCount ??
            current.UploadedRecordCount;

        // =====================================================
        // CREATE UPDATED IMMUTABLE MANIFEST
        // =====================================================

        var updated = new BigQueryBatchManifest
        {
            RunId = current.RunId,

            BatchId = current.BatchId,

            TableId = current.TableId,

            UploadAttemptNumber =
                current.UploadAttemptNumber,

            SiteRecordCounts =
                new Dictionary<string, long>(
                    current.SiteRecordCounts,
                    StringComparer.Ordinal),

            ExpectedRecordCount =
                current.ExpectedRecordCount,

            UploadedRecordCount =
                finalUploadedCount,

            PayloadSizeBytes =
                current.PayloadSizeBytes,

            PayloadHash =
                current.PayloadHash,

            PayloadLocation =
                current.PayloadLocation,


            CloudPayloadBucket =
                current.CloudPayloadBucket,

            CloudPayloadObject =
                current.CloudPayloadObject,

            CloudPayloadGeneration =
                current.CloudPayloadGeneration,

            CloudManifestObject =
                current.CloudManifestObject,

            CloudManifestGeneration =
                current.CloudManifestGeneration,


            BigQueryJobId =
                current.BigQueryJobId,

            BigQueryJobProjectId =
                current.BigQueryJobProjectId,

            BigQueryJobLocation =
                current.BigQueryJobLocation,

            Status = newStatus,

            CreatedAtUtc =
                current.CreatedAtUtc,

            UpdatedAtUtc = now,

            SubmittedAtUtc = submittedAt,

            CompletedAtUtc = completedAt,

            VerifiedAtUtc = verifiedAt,

            ErrorMessage = errorMessage
        };

        // =====================================================
        // PERSIST AUTHORITATIVE CLOUD UPDATE, THEN LOCAL CACHE
        // =====================================================

        string cloudObject = current.CloudManifestObject ??
            throw new InvalidOperationException(
                "Manifest is missing its cloud object identity.");

        long cloudGeneration = current.CloudManifestGeneration ??
            await _cloudStore.GetGenerationAsync(
                cloudObject,
                cancellationToken);

        string cloudJson = JsonSerializer.Serialize(updated, JsonOptions);

        long newGeneration = await _cloudStore.UpdateJsonAsync(
            cloudObject,
            cloudJson,
            cloudGeneration,
            cancellationToken);

        updated = updated with
        {
            CloudManifestGeneration = newGeneration
        };

        await _store.ReplaceAsync(updated, cancellationToken);

        return updated;
    }

    // =========================================================
    // VALIDATE STATUS TRANSITION
    // =========================================================

    private static void ValidateTransition(
        BigQueryBatchStatus current,
        BigQueryBatchStatus next)
    {
        bool allowed = current switch
        {
            BigQueryBatchStatus.Planned =>
                next is BigQueryBatchStatus.Submitted
                    or BigQueryBatchStatus.Unknown
                    or BigQueryBatchStatus.Failed,

            BigQueryBatchStatus.Submitted =>
                next is BigQueryBatchStatus.Committed
                    or BigQueryBatchStatus.Unknown
                    or BigQueryBatchStatus.Failed,

            BigQueryBatchStatus.Committed =>
                next is BigQueryBatchStatus.Verified
                    or BigQueryBatchStatus.Unknown,

            BigQueryBatchStatus.Unknown =>
                next is BigQueryBatchStatus.Submitted
                    or BigQueryBatchStatus.Committed
                    or BigQueryBatchStatus.Failed,

            BigQueryBatchStatus.Failed =>
                next is BigQueryBatchStatus.Unknown,

            BigQueryBatchStatus.Verified =>
                false,

            _ => false
        };

        if (!allowed)
        {
            throw new InvalidOperationException(
                $"Invalid batch status transition: " +
                $"{current} -> {next}.");
        }
    }

    // =========================================================
    // VALIDATE UPLOADED RECORD COUNT
    // =========================================================

    private static void ValidateRecordCount(
        BigQueryBatchManifest manifest,
        BigQueryBatchStatus newStatus,
        long? uploadedRecordCount)
    {
        if (uploadedRecordCount.HasValue)
        {
            if (uploadedRecordCount.Value < 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(uploadedRecordCount));
            }

            if (uploadedRecordCount.Value >
                manifest.ExpectedRecordCount)
            {
                throw new InvalidOperationException(
                    "Uploaded record count exceeds " +
                    "the expected record count.");
            }
        }

        long? effectiveCount =
            uploadedRecordCount ??
            manifest.UploadedRecordCount;

        if (newStatus == BigQueryBatchStatus.Verified)
        {
            if (!effectiveCount.HasValue ||
                effectiveCount.Value !=
                manifest.ExpectedRecordCount)
            {
                throw new InvalidOperationException(
                    "A batch cannot be marked Verified " +
                    "unless its uploaded record count " +
                    "equals the expected record count.");
            }
        }
    }

    // =========================================================
    // VALIDATE ERROR MESSAGE
    // =========================================================

    private static void ValidateErrorMessage(
        BigQueryBatchStatus newStatus,
        string? errorMessage)
    {
        if (newStatus is
            BigQueryBatchStatus.Failed or
            BigQueryBatchStatus.Unknown)
        {
            if (string.IsNullOrWhiteSpace(errorMessage))
            {
                throw new InvalidOperationException(
                    "Failed and Unknown batch states " +
                    "require a diagnostic message.");
            }
        }
    }

    // =========================================================
    // ACQUIRE EXCLUSIVE FILE LOCK
    // =========================================================

    private static async Task<FileStream> AcquireLockAsync(
        string lockPath,
        CancellationToken cancellationToken)
    {
        string directory =
            Path.GetDirectoryName(lockPath)
            ?? throw new InvalidOperationException(
                "Unable to determine lock directory.");

        Directory.CreateDirectory(directory);

        DateTimeOffset deadline =
            DateTimeOffset.UtcNow + LockTimeout;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                return new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None);
            }
            catch (IOException)
            {
                if (DateTimeOffset.UtcNow >= deadline)
                {
                    throw new TimeoutException(
                        "Timed out waiting for manifest lock: " +
                        lockPath);
                }

                await Task.Delay(
                    LockRetryInterval,
                    cancellationToken);
            }
        }
    }

    // =========================================================
    // REPLACE EXISTING MANIFEST
    // =========================================================

    private static async Task ReplaceManifestAsync(
        string manifestPath,
        BigQueryBatchManifest manifest,
        CancellationToken cancellationToken)
    {
        string directory =
            Path.GetDirectoryName(manifestPath)
            ?? throw new InvalidOperationException(
                "Unable to determine manifest directory.");

        Directory.CreateDirectory(directory);

        string temporaryPath =
            manifestPath +
            "." +
            Guid.NewGuid().ToString("N") +
            ".tmp";

        string json =
            JsonSerializer.Serialize(
                manifest,
                JsonOptions);

        byte[] bytes =
            new UTF8Encoding(false).GetBytes(json);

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

            if (!File.Exists(manifestPath))
            {
                throw new FileNotFoundException(
                    "Manifest disappeared before update.",
                    manifestPath);
            }

            // Replace the existing manifest with the
            // fully written temporary file.
            //
            // The exclusive lock prevents cooperating
            // status writers from racing.
            //
            // Atomic replacement depends on the filesystem.

            File.Move(
                temporaryPath,
                manifestPath,
                overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
