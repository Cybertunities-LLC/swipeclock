
using Google.Cloud.BigQuery.V2;

public static class BigQueryCleanupPreviewService
{
    // =========================================================
    // CREATE SITE CLEANUP PREVIEW
    // =========================================================

    public static async Task<BigQuerySiteCleanupPreview>
        CreatePreviewAsync(
            BigQueryClient client,
            BigQuerySiteRecoveryPlan plan)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(plan);


        // =====================================================
        // VALIDATE RECOVERY PLAN
        // =====================================================

        if (plan.RunId == Guid.Empty ||
            string.IsNullOrWhiteSpace(plan.SiteId))
        {
            throw new InvalidOperationException(
                "Invalid cleanup scope.");
        }

        if (plan.IsBlocked ||
            plan.ShouldSkip ||
            !plan.RequiresDataCleanup ||
            plan.Disposition !=
                BigQuerySiteRecoveryDisposition.RequiresRecovery)
        {
            throw new InvalidOperationException(
                $"Site {plan.SiteId} is not eligible " +
                "for recovery cleanup.");
        }

        if (plan.RequiresJobReconciliation ||
            plan.UnresolvedUploadCount > 0)
        {
            throw new InvalidOperationException(
                "Outstanding upload jobs must be reconciled " +
                "before creating a cleanup preview.");
        }

        var siteState = plan.SiteState
            ?? throw new InvalidOperationException(
                "Previous site migration state is missing.");

        if (siteState.SiteAttemptNumber <= 0 ||
            plan.NextSiteAttemptNumber !=
                (long)siteState.SiteAttemptNumber + 1)
        {
            throw new InvalidOperationException(
                "Invalid site recovery attempt numbers.");
        }

        if (siteState.RunId != plan.RunId ||
            siteState.SiteId != plan.SiteId)
        {
            throw new InvalidOperationException(
                "Site migration state does not match cleanup scope.");
        }

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("SITE CLEANUP PREVIEW");
        Console.WriteLine("========================================");

        Console.WriteLine($"Run ID: {plan.RunId}");
        Console.WriteLine($"Site ID: {plan.SiteId}");

        Console.WriteLine(
            $"Previous site attempt: " +
            $"{siteState.SiteAttemptNumber}");

        Console.WriteLine(
            $"Next site attempt: {plan.NextSiteAttemptNumber}");


        // =====================================================
        // VERIFY ALL KNOWN UPLOAD JOBS
        // =====================================================

        var expectedRecordCounts =
            BigQueryTableRegistry.CreateDataTableRecordCounts();

        var verifiedAttempts =
            new HashSet<(string TableId, int SiteAttempt,
                int UploadAttempt)>();

        foreach (var tableState in plan.TableStates)
        {
            if (tableState.RunId != plan.RunId ||
                tableState.SiteId != plan.SiteId ||
                !BigQueryTableRegistry.IsDataTable(
                    tableState.TableId))
            {
                throw new InvalidOperationException(
                    "Unexpected table state in cleanup scope.");
            }

            if (tableState.SiteAttemptNumber <= 0 ||
                tableState.SiteAttemptNumber >
                    siteState.SiteAttemptNumber ||
                tableState.UploadAttemptNumber <= 0)
            {
                throw new InvalidOperationException(
                    "Invalid upload attempt in cleanup scope.");
            }

            if (!verifiedAttempts.Add((
                    tableState.TableId,
                    tableState.SiteAttemptNumber,
                    tableState.UploadAttemptNumber)))
            {
                throw new InvalidOperationException(
                    "Duplicate upload attempt detected.");
            }

            var result =
                await BigQueryJobReconciliationService
                    .ReconcileAsync(client, tableState);

            if (!result.IsResolved || result.BlocksRecovery)
            {
                throw new InvalidOperationException(
                    $"Cannot verify upload for " +
                    $"{tableState.TableId}: {result.Status}");
            }


            // =================================================
            // VALIDATE TRACKING AGAINST ACTUAL JOB OUTCOME
            // =================================================

            switch (tableState.Status)
            {
                case "COMPLETED":

                    if (!result.IsSuccessful ||
                        !result.JobReferenceValidated ||
                        result.RecordCountsMatch != true ||
                        result.ActualRecordCount !=
                            tableState.UploadedRecordCount)
                    {
                        throw new InvalidOperationException(
                            $"Completed upload could not be " +
                            $"verified: {tableState.TableId}");
                    }

                    expectedRecordCounts[tableState.TableId] +=
                        result.ActualRecordCount!.Value;

                    break;

                case "EMPTY":

                    if (result.Status !=
                        BigQueryJobReconciliationStatus.NoJobRequired ||
                        result.ActualRecordCount != 0)
                    {
                        throw new InvalidOperationException(
                            $"Invalid empty upload: " +
                            $"{tableState.TableId}");
                    }

                    break;

                case "FAILED":

                    if (result.Status !=
                            BigQueryJobReconciliationStatus.Failed ||
                        !result.JobReferenceValidated ||
                        result.BigQueryJobState != "DONE")
                    {
                        throw new InvalidOperationException(
                            $"Failed upload could not be " +
                            $"verified: {tableState.TableId}");
                    }

                    break;

                default:

                    throw new InvalidOperationException(
                        $"Unexpected upload status " +
                        $"'{tableState.Status}' for " +
                        $"{tableState.TableId}.");
            }
        }

        Console.WriteLine();
        Console.WriteLine("All known upload outcomes verified.");


        // =====================================================
        // COUNT ACTUAL DESTINATION RECORDS
        // =====================================================

        var actualRecordCounts =
            await GetActualRecordCountsAsync(
                client,
                plan.RunId,
                plan.SiteId);

        var tablePreviews =
            new List<BigQueryTableCleanupPreview>();

        DateTimeOffset checkedAtUtc =
            DateTimeOffset.UtcNow;

        foreach (string tableId in
                 BigQueryTableRegistry.DataTableIds)
        {
            var tablePreview =
                new BigQueryTableCleanupPreview
                {
                    TableId = tableId,

                    RunId = plan.RunId,

                    SiteId = plan.SiteId,

                    ExpectedRecordCount =
                        expectedRecordCounts[tableId],

                    ActualRecordCount =
                        actualRecordCounts[tableId],

                    CheckedAtUtc = checkedAtUtc
                };

            tablePreviews.Add(tablePreview);
        }


        // =====================================================
        // CREATE SITE CLEANUP PREVIEW
        // =====================================================

        var preview = new BigQuerySiteCleanupPreview
        {
            RunId = plan.RunId,

            SiteId = plan.SiteId,

            PreviousSiteAttemptNumber =
                siteState.SiteAttemptNumber,

            NextSiteAttemptNumber =
                plan.NextSiteAttemptNumber,

            CheckedAtUtc = checkedAtUtc,

            TablePreviews = tablePreviews.AsReadOnly(),

            AllUploadJobsVerified = true
        };

        DisplayPreview(preview);

        return preview;
    }


    // =========================================================
    // COUNT RECORDS ACROSS ALL DATA TABLES
    // =========================================================

    public static async Task<IReadOnlyDictionary<string, long>>
        GetActualRecordCountsAsync(
            BigQueryClient client,
            Guid runId,
            string siteId)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "Run ID cannot be empty.",
                nameof(runId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);


        // =====================================================
        // BUILD SINGLE READ-ONLY QUERY
        // =====================================================

        string sql = string.Join(
            "\nUNION ALL\n",
            BigQueryTableRegistry.DataTableIds.Select(
                tableId => $"""
                    SELECT
                        '{tableId}' AS TableId,
                        COUNT(*) AS RecordCount
                    FROM
                        `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.{tableId}`
                    WHERE
                        RunId = @runId
                        AND SiteId = @siteId
                    """));

        var parameters = new[]
        {
            new BigQueryParameter(
                "runId",
                BigQueryDbType.String,
                runId.ToString("D")),

            new BigQueryParameter(
                "siteId",
                BigQueryDbType.String,
                siteId)
        };

        Console.WriteLine();
        Console.WriteLine(
            "Counting destination records across all data tables.");

        var results = await client.ExecuteQueryAsync(
            sql,
            parameters);

        var recordCounts =
            new Dictionary<string, long>(
                StringComparer.Ordinal);


        // =====================================================
        // VALIDATE QUERY RESULTS
        // =====================================================

        foreach (var row in results)
        {
            string tableId =
                Convert.ToString(row["TableId"])
                ?? throw new InvalidOperationException(
                    "Record count query returned no table ID.");

            if (!BigQueryTableRegistry.IsDataTable(tableId))
            {
                throw new InvalidOperationException(
                    $"Unexpected table in count query: {tableId}");
            }

            object? countValue = row["RecordCount"];

            if (countValue == null)
            {
                throw new InvalidOperationException(
                    $"Missing record count for {tableId}.");
            }

            long count = Convert.ToInt64(countValue);

            if (count < 0)
            {
                throw new InvalidOperationException(
                    $"Invalid record count for {tableId}.");
            }

            if (!recordCounts.TryAdd(tableId, count))
            {
                throw new InvalidOperationException(
                    $"Duplicate record count for {tableId}.");
            }
        }

        if (recordCounts.Count !=
                BigQueryTableRegistry.DataTableCount ||
            !BigQueryTableRegistry.DataTableIds.All(
                recordCounts.ContainsKey))
        {
            throw new InvalidOperationException(
                "Record count query did not return " +
                "complete data table coverage.");
        }

        return new System.Collections.ObjectModel
            .ReadOnlyDictionary<string, long>(recordCounts);
    }


    // =========================================================
    // DISPLAY CLEANUP PREVIEW
    // =========================================================

    private static void DisplayPreview(
        BigQuerySiteCleanupPreview preview)
    {
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("CLEANUP RECORD COUNTS BY TABLE");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"{"Table",-32} " +
            $"{"Expected",10} " +
            $"{"Actual",10} " +
            $"{"Match",8}");

        Console.WriteLine(new string('-', 64));

        foreach (var table in preview.TablePreviews)
        {
            Console.WriteLine(
                $"{table.TableId,-32} " +
                $"{table.ExpectedRecordCount,10:N0} " +
                $"{table.ActualRecordCount,10:N0} " +
                $"{table.RecordCountsMatch,8}");
        }

        Console.WriteLine(new string('-', 64));

        Console.WriteLine(
            $"{"TOTAL",-32} " +
            $"{preview.TotalExpectedRecordCount,10:N0} " +
            $"{preview.TotalActualRecordCount,10:N0} " +
            $"{preview.AllRecordCountsMatch,8}");

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("CLEANUP PREVIEW SUMMARY");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Expected tables: {preview.ExpectedTableCount}");

        Console.WriteLine(
            $"Examined tables: {preview.ExaminedTableCount}");

        Console.WriteLine(
            $"Tables containing data: " +
            $"{preview.TablesContainingData}");

        Console.WriteLine(
            $"Empty tables: {preview.EmptyTableCount}");

        Console.WriteLine(
            $"Mismatched tables: {preview.MismatchedTableCount}");

        Console.WriteLine(
            $"Total expected records: " +
            $"{preview.TotalExpectedRecordCount:N0}");

        Console.WriteLine(
            $"Total actual records: " +
            $"{preview.TotalActualRecordCount:N0}");

        Console.WriteLine(
            $"All upload jobs verified: " +
            $"{preview.AllUploadJobsVerified}");

        Console.WriteLine(
            $"Complete table coverage: " +
            $"{preview.HasCompleteTableCoverage}");

        Console.WriteLine(
            $"Consistent cleanup scope: " +
            $"{preview.HasConsistentCleanupScope}");

        Console.WriteLine(
            $"Preview valid: {preview.IsPreviewValid}");

        Console.WriteLine(
            $"Blocks cleanup: {preview.BlocksCleanup}");

        Console.WriteLine();
        Console.WriteLine("PREVIEW ONLY - NO DATA DELETED");
        Console.WriteLine("========================================");
    }
}
