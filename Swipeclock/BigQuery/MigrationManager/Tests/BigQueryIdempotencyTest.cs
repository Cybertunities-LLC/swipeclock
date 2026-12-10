
using Google.Cloud.BigQuery.V2;
using Google.Apis.Bigquery.v2.Data;

public static class BigQueryIdempotencyTest
{
    public static async Task RunAsync(BigQueryClient client)
    {
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("BIGQUERY IDEMPOTENCY TEST");
        Console.WriteLine("========================================");

        Guid testRunId = Guid.NewGuid();

        // Use a unique table for every test execution.
        string tableId = $"test_idempotency_{testRunId:N}";

        var dataset = await client.GetDatasetAsync(
            BigQueryHelper.DatasetId);

        string jobLocation = dataset.Resource.Location
            ?? throw new InvalidOperationException(
                "Unable to determine dataset location.");

        // Define a simple test schema.
        var schema = new TableSchema
        {
            Fields = new List<TableFieldSchema>
            {
                new()
                {
                    Name = "RecordId",
                    Type = "INT64",
                    Mode = "REQUIRED"
                },
                new()
                {
                    Name = "Description",
                    Type = "STRING",
                    Mode = "REQUIRED"
                }
            }
        };

        await BigQueryHelper.EnsureTableExistsAsync(
            client,
            tableId,
            schema);

        // Materialize a fixed payload for both upload attempts.
        var records = new[]
        {
            new { RecordId = 1, Description = "Test record 1" },
            new { RecordId = 2, Description = "Test record 2" },
            new { RecordId = 3, Description = "Test record 3" }
        };

        string jobId = BigQueryJobIdHelper.CreateUploadJobId(
            testRunId,
            "109549",
            tableId,
            siteAttemptNumber: 1,
            uploadAttemptNumber: 1);

        Console.WriteLine($"Test table: {tableId}");
        Console.WriteLine($"Test job ID: {jobId}");

        // =====================================================
        // FIRST UPLOAD
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("FIRST UPLOAD");

        var firstResult =
            await BigQueryHelper.UploadBatchAsync(
                client,
                tableId,
                records,
                jobId: jobId,
                jobLocation: jobLocation);

        ValidateResult(firstResult, jobId, records.Length);

        long firstCount = await GetRecordCountAsync(
            client, tableId);

        Console.WriteLine(
            $"Actual records after first upload: {firstCount}");

        if (firstCount != records.Length)
        {
            throw new InvalidOperationException(
                "Unexpected record count after first upload.");
        }

        // =====================================================
        // SECOND UPLOAD — SAME PAYLOAD AND JOB ID
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("SECOND UPLOAD — SAME JOB ID");

        var secondResult =
            await BigQueryHelper.UploadBatchAsync(
                client,
                tableId,
                records,
                jobId: jobId,
                jobLocation: jobLocation);

        ValidateResult(secondResult, jobId, records.Length);

        long secondCount = await GetRecordCountAsync(
            client, tableId);

        Console.WriteLine(
            $"Actual records after second upload: {secondCount}");

        // =====================================================
        // VERIFY DUPLICATE PREVENTION
        // =====================================================

        if (secondCount != firstCount)
        {
            throw new InvalidOperationException(
                $"IDEMPOTENCY TEST FAILED. " +
                $"First count: {firstCount}. " +
                $"Second count: {secondCount}.");
        }

        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("IDEMPOTENCY TEST PASSED");
        Console.WriteLine("========================================");
        Console.WriteLine($"Records after first upload: {firstCount}");
        Console.WriteLine($"Records after second upload: {secondCount}");
        Console.WriteLine($"Duplicate records: {secondCount - firstCount}");
        Console.WriteLine($"Test table retained: {tableId}");
        Console.WriteLine("========================================");
    }

    private static void ValidateResult(
        BigQueryUploadResult result,
        string expectedJobId,
        long expectedRecordCount)
    {
        if (result.JobId != expectedJobId)
        {
            throw new InvalidOperationException(
                $"Unexpected job ID: {result.JobId}");
        }

        if (result.UploadedRecordCount != expectedRecordCount)
        {
            throw new InvalidOperationException(
                $"Unexpected uploaded record count: " +
                $"{result.UploadedRecordCount}");
        }

        if (result.RecordCountsMatch != true)
        {
            throw new InvalidOperationException(
                "Upload record count validation failed.");
        }
    }

    private static async Task<long> GetRecordCountAsync(
        BigQueryClient client,
        string tableId)
    {
        string sql =
            $"SELECT COUNT(*) AS RecordCount " +
            $"FROM `{BigQueryHelper.ProjectId}." +
            $"{BigQueryHelper.DatasetId}.{tableId}`";

        var results = await client.ExecuteQueryAsync(
            sql,
            parameters: null);

        return Convert.ToInt64(
            results.Single()["RecordCount"]);
    }
}
