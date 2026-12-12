using Google.Cloud.BigQuery.V2;

public sealed class MigrationRecoveryOrchestrator
{
    private readonly BigQueryCloudRecoveryManager _recoveryManager;
    private readonly BigQueryBatchManifestStore _manifestStore;
    private readonly BigQueryBatchUploadCoordinator _uploadCoordinator;
    private readonly BigQueryBatchRecoveryReconciler _reconciler;

    public MigrationRecoveryOrchestrator(
        BigQueryCloudRecoveryManager recoveryManager,
        BigQueryBatchManifestStore manifestStore,
        BigQueryBatchManifestStatusManager statusManager,
        BigQueryBatchUploadCoordinator uploadCoordinator)
    {
        _recoveryManager = recoveryManager ??
            throw new ArgumentNullException(nameof(recoveryManager));
        _manifestStore = manifestStore ??
            throw new ArgumentNullException(nameof(manifestStore));
        _uploadCoordinator = uploadCoordinator ??
            throw new ArgumentNullException(nameof(uploadCoordinator));

        var inspector = new BigQueryBatchRecoveryInspector(manifestStore);
        _reconciler = new BigQueryBatchRecoveryReconciler(
            manifestStore,
            statusManager ?? throw new ArgumentNullException(nameof(statusManager)),
            inspector);
    }

    public async Task<IReadOnlyList<BigQueryBatchManifest>> ResumeSealedRunAsync(
        BigQueryClient client,
        MigrationCloudRunState runState,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(runState);

        if (runState.Phase != MigrationCloudRunPhase.Uploading)
            throw new InvalidOperationException(
                "Only a sealed upload run can be resumed.");

        // Restore only the exact immutable batch set recorded when the run
        // was sealed. Local files are a cache and are never authoritative.
        await _recoveryManager.RestoreRunAsync(
            runState.RunId,
            runState.ManifestBatchIds,
            cancellationToken);

        // Reconcile every restored manifest against its original
        // deterministic BigQuery job before deciding whether any submission
        // is still required. The authoritative ID overload excludes stale
        // local manifests from abandoned preparation attempts.
        BigQueryBatchReconciliationSummary reconciliation =
            await _reconciler.ReconcileRunAsync(
                client,
                runState.RunId,
                runState.ManifestBatchIds,
                cancellationToken);

        var resultByBatchId = reconciliation.Results.ToDictionary(
            item => item.BatchId);

        var completed = new List<BigQueryBatchManifest>(
            runState.ManifestBatchIds.Count);

        foreach (Guid batchId in runState.ManifestBatchIds.OrderBy(value => value))
        {
            cancellationToken.ThrowIfCancellationRequested();

            BigQueryBatchManifest manifest =
                await _manifestStore.LoadAndVerifyAsync(
                    runState.RunId,
                    batchId,
                    cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Restored manifest {batchId:N} is missing.");

            if (manifest.Status is BigQueryBatchStatus.Committed or
                BigQueryBatchStatus.Verified)
            {
                completed.Add(manifest);
                continue;
            }

            if (!resultByBatchId.TryGetValue(
                    batchId,
                    out BigQueryBatchReconciliationResult? reconciliationResult))
            {
                throw new InvalidOperationException(
                    $"Batch {batchId:N} has no reconciliation result.");
            }

            switch (reconciliationResult.InspectionOutcome)
            {
                case BigQueryBatchRecoveryOutcome.JobRunning:
                    // UploadAsync retrieves and polls the same deterministic
                    // job ID. It cannot create a replacement identity.
                    manifest = await _uploadCoordinator.UploadAsync(
                        client,
                        runState.RunId,
                        batchId,
                        cancellationToken);
                    break;

                case BigQueryBatchRecoveryOutcome.JobNotFound
                    when manifest.Status == BigQueryBatchStatus.Planned:
                    // Planned was persisted before any submission intent.
                    // Creating the one deterministic job is safe here.
                    manifest = await _uploadCoordinator.UploadAsync(
                        client,
                        runState.RunId,
                        batchId,
                        cancellationToken);
                    break;

                case BigQueryBatchRecoveryOutcome.JobNotFound:
                    // Submitted/Unknown means a request may have reached
                    // BigQuery. If job metadata is unavailable, resubmitting
                    // after the job-ID retention window could append duplicate
                    // rows, so recovery fails closed.
                    throw new InvalidOperationException(
                        $"Batch {batchId:N} is {manifest.Status}, but its " +
                        "deterministic BigQuery job cannot be found. " +
                        "Automatic resubmission is blocked to prevent duplicates.");

                case BigQueryBatchRecoveryOutcome.JobCompleted:
                    throw new InvalidOperationException(
                        $"Batch {batchId:N} completed in BigQuery but did not " +
                        "reconcile to a terminal manifest state.");

                default:
                    throw new InvalidOperationException(
                        $"Batch {batchId:N} cannot be resumed automatically: " +
                        $"{reconciliationResult.InspectionOutcome}: " +
                        reconciliationResult.DiagnosticMessage);
            }

            if (manifest.Status is not (
                    BigQueryBatchStatus.Committed or
                    BigQueryBatchStatus.Verified))
            {
                throw new InvalidOperationException(
                    $"Batch {batchId:N} remains unresolved in state " +
                    $"{manifest.Status}.");
            }

            completed.Add(manifest);
        }

        if (completed.Count != runState.ManifestBatchIds.Count)
        {
            throw new InvalidOperationException(
                "Recovery did not resolve the complete sealed batch set.");
        }

        return completed.AsReadOnly();
    }
}
