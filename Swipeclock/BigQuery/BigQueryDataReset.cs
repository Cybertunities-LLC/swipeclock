
using System;
using System.Threading.Tasks;
using Google.Cloud.BigQuery.V2;

public static class BigQueryDataReset
{
    private static readonly string[] TableIds =
    {
        "groups",
        "employees",
        "logins",
        "rules",
        "timecards",
        "timecard_dates",
        "timecard_lines",
        "timecard_line_variables",
        "timecard_line_edits",
        "timecard_line_edit_variables",
        "timecard_summary_categories",
        "timecard_notifications",
        "timecard_approvals",
        "timecard_punch_status",
        "timecard_summary",
        "timeoff_requests",
        "timeoff_request_categories",
        "api_response_metadata",
        "ingestion_runs",
        "migration_runs",
        "ingestion_table_runs"
    };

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
            $"Tables to clear: {TableIds.Length}");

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
