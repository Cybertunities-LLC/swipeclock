
using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using Google.Cloud.BigQuery.V2;

public static class BigQueryTrackingWriter
{
    // Allow switching back to the original load-job mechanism
    // without modifying the individual tracking classes.
    public static bool UseStreamingInserts { get; set; } = true;


    // =========================================================
    // WRITE A TRACKING RECORD
    // =========================================================

    public static async Task WriteAsync<T>(
        BigQueryClient client,
        string tableId,
        T record,
        string? logicalRecordId = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(record);

        ValidateTrackingTable(tableId);

        var stopwatch = Stopwatch.StartNew();


        // =====================================================
        // OPTIONAL LEGACY LOAD-JOB MODE
        // =====================================================

        if (!UseStreamingInserts)
        {
            var result = await BigQueryHelper.UploadBatchAsync(
                client,
                tableId,
                new[] { record });

            if (result.RecordCountsMatch != true)
            {
                throw new InvalidOperationException(
                    $"Tracking record could not be verified " +
                    $"for {tableId}.");
            }

            return;
        }


        // =====================================================
        // SERIALIZE TRACKING RECORD
        // =====================================================

        JsonElement json =
            JsonSerializer.SerializeToElement(record);

        if (json.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(
                "Tracking record must be a JSON object.");
        }


        // =====================================================
        // GENERATE INSERT IDENTIFIER
        // =====================================================

        string insertId = CreateInsertId(
            tableId,
            logicalRecordId ?? json.GetRawText());

        var row = new BigQueryInsertRow(insertId);

        foreach (JsonProperty property in json.EnumerateObject())
        {
            row.Add(
                property.Name,
                ConvertValue(property.Value));
        }


        // =====================================================
        // CONFIGURE STRICT STREAMING INSERT
        // =====================================================

        var options = new InsertOptions
        {
            AllowUnknownFields = false,
            SkipInvalidRows = false,
            SuppressInsertErrors = false
        };


        // =====================================================
        // SUBMIT AND AWAIT ACKNOWLEDGMENT
        // =====================================================

        try
        {
            await client.InsertRowsAsync(
                BigQueryHelper.DatasetId,
                tableId,
                new[] { row },
                options);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                $"Tracking write failed for {tableId}.");

            Console.Error.WriteLine(
                $"Tracking Insert ID: {insertId}");

            Console.Error.WriteLine(
                $"Tracking write error: {ex.Message}");

            // Do not silently fall back to a load job.
            // A failed acknowledgment may represent an
            // insert that actually succeeded.
            throw;
        }

        stopwatch.Stop();

        Console.WriteLine(
            $"Tracking record inserted into {tableId} " +
            $"in {stopwatch.Elapsed.TotalSeconds:N3} seconds.");
    }


// =========================================================
// VALIDATE DESTINATION TRACKING TABLE
// =========================================================

    private static void ValidateTrackingTable(string tableId)
    {
        if (tableId != "migration_runs" &&
            tableId != "ingestion_runs" &&
            tableId != "ingestion_table_runs" &&
            tableId != "migration_batch_runs")
        {
            throw new ArgumentException(
                $"Unsupported tracking table: {tableId}",
                nameof(tableId));
        }
    }


    // =========================================================
    // CREATE STABLE INSERT IDENTIFIER
    // =========================================================

    private static string CreateInsertId(
        string tableId,
        string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(
            tableId + "|" + json);

        byte[] hash = SHA256.HashData(bytes);

        return Convert.ToHexString(hash)
            .ToLowerInvariant();
    }


    // =========================================================
    // CONVERT JSON VALUES TO BIGQUERY INSERT VALUES
    // =========================================================

    private static object? ConvertValue(JsonElement value)
    {
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,

            JsonValueKind.Undefined => null,

            JsonValueKind.String => value.GetString(),

            JsonValueKind.True => true,

            JsonValueKind.False => false,

            JsonValueKind.Number
                when value.TryGetInt64(out long integer)
                => integer,

            JsonValueKind.Number
                => value.GetDouble(),

            // BigQuery requires strongly typed arrays.
            JsonValueKind.Array
                when value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.String)
                => value.EnumerateArray()
                    .Select(item => item.GetString()!)
                    .ToArray(),

            JsonValueKind.Array
                when value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.Number &&
                                                        item.TryGetInt64(out _))
                => value.EnumerateArray()
                    .Select(item => item.GetInt64())
                    .ToArray(),

            JsonValueKind.Array
                when value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.Number)
                => value.EnumerateArray()
                    .Select(item => item.GetDouble())
                    .ToArray(),

            JsonValueKind.Array
                when value.EnumerateArray().All(item => item.ValueKind == JsonValueKind.True ||
                                                        item.ValueKind == JsonValueKind.False)
                => value.EnumerateArray()
                    .Select(item => item.GetBoolean())
                    .ToArray(),

            JsonValueKind.Array
                => throw new InvalidOperationException(
                    "Unsupported array element types for " +
                    "BigQuery streaming insert."),

            JsonValueKind.Object => value.GetRawText(),

            _ => throw new InvalidOperationException(
                $"Unsupported tracking value type: " +
                $"{value.ValueKind}.")
        };
    }
}
