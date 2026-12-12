using System;
using System.Threading;
using System.Threading.Tasks;

public static class BigQueryBatchUploadThrottle
{
    // =========================================================
    // SHARED UPLOAD CONCURRENCY LIMIT
    // =========================================================

    // Initially permit only one BigQuery batch upload
    // at a time across the application process.
    //
    // This limits concurrent payload deserialization
    // and JSON serialization memory usage.

    private static readonly SemaphoreSlim UploadSemaphore =
        new(
            initialCount: 2,
            maxCount: 2);

    // =========================================================
    // EXECUTE BOUNDED UPLOAD
    // =========================================================

    public static async Task<T> ExecuteAsync<T>(
        Func<Task<T>> uploadOperation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(uploadOperation);

        await UploadSemaphore.WaitAsync(
            cancellationToken);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            return await uploadOperation();
        }
        finally
        {
            UploadSemaphore.Release();
        }
    }
}