using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

public static class BigQueryBatchPayloadWriter
{
    private static readonly UTF8Encoding Utf8 = new(false);

    // =========================================================
    // WRITE STREAMING BATCH PAYLOAD
    // =========================================================

    public static async Task<BigQueryBatchManifest> WriteAsync(
        BigQueryBufferedBatch batch,
        Guid runId,
        Guid batchId,
        string jobLocation,
        string payloadDirectory,
        int uploadAttemptNumber = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        ArgumentException.ThrowIfNullOrWhiteSpace(jobLocation);
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadDirectory);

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

        if (uploadAttemptNumber <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(uploadAttemptNumber));
        }

        if (batch.RecordCount <= 0)
        {
            throw new InvalidOperationException(
                "Cannot persist an empty batch.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        // =====================================================
        // VALIDATE SITE RECORD COUNTS
        // =====================================================

        long expectedRecordCount = 0;

        foreach (var entry in batch.SiteRecordCounts)
        {
            if (string.IsNullOrWhiteSpace(entry.Key) ||
                entry.Value <= 0)
            {
                throw new InvalidOperationException(
                    "Invalid site record count.");
            }

            expectedRecordCount = checked(
                expectedRecordCount + entry.Value);
        }

        if (expectedRecordCount != batch.RecordCount)
        {
            throw new InvalidOperationException(
                "Site record counts do not match batch size.");
        }

        // =====================================================
        // GENERATE DETERMINISTIC BIGQUERY JOB ID
        // =====================================================

        string jobId =
            BigQueryBatchJobIdHelper.CreateUploadJobId(
                runId,
                batchId,
                batch.TableId,
                uploadAttemptNumber);

        // =====================================================
        // PREPARE FILE PATHS
        // =====================================================

        string directory =
            Path.GetFullPath(payloadDirectory);

        Directory.CreateDirectory(directory);

        string fileName =
            $"{runId:N}_{batchId:N}_{batch.TableId}.ndjson";

        string payloadPath =
            Path.Combine(directory, fileName);

        string temporaryPath =
            payloadPath +
            "." +
            Guid.NewGuid().ToString("N") +
            ".tmp";

        string payloadHash;
        long payloadSizeBytes = 0;

        // =====================================================
        // STREAM RECORDS TO TEMPORARY FILE
        // =====================================================

        try
        {
            using var hash =
                IncrementalHash.CreateHash(
                    HashAlgorithmName.SHA256);

            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             bufferSize: 81920,
                             options:
                                 FileOptions.Asynchronous |
                                 FileOptions.WriteThrough))
            {
                foreach (var record in batch.Records)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    if (record == null)
                    {
                        throw new InvalidOperationException(
                            "Batch contains a null record.");
                    }

                    // Serialize only one record at a time.
                    string json = record.ToJsonString();

                    byte[] recordBytes =
                        Utf8.GetBytes(json);

                    // Write JSON record.
                    await stream.WriteAsync(
                        recordBytes,
                        cancellationToken);

                    hash.AppendData(recordBytes);

                    payloadSizeBytes = checked(
                        payloadSizeBytes +
                        recordBytes.LongLength);

                    // NDJSON requires one newline per record.
                    byte[] newline = { (byte)'\n' };

                    await stream.WriteAsync(
                        newline,
                        cancellationToken);

                    hash.AppendData(newline);

                    payloadSizeBytes = checked(
                        payloadSizeBytes + 1);
                }

                await stream.FlushAsync(
                    cancellationToken);
            }

            // =================================================
            // FINALIZE SHA-256 HASH
            // =================================================

            payloadHash =
                Convert.ToHexString(
                    hash.GetHashAndReset())
                    .ToLowerInvariant();

            // =================================================
            // VERIFY TEMPORARY FILE
            // =================================================

            await VerifyFileAsync(
                temporaryPath,
                payloadHash,
                payloadSizeBytes,
                cancellationToken);

            // =================================================
            // PUBLISH IMMUTABLE PAYLOAD
            // =================================================

            if (File.Exists(payloadPath))
            {
                // Never overwrite an existing payload.
                // Reuse only when its contents match.

                await VerifyFileAsync(
                    payloadPath,
                    payloadHash,
                    payloadSizeBytes,
                    cancellationToken);
            }
            else
            {
                try
                {
                    File.Move(
                        temporaryPath,
                        payloadPath,
                        overwrite: false);
                }
                catch (IOException)
                    when (File.Exists(payloadPath))
                {
                    // Another writer may have published
                    // the same batch concurrently.
                    //
                    // Accept only identical contents.

                    await VerifyFileAsync(
                        payloadPath,
                        payloadHash,
                        payloadSizeBytes,
                        cancellationToken);
                }
            }

            // =================================================
            // CREATE BATCH MANIFEST
            // =================================================

            DateTimeOffset now =
                DateTimeOffset.UtcNow;

            return new BigQueryBatchManifest
            {
                RunId = runId,

                BatchId = batchId,

                TableId = batch.TableId,

                UploadAttemptNumber =
                    uploadAttemptNumber,

                SiteRecordCounts =
                    new Dictionary<string, long>(
                        batch.SiteRecordCounts,
                        StringComparer.Ordinal),

                ExpectedRecordCount =
                    expectedRecordCount,

                UploadedRecordCount = null,

                PayloadSizeBytes =
                    payloadSizeBytes,

                PayloadHash =
                    payloadHash,

                PayloadLocation =
                    payloadPath,

                BigQueryJobId =
                    jobId,

                BigQueryJobProjectId =
                    BigQueryHelper.ProjectId,

                BigQueryJobLocation =
                    jobLocation,

                Status =
                    BigQueryBatchStatus.Planned,

                CreatedAtUtc = now,

                UpdatedAtUtc = now,

                SubmittedAtUtc = null,

                CompletedAtUtc = null,

                VerifiedAtUtc = null,

                ErrorMessage = null
            };
        }
        finally
        {
            // Remove incomplete or redundant temporary files.
            //
            // Never delete the published payload.

            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    // =========================================================
    // VERIFY PAYLOAD FROM MANIFEST
    // =========================================================

    public static async Task VerifyPayloadAsync(
        BigQueryBatchManifest manifest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        if (string.IsNullOrWhiteSpace(
                manifest.PayloadLocation))
        {
            throw new InvalidOperationException(
                "Manifest has no payload location.");
        }

        if (string.IsNullOrWhiteSpace(
                manifest.PayloadHash))
        {
            throw new InvalidOperationException(
                "Manifest has no payload hash.");
        }

        if (manifest.PayloadSizeBytes <= 0)
        {
            throw new InvalidOperationException(
                "Manifest has an invalid payload size.");
        }

        await VerifyFileAsync(
            manifest.PayloadLocation,
            manifest.PayloadHash,
            manifest.PayloadSizeBytes,
            cancellationToken);
    }

    // =========================================================
    // STREAMING FILE HASH VERIFICATION
    // =========================================================

    private static async Task VerifyFileAsync(
        string path,
        string expectedHash,
        long expectedSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "Batch payload is missing.",
                path);
        }

        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            options: FileOptions.Asynchronous);

        if (stream.Length != expectedSize)
        {
            throw new InvalidOperationException(
                "Batch payload size verification failed: " +
                path);
        }

        // SHA-256 is calculated directly from the stream.
        // The entire payload is never loaded into memory.

        byte[] actualHashBytes =
            await SHA256.HashDataAsync(
                stream,
                cancellationToken);

        string actualHash =
            Convert.ToHexString(actualHashBytes)
                .ToLowerInvariant();

        if (!string.Equals(
                actualHash,
                expectedHash,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Batch payload SHA-256 verification failed: " +
                path);
        }
    }
}