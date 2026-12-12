
public static class BigQueryTableRegistryTest
{
    public static void Run()
    {
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("TABLE REGISTRY TEST");
        Console.WriteLine("========================================");

        // =====================================================
        // VALIDATE TABLE COUNTS
        // =====================================================

        if (BigQueryTableRegistry.DataTableCount != 20 ||
            BigQueryTableRegistry.TrackingTableCount != 4 ||
            BigQueryTableRegistry.TotalTableCount != 24)
        {
            throw new InvalidOperationException(
                "Unexpected migration table counts.");
        }
        
        // =====================================================
        // VALIDATE TABLE CLASSIFICATION
        // =====================================================

        foreach (string tableId in
                 BigQueryTableRegistry.DataTableIds)
        {
            if (!BigQueryTableRegistry.IsDataTable(tableId) ||
                BigQueryTableRegistry.IsTrackingTable(tableId) ||
                !BigQueryTableRegistry.IsManagedTable(tableId))
            {
                throw new InvalidOperationException(
                    $"Invalid data table classification: {tableId}");
            }

            Console.WriteLine($"DATA TABLE:     {tableId}");
        }

        foreach (string tableId in
                 BigQueryTableRegistry.TrackingTableIds)
        {
            if (!BigQueryTableRegistry.IsTrackingTable(tableId) ||
                BigQueryTableRegistry.IsDataTable(tableId) ||
                !BigQueryTableRegistry.IsManagedTable(tableId))
            {
                throw new InvalidOperationException(
                    $"Invalid tracking table classification: {tableId}");
            }

            Console.WriteLine($"TRACKING TABLE: {tableId}");
        }


        // =====================================================
        // VALIDATE UNKNOWN TABLE CLASSIFICATION
        // =====================================================

        const string unknownTable = "unknown_test_table";

        if (BigQueryTableRegistry.IsDataTable(unknownTable) ||
            BigQueryTableRegistry.IsTrackingTable(unknownTable) ||
            BigQueryTableRegistry.IsManagedTable(unknownTable))
        {
            throw new InvalidOperationException(
                "Unknown table incorrectly classified.");
        }


        // =====================================================
        // VALIDATE RECORD COUNT INITIALIZATION
        // =====================================================

        var recordCounts =
            BigQueryTableRegistry.CreateDataTableRecordCounts();

        if (recordCounts.Count != 20 ||
            recordCounts.Values.Any(count => count != 0) ||
            !BigQueryTableRegistry.DataTableIds.All(
                recordCounts.ContainsKey))
        {
            throw new InvalidOperationException(
                "Invalid initial data table record counts.");
        }

        foreach (string trackingTable in
                 BigQueryTableRegistry.TrackingTableIds)
        {
            if (recordCounts.ContainsKey(trackingTable))
            {
                throw new InvalidOperationException(
                    $"Tracking table incorrectly included " +
                    $"in data record counters: {trackingTable}");
            }
        }


        // =====================================================
        // VERIFY INDEPENDENT RECORD COUNT DICTIONARIES
        // =====================================================

        recordCounts["employees"] = 100;

        var newRecordCounts =
            BigQueryTableRegistry.CreateDataTableRecordCounts();

        if (newRecordCounts["employees"] != 0)
        {
            throw new InvalidOperationException(
                "Record count dictionaries share mutable state.");
        }


        // =====================================================
        // DISPLAY TEST RESULTS
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("TABLE REGISTRY TEST PASSED");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Data tables: {BigQueryTableRegistry.DataTableCount}");

        Console.WriteLine(
            $"Tracking tables: {BigQueryTableRegistry.TrackingTableCount}");

        Console.WriteLine(
            $"Total tables: {BigQueryTableRegistry.TotalTableCount}");

        Console.WriteLine(
            "Table classification: PASSED");

        Console.WriteLine(
            "Unknown table rejection: PASSED");

        Console.WriteLine(
            "Record count initialization: PASSED");

        Console.WriteLine(
            "Independent record count dictionaries: PASSED");

        Console.WriteLine(
            "Tracking table exclusion from data counters: PASSED");
    }
}
