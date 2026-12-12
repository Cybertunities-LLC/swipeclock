public static class MigrationStartupRecoveryValidator
{
    public static void Validate(
        MigrationCloudRunState cloudState,
        BigQueryMigrationState? bigQueryState)
    {
        ArgumentNullException.ThrowIfNull(cloudState);

        if (bigQueryState == null)
        {
            if (cloudState.Phase == MigrationCloudRunPhase.Uploading)
            {
                throw new InvalidOperationException(
                    $"Sealed cloud run {cloudState.RunId:D} has no " +
                    "BigQuery migration control record. Recovery is blocked.");
            }

            return;
        }

        if (bigQueryState.RunId != cloudState.RunId)
            throw new InvalidOperationException(
                "Cloud and BigQuery migration RunIds do not match.");

// Compare timestamps at BigQuery's microsecond precision.
// DateTimeOffset ticks have 100-nanosecond precision.
// BigQuery timestamps have microsecond precision.

        static long ToMicrosecondTicks(DateTimeOffset value)
        {
            long ticks = value.ToUniversalTime().Ticks;

            return ticks - (ticks % 10);
        }

        if (ToMicrosecondTicks(bigQueryState.SnapshotAtUtc) !=
            ToMicrosecondTicks(cloudState.SnapshotAtUtc))
        {
            throw new InvalidOperationException(
                "Cloud and BigQuery migration snapshots do not match." +
                Environment.NewLine +
                $"Cloud: {cloudState.SnapshotAtUtc:O}" +
                Environment.NewLine +
                $"BigQuery: {bigQueryState.SnapshotAtUtc:O}");
        }

        if (bigQueryState.TestMode != cloudState.TestMode ||
            !string.Equals(
                bigQueryState.TestSiteId,
                cloudState.TestSiteId,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Cloud and BigQuery migration modes do not match.");
        }

        string[] cloudSites = cloudState.SelectedSiteIds
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        string[] bigQuerySites = bigQueryState.SelectedSiteIds
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        if (!cloudSites.SequenceEqual(bigQuerySites, StringComparer.Ordinal))
            throw new InvalidOperationException(
                "Cloud and BigQuery selected-site sets do not match.");

        if (!bigQueryState.CanResume && !bigQueryState.IsCompleted)
            throw new InvalidOperationException(
                $"BigQuery migration state '{bigQueryState.Status}' " +
                "cannot be resumed automatically.");

        if (bigQueryState.ResumeCount > cloudState.ResumeCount)
            throw new InvalidOperationException(
                "BigQuery resume count is newer than the cloud run state.");

        Console.WriteLine(
            $"Startup recovery validated for RunId {cloudState.RunId:D}.");
    }
}
