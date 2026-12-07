
using Google.Apis.Auth.OAuth2;
using Google.Cloud.BigQuery.V2;
using Google.Apis.Bigquery.v2.Data;
using System.Text.Json;
using System.Linq;
using System.Collections.Generic;

public static class BigQueryHelper
{
    public const string ProjectId = "team-swipeclock-data";
    public const string DatasetId = "swipeclock";

    // =========================================================
    // CREATE AUTHENTICATED BIGQUERY CLIENT
    // =========================================================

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


    // =========================================================
    // TEST BIGQUERY CONNECTION
    // =========================================================

    public static async Task TestConnectionAsync()
    {
        using var client = await CreateClientAsync();

        var dataset = await client.GetDatasetAsync(DatasetId);

        Console.WriteLine("BigQuery connection successful!");
        Console.WriteLine($"Project: {ProjectId}");
        Console.WriteLine($"Dataset: {DatasetId}");
        Console.WriteLine($"Location: {dataset.Resource.Location}");
    }


    // =========================================================
    // CREATE TABLE OR UPDATE EXISTING SCHEMA
    // =========================================================

    public static async Task<BigQueryTable> EnsureTableExistsAsync(
        BigQueryClient client,
        string tableId,
        TableSchema schema)
    {
        // Create the table if it does not already exist.
        BigQueryTable table = await client.GetOrCreateTableAsync(
            DatasetId,
            tableId,
            schema);

        // Check whether its schema requires expansion.
        table = await EnsureSchemaAsync(
            table,
            tableId,
            schema);

        Console.WriteLine(
            $"Table ready: {ProjectId}.{DatasetId}.{tableId}");

        return table;
    }


    // =========================================================
    // ENSURE EXISTING TABLE HAS ALL REQUIRED SCHEMA FIELDS
    // =========================================================

    private static async Task<BigQueryTable> EnsureSchemaAsync(
        BigQueryTable table,
        string tableId,
        TableSchema desiredSchema)
    {
        var existingFields = table.Resource.Schema?.Fields
            ?? throw new InvalidOperationException(
                $"Unable to retrieve schema for table {tableId}.");

        var desiredFields = desiredSchema.Fields
            ?? throw new InvalidOperationException(
                $"Desired schema is empty for table {tableId}.");

        // Preserve all existing columns and their ordering.
        var mergedFields =
            new List<TableFieldSchema>(existingFields);

        var existingFieldLookup = existingFields.ToDictionary(
            field => field.Name,
            StringComparer.OrdinalIgnoreCase);

        var addedFields = new List<string>();

        foreach (TableFieldSchema desiredField in desiredFields)
        {
            if (existingFieldLookup.TryGetValue(
                    desiredField.Name,
                    out TableFieldSchema? existingField))
            {
                // Existing columns must remain compatible.
                ValidateFieldCompatibility(
                    existingField,
                    desiredField,
                    $"{tableId}.{desiredField.Name}");

                continue;
            }

            // BigQuery does not permit adding a new REQUIRED
            // top-level column to an existing table.
            string mode = NormalizeFieldMode(
                desiredField.Mode);

            if (mode == "REQUIRED")
            {
                throw new InvalidOperationException(
                    $"Cannot add required column " +
                    $"{tableId}.{desiredField.Name} " +
                    $"to an existing table.");
            }

            // Append new columns without modifying old columns.
            mergedFields.Add(desiredField);

            addedFields.Add(desiredField.Name);
        }

        // No schema update is necessary.
        if (addedFields.Count == 0)
        {
            return table;
        }

        Console.WriteLine();
        Console.WriteLine(
            $"Updating schema for table {tableId}.");

        foreach (string fieldName in addedFields)
        {
            Console.WriteLine($"  Adding column: {fieldName}");
        }

        // Only patch the schema. Preserve all other table settings.
        var patch = new Table
        {
            Schema = new TableSchema
            {
                Fields = mergedFields
            }
        };

        // Use optimistic concurrency protection to avoid
        // overwriting concurrent table metadata changes.
        BigQueryTable updatedTable = await table.PatchAsync(
            patch,
            matchETag: true);

        Console.WriteLine(
            $"Schema updated successfully for {tableId}. " +
            $"{addedFields.Count:N0} columns added.");

        return updatedTable;
    }


    // =========================================================
    // VALIDATE EXISTING FIELD COMPATIBILITY
    // =========================================================

    private static void ValidateFieldCompatibility(
        TableFieldSchema existingField,
        TableFieldSchema desiredField,
        string fieldPath)
    {
        string existingType = NormalizeFieldType(
            existingField.Type);

        string desiredType = NormalizeFieldType(
            desiredField.Type);

        if (!string.Equals(
                existingType,
                desiredType,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Schema type mismatch for {fieldPath}. " +
                $"Existing type: {existingType}. " +
                $"Desired type: {desiredType}.");
        }

        string existingMode = NormalizeFieldMode(
            existingField.Mode);

        string desiredMode = NormalizeFieldMode(
            desiredField.Mode);

        if (!string.Equals(
                existingMode,
                desiredMode,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Schema mode mismatch for {fieldPath}. " +
                $"Existing mode: {existingMode}. " +
                $"Desired mode: {desiredMode}.");
        }

        // Recursively validate nested RECORD fields.
        if (existingType == "RECORD")
        {
            var existingNestedFields =
                existingField.Fields
                ?? new List<TableFieldSchema>();

            var desiredNestedFields =
                desiredField.Fields
                ?? new List<TableFieldSchema>();

            var existingNestedLookup =
                existingNestedFields.ToDictionary(
                    field => field.Name,
                    StringComparer.OrdinalIgnoreCase);

            foreach (var desiredNestedField in desiredNestedFields)
            {
                if (!existingNestedLookup.TryGetValue(
                        desiredNestedField.Name,
                        out TableFieldSchema? existingNestedField))
                {
                    throw new InvalidOperationException(
                        $"Missing nested field " +
                        $"{fieldPath}.{desiredNestedField.Name}. " +
                        $"Automatic nested schema expansion " +
                        $"is not currently supported.");
                }

                ValidateFieldCompatibility(
                    existingNestedField,
                    desiredNestedField,
                    $"{fieldPath}.{desiredNestedField.Name}");
            }
        }
    }


    // =========================================================
    // NORMALIZE BIGQUERY FIELD TYPES
    // =========================================================

    private static string NormalizeFieldType(string? type)
    {
        string normalized =
            (type ?? string.Empty)
                .Trim()
                .ToUpperInvariant();

        return normalized switch
        {
            "INTEGER" => "INT64",
            "FLOAT" => "FLOAT64",
            "BOOLEAN" => "BOOL",
            "STRUCT" => "RECORD",
            "DECIMAL" => "NUMERIC",
            "BIGDECIMAL" => "BIGNUMERIC",
            _ => normalized
        };
    }


    // =========================================================
    // NORMALIZE BIGQUERY FIELD MODES
    // =========================================================

    private static string NormalizeFieldMode(string? mode)
    {
        return string.IsNullOrWhiteSpace(mode)
            ? "NULLABLE"
            : mode.Trim().ToUpperInvariant();
    }


    // =========================================================
    // UPLOAD BATCH OF RECORDS
    // =========================================================

    public static async Task<BigQueryUploadResult> UploadBatchAsync<T>(
        BigQueryClient client,
        string tableId,
        IEnumerable<T> records,
        Guid? runId = null,
        DateTimeOffset? capturedAtUtc = null)
    {
        DateTimeOffset startedAt = DateTimeOffset.UtcNow;

        // Migration identifiers must be supplied together.
        if (runId.HasValue != capturedAtUtc.HasValue)
        {
            throw new ArgumentException(
                "RunId and CapturedAtUtc must be supplied together.");
        }

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be an empty GUID.", nameof(runId));
        }

        var jsonRows = new List<string>();

        foreach (T record in records)
        {
            // Preserve existing serialization for ingestion tracking
            // and other callers that do not supply migration identifiers.
            if (!runId.HasValue)
            {
                jsonRows.Add(JsonSerializer.Serialize(record));
                continue;
            }

            // Enrich a new JSON object without modifying the mapper output.
            var row = JsonSerializer.SerializeToNode(record)
                as System.Text.Json.Nodes.JsonObject
                ?? throw new InvalidOperationException(
                    $"Expected a JSON object for table {tableId}.");

            row.Add("RunId", runId.Value.ToString("D"));

            row.Add(
                "CapturedAtUtc",
                BigQueryDataConverter.ToTimestamp(capturedAtUtc));

            jsonRows.Add(row.ToJsonString());
        }

        // Avoid submitting an empty BigQuery load job.
        if (jsonRows.Count == 0)
        {
            Console.WriteLine(
                $"No records to upload to {tableId}.");

            return new BigQueryUploadResult
            {
                TableId = tableId,
                ExpectedRecordCount = 0,
                UploadedRecordCount = 0,
                StartedAtUtc = startedAt,
                CompletedAtUtc = DateTimeOffset.UtcNow,
                IsEmpty = true
            };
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

        long? uploadedRecordCount =
            job.Resource.Statistics?.Load?.OutputRows;

        var jobReference = job.Resource.JobReference;

        var result = new BigQueryUploadResult
        {
            TableId = tableId,
            ExpectedRecordCount = jsonRows.Count,
            UploadedRecordCount = uploadedRecordCount,
            JobId = jobReference?.JobId,
            JobProjectId = jobReference?.ProjectId,
            JobLocation = jobReference?.Location,
            StartedAtUtc = startedAt,
            CompletedAtUtc = DateTimeOffset.UtcNow,
            IsEmpty = false
        };

        Console.WriteLine(
            $"Successfully uploaded " +
            $"{uploadedRecordCount?.ToString("N0") ?? "unconfirmed"} " +
            $"records to {tableId}.");

        Console.WriteLine(
            $"  Expected records: {result.ExpectedRecordCount:N0}");

        Console.WriteLine(
            $"  BigQuery Job ID: {result.JobId}");

        Console.WriteLine(
            $"  Upload duration: {result.DurationSeconds:N2} seconds");

        if (result.RecordCountsMatch == false)
        {
            Console.Error.WriteLine(
                $"WARNING: Record count mismatch for {tableId}. " +
                $"Expected {result.ExpectedRecordCount:N0}, " +
                $"uploaded {result.UploadedRecordCount:N0}.");
        }

        if (!uploadedRecordCount.HasValue)
        {
            Console.Error.WriteLine(
                $"WARNING: BigQuery did not return an uploaded " +
                $"record count for {tableId}.");
        }

        return result;
    }
}
