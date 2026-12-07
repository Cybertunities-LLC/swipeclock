public sealed class BigQueryUploadResult
{
    public required string TableId { get; init; }

    public long ExpectedRecordCount { get; init; }

    public long? UploadedRecordCount { get; init; }

    public string? JobId { get; init; }

    public string? JobProjectId { get; init; }

    public string? JobLocation { get; init; }

    public DateTimeOffset StartedAtUtc { get; init; }

    public DateTimeOffset CompletedAtUtc { get; init; }

    public bool IsEmpty { get; init; }

    public double DurationSeconds =>
        (CompletedAtUtc - StartedAtUtc).TotalSeconds;

    public bool? RecordCountsMatch =>
        UploadedRecordCount.HasValue
            ? ExpectedRecordCount == UploadedRecordCount.Value
            : null;
}