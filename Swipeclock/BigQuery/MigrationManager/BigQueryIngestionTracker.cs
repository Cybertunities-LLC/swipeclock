

using Google.Cloud.BigQuery.V2;

public static class BigQueryIngestionTracker
{
    public static async Task RecordStatusAsync(
        BigQueryClient client,
        Guid runId,
        string siteId,
        DateTimeOffset snapshotTime,
        DateTimeOffset startedAt,
        string status,
        DateTimeOffset? completedAt = null,
        string? failedEndpoint = null,
        string? errorMessage = null,
        long? recordsUploaded = null,
        int siteAttemptNumber = 1,
        DateTimeOffset? capturedAtUtc = null,
        bool? recoveryRequired = null,
        string? recoveryReason = null,
        int? tablesCompleted = null,
        int? tablesExpected = null)
    {
        DateTimeOffset updatedAt = DateTimeOffset.UtcNow;

        var record = new
        {
            RunId = runId.ToString("D"),

            SiteId = siteId,

            SnapshotAtUtc =
                BigQueryDataConverter.ToTimestamp(snapshotTime),

            StartedAtUtc =
                BigQueryDataConverter.ToTimestamp(startedAt),

            CompletedAtUtc = completedAt.HasValue
                ? BigQueryDataConverter.ToTimestamp(completedAt)
                : null,

            Status = status,

            FailedEndpoint = failedEndpoint,

            ErrorMessage = errorMessage,

            RecordsUploaded = recordsUploaded,

            DurationSeconds = completedAt.HasValue
                ? (completedAt.Value - startedAt).TotalSeconds
                : (double?)null,

            // =============================================
            // MIGRATION RECOVERY AND ATTEMPT TRACKING
            // =============================================

            SiteAttemptNumber = siteAttemptNumber,

            CapturedAtUtc = capturedAtUtc.HasValue
                ? BigQueryDataConverter.ToTimestamp(capturedAtUtc)
                : null,

            UpdatedAtUtc =
                BigQueryDataConverter.ToTimestamp(updatedAt),

            RecoveryRequired = recoveryRequired,

            RecoveryReason = recoveryReason,

            TablesCompleted = tablesCompleted,

            TablesExpected = tablesExpected
        };

        await BigQueryTrackingWriter.WriteAsync(
            client,
            "ingestion_runs",
            record,
            logicalRecordId:
                $"{runId:D}|{siteId}|{siteAttemptNumber}|{status}|" +
                $"{tablesCompleted?.ToString() ?? "null"}|" +
                $"{recordsUploaded?.ToString() ?? "null"}|" +
                $"{recoveryRequired?.ToString() ?? "null"}|" +
                $"{failedEndpoint ?? "null"}|" +
                $"{recoveryReason ?? "null"}|{errorMessage ?? "null"}");
    }
}
