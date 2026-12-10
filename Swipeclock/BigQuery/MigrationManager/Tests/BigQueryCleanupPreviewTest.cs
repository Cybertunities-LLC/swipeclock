
using Google.Cloud.BigQuery.V2;

public static class BigQueryCleanupPreviewTest
{
    public static async Task RunAsync(BigQueryClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        Guid runId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        const string siteId = "109549";

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("CLEANUP PREVIEW TEST");
        Console.WriteLine("========================================");


        // =====================================================
        // RETRIEVE MIGRATION STATE
        // =====================================================

        var migrationState =
            await BigQueryMigrationStateReader.GetAsync(
                client,
                runId)
            ?? throw new InvalidOperationException(
                "Interrupted migration was not found.");

        var siteStates =
            await BigQuerySiteMigrationStateReader.GetAsync(
                client,
                runId);

        var tableStates =
            await BigQueryTableMigrationStateReader.GetAsync(
                client,
                runId);


        // =====================================================
        // BUILD RECOVERY PLAN
        // =====================================================

        var plans =
            BigQueryMigrationRecoveryPlanner.CreatePlan(
                migrationState,
                siteStates,
                tableStates);

        var plan = plans.Single(
            p => p.SiteId == siteId);

        if (plan.IsBlocked ||
            !plan.RequiresDataCleanup ||
            plan.RequiresJobReconciliation)
        {
            throw new InvalidOperationException(
                "Recovery plan is not eligible for cleanup preview.");
        }


        // =====================================================
        // CREATE CLEANUP PREVIEW
        // =====================================================

        var preview =
            await BigQueryCleanupPreviewService
                .CreatePreviewAsync(client, plan);


        // =====================================================
        // VALIDATE CLEANUP PREVIEW SUMMARY
        // =====================================================

        if (preview.RunId != runId ||
            preview.SiteId != siteId ||
            preview.PreviousSiteAttemptNumber != 1 ||
            preview.NextSiteAttemptNumber != 2 ||
            preview.ExpectedTableCount != 18 ||
            preview.ExaminedTableCount != 18 ||
            preview.TablesContainingData != 7 ||
            preview.EmptyTableCount != 11 ||
            preview.MismatchedTableCount != 0 ||
            preview.BlockedTableCount != 0 ||
            preview.TotalExpectedRecordCount != 159 ||
            preview.TotalActualRecordCount != 159 ||
            preview.TotalRecordCountDifference != 0 ||
            !preview.AllUploadJobsVerified ||
            !preview.HasCompleteTableCoverage ||
            !preview.HasConsistentCleanupScope ||
            !preview.AllRecordCountsMatch ||
            !preview.IsPreviewValid ||
            preview.BlocksCleanup)
        {
            throw new InvalidOperationException(
                "Cleanup preview summary failed validation.");
        }


        // =====================================================
        // VALIDATE INDIVIDUAL TABLE COUNTS
        // =====================================================

        var expectedCounts =
            BigQueryTableRegistry.CreateDataTableRecordCounts();

        expectedCounts["employees"] = 2;
        expectedCounts["logins"] = 1;
        expectedCounts["rules"] = 17;
        expectedCounts["timecards"] = 6;
        expectedCounts["timecard_dates"] = 84;
        expectedCounts["timecard_lines"] = 7;
        expectedCounts["timecard_line_variables"] = 42;

        foreach (var table in preview.TablePreviews)
        {
            long expectedCount = expectedCounts[table.TableId];

            if (table.ExpectedRecordCount != expectedCount ||
                table.ActualRecordCount != expectedCount ||
                !table.RecordCountsMatch ||
                table.BlocksCleanup ||
                !table.IsDataTable)
            {
                throw new InvalidOperationException(
                    $"Unexpected cleanup preview for " +
                    $"{table.TableId}.");
            }
        }


        // =====================================================
        // VERIFY TRACKING TABLE EXCLUSION
        // =====================================================

        if (preview.TablePreviews.Any(
                t => BigQueryTableRegistry.IsTrackingTable(
                    t.TableId)))
        {
            throw new InvalidOperationException(
                "Tracking tables must not be included " +
                "in scoped cleanup.");
        }


        // =====================================================
        // DISPLAY TEST RESULTS
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("CLEANUP PREVIEW TEST PASSED");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Tables verified: {preview.ExaminedTableCount}");

        Console.WriteLine(
            $"Tables containing data: " +
            $"{preview.TablesContainingData}");

        Console.WriteLine(
            $"Expected records: " +
            $"{preview.TotalExpectedRecordCount}");

        Console.WriteLine(
            $"Actual records: " +
            $"{preview.TotalActualRecordCount}");

        Console.WriteLine(
            $"Mismatched tables: " +
            $"{preview.MismatchedTableCount}");

        Console.WriteLine(
            $"Preview valid: {preview.IsPreviewValid}");

        Console.WriteLine(
            "Tracking tables excluded: True");

        Console.WriteLine(
            "Cleanup authorized: False");

        Console.WriteLine(
            "No records deleted.");

        Console.WriteLine("========================================");
    }
}
