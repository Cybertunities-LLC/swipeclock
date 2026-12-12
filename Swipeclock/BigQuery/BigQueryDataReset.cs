
using System;
using System.Threading.Tasks;
using Google.Cloud.BigQuery.V2;

public static class BigQueryDataReset
{
    private static readonly IReadOnlyList<string> TableIds =
        BigQueryTableRegistry.AllTableIds;

    public static async Task ClearAllDataAsync(
        BigQueryClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        await Task.CompletedTask;
        throw new NotSupportedException(
            "Unscoped TRUNCATE cleanup is disabled. Use " +
            "BigQueryTestDataCleanupService with explicit test RunIds, " +
            "a fresh count preview, and short-lived exact confirmation.");
    }
}
