public static class BigQueryTableRegistry
{
    // =========================================================
    // MIGRATION DATA TABLES
    // =========================================================

    public static IReadOnlyList<string> DataTableIds { get; } =
        Array.AsReadOnly(new[]
        {
            "groups",
            "employees",
            "logins",
            "rules",
            "integrated_scheduling_rules",
            "optional_api_responses", 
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
            "api_response_metadata"
        });


    // =========================================================
    // MIGRATION TRACKING TABLES
    // =========================================================

    public static IReadOnlyList<string> TrackingTableIds { get; } =
        Array.AsReadOnly(new[]
        {
            "migration_runs",
            "ingestion_runs",
            "ingestion_table_runs",
            "migration_cleanup_runs"
        });


    // =========================================================
    // ALL MANAGED MIGRATION TABLES
    // =========================================================

    public static IReadOnlyList<string> AllTableIds { get; } =
        Array.AsReadOnly(
            DataTableIds
                .Concat(TrackingTableIds)
                .ToArray());


    // =========================================================
    // TABLE COUNTS
    // =========================================================

    public static int DataTableCount =>
        DataTableIds.Count;

    public static int TrackingTableCount =>
        TrackingTableIds.Count;

    public static int TotalTableCount =>
        AllTableIds.Count;


    // =========================================================
    // TABLE CLASSIFICATION
    // =========================================================

    public static bool IsDataTable(string tableId)
    {
        return DataTableIds.Contains(
            tableId,
            StringComparer.Ordinal);
    }

    public static bool IsTrackingTable(string tableId)
    {
        return TrackingTableIds.Contains(
            tableId,
            StringComparer.Ordinal);
    }

    public static bool IsManagedTable(string tableId)
    {
        return AllTableIds.Contains(
            tableId,
            StringComparer.Ordinal);
    }


    // =========================================================
    // VALIDATION
    // =========================================================

    static BigQueryTableRegistry()
    {
        if (AllTableIds.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException(
                "The table registry contains an empty table ID.");
        }

        if (AllTableIds.Distinct(StringComparer.Ordinal).Count()
            != AllTableIds.Count)
        {
            throw new InvalidOperationException(
                "Duplicate table IDs detected in the registry.");
        }
    }


    // =========================================================
    // INITIALIZE DATA TABLE RECORD COUNTERS
    // =========================================================

    public static Dictionary<string, long>
        CreateDataTableRecordCounts()
    {
        return DataTableIds.ToDictionary(
            tableId => tableId,
            _ => 0L,
            StringComparer.Ordinal);
    }
}