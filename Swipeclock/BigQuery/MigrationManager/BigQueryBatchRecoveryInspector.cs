using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.Bigquery.v2.Data;
using Google.Cloud.BigQuery.V2;

public enum BigQueryBatchRecoveryOutcome
{
    JobNotFound,
    JobRunning,
    JobCompleted,
    JobFailed,
    JobIdentityMismatch,
    PayloadInvalid,
    InspectionFailed
}

public sealed record BigQueryBatchRecoveryInspection(
    Guid RunId,
    Guid BatchId,
    string TableId,
    BigQueryBatchStatus ManifestStatus,
    BigQueryBatchRecoveryOutcome Outcome,
    string BigQueryJobId,
    long ExpectedRecordCount,
    long? BigQueryOutputRows,
    string? DiagnosticMessage
);

public sealed class BigQueryBatchRecoveryInspector
{
    private readonly BigQueryBatchManifestStore _store;

    public BigQueryBatchRecoveryInspector(
        BigQueryBatchManifestStore store)
    {
        _store = store ??
            throw new ArgumentNullException(nameof(store));
    }

    // =========================================================
    // INSPECT ALL BATCHES IN A MIGRATION RUN
    // =========================================================

    public async Task<IReadOnlyList<
        BigQueryBatchRecoveryInspection>> InspectRunAsync(
        BigQueryClient client,
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        IReadOnlyList<BigQueryBatchManifest> manifests =
            await _store.LoadRunAsync(
                runId,
                cancellationToken);

        var results =
            new List<BigQueryBatchRecoveryInspection>();

        foreach (BigQueryBatchManifest manifest in manifests)
        {
            cancellationToken.ThrowIfCancellationRequested();

            results.Add(
                await InspectBatchAsync(
                    client,
                    manifest,
                    cancellationToken));
        }

        return results;
    }

    // =========================================================
    // INSPECT ONE BATCH
    // =========================================================

    public async Task<BigQueryBatchRecoveryInspection>
        InspectBatchAsync(
            BigQueryClient client,
            BigQueryBatchManifest manifest,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(manifest);

        cancellationToken.ThrowIfCancellationRequested();

        BigQueryBatchRecoveryInspection Result(
            BigQueryBatchRecoveryOutcome outcome,
            long? outputRows = null,
            string? message = null)
        {
            return new BigQueryBatchRecoveryInspection(
                manifest.RunId,
                manifest.BatchId,
                manifest.TableId,
                manifest.Status,
                outcome,
                manifest.BigQueryJobId,
                manifest.ExpectedRecordCount,
                outputRows,
                message);
        }

        // =====================================================
        // VERIFY DURABLE PAYLOAD
        // =====================================================

        try
        {
            await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
                manifest,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result(
                BigQueryBatchRecoveryOutcome.PayloadInvalid,
                message: ex.Message);
        }

        // =====================================================
        // VERIFY DETERMINISTIC JOB ID
        // =====================================================

        string expectedJobId;

        try
        {
            expectedJobId =
                BigQueryBatchJobIdHelper.CreateUploadJobId(
                    manifest.RunId,
                    manifest.BatchId,
                    manifest.TableId,
                    manifest.UploadAttemptNumber);
        }
        catch (Exception ex)
        {
            return Result(
                BigQueryBatchRecoveryOutcome.JobIdentityMismatch,
                message: ex.Message);
        }

        if (!string.Equals(
                expectedJobId,
                manifest.BigQueryJobId,
                StringComparison.Ordinal))
        {
            return Result(
                BigQueryBatchRecoveryOutcome.JobIdentityMismatch,
                message:
                    "Manifest contains an unexpected job ID.");
        }

        // =====================================================
        // RETRIEVE BIGQUERY JOB
        // =====================================================

        BigQueryJob job;

        try
        {
            var reference = new JobReference
            {
                ProjectId = manifest.BigQueryJobProjectId,
                JobId = manifest.BigQueryJobId,
                Location = manifest.BigQueryJobLocation
            };

            job = await client.GetJobAsync(reference);
        }
        catch (Google.GoogleApiException ex)
            when (ex.HttpStatusCode == HttpStatusCode.NotFound)
        {
            return Result(
                BigQueryBatchRecoveryOutcome.JobNotFound,
                message:
                    "No matching BigQuery job was found. " +
                    "Do not automatically resubmit.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result(
                BigQueryBatchRecoveryOutcome.InspectionFailed,
                message: ex.Message);
        }

        // =====================================================
        // VALIDATE JOB IDENTITY AND DESTINATION
        // =====================================================

        var jobReference = job.Resource.JobReference;
        var load = job.Resource.Configuration?.Load;
        var destination = load?.DestinationTable;

        bool identityMatches =
            jobReference != null &&
            string.Equals(
                jobReference.ProjectId,
                manifest.BigQueryJobProjectId,
                StringComparison.Ordinal) &&
            string.Equals(
                jobReference.JobId,
                manifest.BigQueryJobId,
                StringComparison.Ordinal) &&
            string.Equals(
                jobReference.Location,
                manifest.BigQueryJobLocation,
                StringComparison.OrdinalIgnoreCase) &&
            destination != null &&
            string.Equals(
                destination.ProjectId,
                BigQueryHelper.ProjectId,
                StringComparison.Ordinal) &&
            string.Equals(
                destination.DatasetId,
                BigQueryHelper.DatasetId,
                StringComparison.Ordinal) &&
            string.Equals(
                destination.TableId,
                manifest.TableId,
                StringComparison.Ordinal) &&
            string.Equals(
                load?.WriteDisposition,
                "WRITE_APPEND",
                StringComparison.Ordinal);

        if (!identityMatches)
        {
            return Result(
                BigQueryBatchRecoveryOutcome.JobIdentityMismatch,
                message:
                    "BigQuery job identity or destination " +
                    "does not match the manifest.");
        }

        // =====================================================
        // INSPECT JOB STATUS
        // =====================================================

        string? state = job.Resource.Status?.State;

        if (!string.Equals(
                state,
                "DONE",
                StringComparison.OrdinalIgnoreCase))
        {
            return Result(
                BigQueryBatchRecoveryOutcome.JobRunning,
                message:
                    $"BigQuery job state: {state ?? "UNKNOWN"}");
        }

        if (job.Resource.Status?.ErrorResult != null ||
            job.Resource.Status?.Errors?.Count > 0)
        {
            string error =
                job.Resource.Status.ErrorResult?.Message
                ?? string.Join(
                    "; ",
                    job.Resource.Status.Errors!
                        .Select(e => e.Message));

            return Result(
                BigQueryBatchRecoveryOutcome.JobFailed,
                message: error);
        }

        // =====================================================
        // EXTRACT OUTPUT ROW COUNT
        // =====================================================

        long? outputRows =
            job.Resource.Statistics?.Load?.OutputRows;

        return Result(
            BigQueryBatchRecoveryOutcome.JobCompleted,
            outputRows,
            outputRows == manifest.ExpectedRecordCount
                ? "BigQuery load job completed with the " +
                  "expected output row count."
                : "BigQuery job completed, but the output " +
                  "row count is missing or differs from " +
                  "the expected count. Reconciliation required.");
    }
}