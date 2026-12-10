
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
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("WARNING: CLEARING EXISTING BIGQUERY DATA");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Project: {BigQueryHelper.ProjectId}");

        Console.WriteLine(
            $"Dataset: {BigQueryHelper.DatasetId}");

        Console.WriteLine(
            $"Tables to clear: {TableIds.Count}");

        foreach (string tableId in TableIds)
        {
            string fullTableName =
                $"{BigQueryHelper.ProjectId}." +
                $"{BigQueryHelper.DatasetId}." +
                $"{tableId}";

            string sql =
                $"TRUNCATE TABLE `{fullTableName}`";

            Console.WriteLine(
                $"Clearing table: {tableId}");

            await client.ExecuteQueryAsync(
                sql,
                parameters: null);

            Console.WriteLine(
                $"Table cleared: {tableId}");
        }

        Console.WriteLine("========================================");
        Console.WriteLine("ALL MIGRATION TABLES CLEARED");
        Console.WriteLine("========================================");
        Console.WriteLine();
    }
}
