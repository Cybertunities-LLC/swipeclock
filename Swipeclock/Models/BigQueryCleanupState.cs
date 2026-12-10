
public sealed class BigQueryCleanupState
{
    public required Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public required int PreviousSiteAttemptNumber { get; init; }

    public required int NextSiteAttemptNumber { get; init; }

    public required int CleanupAttemptNumber { get; init; }

    public required BigQueryCleanupStatus Status { get; init; }

    public required DateTimeOffset StartedAtUtc { get; init; }

    public required DateTimeOffset UpdatedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    public DateTimeOffset? AuthorizedAtUtc { get; init; }

    public DateTimeOffset? AuthorizationExpiresAtUtc { get; init; }

    public required long ExpectedRecordCount { get; init; }

    public long? DeletedRecordCount { get; init; }

    public long? RemainingRecordCount { get; init; }

    public string? BigQueryJobId { get; init; }

    public string? BigQueryJobProjectId { get; init; }

    public string? BigQueryJobLocation { get; init; }

    public string? ExpectedTableRecordCountsJson { get; init; }

    public string? DeletedTableRecordCountsJson { get; init; }

    public string? RemainingTableRecordCountsJson { get; init; }

    public string? ErrorMessage { get; init; }


    // =========================================================
    // COMPUTED PROPERTIES
    // =========================================================

    public bool HasJobReference =>
        !string.IsNullOrWhiteSpace(BigQueryJobId) &&
        !string.IsNullOrWhiteSpace(BigQueryJobProjectId) &&
        !string.IsNullOrWhiteSpace(BigQueryJobLocation);

    public bool RequiresReconciliation =>
        Status is
            BigQueryCleanupStatus.Planned or
            BigQueryCleanupStatus.Submitted or
            BigQueryCleanupStatus.Unknown;

    public bool RequiresPostCleanupVerification =>
        Status == BigQueryCleanupStatus.Committed;

    public bool IsVerified =>
        Status == BigQueryCleanupStatus.Verified;

    public bool IsFailed =>
        Status == BigQueryCleanupStatus.Failed;

    public bool? DeletedRecordCountsMatch =>
        DeletedRecordCount.HasValue
            ? DeletedRecordCount.Value == ExpectedRecordCount
            : null;

    public bool AllRecordsRemoved =>
        RemainingRecordCount.HasValue &&
        RemainingRecordCount.Value == 0;

    public bool BlocksRecovery =>
        !IsVerified ||
        !HasJobReference ||
        DeletedRecordCountsMatch != true ||
        !AllRecordsRemoved;
}
