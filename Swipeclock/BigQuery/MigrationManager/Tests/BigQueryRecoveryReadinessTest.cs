using Google.Cloud.BigQuery.V2;

public static class BigQueryRecoveryReadinessTest
{
    public static async Task RunAsync(BigQueryClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        Guid runId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        const string siteId = "109549";

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("RECOVERY READINESS TEST");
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
        // REBUILD RECOVERY PLAN
        // =====================================================

        var plans =
            BigQueryMigrationRecoveryPlanner.CreatePlan(
                migrationState,
                siteStates,
                tableStates);

        if (plans.Count != 1)
        {
            throw new InvalidOperationException(
                $"Expected one recovery plan, found {plans.Count}.");
        }

        var plan = plans.Single(p => p.SiteId == siteId);


        // =====================================================
        // VALIDATE UPDATED RECOVERY PLAN
        // =====================================================

        if (plan.Disposition !=
            BigQuerySiteRecoveryDisposition.RequiresRecovery ||
            plan.SiteState?.SiteAttemptNumber != 1 ||
            plan.NextSiteAttemptNumber != 2 ||
            plan.CompletedTableCount != 8 ||
            plan.ExpectedTableCount != 18 ||
            plan.UnresolvedUploadCount != 0 ||
            plan.RequiresJobReconciliation ||
            !plan.RequiresDataCleanup ||
            plan.ShouldSkip ||
            plan.IsBlocked)
        {
            Console.WriteLine(
                $"Disposition: {plan.Disposition}");

            Console.WriteLine(
                $"Reason: {plan.Reason}");

            Console.WriteLine(
                $"Expected tables: {plan.ExpectedTableCount}");

            Console.WriteLine(
                $"Completed tables: {plan.CompletedTableCount}");

            Console.WriteLine(
                $"Blocked: {plan.IsBlocked}");

            throw new InvalidOperationException(
                "Unexpected recovery plan after reconciliation.");
        }


        // =====================================================
        // VALIDATE RECONCILED TABLE
        // =====================================================

        var reconciledTable = plan.TableStates.Single(t => t.TableId == "timecard_line_variables" &&
                                                           t.SiteAttemptNumber == 1 &&
                                                           t.UploadAttemptNumber == 1);

        if (reconciledTable.Status != "COMPLETED" ||
            reconciledTable.ExpectedRecordCount != 42 ||
            reconciledTable.UploadedRecordCount != 42 ||
            reconciledTable.RecordCountsMatch != true ||
            reconciledTable.RequiresReconciliation)
        {
            throw new InvalidOperationException(
                "Reconciled table state is incorrect.");
        }


        // =====================================================
        // VERIFY ALL KNOWN UPLOAD OUTCOMES
        // =====================================================

        long confirmedRecordCount = 0;

        foreach (var tableState in plan.TableStates)
        {
            var result =
                await BigQueryJobReconciliationService
                    .ReconcileAsync(client, tableState);

            if (result.BlocksRecovery ||
                !result.IsResolved)
            {
                throw new InvalidOperationException(
                    $"Unresolved upload detected for " +
                    $"{tableState.TableId}: {result.Status}");
            }

            if (tableState.Status == "COMPLETED" &&
                !result.IsSuccessful)
            {
                throw new InvalidOperationException(
                    $"Completed table {tableState.TableId} " +
                    "could not be independently verified.");
            }

            if (tableState.Status == "EMPTY" &&
                result.Status !=
                BigQueryJobReconciliationStatus.NoJobRequired)
            {
                throw new InvalidOperationException(
                    $"Unexpected job for empty table " +
                    $"{tableState.TableId}.");
            }

            confirmedRecordCount +=
                result.ActualRecordCount ?? 0;

            Console.WriteLine(
                $"Verified {tableState.TableId}: " +
                $"{result.Status}, " +
                $"{result.ActualRecordCount ?? 0:N0} records");
        }

        if (confirmedRecordCount != 159)
        {
            throw new InvalidOperationException(
                $"Expected 159 confirmed records, " +
                $"found {confirmedRecordCount}.");
        }


        // =====================================================
        // DISPLAY RECOVERY READINESS SUMMARY
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("RECOVERY READINESS SUMMARY");
        Console.WriteLine("========================================");

        Console.WriteLine($"Run ID: {plan.RunId}");
        Console.WriteLine($"Site ID: {plan.SiteId}");
        Console.WriteLine($"Disposition: {plan.Disposition}");

        Console.WriteLine(
            $"Completed tables: {plan.CompletedTableCount}");

        Console.WriteLine(
            $"Expected tables: {plan.ExpectedTableCount}");

        Console.WriteLine(
            $"Remaining tables: " +
            $"{plan.ExpectedTableCount - plan.CompletedTableCount}");

        Console.WriteLine(
            $"Confirmed uploaded records: {confirmedRecordCount}");

        Console.WriteLine(
            $"Unresolved uploads: {plan.UnresolvedUploadCount}");

        Console.WriteLine(
            $"Requires job reconciliation: " +
            $"{plan.RequiresJobReconciliation}");

        Console.WriteLine(
            $"Requires data cleanup: {plan.RequiresDataCleanup}");

        Console.WriteLine(
            $"Next site attempt: {plan.NextSiteAttemptNumber}");

        Console.WriteLine($"Is blocked: {plan.IsBlocked}");

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("RECOVERY READINESS TEST PASSED");
        Console.WriteLine("========================================");

        Console.WriteLine(
            "All known upload outcomes independently verified.");

        Console.WriteLine(
            "Destination data cleanup has not been performed.");
    }
}