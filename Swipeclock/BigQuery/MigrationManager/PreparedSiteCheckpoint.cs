using System;
using System.Collections.Generic;

// Durable representation of a successfully prepared site.
// Written only after all site preparation steps succeed.
public sealed record PreparedSiteCheckpoint
{
    public Guid RunId { get; init; }

    public string SiteId { get; init; } = string.Empty;

    public DateTimeOffset SiteStartedAtUtc { get; init; }

    public DateTimeOffset CapturedAtUtc { get; init; }

    public DateTimeOffset PreparedAtUtc { get; init; }

    public IReadOnlyDictionary<string, long>
        ExpectedRecordCounts { get; init; } =
        new Dictionary<string, long>();

    public IReadOnlyDictionary<string, DateTimeOffset>
        TableStartedAtUtc { get; init; } =
        new Dictionary<string, DateTimeOffset>();
}