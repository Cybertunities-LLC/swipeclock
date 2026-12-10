using System;
using System.Text.RegularExpressions;

public static class BigQueryBatchJobIdHelper
{
    public static string CreateUploadJobId(
        Guid runId,
        Guid batchId,
        string tableId,
        int uploadAttemptNumber)
    {
        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        if (batchId == Guid.Empty)
        {
            throw new ArgumentException(
                "BatchId cannot be empty.",
                nameof(batchId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(
            tableId);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
            uploadAttemptNumber);

        if (!Regex.IsMatch(
                tableId,
                @"\A[A-Za-z0-9_]+\z"))
        {
            throw new ArgumentException(
                "Invalid table identifier.",
                nameof(tableId));
        }

        string jobId =
            $"swipeclock_batch_{runId:N}_" +
            $"{batchId:N}_{tableId}_" +
            $"u{uploadAttemptNumber}";

        if (jobId.Length > 1024)
        {
            throw new InvalidOperationException(
                "BigQuery job ID exceeds maximum length.");
        }

        return jobId;
    }
}