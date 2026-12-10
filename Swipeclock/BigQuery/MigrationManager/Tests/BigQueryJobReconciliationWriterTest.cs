
using Google.Cloud.BigQuery.V2;

public static class BigQueryJobReconciliationWriterTest
{
    public static async Task RunAsync(BigQueryClient client)
    {
        ArgumentNullException.ThrowIfNull(client);

        Guid runId = Guid.Parse(
            "e533fa95-9a2b-444a-a5c8-02f53abb15b7");

        const string siteId = "109549";
        const string tableId = "timecard_line_variables";

        const long expectedRecordCount = 42;

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("JOB RECONCILIATION WRITER TEST");
        Console.WriteLine("========================================");


        // =====================================================
        // RETRIEVE ORIGINAL TABLE STATE
        // =====================================================

        var tableStates =
            await BigQueryTableMigrationStateReader.GetAsync(
                client,
                runId,
                siteId);

        var originalState = tableStates.Single(
            s => s.TableId == tableId &&
                 s.SiteAttemptNumber == 1 &&
                 s.UploadAttemptNumber == 1);

        Console.WriteLine(
            $"Original tracking status: {originalState.Status}");

        if (originalState.Status is not
            ("RUNNING" or "COMPLETED"))
        {
            throw new InvalidOperationException(
                "Unexpected original table status.");
        }


        // =====================================================
        // VERIFY EXISTING DATA BEFORE RECONCILIATION
        // =====================================================

        long initialRecordCount =
            await GetDataRecordCountAsync(
                client,
                runId,
                siteId);

        if (initialRecordCount != expectedRecordCount)
        {
            throw new InvalidOperationException(
                $"Unexpected initial data record count: " +
                $"{initialRecordCount}.");
        }

        long initialTrackingCount =
            await GetTrackingRecordCountAsync(
                client,
                runId,
                siteId);


        // =====================================================
        // INDEPENDENTLY RECONCILE BIGQUERY JOB
        // =====================================================

        var reconciliationResult =
            await BigQueryJobReconciliationService.ReconcileAsync(
                client,
                originalState);

        if (!reconciliationResult.IsSuccessful ||
            !reconciliationResult.JobReferenceValidated ||
            reconciliationResult.RecordCountsMatch != true ||
            reconciliationResult.ActualRecordCount !=
                expectedRecordCount ||
            reconciliationResult.BlocksRecovery)
        {
            throw new InvalidOperationException(
                "Job reconciliation failed validation.");
        }


        // =====================================================
        // FIRST PERSISTENCE ATTEMPT
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("FIRST PERSISTENCE ATTEMPT");

        bool firstWrite =
            await BigQueryJobReconciliationWriter.PersistAsync(
                client,
                reconciliationResult);

        Console.WriteLine(
            $"New tracking record created: {firstWrite}");

        if (originalState.Status == "RUNNING" && !firstWrite)
        {
            throw new InvalidOperationException(
                "Expected a new reconciliation tracking record.");
        }

        if (originalState.Status == "COMPLETED" && firstWrite)
        {
            throw new InvalidOperationException(
                "Completed upload unexpectedly received " +
                "another tracking record.");
        }

        long trackingCountAfterFirstWrite =
            await GetTrackingRecordCountAsync(
                client,
                runId,
                siteId);

        long expectedTrackingCount =
            initialTrackingCount + (firstWrite ? 1 : 0);

        if (trackingCountAfterFirstWrite != expectedTrackingCount)
        {
            throw new InvalidOperationException(
                "Unexpected tracking record count after persistence.");
        }


        // =====================================================
        // VERIFY UPDATED TRACKING STATE
        // =====================================================

        var updatedStates =
            await BigQueryTableMigrationStateReader.GetAsync(
                client,
                runId,
                siteId);

        var updatedState = updatedStates.Single(
            s => s.TableId == tableId &&
                 s.SiteAttemptNumber == 1 &&
                 s.UploadAttemptNumber == 1);

        if (updatedState.Status != "COMPLETED" ||
            updatedState.UploadedRecordCount !=
                expectedRecordCount ||
            updatedState.RecordCountsMatch != true ||
            updatedState.RequiresReconciliation ||
            updatedState.BigQueryJobId !=
                originalState.BigQueryJobId)
        {
            throw new InvalidOperationException(
                "Persisted reconciliation state is incorrect.");
        }


        // =====================================================
        // SECOND PERSISTENCE ATTEMPT
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("SECOND PERSISTENCE ATTEMPT");

        bool secondWrite =
            await BigQueryJobReconciliationWriter.PersistAsync(
                client,
                reconciliationResult);

        Console.WriteLine(
            $"New tracking record created: {secondWrite}");

        if (secondWrite)
        {
            throw new InvalidOperationException(
                "Duplicate reconciliation record was created.");
        }

        long finalTrackingCount =
            await GetTrackingRecordCountAsync(
                client,
                runId,
                siteId);

        if (finalTrackingCount != trackingCountAfterFirstWrite)
        {
            throw new InvalidOperationException(
                "Duplicate tracking records were detected.");
        }


        // =====================================================
        // VERIFY MIGRATION DATA REMAINS UNCHANGED
        // =====================================================

        long finalRecordCount =
            await GetDataRecordCountAsync(
                client,
                runId,
                siteId);

        if (finalRecordCount != initialRecordCount)
        {
            throw new InvalidOperationException(
                "Migration data changed during reconciliation.");
        }


        // =====================================================
        // DISPLAY TEST RESULTS
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("========================================");

        Console.WriteLine(
            "JOB RECONCILIATION WRITER TEST PASSED");

        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Original status: {originalState.Status}");

        Console.WriteLine(
            $"Final status: {updatedState.Status}");

        Console.WriteLine(
            $"Data records before: {initialRecordCount}");

        Console.WriteLine(
            $"Data records after: {finalRecordCount}");

        Console.WriteLine(
            $"Initial tracking records: {initialTrackingCount}");

        Console.WriteLine(
            $"Final tracking records: {finalTrackingCount}");

        Console.WriteLine(
            $"Duplicate tracking records: " +
            $"{finalTrackingCount - trackingCountAfterFirstWrite}");

        Console.WriteLine(
            "Existing migration data remains unchanged.");

        Console.WriteLine("========================================");
    }


    // =========================================================
    // COUNT MIGRATION DATA RECORDS
    // =========================================================

    private static async Task<long> GetDataRecordCountAsync(
        BigQueryClient client,
        Guid runId,
        string siteId)
    {
        string sql = $"""
            SELECT COUNT(*) AS RecordCount
            FROM
                `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.timecard_line_variables`
            WHERE
                RunId = @runId
                AND SiteId = @siteId
            """;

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

        var results = await client.ExecuteQueryAsync(
            sql,
            parameters);

        return Convert.ToInt64(
            results.Single()["RecordCount"]);
    }


    // =========================================================
    // COUNT TRACKING RECORDS FOR ORIGINAL UPLOAD ATTEMPT
    // =========================================================

    private static async Task<long> GetTrackingRecordCountAsync(
        BigQueryClient client,
        Guid runId,
        string siteId)
    {
        string sql = $"""
            SELECT COUNT(*) AS RecordCount
            FROM
                `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.ingestion_table_runs`
            WHERE
                RunId = @runId
                AND SiteId = @siteId
                AND TableId = 'timecard_line_variables'
                AND SiteAttemptNumber = 1
                AND UploadAttemptNumber = 1
            """;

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

        var results = await client.ExecuteQueryAsync(
            sql,
            parameters);

        return Convert.ToInt64(
            results.Single()["RecordCount"]);
    }
}
