
public sealed class BigQuerySiteCleanupResult
{
    public Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public int PreviousSiteAttemptNumber { get; init; }

    public int NextSiteAttemptNumber { get; init; }

    public DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset CompletedAtUtc { get; init; }

    public required BigQuerySiteCleanupPreview Preview
    {
        get;
        init;
    }

    public bool TransactionCommitted { get; init; }

    public bool PostCleanupVerificationCompleted { get; init; }

    public string? BigQueryJobId { get; init; }

    public string? BigQueryJobProjectId { get; init; }

    public string? BigQueryJobLocation { get; init; }

    public string? ErrorMessage { get; init; }

    public required IReadOnlyDictionary<string, long>
        DeletedRecordCounts { get; init; }

    public required IReadOnlyDictionary<string, long>
        RemainingRecordCounts { get; init; }


    // =========================================================
    // RECORD COUNTS
    // =========================================================

    public long TotalExpectedDeletedRecords =>
        Preview.TotalActualRecordCount;

    public long TotalDeletedRecords =>
        DeletedRecordCounts.Values.Sum();

    public long TotalRemainingRecords =>
        RemainingRecordCounts.Values.Sum();

    public bool DeletedRecordCountsMatch =>
        HasCompleteTableCoverage &&
        Preview.TablePreviews.All(
            table =>
                DeletedRecordCounts.TryGetValue(
                    table.TableId,
                    out long deletedCount) &&
                deletedCount == table.ActualRecordCount);


    // =========================================================
    // TABLE COVERAGE VALIDATION
    // =========================================================

    public bool HasCompleteTableCoverage =>
        DeletedRecordCounts.Count ==
            BigQueryTableRegistry.DataTableCount &&
        RemainingRecordCounts.Count ==
            BigQueryTableRegistry.DataTableCount &&
        BigQueryTableRegistry.DataTableIds.All(
            tableId =>
                DeletedRecordCounts.ContainsKey(tableId) &&
                RemainingRecordCounts.ContainsKey(tableId));


    // =========================================================
    // CLEANUP SCOPE VALIDATION
    // =========================================================

    public bool HasConsistentCleanupScope =>
        RunId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(SiteId) &&
        RunId == Preview.RunId &&
        string.Equals(
            SiteId,
            Preview.SiteId,
            StringComparison.Ordinal) &&
        PreviousSiteAttemptNumber ==
            Preview.PreviousSiteAttemptNumber &&
        NextSiteAttemptNumber ==
            Preview.NextSiteAttemptNumber &&
        Preview.HasConsistentCleanupScope;


    // =========================================================
    // EXECUTION VERIFICATION
    // =========================================================

    public bool HasJobReference =>
        !string.IsNullOrWhiteSpace(BigQueryJobId) &&
        !string.IsNullOrWhiteSpace(BigQueryJobProjectId) &&
        !string.IsNullOrWhiteSpace(BigQueryJobLocation);

    public bool AllDestinationRecordsRemoved =>
        PostCleanupVerificationCompleted &&
        HasCompleteTableCoverage &&
        RemainingRecordCounts.Values.All(
            count => count == 0);

    public double DurationSeconds =>
        (CompletedAtUtc - StartedAtUtc).TotalSeconds;

    public bool IsSuccessful =>
        Preview.IsPreviewValid &&
        HasConsistentCleanupScope &&
        HasJobReference &&
        TransactionCommitted &&
        PostCleanupVerificationCompleted &&
        DeletedRecordCountsMatch &&
        AllDestinationRecordsRemoved &&
        CompletedAtUtc >= StartedAtUtc &&
        string.IsNullOrWhiteSpace(ErrorMessage);

    public bool BlocksRecovery =>
        !IsSuccessful;
}
