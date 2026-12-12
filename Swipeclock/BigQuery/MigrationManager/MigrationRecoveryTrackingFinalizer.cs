using Google.Cloud.BigQuery.V2;

public sealed record MigrationRecoveryFinalizationResult(
    int CompletedSites,
    long TotalRecordsUploaded);

public static class MigrationRecoveryTrackingFinalizer
{
    public static async Task<MigrationRecoveryFinalizationResult> FinalizeAsync(
        BigQueryClient client,
        MigrationCloudRunState runState,
        IReadOnlyList<BigQueryBatchManifest> terminalManifests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(runState);
        ArgumentNullException.ThrowIfNull(terminalManifests);

        if (runState.Phase != MigrationCloudRunPhase.Uploading)
            throw new InvalidOperationException(
                "Only a sealed upload run can be finalized.");

        Guid[] expectedBatchIds = runState.ManifestBatchIds
            .OrderBy(value => value)
            .ToArray();
        Guid[] actualBatchIds = terminalManifests
            .Select(manifest => manifest.BatchId)
            .OrderBy(value => value)
            .ToArray();

        if (!expectedBatchIds.SequenceEqual(actualBatchIds))
            throw new InvalidOperationException(
                "Recovered manifests do not match the sealed batch set.");

        if (terminalManifests.Any(manifest =>
                manifest.RunId != runState.RunId ||
                manifest.Status is not (
                    BigQueryBatchStatus.Committed or
                    BigQueryBatchStatus.Verified) ||
                manifest.UploadedRecordCount != manifest.ExpectedRecordCount))
        {
            throw new InvalidOperationException(
                "A recovered manifest is not terminal or has mismatched counts.");
        }

        IReadOnlyList<BigQuerySiteMigrationState> siteStates =
            await BigQuerySiteMigrationStateReader.GetAsync(
                client,
                runState.RunId);
        IReadOnlyList<BigQueryTableMigrationState> tableStates =
            await BigQueryTableMigrationStateReader.GetAsync(
                client,
                runState.RunId);

        var latestSiteStates = siteStates.ToDictionary(
            state => state.SiteId,
            StringComparer.Ordinal);

        long totalRecordsUploaded = 0;
        DateTimeOffset completedAt = DateTimeOffset.UtcNow;

        foreach (string siteId in runState.SelectedSiteIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!latestSiteStates.TryGetValue(
                    siteId,
                    out BigQuerySiteMigrationState? siteState))
            {
                throw new InvalidOperationException(
                    $"Recovery tracking is missing site state for {siteId}.");
            }

            if (siteState.SnapshotAtUtc != runState.SnapshotAtUtc ||
                !siteState.CapturedAtUtc.HasValue)
            {
                throw new InvalidOperationException(
                    $"Recovery tracking is incomplete for site {siteId}.");
            }

            long siteUploaded = 0;

            foreach (string tableId in BigQueryTableRegistry.DataTableIds)
            {
                BigQueryTableMigrationState? tableState = tableStates
                    .Where(state =>
                        string.Equals(state.SiteId, siteId, StringComparison.Ordinal) &&
                        string.Equals(state.TableId, tableId, StringComparison.Ordinal) &&
                        state.SiteAttemptNumber == siteState.SiteAttemptNumber)
                    .OrderByDescending(state => state.UploadAttemptNumber)
                    .ThenByDescending(state => state.UpdatedAtUtc)
                    .FirstOrDefault();

                if (tableState == null ||
                    tableState.SnapshotAtUtc != runState.SnapshotAtUtc ||
                    !tableState.CapturedAtUtc.HasValue)
                {
                    throw new InvalidOperationException(
                        $"Recovery tracking is missing {siteId}/{tableId}.");
                }

                BigQueryBatchManifest[] contributions = terminalManifests
                    .Where(manifest =>
                        string.Equals(
                            manifest.TableId,
                            tableId,
                            StringComparison.Ordinal) &&
                        manifest.SiteRecordCounts.ContainsKey(siteId))
                    .ToArray();

                long expectedCount = contributions.Sum(
                    manifest => manifest.SiteRecordCounts[siteId]);

                if (tableState.ExpectedRecordCount != expectedCount)
                {
                    throw new InvalidOperationException(
                        $"Recovered count for {siteId}/{tableId} does not " +
                        "match its persisted expected count.");
                }

                BigQueryBatchManifest? singleContribution =
                    contributions.Length == 1 ? contributions[0] : null;

                await BigQueryTableIngestionTracker.RecordStatusAsync(
                    client,
                    runState.RunId,
                    siteId,
                    runState.SnapshotAtUtc,
                    tableState.CapturedAtUtc,
                    tableId,
                    tableState.StartedAtUtc,
                    expectedCount == 0 ? "EMPTY" : "COMPLETED",
                    siteAttemptNumber: tableState.SiteAttemptNumber,
                    uploadAttemptNumber: tableState.UploadAttemptNumber,
                    expectedRecordCount: expectedCount,
                    uploadedRecordCount: expectedCount,
                    bigQueryJobId: singleContribution?.BigQueryJobId,
                    bigQueryJobProjectId:
                        singleContribution?.BigQueryJobProjectId,
                    bigQueryJobLocation:
                        singleContribution?.BigQueryJobLocation,
                    completedAt: completedAt);

                siteUploaded = checked(siteUploaded + expectedCount);
            }

            await BigQueryIngestionTracker.RecordStatusAsync(
                client,
                runState.RunId,
                siteId,
                runState.SnapshotAtUtc,
                siteState.StartedAtUtc,
                "COMPLETED",
                completedAt: completedAt,
                recordsUploaded: siteUploaded,
                siteAttemptNumber: siteState.SiteAttemptNumber,
                capturedAtUtc: siteState.CapturedAtUtc,
                recoveryRequired: false,
                tablesCompleted: BigQueryTableRegistry.DataTableCount,
                tablesExpected: BigQueryTableRegistry.DataTableCount);

            totalRecordsUploaded = checked(
                totalRecordsUploaded + siteUploaded);
        }

        return new MigrationRecoveryFinalizationResult(
            runState.SelectedSiteIds.Count,
            totalRecordsUploaded);
    }
}
