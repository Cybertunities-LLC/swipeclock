public static class BigQueryMigrationRecoveryPlanner
{
    // =========================================================
    // EXPECTED MIGRATION DATA TABLES
    // =========================================================

    private static readonly IReadOnlyList<string> ExpectedTableIds =
        BigQueryTableRegistry.DataTableIds;


    // =========================================================
    // BUILD MIGRATION RECOVERY PLAN
    // =========================================================

    public static IReadOnlyList<BigQuerySiteRecoveryPlan>
        CreatePlan(
            BigQueryMigrationState migrationState,
            IReadOnlyList<BigQuerySiteMigrationState> siteStates,
            IReadOnlyList<BigQueryTableMigrationState> tableStates)
    {
        ArgumentNullException.ThrowIfNull(migrationState);
        ArgumentNullException.ThrowIfNull(siteStates);
        ArgumentNullException.ThrowIfNull(tableStates);

        if (!migrationState.CanResume)
        {
            throw new InvalidOperationException(
                $"Migration {migrationState.RunId} cannot be resumed. " +
                $"Current status: {migrationState.Status}.");
        }

        var selectedSites = new HashSet<string>(
            migrationState.SelectedSiteIds,
            StringComparer.Ordinal);

        if (selectedSites.Count == 0 ||
            selectedSites.Count != migrationState.TotalSites ||
            selectedSites.Count != migrationState.SelectedSiteIds.Count)
        {
            throw new InvalidOperationException(
                "Invalid selected site configuration.");
        }


        // =====================================================
        // VALIDATE SITE AND TABLE REFERENCES
        // =====================================================

        foreach (var siteState in siteStates)
        {
            if (siteState.RunId != migrationState.RunId ||
                !selectedSites.Contains(siteState.SiteId))
            {
                throw new InvalidOperationException(
                    $"Unexpected site state for {siteState.SiteId}.");
            }
        }

        foreach (var tableState in tableStates)
        {
            if (tableState.RunId != migrationState.RunId ||
                !selectedSites.Contains(tableState.SiteId))
            {
                throw new InvalidOperationException(
                    $"Unexpected table state for " +
                    $"{tableState.SiteId}/{tableState.TableId}.");
            }
        }

        if (siteStates
            .GroupBy(s => s.SiteId, StringComparer.Ordinal)
            .Any(g => g.Count() > 1))
        {
            throw new InvalidOperationException(
                "Duplicate site migration states detected.");
        }

        if (tableStates
            .GroupBy(s => (
                s.SiteId,
                s.TableId,
                s.SiteAttemptNumber,
                s.UploadAttemptNumber))
            .Any(g => g.Count() > 1))
        {
            throw new InvalidOperationException(
                "Duplicate table upload attempt states detected.");
        }


        // =====================================================
        // INDEX SITE AND TABLE STATES
        // =====================================================

        var siteLookup = siteStates.ToDictionary(
            s => s.SiteId,
            StringComparer.Ordinal);

        var tableLookup = tableStates.ToLookup(
            s => s.SiteId,
            StringComparer.Ordinal);

        var plans = new List<BigQuerySiteRecoveryPlan>();


        // =====================================================
        // CLASSIFY EVERY SELECTED SITE
        // =====================================================

        foreach (string siteId in migrationState.SelectedSiteIds)
        {
            siteLookup.TryGetValue(
                siteId,
                out var siteState);

            var siteTableStates = tableLookup[siteId]
                .ToList()
                .AsReadOnly();

            var plan = ClassifySite(
                migrationState,
                siteId,
                siteState,
                siteTableStates);

            plans.Add(plan);
        }

        DisplaySummary(plans);

        return plans.AsReadOnly();
    }


    // =========================================================
    // CLASSIFY INDIVIDUAL SITE
    // =========================================================

    private static BigQuerySiteRecoveryPlan ClassifySite(
        BigQueryMigrationState migrationState,
        string siteId,
        BigQuerySiteMigrationState? siteState,
        IReadOnlyList<BigQueryTableMigrationState> tableStates)
    {
        int expectedTableCount = ExpectedTableIds.Count;


        // =====================================================
        // IDENTIFY SITES THAT HAVE NOT STARTED
        // =====================================================

        if (siteState == null)
        {
            if (tableStates.Count > 0)
            {
                return CreateSitePlan(
                    migrationState.RunId,
                    siteId,
                    null,
                    tableStates,
                    BigQuerySiteRecoveryDisposition.Blocked,
                    "Table tracking records exist without a site state.",
                    nextAttempt: 0,
                    completedTables: 0,
                    expectedTables: expectedTableCount);
            }

            return CreateSitePlan(
                migrationState.RunId,
                siteId,
                null,
                tableStates,
                BigQuerySiteRecoveryDisposition.NotStarted,
                "No previous migration attempt exists.",
                nextAttempt: 1,
                completedTables: 0,
                expectedTables: expectedTableCount);
        }


        // =====================================================
        // IDENTIFY LATEST TABLE UPLOAD ATTEMPTS
        // =====================================================

        var latestTableStates = tableStates
            .Where(t =>
                t.SiteAttemptNumber ==
                siteState.SiteAttemptNumber)
            .GroupBy(
                t => t.TableId,
                StringComparer.Ordinal)
            .Select(g => g
                .OrderByDescending(t => t.UploadAttemptNumber)
                .First())
            .ToList();

        int completedTableCount = latestTableStates
            .Count(t => t.IsCompleted);


        // =====================================================
        // VALIDATE SITE CONSISTENCY
        // =====================================================

        string? blockingReason = null;

        if (siteState.SiteAttemptNumber < 1)
        {
            blockingReason = "Invalid site attempt number.";
        }
        else if (siteState.SnapshotAtUtc !=
                 migrationState.SnapshotAtUtc)
        {
            blockingReason = "Site snapshot timestamp mismatch.";
        }
        else if (siteState.TablesExpected != expectedTableCount)
        {
            blockingReason =
                "Persisted expected table count does not match " +
                "the current migration table configuration.";
        }
        else if (tableStates.Any(t =>
                     t.SnapshotAtUtc !=
                     migrationState.SnapshotAtUtc))
        {
            blockingReason = "Table snapshot timestamp mismatch.";
        }
        else if (tableStates.Any(t =>
                     !ExpectedTableIds.Contains(
                         t.TableId,
                         StringComparer.Ordinal)))
        {
            blockingReason = "Unexpected migration table detected.";
        }
        else if (tableStates.Any(t =>
                     t.SiteAttemptNumber >
                     siteState.SiteAttemptNumber))
        {
            blockingReason =
                "Table tracking contains a newer site attempt.";
        }
        else if (tableStates.Any(t =>
                     t.RequiresReconciliation &&
                     t.ExpectedRecordCount != 0 &&
                     !t.HasJobReference))
        {
            blockingReason =
                "An unresolved upload is missing its job reference.";
        }
        else if (tableStates.Any(t =>
                     t.IsFailed &&
                     t.ExpectedRecordCount != 0 &&
                     !t.HasJobReference))
        {
            blockingReason =
                "A failed upload is missing its job reference.";
        }
        else if (tableStates.Any(t =>
                     t.RequiresReconciliation &&
                     t.ExpectedRecordCount == 0 &&
                     (t.BigQueryJobId != null ||
                      t.BigQueryJobProjectId != null ||
                      t.BigQueryJobLocation != null)))
        {
            blockingReason =
                "An unresolved empty upload contains job identifiers.";
        }
        else if (latestTableStates
                     .Select(t => t.CapturedAtUtc)
                     .Distinct()
                     .Count() > 1)
        {
            blockingReason =
                "Multiple capture timestamps exist within " +
                "the current site attempt.";
        }
        else if (latestTableStates.Any(t =>
                     !t.CapturedAtUtc.HasValue))
        {
            blockingReason =
                "A table upload is missing its capture timestamp.";
        }
        else if (siteState.CapturedAtUtc.HasValue &&
                 latestTableStates.Any(t =>
                     t.CapturedAtUtc != siteState.CapturedAtUtc))
        {
            blockingReason =
                "Site and table capture timestamps do not match.";
        }

        if (blockingReason != null)
        {
            return CreateSitePlan(
                migrationState.RunId,
                siteId,
                siteState,
                tableStates,
                BigQuerySiteRecoveryDisposition.Blocked,
                blockingReason,
                nextAttempt: 0,
                completedTables: completedTableCount,
                expectedTables: expectedTableCount);
        }


        // =====================================================
        // CLASSIFY COMPLETED SITES
        // =====================================================

        if (siteState.IsCompleted)
        {
            bool allTablesCompleted =
                completedTableCount == expectedTableCount;

            bool hasUnresolvedUploads =
                tableStates.Any(t => t.RequiresReconciliation);

            long recordedTableRecords = latestTableStates
                .Sum(t => t.UploadedRecordCount ?? 0);

            if (!allTablesCompleted ||
                hasUnresolvedUploads ||
                siteState.RecoveryRequired == true ||
                siteState.TablesCompleted != expectedTableCount ||
                siteState.RecordsUploaded != recordedTableRecords)
            {
                return CreateSitePlan(
                    migrationState.RunId,
                    siteId,
                    siteState,
                    tableStates,
                    BigQuerySiteRecoveryDisposition.Blocked,
                    "Completed site contains inconsistent " +
                    "or unresolved table tracking records.",
                    nextAttempt: 0,
                    completedTables: completedTableCount,
                    expectedTables: expectedTableCount);
            }

            return CreateSitePlan(
                migrationState.RunId,
                siteId,
                siteState,
                tableStates,
                BigQuerySiteRecoveryDisposition.Completed,
                "Site and table completion records reconcile.",
                nextAttempt: 0,
                completedTables: completedTableCount,
                expectedTables: expectedTableCount);
        }


        // =====================================================
        // CLASSIFY INTERRUPTED OR FAILED SITES
        // =====================================================

        if (siteState.RequiresRecovery)
        {
            return CreateSitePlan(
                migrationState.RunId,
                siteId,
                siteState,
                tableStates,
                BigQuerySiteRecoveryDisposition.RequiresRecovery,
                "Previous site attempt did not complete. " +
                "Job reconciliation and scoped cleanup required.",
                nextAttempt: checked(
                    siteState.SiteAttemptNumber + 1),
                completedTables: completedTableCount,
                expectedTables: expectedTableCount);
        }


        // =====================================================
        // BLOCK UNRECOGNIZED SITE STATES
        // =====================================================

        return CreateSitePlan(
            migrationState.RunId,
            siteId,
            siteState,
            tableStates,
            BigQuerySiteRecoveryDisposition.Blocked,
            $"Unsupported site status: {siteState.Status}.",
            nextAttempt: 0,
            completedTables: completedTableCount,
            expectedTables: expectedTableCount);
    }


    // =========================================================
    // CREATE INDIVIDUAL SITE RECOVERY PLAN
    // =========================================================

    private static BigQuerySiteRecoveryPlan CreateSitePlan(
        Guid runId,
        string siteId,
        BigQuerySiteMigrationState? siteState,
        IReadOnlyList<BigQueryTableMigrationState> tableStates,
        BigQuerySiteRecoveryDisposition disposition,
        string reason,
        int nextAttempt,
        int completedTables,
        int expectedTables)
    {
        return new BigQuerySiteRecoveryPlan
        {
            RunId = runId,

            SiteId = siteId,

            SiteState = siteState,

            TableStates = tableStates,

            Disposition = disposition,

            Reason = reason,

            NextSiteAttemptNumber = nextAttempt,

            CompletedTableCount = completedTables,

            ExpectedTableCount = expectedTables
        };
    }


    // =========================================================
    // DISPLAY MIGRATION RECOVERY SUMMARY
    // =========================================================

    private static void DisplaySummary(
        IReadOnlyList<BigQuerySiteRecoveryPlan> plans)
    {
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("MIGRATION RECOVERY PLAN");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Total sites: {plans.Count:N0}");

        foreach (var disposition in
                 Enum.GetValues<BigQuerySiteRecoveryDisposition>())
        {
            int count = plans.Count(p => p.Disposition == disposition);

            Console.WriteLine(
                $"{disposition}: {count:N0}");
        }

        Console.WriteLine(
            $"Unresolved uploads: " +
            $"{plans.Sum(p => p.UnresolvedUploadCount):N0}");

        Console.WriteLine(
            $"Sites requiring cleanup: " +
            $"{plans.Count(p => p.RequiresDataCleanup):N0}");

        Console.WriteLine(
            $"Sites requiring job reconciliation: " +
            $"{plans.Count(p => p.RequiresJobReconciliation):N0}");

        Console.WriteLine("========================================");
    }
}