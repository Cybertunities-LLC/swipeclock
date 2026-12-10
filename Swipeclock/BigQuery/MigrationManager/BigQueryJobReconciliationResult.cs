public sealed class BigQueryJobReconciliationResult
{
    public required BigQueryTableMigrationState TableState
    {
        get;
        init;
    }

    public required BigQueryJobReconciliationStatus Status
    {
        get;
        init;
    }

    public string? BigQueryJobState { get; init; }

    public long? ExpectedRecordCount { get; init; }

    public long? ActualRecordCount { get; init; }

    public DateTimeOffset CheckedAtUtc { get; init; }

    public string? ErrorReason { get; init; }

    public string? ErrorMessage { get; init; }

    public bool JobReferenceValidated { get; init; }


    // =========================================================
    // COMPUTED PROPERTIES
    // =========================================================

    public bool IsSuccessful =>
        Status ==
        BigQueryJobReconciliationStatus.Succeeded;

    public bool IsResolved =>
        Status is
            BigQueryJobReconciliationStatus.NoJobRequired or
            BigQueryJobReconciliationStatus.Succeeded or
            BigQueryJobReconciliationStatus.Failed;

    public bool BlocksRecovery =>
        !IsResolved;

    public bool? RecordCountsMatch =>
        ExpectedRecordCount.HasValue &&
        ActualRecordCount.HasValue
            ? ExpectedRecordCount.Value ==
              ActualRecordCount.Value
            : null;
}