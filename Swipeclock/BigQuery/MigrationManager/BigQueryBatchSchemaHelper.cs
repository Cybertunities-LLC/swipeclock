using System;
using System.Collections.Generic;
using System.Linq;
using Google.Apis.Bigquery.v2.Data;

public static class BigQueryBatchSchemaHelper
{
    // =========================================================
    // BATCH IDENTITY CONFIGURATION
    // =========================================================

    public const string BatchIdFieldName = "BatchId";

    private static readonly HashSet<string>
        MigrationDataTables = new(
            StringComparer.Ordinal)
        {
            "groups",
            "rules",
            "integrated_scheduling_rules",
            "optional_api_responses",
            "logins",
            "employees",
            "timecards",
            "timecard_punch_status",
            "timecard_summary",
            "timeoff_requests",
            "timeoff_request_categories",
            "api_response_metadata",
            "timecard_dates",
            "timecard_lines",
            "timecard_line_variables",
            "timecard_line_edits",
            "timecard_line_edit_variables",
            "timecard_summary_categories",
            "timecard_notifications",
            "timecard_approvals"
        };

    // =========================================================
    // IDENTIFY MIGRATION DATA TABLE
    // =========================================================

    public static bool IsMigrationDataTable(
        string tableId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            tableId);

        return MigrationDataTables.Contains(tableId);
    }

    // =========================================================
    // ADD BATCH IDENTITY TO TABLE SCHEMA
    // =========================================================

    public static TableSchema WithBatchId(
        string tableId,
        TableSchema originalSchema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            tableId);

        ArgumentNullException.ThrowIfNull(
            originalSchema);

        if (!IsMigrationDataTable(tableId))
        {
            throw new InvalidOperationException(
                $"Table '{tableId}' is not a registered " +
                "migration data table.");
        }

        if (originalSchema.Fields == null)
        {
            throw new InvalidOperationException(
                $"Table '{tableId}' has no schema fields.");
        }

        // Preserve all existing fields and their order.
        var fields = originalSchema.Fields.ToList();

        // =====================================================
        // CHECK EXISTING BATCH ID FIELD
        // =====================================================

        TableFieldSchema? existingBatchId =
            fields.FirstOrDefault(
                field => string.Equals(
                    field.Name,
                    BatchIdFieldName,
                    StringComparison.OrdinalIgnoreCase));

        if (existingBatchId != null)
        {
            ValidateExistingBatchId(
                tableId,
                existingBatchId);

            return originalSchema;
        }

        // =====================================================
        // ADD NULLABLE BATCH ID
        // =====================================================

        // Nullable is essential because existing BigQuery
        // tables may already contain historical records
        // without batch identity.

        fields.Add(
            new TableFieldSchema
            {
                Name = BatchIdFieldName,
                Type = "STRING",
                Mode = "NULLABLE",
                Description =
                    "Deterministic migration batch identity. " +
                    "Used for batch-level recovery, " +
                    "reconciliation, and verification."
            });

        // =====================================================
        // RETURN EXTENDED SCHEMA
        // =====================================================

        return new TableSchema
        {
            Fields = fields
        };
    }

    // =========================================================
    // VALIDATE EXISTING BATCH ID
    // =========================================================

    private static void ValidateExistingBatchId(
        string tableId,
        TableFieldSchema field)
    {
        if (!string.Equals(
                field.Type,
                "STRING",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Existing BatchId field in '{tableId}' " +
                "must have type STRING.");
        }

        string mode =
            string.IsNullOrWhiteSpace(field.Mode)
                ? "NULLABLE"
                : field.Mode;

        if (!string.Equals(
                mode,
                "NULLABLE",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Existing BatchId field in '{tableId}' " +
                "must be NULLABLE.");
        }
    }

    // =========================================================
    // VALIDATE ALL MIGRATION DATA TABLES
    // =========================================================

    public static void ValidateMigrationTableCoverage(
        IEnumerable<string> tableIds)
    {
        ArgumentNullException.ThrowIfNull(tableIds);

        var actualTables =
            new HashSet<string>(
                tableIds,
                StringComparer.Ordinal);

        string[] missingTables =
            MigrationDataTables
                .Except(actualTables)
                .OrderBy(
                    table => table,
                    StringComparer.Ordinal)
                .ToArray();

        string[] unexpectedTables =
            actualTables
                .Except(MigrationDataTables)
                .OrderBy(
                    table => table,
                    StringComparer.Ordinal)
                .ToArray();

        if (missingTables.Length > 0 ||
            unexpectedTables.Length > 0)
        {
            throw new InvalidOperationException(
                "Migration table registry mismatch. " +
                $"Missing: [{string.Join(", ", missingTables)}]. " +
                $"Unexpected: [{string.Join(", ", unexpectedTables)}].");
        }
    }

    // =========================================================
    // RETURN REGISTERED TABLE NAMES
    // =========================================================

    public static IReadOnlyList<string>
        GetMigrationDataTables()
    {
        return Array.AsReadOnly(
            MigrationDataTables
                .OrderBy(
                    table => table,
                    StringComparer.Ordinal)
                .ToArray());
    }
}