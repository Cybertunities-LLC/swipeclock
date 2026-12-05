using Google.Apis.Auth.OAuth2;
using Google.Cloud.BigQuery.V2;
using Google.Apis.Bigquery.v2.Data;
using System.Text.Json;
using Google.Cloud.BigQuery.V2;
using System.Linq;

public static class BigQueryHelper
{
    public const string ProjectId = "team-swipeclock-data";
    public const string DatasetId = "swipeclock";

    public static async Task<BigQueryClient> CreateClientAsync()
    {
        string credentialsJson =
            await OnePasswordHelper.GetDocumentAsync(
                "Swipeclock Migration - RMS Google API Key",
                "Private");

        GoogleCredential credential =
            CredentialFactory
                .FromJson<ServiceAccountCredential>(credentialsJson)
                .ToGoogleCredential();

        return await BigQueryClient.CreateAsync(
            ProjectId, credential);
    }

    public static async Task TestConnectionAsync()
    {
        using var client = await CreateClientAsync();

        var dataset = await client.GetDatasetAsync(DatasetId);

        Console.WriteLine("BigQuery connection successful!");
        Console.WriteLine($"Project: {ProjectId}");
        Console.WriteLine($"Dataset: {DatasetId}");
        Console.WriteLine($"Location: {dataset.Resource.Location}");
    }


    public static async Task<BigQueryTable> EnsureTableExistsAsync(
        BigQueryClient client,
        string tableId,
        TableSchema schema)
    {
        BigQueryTable table = await client.GetOrCreateTableAsync(
            DatasetId,
            tableId,
            schema);

        Console.WriteLine(
            $"Table ready: {ProjectId}.{DatasetId}.{tableId}");

        return table;
    }


    public static async Task UploadBatchAsync<T>(
        BigQueryClient client,
        string tableId,
        IEnumerable<T> records)
    {
        // Serialize each record as an individual JSON row.
        var jsonRows = records
            .Select(record => JsonSerializer.Serialize(record))
            .ToList();

        // Avoid submitting an empty BigQuery load job.
        if (jsonRows.Count == 0)
        {
            Console.WriteLine($"No records to upload to {tableId}.");
            return;
        }

        var table = await client.GetTableAsync(
            DatasetId,
            tableId);

        var options = new UploadJsonOptions
        {
            WriteDisposition = WriteDisposition.WriteAppend,
            MaxBadRecords = 0,
            AllowUnknownFields = false
        };

        // Submit the batch load job.
        var job = await table.UploadJsonAsync(
            jsonRows,
            options);

        // Wait for BigQuery to finish processing the data.
        job = await job.PollUntilCompletedAsync();

        // Throw an exception if the load job failed.
        job.ThrowOnAnyError();

        Console.WriteLine(
            $"Successfully uploaded {jsonRows.Count:N0} " +
            $"records to {tableId}.");
    }
}