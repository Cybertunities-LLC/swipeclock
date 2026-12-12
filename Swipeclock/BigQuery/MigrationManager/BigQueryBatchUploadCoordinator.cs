using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Google.Cloud.BigQuery.V2;

public sealed class BigQueryBatchUploadCoordinator
{
    private readonly BigQueryBatchManifestStore _manifestStore;

    private readonly BigQueryBatchManifestStatusManager
        _statusManager;

    private readonly BigQueryCloudRecoveryStore _cloudStore;

    private readonly string _payloadDirectory;

    private readonly string _jobLocation;

    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public BigQueryBatchUploadCoordinator(
        BigQueryBatchManifestStore manifestStore,
        BigQueryBatchManifestStatusManager statusManager,
        BigQueryCloudRecoveryStore cloudStore,
        string payloadDirectory,
        string jobLocation)
    {
        _manifestStore = manifestStore ??
                         throw new ArgumentNullException(
                             nameof(manifestStore));

        _statusManager = statusManager ??
                         throw new ArgumentNullException(
                             nameof(statusManager));

        _cloudStore = cloudStore ??
                      throw new ArgumentNullException(nameof(cloudStore));

        ArgumentException.ThrowIfNullOrWhiteSpace(
            payloadDirectory);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            jobLocation);

        _payloadDirectory =
            Path.GetFullPath(payloadDirectory);

        _jobLocation = jobLocation;
    }

    // =========================================================
    // PREPARE AND PERSIST BATCH
    // =========================================================

    public async Task<BigQueryBatchManifest> PrepareAsync(
        BigQueryBufferedBatch batch,
        Guid runId,
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);

        cancellationToken.ThrowIfCancellationRequested();

        // =====================================================
        // CREATE DURABLE PAYLOAD
        // =====================================================

        BigQueryBatchManifest manifest =
            await BigQueryBatchPayloadWriter.WriteAsync(
                batch,
                runId,
                batchId,
                _jobLocation,
                _payloadDirectory,
                uploadAttemptNumber: 1,
                cancellationToken: cancellationToken);

        string payloadObject =
            BigQueryCloudRecoveryStore.GetPayloadObjectName(
                runId,
                batchId);

        CloudObjectWriteResult payloadWrite =
            await _cloudStore.EnsureImmutableAsync(
                manifest.PayloadLocation!,
                payloadObject,
                "application/x-ndjson",
                manifest.PayloadHash,
                cancellationToken);

        string manifestObject =
            BigQueryCloudRecoveryStore.GetManifestObjectName(
                runId,
                batchId);

        manifest = manifest with
        {
            CloudPayloadBucket =
                BigQueryCloudRecoveryStore.BucketName,
            CloudPayloadObject = payloadObject,
            CloudPayloadGeneration = payloadWrite.Generation,
            CloudManifestObject = manifestObject,
            CloudManifestGeneration = null
        };

        // =====================================================
        // PERSIST MANIFEST
        // =====================================================

        string manifestPath = await _manifestStore.SaveAsync(
            manifest,
            cancellationToken);

        string manifestSha256 =
            await BigQueryCloudRecoveryStore.ComputeSha256Async(
                manifestPath,
                cancellationToken);

        CloudObjectWriteResult manifestWrite =
            await _cloudStore.EnsureImmutableAsync(
                manifestPath,
                manifestObject,
                "application/json",
                manifestSha256,
                cancellationToken);

        manifest = manifest with
        {
            CloudManifestGeneration = manifestWrite.Generation
        };

        await _manifestStore.ReplaceAsync(
            manifest,
            cancellationToken);

        // Return the persisted version rather than relying
        // on the original in-memory object.
        return await _manifestStore.LoadAndVerifyAsync(
                   runId,
                   batchId,
                   cancellationToken)
               ?? throw new InvalidOperationException(
                   "Batch manifest was not found after saving.");
    }

    // =========================================================
    // UPLOAD PREPARED BATCH
    // =========================================================

    // =========================================================
// MEMORY-BOUNDED BATCH UPLOAD
// =========================================================

    public Task<BigQueryBatchManifest> UploadAsync(
        BigQueryClient client,
        Guid runId,
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        return BigQueryBatchUploadThrottle.ExecuteAsync(
            () => UploadCoreAsync(
                client,
                runId,
                batchId,
                cancellationToken),
            cancellationToken);
    }


    public async Task<BigQueryBatchManifest> UploadCoreAsync(
        BigQueryClient client,
        Guid runId,
        Guid batchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        cancellationToken.ThrowIfCancellationRequested();

        // =====================================================
        // LOAD AND VERIFY MANIFEST
        // =====================================================

        BigQueryBatchManifest manifest =
            await _manifestStore.LoadAndVerifyAsync(
                runId,
                batchId,
                cancellationToken)
            ?? throw new FileNotFoundException(
                "Batch manifest does not exist.");


        // =====================================================
// FINAL BATCH UPLOAD SAFETY VALIDATION
// =====================================================

// Confirm manifest identity.
        if (manifest.RunId != runId ||
            manifest.BatchId != batchId)
        {
            throw new InvalidOperationException(
                "Batch manifest identity mismatch.");
        }

// Confirm this is a registered migration data table.
        if (!BigQueryBatchSchemaHelper.IsMigrationDataTable(
                manifest.TableId))
        {
            throw new InvalidOperationException(
                $"Unsupported migration table: {manifest.TableId}");
        }

// Confirm deterministic BigQuery job identity.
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
                "Batch BigQuery job ID mismatch.");
        }

// Verify the destination table has BatchId support.
        var destinationTable = await client.GetTableAsync(
            BigQueryHelper.DatasetId,
            manifest.TableId);

        BigQueryBatchSchemaInitializer.ValidateBatchIdSchema(
            manifest.TableId,
            destinationTable.Resource.Schema);

// Verify original payload integrity.
        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

// Only states that can safely reuse the deterministic job ID
// may enter the upload path. Committed/Verified batches are
// terminal and Failed batches require explicit investigation.
        if (manifest.Status is not (
                BigQueryBatchStatus.Planned or
                BigQueryBatchStatus.Submitted or
                BigQueryBatchStatus.Unknown))
        {
            throw new InvalidOperationException(
                $"Batch {batchId:N} is {manifest.Status}. " +
                "It cannot be submitted automatically.");
        }

        Console.WriteLine(
            $"Batch {batchId:N} passed upload preflight validation.");


        // =====================================================
        // VALIDATE SUBMISSION STATE
        // =====================================================

        if (!string.Equals(
                manifest.BigQueryJobLocation,
                _jobLocation,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Batch job location does not match " +
                "the coordinator configuration.");
        }


        // =====================================================
// VALIDATE PERSISTED PAYLOAD IDENTITIES
// =====================================================

// Verify that every record belongs to the expected
// migration run, batch, and originating site.
//
// Also verify per-site record counts and payload integrity.
//
// This must happen before changing the manifest status
// from Planned to Submitted.
        await BigQueryBatchPayloadIdentityValidator.ValidateAsync(
            manifest,
            cancellationToken);


        // =====================================================
        // READ ORIGINAL PAYLOAD
        // =====================================================

        IReadOnlyList<JsonObject> records =
            await ReadPayloadAsync(
                manifest,
                cancellationToken);

        if (records.Count != manifest.ExpectedRecordCount)
        {
            throw new InvalidOperationException(
                "Payload record count does not match " +
                "the manifest expected record count.");
        }

        // =====================================================
        // MARK SUBMISSION INTENT
        // =====================================================

        // Persist Submitted BEFORE invoking BigQuery.
        //
        // If the process crashes after this transition,
        // recovery must inspect the deterministic job ID.
        //
        // A Submitted manifest does not prove that BigQuery
        // accepted the job.

        if (manifest.Status == BigQueryBatchStatus.Planned)
        {
            manifest = await _statusManager.TransitionAsync(
                runId,
                batchId,
                BigQueryBatchStatus.Planned,
                BigQueryBatchStatus.Submitted,
                cancellationToken: cancellationToken);
        }

        // =====================================================
        // SUBMIT DETERMINISTIC BIGQUERY LOAD JOB
        // =====================================================

        BigQueryUploadResult result;

        try
        {
            // Records were already enriched by
            // PrepareMigrationRecords().
            //
            // Do not supply runId/capturedAtUtc again.
            //
            // UploadBatchAsync reuses an existing job when
            // the deterministic job ID already exists.
            result = await BigQueryHelper.UploadBatchAsync(
                client,
                manifest.TableId,
                records,
                jobId: manifest.BigQueryJobId,
                jobLocation: manifest.BigQueryJobLocation);
        }
        catch (Exception ex)
        {
            // The request may have reached BigQuery even
            // though the application received an exception.
            //
            // Never classify this as Failed automatically.
            //
            // Preserve the original job ID for reconciliation.

            try
            {
                if (manifest.Status == BigQueryBatchStatus.Submitted)
                {
                    await _statusManager.TransitionAsync(
                        runId,
                        batchId,
                        BigQueryBatchStatus.Submitted,
                        BigQueryBatchStatus.Unknown,
                        errorMessage:
                        "BigQuery upload outcome is uncertain: " +
                        ex.Message,
                        cancellationToken: CancellationToken.None);
                }
            }
            catch (Exception trackingException)
            {
                Console.Error.WriteLine(
                    "Unable to persist uncertain batch status: " +
                    trackingException);
            }

            throw;
        }

        // =====================================================
        // VALIDATE RETURNED JOB IDENTITY
        // =====================================================

        bool identityMatches =
            string.Equals(
                result.JobId,
                manifest.BigQueryJobId,
                StringComparison.Ordinal) &&
            string.Equals(
                result.JobProjectId,
                manifest.BigQueryJobProjectId,
                StringComparison.Ordinal) &&
            string.Equals(
                result.JobLocation,
                manifest.BigQueryJobLocation,
                StringComparison.OrdinalIgnoreCase);

        if (!identityMatches)
        {
            return await MarkUnknownAsync(
                manifest,
                "BigQuery returned a job identity that " +
                "does not match the batch manifest.");
        }

        // =====================================================
        // VALIDATE EXPECTED RECORD COUNT
        // =====================================================

        if (result.ExpectedRecordCount !=
            manifest.ExpectedRecordCount)
        {
            return await MarkUnknownAsync(
                manifest,
                "BigQuery upload result expected count " +
                "does not match the batch manifest.");
        }

        // =====================================================
        // HANDLE UNCONFIRMED UPLOAD COUNT
        // =====================================================

        if (!result.UploadedRecordCount.HasValue)
        {
            return await MarkUnknownAsync(
                manifest,
                "BigQuery completed the load job but did " +
                "not return a confirmed uploaded record count.");
        }

        // =====================================================
        // VALIDATE ACTUAL RECORD COUNT
        // =====================================================

        if (result.UploadedRecordCount.Value !=
            manifest.ExpectedRecordCount)
        {
            return await MarkUnknownAsync(
                manifest,
                "BigQuery uploaded record count differs " +
                "from the manifest expected record count.");
        }

        // =====================================================
        // MARK BATCH COMMITTED
        // =====================================================

        // Committed means the deterministic load job
        // completed successfully and reported the
        // expected output row count.
        //
        // Verified is reserved for independent
        // reconciliation.

        return await _statusManager.TransitionAsync(
            runId,
            batchId,
            manifest.Status,
            BigQueryBatchStatus.Committed,
            uploadedRecordCount:
            result.UploadedRecordCount.Value,
            cancellationToken: CancellationToken.None);
    }

    // =========================================================
    // PREPARE AND UPLOAD
    // =========================================================

    public async Task<BigQueryBatchManifest>
        PrepareAndUploadAsync(
            BigQueryClient client,
            BigQueryBufferedBatch batch,
            Guid runId,
            Guid batchId,
            CancellationToken cancellationToken = default)
    {
        await PrepareAsync(
            batch,
            runId,
            batchId,
            cancellationToken);

        return await UploadAsync(
            client,
            runId,
            batchId,
            cancellationToken);
    }

    // =========================================================
    // MARK UNCERTAIN OUTCOME
    // =========================================================

    private async Task<BigQueryBatchManifest> MarkUnknownAsync(
        BigQueryBatchManifest manifest,
        string reason)
    {
        return await _statusManager.TransitionAsync(
            manifest.RunId,
            manifest.BatchId,
            BigQueryBatchStatus.Submitted,
            BigQueryBatchStatus.Unknown,
            errorMessage: reason,
            cancellationToken: CancellationToken.None);
    }

    // =========================================================
    // READ AND VALIDATE NDJSON PAYLOAD
    // =========================================================

    private static async Task<IReadOnlyList<JsonObject>>
        ReadPayloadAsync(
            BigQueryBatchManifest manifest,
            CancellationToken cancellationToken)
    {
        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

        string payloadPath =
            manifest.PayloadLocation
            ?? throw new InvalidOperationException(
                "Manifest payload location is missing.");

        var records = new List<JsonObject>();

        using var stream = new FileStream(
            payloadPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            options: FileOptions.Asynchronous);

        using var reader = new StreamReader(
            stream,
            new UTF8Encoding(false),
            detectEncodingFromByteOrderMarks: true);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string? line =
                await reader.ReadLineAsync(cancellationToken);

            if (line == null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                throw new InvalidOperationException(
                    "Batch payload contains an empty NDJSON line.");
            }

            JsonNode? node = JsonNode.Parse(line);

            if (node is not JsonObject record)
            {
                throw new InvalidOperationException(
                    "Batch payload contains a non-object JSON record.");
            }

            records.Add(record);

            if (records.Count > manifest.ExpectedRecordCount)
            {
                throw new InvalidOperationException(
                    "Batch payload contains more records " +
                    "than expected.");
            }
        }

        if (records.Count != manifest.ExpectedRecordCount)
        {
            throw new InvalidOperationException(
                "Batch payload record count mismatch.");
        }

        // Verify the file again after reading it.
        // This detects changes made during payload loading.

        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

        return records;
    }
}
