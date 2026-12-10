public sealed class BigQuerySiteRecoveryPlan
{
    public Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public BigQuerySiteMigrationState? SiteState
    {
        get;
        init;
    }

    public required IReadOnlyList<BigQueryTableMigrationState>
        TableStates
    {
        get;
        init;
    }

    public required BigQuerySiteRecoveryDisposition Disposition
    {
        get;
        init;
    }

    public required string Reason { get; init; }

    public int NextSiteAttemptNumber { get; init; }

    public int CompletedTableCount { get; init; }

    public int ExpectedTableCount { get; init; }

    public int UnresolvedUploadCount =>
        TableStates.Count(s => s.RequiresReconciliation);

    public bool RequiresJobReconciliation =>
        UnresolvedUploadCount > 0;

    public bool RequiresDataCleanup =>
        Disposition ==
        BigQuerySiteRecoveryDisposition.RequiresRecovery;

    public bool ShouldSkip =>
        Disposition ==
        BigQuerySiteRecoveryDisposition.Completed;

    public bool IsBlocked =>
        Disposition ==
        BigQuerySiteRecoveryDisposition.Blocked;
}