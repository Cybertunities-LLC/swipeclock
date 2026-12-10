
using System.Text.RegularExpressions;

public static class BigQueryCleanupJobIdHelper
{
    public static string CreateCleanupJobId(
        Guid runId,
        string siteId,
        int previousSiteAttemptNumber,
        int nextSiteAttemptNumber,
        int cleanupAttemptNumber = 1)
    {
        // =====================================================
        // VALIDATE INPUT
        // =====================================================

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "Run ID cannot be empty.",
                nameof(runId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);

        if (!Regex.IsMatch(
                siteId,
                @"\A[A-Za-z0-9_-]+\z"))
        {
            throw new ArgumentException(
                "Site ID contains invalid characters.",
                nameof(siteId));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            previousSiteAttemptNumber);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            nextSiteAttemptNumber);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            cleanupAttemptNumber);

        if (nextSiteAttemptNumber !=
            (long)previousSiteAttemptNumber + 1)
        {
            throw new ArgumentException(
                "The next site attempt must immediately follow " +
                "the previous site attempt.",
                nameof(nextSiteAttemptNumber));
        }


        // =====================================================
        // GENERATE DETERMINISTIC CLEANUP JOB ID
        // =====================================================

        string jobId = FormattableString.Invariant(
            $"swipeclock_cleanup_{runId:N}_{siteId}_s{previousSiteAttemptNumber}_to_s{nextSiteAttemptNumber}_c{cleanupAttemptNumber}");

        if (jobId.Length > 1024)
        {
            throw new InvalidOperationException(
                "Generated cleanup job ID exceeds " +
                "the maximum permitted length.");
        }

        return jobId;
    }
}
