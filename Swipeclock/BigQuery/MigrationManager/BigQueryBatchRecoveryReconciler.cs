
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Cloud.BigQuery.V2;

// =============================================================
// RECONCILIATION RESULT
// =============================================================

public sealed record BigQueryBatchReconciliationResult(
    Guid RunId,
    Guid BatchId,
    string TableId,
    BigQueryBatchStatus PreviousStatus,
    BigQueryBatchStatus CurrentStatus,
    BigQueryBatchRecoveryOutcome InspectionOutcome,
    bool StatusChanged,
    long ExpectedRecordCount,
    long? BigQueryOutputRows,
    string? DiagnosticMessage
);

// =============================================================
// RECOVERY RECONCILIATION SUMMARY
// =============================================================

public sealed class BigQueryBatchReconciliationSummary
{
    public Guid RunId { get; }

    public IReadOnlyList<BigQueryBatchReconciliationResult>
        Results { get; }

    public int TotalBatches => Results.Count;

    public int CommittedBatches =>
        Results.Count(
            result =>
                result.CurrentStatus ==
                BigQueryBatchStatus.Committed);

    public int VerifiedBatches =>
        Results.Count(
            result =>
                result.CurrentStatus ==
                BigQueryBatchStatus.Verified);

    public int UnresolvedBatches =>
        Results.Count(
            result =>
                result.CurrentStatus !=
                    BigQueryBatchStatus.Committed &&
                result.CurrentStatus !=
                    BigQueryBatchStatus.Verified);

    public int UpdatedBatches =>
        Results.Count(
            result => result.StatusChanged);

    public bool AllBatchesCommittedOrVerified =>
        Results.All(
            result =>
                result.CurrentStatus ==
                    BigQueryBatchStatus.Committed ||
                result.CurrentStatus ==
                    BigQueryBatchStatus.Verified);

    public BigQueryBatchReconciliationSummary(
        Guid runId,
        IReadOnlyList<BigQueryBatchReconciliationResult> results)
    {
        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        ArgumentNullException.ThrowIfNull(results);

        RunId = runId;

        Results = Array.AsReadOnly(
            results.ToArray());
    }
}

// =============================================================
// BIGQUERY BATCH RECOVERY RECONCILER
// =============================================================

public sealed class BigQueryBatchRecoveryReconciler
{
    private readonly BigQueryBatchManifestStore _store;

    private readonly BigQueryBatchManifestStatusManager
        _statusManager;

    private readonly BigQueryBatchRecoveryInspector
        _inspector;

    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public BigQueryBatchRecoveryReconciler(
        BigQueryBatchManifestStore store,
        BigQueryBatchManifestStatusManager statusManager,
        BigQueryBatchRecoveryInspector inspector)
    {
        _store = store ??
            throw new ArgumentNullException(
                nameof(store));

        _statusManager = statusManager ??
            throw new ArgumentNullException(
                nameof(statusManager));

        _inspector = inspector ??
            throw new ArgumentNullException(
                nameof(inspector));
    }

    // =========================================================
    // RECONCILE ENTIRE MIGRATION RUN
    // =========================================================

    public async Task<BigQueryBatchReconciliationSummary>
        ReconcileRunAsync(
            BigQueryClient client,
            Guid runId,
            CancellationToken cancellationToken = default)
    {
        IReadOnlyList<BigQueryBatchManifest> manifests =
            await _store.LoadRunAsync(
                runId,
                cancellationToken);

        return await ReconcileRunAsync(
            client,
            runId,
            manifests.Select(manifest => manifest.BatchId).ToArray(),
            cancellationToken);
    }

    // Reconcile only the batch identities sealed into the authoritative
    // cloud run. This prevents stale local manifests from another computer
    // or an abandoned preparation attempt from entering recovery.
    public async Task<BigQueryBatchReconciliationSummary>
        ReconcileRunAsync(
            BigQueryClient client,
            Guid runId,
            IReadOnlyCollection<Guid> authoritativeBatchIds,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(authoritativeBatchIds);

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        if (authoritativeBatchIds.Any(batchId => batchId == Guid.Empty) ||
            authoritativeBatchIds.Distinct().Count() != authoritativeBatchIds.Count)
        {
            throw new InvalidOperationException(
                "The authoritative recovery batch set is invalid.");
        }

        var results =
            new List<BigQueryBatchReconciliationResult>();

        foreach (Guid batchId in authoritativeBatchIds.OrderBy(value => value))
        {
            cancellationToken.ThrowIfCancellationRequested();

            BigQueryBatchManifest manifest =
                await _store.LoadAsync(
                    runId,
                    batchId,
                    cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Authoritative manifest {batchId:N} is missing.");

            BigQueryBatchReconciliationResult result =
                await ReconcileBatchAsync(
                    client,
                    manifest.RunId,
                    manifest.BatchId,
                    cancellationToken);

            results.Add(result);
        }

        var summary =
            new BigQueryBatchReconciliationSummary(
                runId,
                results);

        PrintSummary(summary);

        return summary;
    }

    // =========================================================
    // RECONCILE INDIVIDUAL BATCH
    // =========================================================

    public async Task<BigQueryBatchReconciliationResult>
        ReconcileBatchAsync(
            BigQueryClient client,
            Guid runId,
            Guid batchId,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        cancellationToken.ThrowIfCancellationRequested();

        BigQueryBatchManifest manifest =
            await _store.LoadAsync(
                runId,
                batchId,
                cancellationToken)
            ?? throw new InvalidOperationException(
                $"Manifest not found for batch {batchId}.");

        BigQueryBatchStatus previousStatus =
            manifest.Status;

        // =====================================================
        // INSPECT ORIGINAL BIGQUERY JOB
        // =====================================================

        BigQueryBatchRecoveryInspection inspection =
            await _inspector.InspectBatchAsync(
                client,
                manifest,
                cancellationToken);

        // =====================================================
        // HANDLE INCONCLUSIVE INSPECTION
        // =====================================================

        if (inspection.Outcome !=
            BigQueryBatchRecoveryOutcome.JobCompleted)
        {
            return CreateResult(
                manifest,
                previousStatus,
                inspection,
                false,
                inspection.DiagnosticMessage);
        }

        // =====================================================
        // VALIDATE BIGQUERY OUTPUT RECORD COUNT
        // =====================================================

        if (!inspection.BigQueryOutputRows.HasValue)
        {
            return CreateResult(
                manifest,
                previousStatus,
                inspection,
                false,
                "BigQuery completed the job but did not " +
                "report an output record count.");
        }

        if (inspection.BigQueryOutputRows.Value !=
            manifest.ExpectedRecordCount)
        {
            return CreateResult(
                manifest,
                previousStatus,
                inspection,
                false,
                "BigQuery output row count does not match " +
                "the manifest expected record count.");
        }

        // =====================================================
        // VALIDATE DETERMINISTIC JOB IDENTITY
        // =====================================================

        string expectedJobId =
            BigQueryBatchJobIdHelper.CreateUploadJobId(
                manifest.RunId,
                manifest.BatchId,
                manifest.TableId,
                manifest.UploadAttemptNumber);

        if (!string.Equals(
                expectedJobId,
                manifest.BigQueryJobId,
                StringComparison.Ordinal))
        {
            return CreateResult(
                manifest,
                previousStatus,
                inspection,
                false,
                "Manifest deterministic job ID mismatch.");
        }

        // =====================================================
        // HANDLE ALREADY COMMITTED OR VERIFIED
        // =====================================================

        if (manifest.Status ==
                BigQueryBatchStatus.Committed ||
            manifest.Status ==
                BigQueryBatchStatus.Verified)
        {
            return CreateResult(
                manifest,
                previousStatus,
                inspection,
                false,
                "Batch already committed or verified.");
        }

        // =====================================================
        // HANDLE FAILED BATCH
        // =====================================================

        // A Failed manifest requires explicit investigation.
        //
        // We deliberately do not automatically reverse a
        // Failed state, even if a matching BigQuery job exists.
        //
        // Recovery policy for Failed batches will be handled
        // separately.

        if (manifest.Status == BigQueryBatchStatus.Failed)
        {
            return CreateResult(
                manifest,
                previousStatus,
                inspection,
                false,
                "Batch is marked Failed. Manual review " +
                "is required before changing its status.");
        }

        // =====================================================
        // ADVANCE PLANNED BATCH
        // =====================================================

        // A Planned manifest can coexist with an existing
        // BigQuery job if the application was interrupted
        // during a previous submission.
        //
        // The inspector has confirmed that the original
        // deterministic job completed successfully.

        if (manifest.Status == BigQueryBatchStatus.Planned)
        {
            manifest =
                await _statusManager.TransitionAsync(
                    runId,
                    batchId,
                    BigQueryBatchStatus.Planned,
                    BigQueryBatchStatus.Submitted,
                    cancellationToken: cancellationToken);
        }

        // =====================================================
        // ADVANCE SUBMITTED OR UNKNOWN BATCH
        // =====================================================

        if (manifest.Status ==
                BigQueryBatchStatus.Submitted ||
            manifest.Status ==
                BigQueryBatchStatus.Unknown)
        {
            BigQueryBatchStatus expectedStatus =
                manifest.Status;

            manifest =
                await _statusManager.TransitionAsync(
                    runId,
                    batchId,
                    expectedStatus,
                    BigQueryBatchStatus.Committed,
                    uploadedRecordCount:
                        inspection.BigQueryOutputRows.Value,
                    cancellationToken: cancellationToken);

            return CreateResult(
                manifest,
                previousStatus,
                inspection,
                previousStatus != manifest.Status,
                "Original BigQuery load job completed " +
                "successfully with the expected row count. " +
                "Batch reconciled to Committed.");
        }

        // =====================================================
        // UNSUPPORTED STATE
        // =====================================================

        return CreateResult(
            manifest,
            previousStatus,
            inspection,
            false,
            "No automatic reconciliation transition " +
            "is defined for the current batch status.");
    }

    // =========================================================
    // CREATE RECONCILIATION RESULT
    // =========================================================

    private static BigQueryBatchReconciliationResult
        CreateResult(
            BigQueryBatchManifest manifest,
            BigQueryBatchStatus previousStatus,
            BigQueryBatchRecoveryInspection inspection,
            bool statusChanged,
            string? diagnosticMessage)
    {
        return new BigQueryBatchReconciliationResult(
            manifest.RunId,
            manifest.BatchId,
            manifest.TableId,
            previousStatus,
            manifest.Status,
            inspection.Outcome,
            statusChanged,
            manifest.ExpectedRecordCount,
            inspection.BigQueryOutputRows,
            diagnosticMessage);
    }

    // =========================================================
    // PRINT RECONCILIATION SUMMARY
    // =========================================================

    private static void PrintSummary(
        BigQueryBatchReconciliationSummary summary)
    {
        Console.WriteLine();

        Console.WriteLine(
            "========================================");

        Console.WriteLine(
            "BIGQUERY BATCH RECONCILIATION");

        Console.WriteLine(
            "========================================");

        Console.WriteLine(
            $"Run ID: {summary.RunId}");

        Console.WriteLine(
            $"Total batches: {summary.TotalBatches:N0}");

        Console.WriteLine(
            $"Committed batches: " +
            $"{summary.CommittedBatches:N0}");

        Console.WriteLine(
            $"Verified batches: " +
            $"{summary.VerifiedBatches:N0}");

        Console.WriteLine(
            $"Updated batches: " +
            $"{summary.UpdatedBatches:N0}");

        Console.WriteLine(
            $"Unresolved batches: " +
            $"{summary.UnresolvedBatches:N0}");

        Console.WriteLine(
            "----------------------------------------");

        foreach (BigQueryBatchReconciliationResult result
                 in summary.Results)
        {
            Console.WriteLine(
                $"Batch: {result.BatchId:N}");

            Console.WriteLine(
                $"  Table: {result.TableId}");

            Console.WriteLine(
                $"  Previous status: " +
                $"{result.PreviousStatus}");

            Console.WriteLine(
                $"  Current status: " +
                $"{result.CurrentStatus}");

            Console.WriteLine(
                $"  BigQuery outcome: " +
                $"{result.InspectionOutcome}");

            Console.WriteLine(
                $"  Expected records: " +
                $"{result.ExpectedRecordCount:N0}");

            Console.WriteLine(
                $"  BigQuery output rows: " +
                $"{result.BigQueryOutputRows?.ToString("N0")
                   ?? "Unknown"}");

            if (!string.IsNullOrWhiteSpace(
                    result.DiagnosticMessage))
            {
                Console.WriteLine(
                    $"  Diagnostic: " +
                    $"{result.DiagnosticMessage}");
            }
        }

        Console.WriteLine(
            "========================================");
    }
}
