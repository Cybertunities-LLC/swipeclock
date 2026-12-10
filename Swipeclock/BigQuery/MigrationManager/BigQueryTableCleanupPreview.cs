public sealed class BigQueryTableCleanupPreview
{
    public required string TableId { get; init; }

    public Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public long ExpectedRecordCount { get; init; }

    public long ActualRecordCount { get; init; }

    public DateTimeOffset CheckedAtUtc { get; init; }


    // =========================================================
    // COMPUTED PROPERTIES
    // =========================================================

    public bool RecordCountsMatch =>
        ExpectedRecordCount == ActualRecordCount;

    public long RecordCountDifference =>
        ActualRecordCount - ExpectedRecordCount;

    public bool ContainsData =>
        ActualRecordCount > 0;

    public bool IsDataTable =>
        BigQueryTableRegistry.IsDataTable(TableId);

    public bool BlocksCleanup =>
        !IsDataTable ||
        !RecordCountsMatch ||
        ExpectedRecordCount < 0 ||
        ActualRecordCount < 0;
}