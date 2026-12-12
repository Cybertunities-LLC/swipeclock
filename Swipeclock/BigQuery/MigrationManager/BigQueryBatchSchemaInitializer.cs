using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Google.Apis.Bigquery.v2.Data;
using Google.Cloud.BigQuery.V2;

public static class BigQueryBatchSchemaInitializer
{
    // =========================================================
    // ENSURE ONE MIGRATION TABLE SUPPORTS BATCH IDENTITY
    // =========================================================

    public static async Task<BigQueryTable> EnsureTableAsync(
        BigQueryClient client,
        string tableId,
        TableSchema originalSchema,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(originalSchema);

        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);

        cancellationToken.ThrowIfCancellationRequested();

        // Tracking tables must not receive BatchId
        // through this migration-data schema initializer.

        if (!BigQueryBatchSchemaHelper.IsMigrationDataTable(
                tableId))
        {
            throw new InvalidOperationException(
                $"Table '{tableId}' is not registered " +
                "as a migration data table.");
        }

        // =====================================================
        // EXTEND THE ORIGINAL SCHEMA
        // =====================================================

        TableSchema extendedSchema =
            BigQueryBatchSchemaHelper.WithBatchId(
                tableId,
                originalSchema);

        // =====================================================
        // REUSE EXISTING SCHEMA MANAGEMENT
        // =====================================================

        BigQueryTable table =
            await BigQueryHelper.EnsureTableExistsAsync(
                client,
                tableId,
                extendedSchema);

        cancellationToken.ThrowIfCancellationRequested();

        // =====================================================
        // VERIFY THE RESULTING SCHEMA
        // =====================================================

        ValidateBatchIdSchema(
            tableId,
            table.Resource.Schema);

        Console.WriteLine(
            $"Batch identity schema ready: {tableId}");

        return table;
    }

    // =========================================================
    // ENSURE ALL MIGRATION TABLES SUPPORT BATCH IDENTITY
    // =========================================================

    public static async Task EnsureAllAsync(
        BigQueryClient client,
        IReadOnlyDictionary<string, TableSchema> schemas,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(schemas);

        // =====================================================
        // VALIDATE TABLE COVERAGE
        // =====================================================

        BigQueryBatchSchemaHelper.ValidateMigrationTableCoverage(
            schemas.Keys);

        // =====================================================
        // PROCESS TABLES IN DETERMINISTIC ORDER
        // =====================================================

        foreach (string tableId in schemas.Keys.OrderBy(
                     value => value,
                     StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            TableSchema schema = schemas[tableId];

            await EnsureTableAsync(
                client,
                tableId,
                schema,
                cancellationToken);
        }

        Console.WriteLine();

        Console.WriteLine(
            "All registered migration tables support BatchId.");
    }

    // =========================================================
    // VALIDATE BATCH ID SCHEMA
    // =========================================================

    public static void ValidateBatchIdSchema(
        string tableId,
        TableSchema? schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);

        if (schema?.Fields == null)
        {
            throw new InvalidOperationException(
                $"Table '{tableId}' has no schema fields.");
        }

        List<TableFieldSchema> matchingFields =
            schema.Fields
                .Where(field =>
                    string.Equals(
                        field.Name,
                        "BatchId",
                        StringComparison.OrdinalIgnoreCase))
                .ToList();

        if (matchingFields.Count != 1)
        {
            throw new InvalidOperationException(
                $"Table '{tableId}' must contain exactly " +
                "one BatchId field.");
        }

        TableFieldSchema batchIdField =
            matchingFields[0];

        if (!string.Equals(
                batchIdField.Type,
                "STRING",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Table '{tableId}' has an incompatible " +
                "BatchId field type.");
        }

        string mode =
            string.IsNullOrWhiteSpace(batchIdField.Mode)
                ? "NULLABLE"
                : batchIdField.Mode;

        if (!string.Equals(
                mode,
                "NULLABLE",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Table '{tableId}' must have a " +
                "nullable BatchId field.");
        }
    }
}