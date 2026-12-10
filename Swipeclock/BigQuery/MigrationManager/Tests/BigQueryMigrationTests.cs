using System;
using System.Linq;
using System.Threading.Tasks;

public static class BigQueryMigrationTests
{
    public static async Task RunIdempotencyAsync()
    {
        using var testClient =
            await BigQueryHelper.CreateClientAsync();

        await BigQueryIdempotencyTest.RunAsync(testClient);
    }

    public static async Task RunMigrationStateReaderAsync()
    {
        using var stateTestClient =
            await BigQueryHelper.CreateClientAsync();

        Guid interruptedRunId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        var state = await BigQueryMigrationStateReader.GetAsync(
            stateTestClient,
            interruptedRunId);

        if (state == null)
        {
            throw new InvalidOperationException(
                "Interrupted migration was not found.");
        }

        Console.WriteLine();
        Console.WriteLine("SELECTED SITE IDS");

        foreach (string selectedSiteId in state.SelectedSiteIds)
        {
            Console.WriteLine($"  {selectedSiteId}");
        }

        Console.WriteLine();
        Console.WriteLine("MIGRATION STATE READER TEST PASSED");
    }

    public static async Task RunSiteMigrationStateReaderAsync()
    {
        using var siteTestClient =
            await BigQueryHelper.CreateClientAsync();

        Guid interruptedRunId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        var states =
            await BigQuerySiteMigrationStateReader.GetAsync(
                siteTestClient,
                interruptedRunId);

        if (states.Count != 1)
        {
            throw new InvalidOperationException(
                $"Expected 1 site, found {states.Count}.");
        }

        foreach (var state in states)
        {
            Console.WriteLine();
            Console.WriteLine("SITE MIGRATION STATE");
            Console.WriteLine("----------------------------------------");

            Console.WriteLine($"Run ID: {state.RunId}");
            Console.WriteLine($"Site ID: {state.SiteId}");
            Console.WriteLine($"Status: {state.Status}");

            Console.WriteLine(
                $"Snapshot: {state.SnapshotAtUtc:O}");

            Console.WriteLine(
                $"Started: {state.StartedAtUtc:O}");

            Console.WriteLine(
                $"Last updated: {state.UpdatedAtUtc:O}");

            Console.WriteLine(
                $"Captured: {state.CapturedAtUtc:O}");

            Console.WriteLine(
                $"Completed: {state.CompletedAtUtc:O}");

            Console.WriteLine(
                $"Site attempt: {state.SiteAttemptNumber}");

            Console.WriteLine(
                $"Recorded uploaded records: {state.RecordsUploaded}");

            Console.WriteLine(
                $"Tables completed: {state.TablesCompleted}");

            Console.WriteLine(
                $"Tables expected: {state.TablesExpected}");

            Console.WriteLine(
                $"Is completed: {state.IsCompleted}");

            Console.WriteLine(
                $"Requires recovery: {state.RequiresRecovery}");

            // Verify the known interrupted migration state.
            if (state.SiteId != "109549" ||
                state.Status != "RUNNING" ||
                state.SiteAttemptNumber != 1 ||
                state.TablesExpected != 18 ||
                state.IsCompleted ||
                !state.RequiresRecovery)
            {
                throw new InvalidOperationException(
                    "Unexpected interrupted site migration state.");
            }
        }

        Console.WriteLine();
        Console.WriteLine("SITE MIGRATION STATE READER TEST PASSED");
    }

    public static async Task RunTableMigrationStateReaderAsync()
    {
        using var tableTestClient =
            await BigQueryHelper.CreateClientAsync();

        Guid interruptedRunId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        var states =
            await BigQueryTableMigrationStateReader.GetAsync(
                tableTestClient,
                interruptedRunId,
                "109549");

        Console.WriteLine();
        Console.WriteLine("TABLE MIGRATION STATES");
        Console.WriteLine("========================================");

        foreach (var state in states)
        {
            Console.WriteLine();
            Console.WriteLine($"Table: {state.TableId}");
            Console.WriteLine($"Status: {state.Status}");

            Console.WriteLine(
                $"Site attempt: {state.SiteAttemptNumber}");

            Console.WriteLine(
                $"Upload attempt: {state.UploadAttemptNumber}");

            Console.WriteLine(
                $"Expected records: {state.ExpectedRecordCount}");

            Console.WriteLine(
                $"Uploaded records: " +
                $"{state.UploadedRecordCount?.ToString() ?? "Unknown"}");

            Console.WriteLine(
                $"Job ID: {state.BigQueryJobId ?? "None"}");

            Console.WriteLine(
                $"Job project: {state.BigQueryJobProjectId ?? "None"}");

            Console.WriteLine(
                $"Job location: {state.BigQueryJobLocation ?? "None"}");

            Console.WriteLine(
                $"Requires reconciliation: " +
                $"{state.RequiresReconciliation}");

            Console.WriteLine(
                $"Has job reference: {state.HasJobReference}");
        }

        int completed = states.Count(s => s.Status == "COMPLETED");

        int empty = states.Count(s => s.IsEmpty);

        int unresolved = states.Count(s => s.RequiresReconciliation);

        long expectedRecords = states.Sum(s => s.ExpectedRecordCount ?? 0);

        long recordedUploadedRecords = states.Sum(s => s.UploadedRecordCount ?? 0);

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("TABLE MIGRATION STATE SUMMARY");
        Console.WriteLine("========================================");

        Console.WriteLine($"Tables retrieved: {states.Count}");
        Console.WriteLine($"Completed: {completed}");
        Console.WriteLine($"Empty: {empty}");
        Console.WriteLine($"Unresolved: {unresolved}");

        Console.WriteLine(
            $"Expected records: {expectedRecords}");

        Console.WriteLine(
            $"Recorded uploaded records: {recordedUploadedRecords}");

        if (states.Count != 8 ||
            completed != 6 ||
            empty != 1 ||
            unresolved != 1 ||
            expectedRecords != 159 ||
            recordedUploadedRecords != 117)
        {
            throw new InvalidOperationException(
                "Unexpected table migration state summary.");
        }

        var unresolvedState = states.Single(s => s.RequiresReconciliation);

        if (unresolvedState.TableId != "timecard_line_variables" ||
            unresolvedState.Status != "RUNNING" ||
            unresolvedState.ExpectedRecordCount != 42 ||
            unresolvedState.UploadedRecordCount != null ||
            unresolvedState.SiteAttemptNumber != 1 ||
            unresolvedState.UploadAttemptNumber != 1 ||
            !unresolvedState.HasJobReference ||
            unresolvedState.BigQueryJobId !=
            "swipeclock_e533fa959a2b444aa5c802f53abb15b7_109549_timecard_line_variables_s1_u1")
        {
            throw new InvalidOperationException(
                "Unexpected unresolved upload state.");
        }

        Console.WriteLine();
        Console.WriteLine("TABLE MIGRATION STATE READER TEST PASSED");
    }

    public static async Task RunMigrationRecoveryPlannerAsync()
    {
        using var recoveryTestClient =
            await BigQueryHelper.CreateClientAsync();

        Guid interruptedRunId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        // Retrieve migration-level state.
        var migrationState =
            await BigQueryMigrationStateReader.GetAsync(
                recoveryTestClient,
                interruptedRunId)
            ?? throw new InvalidOperationException(
                "Interrupted migration was not found.");

        // Retrieve site-level states.
        var siteStates =
            await BigQuerySiteMigrationStateReader.GetAsync(
                recoveryTestClient,
                interruptedRunId);

        // Retrieve table-level states across all selected sites.
        var tableStates =
            await BigQueryTableMigrationStateReader.GetAsync(
                recoveryTestClient,
                interruptedRunId);

        // Build the recovery plan.
        var plans =
            BigQueryMigrationRecoveryPlanner.CreatePlan(
                migrationState,
                siteStates,
                tableStates);

        if (plans.Count != 1)
        {
            throw new InvalidOperationException(
                $"Expected 1 recovery plan, found {plans.Count}.");
        }

        var plan = plans.Single();

        Console.WriteLine();
        Console.WriteLine("SITE RECOVERY PLAN DETAILS");
        Console.WriteLine("========================================");

        Console.WriteLine($"Run ID: {plan.RunId}");

        Console.WriteLine($"Site ID: {plan.SiteId}");

        Console.WriteLine($"Disposition: {plan.Disposition}");

        Console.WriteLine($"Reason: {plan.Reason}");

        Console.WriteLine(
            $"Previous site attempt: " +
            $"{plan.SiteState?.SiteAttemptNumber}");

        Console.WriteLine(
            $"Next site attempt: {plan.NextSiteAttemptNumber}");

        Console.WriteLine(
            $"Completed tables: {plan.CompletedTableCount}");

        Console.WriteLine(
            $"Expected tables: {plan.ExpectedTableCount}");

        Console.WriteLine(
            $"Unresolved uploads: {plan.UnresolvedUploadCount}");

        Console.WriteLine(
            $"Requires job reconciliation: " +
            $"{plan.RequiresJobReconciliation}");

        Console.WriteLine(
            $"Requires data cleanup: {plan.RequiresDataCleanup}");

        Console.WriteLine($"Should skip: {plan.ShouldSkip}");

        Console.WriteLine($"Is blocked: {plan.IsBlocked}");


        // =====================================================
        // VALIDATE EXPECTED RECOVERY PLAN
        // =====================================================

        if (plan.RunId != interruptedRunId ||
            plan.SiteId != "109549" ||
            plan.Disposition !=
            BigQuerySiteRecoveryDisposition.RequiresRecovery ||
            plan.SiteState?.SiteAttemptNumber != 1 ||
            plan.NextSiteAttemptNumber != 2 ||
            plan.CompletedTableCount != 7 ||
            plan.ExpectedTableCount != 18 ||
            plan.UnresolvedUploadCount != 1 ||
            !plan.RequiresJobReconciliation ||
            !plan.RequiresDataCleanup ||
            plan.ShouldSkip ||
            plan.IsBlocked)
        {
            throw new InvalidOperationException(
                "Unexpected migration recovery plan.");
        }


        // =====================================================
        // DISPLAY UNRESOLVED UPLOADS
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("UNRESOLVED UPLOADS");
        Console.WriteLine("----------------------------------------");

        foreach (var tableState in plan.TableStates
                     .Where(t => t.RequiresReconciliation))
        {
            Console.WriteLine($"Table: {tableState.TableId}");

            Console.WriteLine($"Status: {tableState.Status}");

            Console.WriteLine(
                $"Expected records: " +
                $"{tableState.ExpectedRecordCount}");

            Console.WriteLine(
                $"Job ID: {tableState.BigQueryJobId}");

            Console.WriteLine(
                $"Job location: {tableState.BigQueryJobLocation}");

            Console.WriteLine();
        }

        var unresolvedUpload = plan.TableStates.Single(t => t.RequiresReconciliation);

        if (unresolvedUpload.TableId != "timecard_line_variables" ||
            unresolvedUpload.ExpectedRecordCount != 42 ||
            !unresolvedUpload.HasJobReference)
        {
            throw new InvalidOperationException(
                "Unexpected unresolved table upload.");
        }

        Console.WriteLine("========================================");
        Console.WriteLine("MIGRATION RECOVERY PLANNER TEST PASSED");
        Console.WriteLine("========================================");
    }

    public static async Task RunJobReconciliationAsync()
    {
        using var reconciliationTestClient =
            await BigQueryHelper.CreateClientAsync();

        Guid interruptedRunId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        var migrationState =
            await BigQueryMigrationStateReader.GetAsync(
                reconciliationTestClient,
                interruptedRunId)
            ?? throw new InvalidOperationException(
                "Interrupted migration was not found.");

        var siteStates =
            await BigQuerySiteMigrationStateReader.GetAsync(
                reconciliationTestClient,
                interruptedRunId);

        var tableStates =
            await BigQueryTableMigrationStateReader.GetAsync(
                reconciliationTestClient,
                interruptedRunId);

        var plans =
            BigQueryMigrationRecoveryPlanner.CreatePlan(
                migrationState,
                siteStates,
                tableStates);

        var plan = plans.Single(p => p.SiteId == "109549");

        if (plan.Disposition !=
            BigQuerySiteRecoveryDisposition.RequiresRecovery)
        {
            throw new InvalidOperationException(
                "Site was not classified as requiring recovery.");
        }


        // =====================================================
        // RECONCILE OUTSTANDING BIGQUERY JOBS
        // =====================================================

        var results =
            await BigQueryJobReconciliationService
                .ReconcileSiteAsync(
                    reconciliationTestClient,
                    plan);


        // =====================================================
        // VALIDATE RECONCILIATION RESULTS
        // =====================================================

        if (results.Count != 1)
        {
            throw new InvalidOperationException(
                $"Expected 1 reconciliation result, " +
                $"found {results.Count}.");
        }

        var result = results.Single();

        if (result.TableState.TableId !=
            "timecard_line_variables" ||
            result.TableState.Status != "RUNNING" ||
            result.Status !=
            BigQueryJobReconciliationStatus.Succeeded ||
            result.BigQueryJobState != "DONE" ||
            result.ExpectedRecordCount != 42 ||
            result.ActualRecordCount != 42 ||
            result.RecordCountsMatch != true ||
            !result.JobReferenceValidated ||
            !result.IsSuccessful ||
            !result.IsResolved ||
            result.BlocksRecovery ||
            result.ErrorReason != null ||
            result.ErrorMessage != null)
        {
            throw new InvalidOperationException(
                "Unexpected job reconciliation result.");
        }

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("JOB RECONCILIATION TEST PASSED");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Successfully reconciled table: " +
            $"{result.TableState.TableId}");

        Console.WriteLine(
            $"Confirmed committed records: " +
            $"{result.ActualRecordCount}");

        Console.WriteLine(
            "No unresolved jobs remain in this recovery plan.");

        Console.WriteLine(
            "Existing migration data remains unchanged.");
    }

    public static async Task RunJobReconciliationWriterAsync()
    {
        using var writerTestClient =
            await BigQueryHelper.CreateClientAsync();

        await BigQueryJobReconciliationWriterTest.RunAsync(
            writerTestClient);
    }

    public static async Task RunRecoveryReadinessAsync()
    {
        using var client =
            await BigQueryHelper.CreateClientAsync();

        await BigQueryRecoveryReadinessTest.RunAsync(client);
    }

    public static Task RunTableRegistryAsync()
    {
        BigQueryTableRegistryTest.Run();

        return Task.CompletedTask;
    }

    public static async Task RunCleanupPreviewAsync()
    {
        using var client =
            await BigQueryHelper.CreateClientAsync();

        await BigQueryCleanupPreviewTest.RunAsync(client);
    }

    public static Task RunExecutionLockAsync(
        MigrationExecutionLock executionLock)
    {
        MigrationExecutionLockTest.Run(executionLock);

        return Task.CompletedTask;
    }
}