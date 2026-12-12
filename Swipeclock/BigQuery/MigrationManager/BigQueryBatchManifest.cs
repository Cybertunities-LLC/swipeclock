using System;
using System.Collections.Generic;

public sealed record BigQueryBatchManifest
{
    public Guid RunId { get; init; }

    public Guid BatchId { get; init; }

    public string TableId { get; init; } = string.Empty;

    public int UploadAttemptNumber { get; init; } = 1;

    public IReadOnlyDictionary<string, long> SiteRecordCounts { get; init; } = new Dictionary<string, long>();

    public long ExpectedRecordCount { get; init; }

    public long? UploadedRecordCount { get; init; }

    public long PayloadSizeBytes { get; init; }

    public string PayloadHash { get; init; } = string.Empty;

    public string? PayloadLocation { get; init; }

    // =========================================================
// CLOUD RECOVERY STORAGE
// =========================================================

    public string? CloudPayloadBucket { get; init; }

    public string? CloudPayloadObject { get; init; }

    public long? CloudPayloadGeneration { get; init; }

    public string? CloudManifestObject { get; init; }

    public long? CloudManifestGeneration { get; init; }

    public string BigQueryJobId { get; init; } = string.Empty;

    public string BigQueryJobProjectId { get; init; } = string.Empty;

    public string BigQueryJobLocation { get; init; } = string.Empty;

    public BigQueryBatchStatus Status { get; init; } =
        BigQueryBatchStatus.Planned;

    public DateTimeOffset CreatedAtUtc { get; init; }

    public DateTimeOffset UpdatedAtUtc { get; init; }

    public DateTimeOffset? SubmittedAtUtc { get; init; }

    public DateTimeOffset? CompletedAtUtc { get; init; }

    public DateTimeOffset? VerifiedAtUtc { get; init; }

    public string? ErrorMessage { get; init; }
}
