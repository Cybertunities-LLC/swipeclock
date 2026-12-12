

using Google.Cloud.BigQuery.V2;

public static class BigQueryTableIngestionTracker
{
    public static async Task RecordStatusAsync(
        BigQueryClient client,
        Guid runId,
        string siteId,
        DateTimeOffset snapshotTime,
        DateTimeOffset? capturedAtUtc,
        string tableId,
        DateTimeOffset startedAt,
        string status,
        int siteAttemptNumber = 1,
        int uploadAttemptNumber = 1,
        long? expectedRecordCount = null,
        long? uploadedRecordCount = null,
        string? bigQueryJobId = null,
        string? bigQueryJobProjectId = null,
        string? bigQueryJobLocation = null,
        DateTimeOffset? completedAt = null,
        string? errorMessage = null)
    {
        DateTimeOffset updatedAt = DateTimeOffset.UtcNow;

        var record = new
        {
            RunId = runId.ToString("D"),

            SiteId = siteId,

            SnapshotAtUtc =
                BigQueryDataConverter.ToTimestamp(snapshotTime),

            CapturedAtUtc = capturedAtUtc.HasValue
                ? BigQueryDataConverter.ToTimestamp(
                    capturedAtUtc.Value)
                : null,

            TableId = tableId,

            SiteAttemptNumber = siteAttemptNumber,

            UploadAttemptNumber = uploadAttemptNumber,

            Status = status,

            StartedAtUtc =
                BigQueryDataConverter.ToTimestamp(startedAt),

            CompletedAtUtc = completedAt.HasValue
                ? BigQueryDataConverter.ToTimestamp(completedAt)
                : null,

            UpdatedAtUtc =
                BigQueryDataConverter.ToTimestamp(updatedAt),

            BigQueryJobId = bigQueryJobId,

            BigQueryJobProjectId = bigQueryJobProjectId,

            BigQueryJobLocation = bigQueryJobLocation,

            ExpectedRecordCount = expectedRecordCount,

            UploadedRecordCount = uploadedRecordCount,

            DurationSeconds = completedAt.HasValue
                ? (completedAt.Value - startedAt).TotalSeconds
                : (double?)null,

            ErrorMessage = errorMessage
        };

        await BigQueryTrackingWriter.WriteAsync(
            client,
            "ingestion_table_runs",
            record,
            logicalRecordId:
                $"{runId:D}|{siteId}|{tableId}|{siteAttemptNumber}|" +
                $"{uploadAttemptNumber}|{status}|" +
                $"{expectedRecordCount?.ToString() ?? "null"}|" +
                $"{uploadedRecordCount?.ToString() ?? "null"}|" +
                $"{bigQueryJobId ?? "null"}|{errorMessage ?? "null"}");
    }
}
