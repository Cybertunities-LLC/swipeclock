
public sealed class BigQuerySiteCleanupPreview
{
    public Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public int PreviousSiteAttemptNumber { get; init; }

    public int NextSiteAttemptNumber { get; init; }

    public DateTimeOffset CheckedAtUtc { get; init; }

    public required IReadOnlyList<BigQueryTableCleanupPreview>
        TablePreviews { get; init; }

    public bool AllUploadJobsVerified { get; init; }


    // =========================================================
    // TABLE COUNTS
    // =========================================================

    public int ExpectedTableCount =>
        BigQueryTableRegistry.DataTableCount;

    public int ExaminedTableCount =>
        TablePreviews.Count;

    public int TablesContainingData =>
        TablePreviews.Count(t => t.ContainsData);

    public int EmptyTableCount =>
        TablePreviews.Count(t => !t.ContainsData);

    public int MismatchedTableCount =>
        TablePreviews.Count(t => !t.RecordCountsMatch);

    public int BlockedTableCount =>
        TablePreviews.Count(t => t.BlocksCleanup);


    // =========================================================
    // RECORD COUNTS
    // =========================================================

    public long TotalExpectedRecordCount =>
        TablePreviews.Sum(t => t.ExpectedRecordCount);

    public long TotalActualRecordCount =>
        TablePreviews.Sum(t => t.ActualRecordCount);

    public long TotalRecordCountDifference =>
        TotalActualRecordCount - TotalExpectedRecordCount;

    public bool ContainsData =>
        TotalActualRecordCount > 0;

    public bool AllRecordCountsMatch =>
        TablePreviews.All(t => t.RecordCountsMatch);


    // =========================================================
    // VALIDATE TABLE COVERAGE
    // =========================================================

    public bool HasCompleteTableCoverage =>
        ExaminedTableCount == ExpectedTableCount &&
        TablePreviews
            .Select(t => t.TableId)
            .Distinct(StringComparer.Ordinal)
            .Count() == ExpectedTableCount &&
        BigQueryTableRegistry.DataTableIds.All(
            tableId => TablePreviews.Any(
                t => string.Equals(
                    t.TableId,
                    tableId,
                    StringComparison.Ordinal)));


    // =========================================================
    // VALIDATE CLEANUP SCOPE
    // =========================================================

    public bool HasConsistentCleanupScope =>
        RunId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(SiteId) &&
        PreviousSiteAttemptNumber > 0 &&
        NextSiteAttemptNumber ==
            (long)PreviousSiteAttemptNumber + 1 &&
        TablePreviews.All(
            t => t.RunId == RunId &&
                 string.Equals(
                     t.SiteId,
                     SiteId,
                     StringComparison.Ordinal));


    // =========================================================
    // CLEANUP PREVIEW VALIDATION
    // =========================================================

    public bool BlocksCleanup =>
        !AllUploadJobsVerified ||
        !HasCompleteTableCoverage ||
        !HasConsistentCleanupScope ||
        !AllRecordCountsMatch ||
        BlockedTableCount > 0;

    public bool IsPreviewValid =>
        !BlocksCleanup;
}
