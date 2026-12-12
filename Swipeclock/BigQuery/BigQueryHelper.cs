using Google.Apis.Auth.OAuth2;
using Google.Cloud.BigQuery.V2;
using Google.Apis.Bigquery.v2.Data;
using System.Text.Json;
using Google.Api.Gax;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Collections.Generic;

public static class BigQueryHelper
{
    public const string ProjectId = "team-swipeclock-data";
    public const string DatasetId = "swipeclock";


    // =========================================================
    // JOB POLLING CONFIGURATION
    // =========================================================

    public static TimeSpan JobPollingInterval { get; set; } =
        TimeSpan.FromMilliseconds(500);

    public static TimeSpan JobPollingTimeout { get; set; } =
        TimeSpan.FromMinutes(10);


    // =========================================================
    // DESTINATION TABLE CACHE
    // =========================================================

    private static readonly ConditionalWeakTable<
            BigQueryClient,
            ConcurrentDictionary<string, BigQueryTable>>
        TableCache = new();

    private static async Task<BigQueryTable> GetCachedTableAsync(
        BigQueryClient client,
        string tableId)
    {
        var cache = TableCache.GetValue(
            client,
            _ => new ConcurrentDictionary<string, BigQueryTable>(
                StringComparer.Ordinal));

        if (cache.TryGetValue(tableId, out var cachedTable))
        {
            return cachedTable;
        }

        var table = await client.GetTableAsync(
            DatasetId,
            tableId);

        return cache.GetOrAdd(tableId, table);
    }


    // =========================================================
    // CREATE AUTHENTICATED BIGQUERY CLIENT
    // =========================================================

    public static async Task<BigQueryClient> CreateClientAsync()
    {
        GoogleCredential credential =
            await GoogleCloudCredentialHelper.GetCredentialAsync();

        return await BigQueryClient.CreateAsync(
            ProjectId,
            credential);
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

        // Cache the table after all schema updates are complete.
        var cache = TableCache.GetValue(
            client,
            _ => new ConcurrentDictionary<string, BigQueryTable>(
                StringComparer.Ordinal));

        cache[tableId] = table;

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
    // RETRIEVE EXISTING BIGQUERY JOB
    // =========================================================

    public static async Task<BigQueryJob?> GetExistingJobAsync(
        BigQueryClient client,
        string jobId,
        string jobLocation,
        string? jobProjectId = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        ArgumentException.ThrowIfNullOrWhiteSpace(jobLocation);

        string projectId = jobProjectId ?? ProjectId;

        ArgumentException.ThrowIfNullOrWhiteSpace(projectId);

        var jobReference = new JobReference
        {
            ProjectId = projectId,
            JobId = jobId,
            Location = jobLocation
        };

        try
        {
            var job = await client.GetJobAsync(jobReference);

            Console.WriteLine(
                $"Existing BigQuery job found: {jobId}");

            Console.WriteLine(
                $"  Project: {projectId}");

            Console.WriteLine(
                $"  Location: {jobLocation}");

            Console.WriteLine(
                $"  State: {job.Resource.Status?.State}");

            return job;
        }
        catch (Google.GoogleApiException ex)
            when (ex.HttpStatusCode ==
                  System.Net.HttpStatusCode.NotFound)
        {
            Console.WriteLine(
                $"BigQuery job not found: {jobId}");

            return null;
        }
    }


    // =========================================================
    // SUBMIT OR RETRIEVE A DETERMINISTIC LOAD JOB
    // =========================================================

    private static async Task<BigQueryJob> SubmitOrRetrieveUploadJobAsync(
        BigQueryClient client,
        BigQueryTable table,
        string tableId,
        List<string> jsonRows,
        UploadJsonOptions options,
        string? jobId,
        string? jobLocation)
    {
        // Tracking writes and other legacy callers retain their behavior.
        if (jobId == null)
        {
            return await table.UploadJsonAsync(jsonRows, options);
        }

        string location = jobLocation
                          ?? throw new ArgumentNullException(nameof(jobLocation));

        var existingJob = await GetExistingJobAsync(
            client, jobId, location, ProjectId);

        if (existingJob != null)
        {
            ValidateExistingUploadJob(existingJob, tableId, jobId, location);
            Console.WriteLine($"Reusing existing load job: {jobId}");
            return existingJob;
        }

        try
        {
            var submittedJob = await table.UploadJsonAsync(jsonRows, options);
            ValidateExistingUploadJob(submittedJob, tableId, jobId, location);
            return submittedJob;
        }
        catch (Google.GoogleApiException ex)
            when (ex.HttpStatusCode == System.Net.HttpStatusCode.Conflict)
        {
            // Another submission may have won the race after our lookup.
            // Never generate a replacement job ID here.
            var recoveredJob = await GetExistingJobAsync(
                client, jobId, location, ProjectId);

            if (recoveredJob == null)
            {
                // Outcome remains uncertain. Preserve the original error.
                throw;
            }

            ValidateExistingUploadJob(recoveredJob, tableId, jobId, location);
            Console.WriteLine($"Recovered conflicting load job: {jobId}");
            return recoveredJob;
        }
    }


    // =========================================================
    // VALIDATE THE IDENTITY AND DESTINATION OF A LOAD JOB
    // =========================================================

    private static void ValidateExistingUploadJob(
        BigQueryJob job,
        string tableId,
        string jobId,
        string jobLocation)
    {
        var reference = job.Resource.JobReference;
        var load = job.Resource.Configuration?.Load;
        var destination = load?.DestinationTable;

        if (reference == null ||
            !string.Equals(reference.ProjectId, ProjectId, StringComparison.Ordinal) ||
            !string.Equals(reference.JobId, jobId, StringComparison.Ordinal) ||
            !string.Equals(reference.Location, jobLocation, StringComparison.OrdinalIgnoreCase) ||
            destination == null ||
            !string.Equals(destination.ProjectId, ProjectId, StringComparison.Ordinal) ||
            !string.Equals(destination.DatasetId, DatasetId, StringComparison.Ordinal) ||
            !string.Equals(destination.TableId, tableId, StringComparison.Ordinal) ||
            !string.Equals(load?.WriteDisposition, "WRITE_APPEND", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"BigQuery job {jobId} does not match the expected " +
                $"append load into {ProjectId}.{DatasetId}.{tableId} " +
                $"in location {jobLocation}.");
        }
    }


// =========================================================
// PREPARE SITE RECORDS FOR CROSS-SITE BATCHING
// =========================================================

    public static IEnumerable<System.Text.Json.Nodes.JsonObject>
        PrepareMigrationRecords<T>(
            string tableId,
            string siteId,
            IEnumerable<T> records,
            Guid runId,
            DateTimeOffset capturedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentNullException.ThrowIfNull(records);

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be an empty GUID.",
                nameof(runId));
        }

        foreach (T record in records)
        {
            var row = JsonSerializer.SerializeToNode(record)
                          as System.Text.Json.Nodes.JsonObject
                      ?? throw new InvalidOperationException(
                          $"Expected a JSON object for table {tableId}.");

            // Ensure that records cannot accidentally be
            // assigned to the wrong site.
            if (row["SiteId"] is not
                    System.Text.Json.Nodes.JsonValue siteValue ||
                !siteValue.TryGetValue<string>(
                    out string? recordSiteId) ||
                !string.Equals(
                    recordSiteId,
                    siteId,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"SiteId mismatch while preparing records " +
                    $"for table {tableId}, site {siteId}.");
            }

            // Do not silently overwrite migration identifiers.
            if (row.ContainsKey("RunId") ||
                row.ContainsKey("CapturedAtUtc"))
            {
                throw new InvalidOperationException(
                    $"Migration identifiers already exist " +
                    $"on a record for table {tableId}.");
            }

            row.Add(
                "RunId",
                runId.ToString("D"));

            row.Add(
                "CapturedAtUtc",
                BigQueryDataConverter.ToTimestamp(
                    capturedAtUtc));

            yield return row;
        }
    }


    // =========================================================
    // UPLOAD BATCH OF RECORDS
    // =========================================================

    public static async Task<BigQueryUploadResult> UploadBatchAsync<T>(
        BigQueryClient client,
        string tableId,
        IEnumerable<T> records,
        Guid? runId = null,
        DateTimeOffset? capturedAtUtc = null,
        string? jobId = null,
        string? jobLocation = null)
    {
        DateTimeOffset startedAt = DateTimeOffset.UtcNow;


        // =====================================================
        // VALIDATE MIGRATION IDENTIFIERS
        // =====================================================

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


        // =====================================================
        // VALIDATE CUSTOM BIGQUERY JOB IDENTIFIERS
        // =====================================================

        if (jobId != null && string.IsNullOrWhiteSpace(jobId))
        {
            throw new ArgumentException(
                "JobId cannot be empty.", nameof(jobId));
        }

        if (jobLocation != null &&
            string.IsNullOrWhiteSpace(jobLocation))
        {
            throw new ArgumentException(
                "JobLocation cannot be empty.", nameof(jobLocation));
        }

        if (jobId != null && jobLocation == null)
        {
            throw new ArgumentException(
                "JobLocation must be supplied when using a custom JobId.");
        }


        // =====================================================
        // SERIALIZE RECORDS
        // =====================================================

        var jsonRows = new List<string>();

        foreach (T record in records)
        {
            // =====================================================
            // OPTIMIZED SERIALIZATION FOR PREPARED BATCH RECORDS
            // =====================================================

            if (!runId.HasValue)
            {
                // Shared migration batches already contain
                // RunId, SiteId, CapturedAtUtc, and BatchId.
                //
                // Serialize JsonObject directly without creating
                // another intermediate JSON representation.

                if (record is System.Text.Json.Nodes.JsonObject jsonObject)
                {
                    jsonRows.Add(jsonObject.ToJsonString());
                }
                else
                {
                    // Preserve existing behavior for legacy callers
                    // and ingestion tracking records.

                    jsonRows.Add(JsonSerializer.Serialize(record));
                }

                continue;
            }


            // Enrich a new JSON object without modifying mapper output.
            var row = JsonSerializer.SerializeToNode(record)
                          as System.Text.Json.Nodes.JsonObject
                      ?? throw new InvalidOperationException(
                          $"Expected a JSON object for table {tableId}.");

            row.Add(
                "RunId",
                runId.Value.ToString("D"));

            row.Add(
                "CapturedAtUtc",
                BigQueryDataConverter.ToTimestamp(capturedAtUtc));

            jsonRows.Add(row.ToJsonString());
        }


        // =====================================================
        // HANDLE EMPTY TABLES
        // =====================================================

        // Avoid submitting an empty BigQuery load job.
        if (jsonRows.Count == 0)
        {
            // A formerly nonempty upload cannot be retried as an empty one.
            if (jobId != null &&
                await GetExistingJobAsync(client, jobId, jobLocation!, ProjectId) != null)
            {
                throw new InvalidOperationException(
                    $"Job {jobId} already exists for an empty upload. " +
                    "Reconcile the original payload before continuing.");
            }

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


        // =====================================================
        // RETRIEVE DESTINATION TABLE
        // =====================================================

        var table = await GetCachedTableAsync(
            client,
            tableId);


        // =====================================================
        // CONFIGURE BIGQUERY LOAD JOB
        // =====================================================

        var options = new UploadJsonOptions
        {
            WriteDisposition = WriteDisposition.WriteAppend,

            MaxBadRecords = 0,

            AllowUnknownFields = false
        };

        // Assign a deterministic job ID when supplied.
        if (jobId != null)
        {
            options.JobId = jobId;

            Console.WriteLine(
                $"Submitting custom BigQuery Job ID: {jobId}");
        }

        // Explicitly assign the BigQuery job location.
        if (jobLocation != null)
        {
            options.JobLocation = jobLocation;
        }


        // =====================================================
        // SUBMIT BIGQUERY LOAD JOB
        // =====================================================

        var job = await SubmitOrRetrieveUploadJobAsync(
            client,
            table,
            tableId,
            jsonRows,
            options,
            jobId,
            jobLocation);


        // =====================================================
        // WAIT FOR JOB COMPLETION
        // =====================================================

        var pollSettings = new PollSettings(
            Expiration.FromTimeout(JobPollingTimeout),
            JobPollingInterval);

        job = await job.PollUntilCompletedAsync(
            pollSettings: pollSettings);


        if (jobId != null)
        {
            ValidateExistingUploadJob(job, tableId, jobId, jobLocation!);
        }

        // Throw an exception if the load job failed.
        job.ThrowOnAnyError();


        // =====================================================
        // RETRIEVE ACTUAL UPLOAD STATISTICS
        // =====================================================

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


        // =====================================================
        // LOG UPLOAD RESULTS
        // =====================================================

        Console.WriteLine(
            $"Successfully uploaded " +
            $"{uploadedRecordCount?.ToString("N0") ?? "unconfirmed"} " +
            $"records to {tableId}.");

        Console.WriteLine(
            $"  Expected records: {result.ExpectedRecordCount:N0}");

        Console.WriteLine(
            $"  BigQuery Job ID: {result.JobId}");

        Console.WriteLine(
            $"  BigQuery Job Project: {result.JobProjectId}");

        Console.WriteLine(
            $"  BigQuery Job Location: {result.JobLocation}");

        Console.WriteLine(
            $"  Upload duration: {result.DurationSeconds:N2} seconds");


        // =====================================================
        // VALIDATE UPLOAD RECORD COUNTS
        // =====================================================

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