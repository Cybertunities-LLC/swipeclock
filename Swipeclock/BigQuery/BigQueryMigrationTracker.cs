

using Google.Cloud.BigQuery.V2;

public static class BigQueryMigrationTracker
{
    public static async Task RecordStatusAsync(
        BigQueryClient client,
        Guid runId,
        DateTimeOffset snapshotTime,
        DateTimeOffset startedAt,
        string status,
        bool testMode,
        string? testSiteId,
        IEnumerable<string> selectedSiteIds,
        int completedSites = 0,
        int failedSites = 0,
        long totalRecordsUploaded = 0,
        int resumeCount = 0,
        DateTimeOffset? completedAt = null,
        string? errorMessage = null)
    {
        var sites = selectedSiteIds.ToArray();

        int totalSites = sites.Length;

        int remainingSites =
            totalSites - completedSites - failedSites;

        if (completedSites < 0 ||
            failedSites < 0 ||
            remainingSites < 0)
        {
            throw new InvalidOperationException(
                "Invalid migration site counts.");
        }

        DateTimeOffset updatedAt = DateTimeOffset.UtcNow;

        var record = new
        {
            RunId = runId.ToString("D"),

            SnapshotAtUtc =
                BigQueryDataConverter.ToTimestamp(snapshotTime),

            StartedAtUtc =
                BigQueryDataConverter.ToTimestamp(startedAt),

            CompletedAtUtc = completedAt.HasValue
                ? BigQueryDataConverter.ToTimestamp(completedAt)
                : null,

            UpdatedAtUtc =
                BigQueryDataConverter.ToTimestamp(updatedAt),

            Status = status,

            TestMode = testMode,

            TestSiteId = testSiteId,

            TotalSites = totalSites,

            CompletedSites = completedSites,

            FailedSites = failedSites,

            RemainingSites = remainingSites,

            TotalRecordsUploaded = totalRecordsUploaded,

            DurationSeconds =
                ((completedAt ?? updatedAt) - startedAt)
                    .TotalSeconds,

            ResumeCount = resumeCount,

            SelectedSiteIds = sites,

            Configuration = BigQueryDataConverter.ToJson(new
            {
                TestMode = testMode,
                TestSiteId = testSiteId
            }),

            ErrorMessage = errorMessage
        };

        await BigQueryTrackingWriter.WriteAsync(
            client,
            "migration_runs",
            record,
            logicalRecordId:
                $"{runId:D}|{status}|{resumeCount}|" +
                $"{completedSites}|{failedSites}|{totalRecordsUploaded}|" +
                $"{errorMessage ?? "null"}");
    }
}
