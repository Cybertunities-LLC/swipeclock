
public sealed class BigQueryCleanupAuthorization
{
    public required Guid RunId { get; init; }

    public required string SiteId { get; init; }

    public required int PreviousSiteAttemptNumber { get; init; }

    public required int NextSiteAttemptNumber { get; init; }

    public required long AuthorizedRecordCount { get; init; }

    public required DateTimeOffset AuthorizedAtUtc { get; init; }

    public required DateTimeOffset ExpiresAtUtc { get; init; }

    public required string ConfirmationText { get; init; }


    // =========================================================
    // GENERATE REQUIRED CONFIRMATION TEXT
    // =========================================================

    public static string CreateConfirmationText(
        BigQuerySiteCleanupPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);

        return FormattableString.Invariant(
            $"DELETE {preview.TotalActualRecordCount} RECORDS FROM RUN {preview.RunId:D} SITE {preview.SiteId} ATTEMPT {preview.PreviousSiteAttemptNumber}");
    }


    // =========================================================
    // VALIDATE AUTHORIZATION
    // =========================================================

    public void Validate(
        BigQuerySiteCleanupPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);

        if (!preview.IsPreviewValid)
        {
            throw new InvalidOperationException(
                "Cleanup preview is invalid.");
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;


        // =====================================================
        // VALIDATE AUTHORIZATION TIMING
        // =====================================================

        if (AuthorizedAtUtc > now ||
            ExpiresAtUtc <= now ||
            ExpiresAtUtc <= AuthorizedAtUtc)
        {
            throw new InvalidOperationException(
                "Cleanup authorization is expired or invalid.");
        }

        if (ExpiresAtUtc - AuthorizedAtUtc >
            TimeSpan.FromMinutes(15))
        {
            throw new InvalidOperationException(
                "Cleanup authorization cannot exceed 15 minutes.");
        }


        // =====================================================
        // VALIDATE AUTHORIZED CLEANUP SCOPE
        // =====================================================

        if (RunId == Guid.Empty ||
            RunId != preview.RunId ||
            string.IsNullOrWhiteSpace(SiteId) ||
            !string.Equals(
                SiteId,
                preview.SiteId,
                StringComparison.Ordinal) ||
            PreviousSiteAttemptNumber !=
                preview.PreviousSiteAttemptNumber ||
            NextSiteAttemptNumber !=
                preview.NextSiteAttemptNumber)
        {
            throw new InvalidOperationException(
                "Cleanup authorization does not match " +
                "the requested recovery scope.");
        }


        // =====================================================
        // VALIDATE AUTHORIZED RECORD COUNT
        // =====================================================

        if (AuthorizedRecordCount < 0 ||
            AuthorizedRecordCount !=
                preview.TotalActualRecordCount)
        {
            throw new InvalidOperationException(
                "Authorized record count does not match " +
                "the cleanup preview.");
        }


        // =====================================================
        // VALIDATE EXPLICIT CONFIRMATION
        // =====================================================

        string expectedConfirmation =
            CreateConfirmationText(preview);

        if (!string.Equals(
                ConfirmationText,
                expectedConfirmation,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Explicit cleanup confirmation is invalid.");
        }
    }
}
