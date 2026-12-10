public sealed class BigQueryMigrationState
{
    public Guid RunId { get; init; }

    public DateTimeOffset SnapshotAtUtc { get; init; }

    public DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset UpdatedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    public required string Status { get; init; }

    public bool TestMode { get; init; }

    public string? TestSiteId { get; init; }

    public required IReadOnlyList<string> SelectedSiteIds
    {
        get;
        init;
    }

    public int TotalSites { get; init; }

    public int CompletedSites { get; init; }

    public int FailedSites { get; init; }

    public int RemainingSites { get; init; }

    public long TotalRecordsUploaded { get; init; }

    public int ResumeCount { get; init; }

    public string? ErrorMessage { get; init; }

    public bool IsCompleted =>
        Status == "COMPLETED";

    public bool CanResume =>
        Status is
            "RUNNING" or
            "IN_PROGRESS" or
            "FAILED" or
            "COMPLETED_WITH_ERRORS" or
            "RESUMED";
}