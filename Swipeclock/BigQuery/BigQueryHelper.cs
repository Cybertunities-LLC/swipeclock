using Google.Apis.Auth.OAuth2;
using Google.Cloud.BigQuery.V2;
using Google.Apis.Bigquery.v2.Data;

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
}