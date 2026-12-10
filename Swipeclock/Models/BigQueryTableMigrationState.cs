public sealed class BigQueryTableMigrationState
{
    public Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public required string TableId { get; init; }

    public DateTimeOffset SnapshotAtUtc { get; init; }

    public DateTimeOffset? CapturedAtUtc { get; init; }

    public DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset UpdatedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    public required string Status { get; init; }

    public int SiteAttemptNumber { get; init; }

    public int UploadAttemptNumber { get; init; }

    public long? ExpectedRecordCount { get; init; }

    public long? UploadedRecordCount { get; init; }

    public string? BigQueryJobId { get; init; }

    public string? BigQueryJobProjectId { get; init; }

    public string? BigQueryJobLocation { get; init; }

    public double? DurationSeconds { get; init; }

    public string? ErrorMessage { get; init; }


    // =========================================================
    // COMPUTED STATE PROPERTIES
    // =========================================================

    public bool IsCompleted =>
        Status is "COMPLETED" or "EMPTY";

    public bool IsEmpty =>
        Status == "EMPTY";

    public bool IsFailed =>
        Status == "FAILED";

    public bool RequiresReconciliation =>
        Status is "RUNNING" or "SUBMITTED" or "UNKNOWN";

    public bool HasJobReference =>
        !string.IsNullOrWhiteSpace(BigQueryJobId) &&
        !string.IsNullOrWhiteSpace(BigQueryJobProjectId) &&
        !string.IsNullOrWhiteSpace(BigQueryJobLocation);

    public bool? RecordCountsMatch =>
        ExpectedRecordCount.HasValue &&
        UploadedRecordCount.HasValue
            ? ExpectedRecordCount.Value ==
              UploadedRecordCount.Value
            : null;
}