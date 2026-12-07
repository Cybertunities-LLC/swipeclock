using System.Text.RegularExpressions;

public static class BigQueryJobIdHelper
{
    public static string CreateUploadJobId(
        Guid runId,
        string siteId,
        string tableId,
        int siteAttemptNumber = 1,
        int uploadAttemptNumber = 1)
    {
        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.", nameof(runId));
        }

        ValidateIdentifier(siteId, nameof(siteId));
        ValidateIdentifier(tableId, nameof(tableId));

        if (siteAttemptNumber < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(siteAttemptNumber));
        }

        if (uploadAttemptNumber < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(uploadAttemptNumber));
        }

        string jobId = FormattableString.Invariant(
            $"swipeclock_{runId:N}_{siteId}_{tableId}_s{siteAttemptNumber}_u{uploadAttemptNumber}");

        if (jobId.Length > 1024)
        {
            throw new InvalidOperationException(
                "BigQuery job ID exceeds the maximum length.");
        }

        return jobId;
    }

    private static void ValidateIdentifier(
        string value,
        string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException(
                "Identifier cannot be empty.",
                parameterName);
        }

        if (!Regex.IsMatch(value, @"\A[A-Za-z0-9_-]+\z"))
        {
            throw new ArgumentException(
                "Identifier contains unsupported characters.",
                parameterName);
        }
    }
}