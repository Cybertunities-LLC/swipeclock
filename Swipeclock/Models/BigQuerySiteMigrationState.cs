public sealed class BigQuerySiteMigrationState
{
    public Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public DateTimeOffset SnapshotAtUtc { get; init; }

    public DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset? UpdatedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    public DateTimeOffset? CapturedAtUtc { get; init; }

    public required string Status { get; init; }

    public int SiteAttemptNumber { get; init; }

    public long? RecordsUploaded { get; init; }

    public int? TablesCompleted { get; init; }

    public int? TablesExpected { get; init; }

    public string? FailedEndpoint { get; init; }

    public string? ErrorMessage { get; init; }

    public bool? RecoveryRequired { get; init; }

    public string? RecoveryReason { get; init; }

    public bool IsCompleted =>
        Status == "COMPLETED";

    public bool RequiresRecovery =>
        RecoveryRequired == true ||
        Status is "RUNNING" or "FAILED";
}