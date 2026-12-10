using Google.Apis.Bigquery.v2.Data;
using Google.Cloud.BigQuery.V2;

public static class BigQueryIngestionSchemas
{
    // =========================================================
    // OVERALL MIGRATION RUN TRACKING
    // =========================================================

    public static TableSchema MigrationRuns()
    {
        var schema = new TableSchemaBuilder
        {
            {
                "RunId", BigQueryDbType.String,
                BigQueryFieldMode.Required
            },

            {
                "SnapshotAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },

            {
                "StartedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },

            { "CompletedAtUtc", BigQueryDbType.Timestamp },

            {
                "UpdatedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },

            {
                "Status", BigQueryDbType.String,
                BigQueryFieldMode.Required
            },

            {
                "TestMode", BigQueryDbType.Bool,
                BigQueryFieldMode.Required
            },

            { "TestSiteId", BigQueryDbType.String },

            { "TotalSites", BigQueryDbType.Int64 },
            { "CompletedSites", BigQueryDbType.Int64 },
            { "FailedSites", BigQueryDbType.Int64 },
            { "RemainingSites", BigQueryDbType.Int64 },

            { "TotalRecordsUploaded", BigQueryDbType.Int64 },
            { "DurationSeconds", BigQueryDbType.Float64 },

            { "ResumeCount", BigQueryDbType.Int64 },

            {
                "SelectedSiteIds", BigQueryDbType.String,
                BigQueryFieldMode.Repeated
            },

            { "Configuration", BigQueryDbType.Json },
            { "ErrorMessage", BigQueryDbType.String }
        };

        return schema.Build();
    }


    // =========================================================
    // INDIVIDUAL TABLE UPLOAD TRACKING
    // =========================================================

    public static TableSchema IngestionTableRuns()
    {
        var schema = new TableSchemaBuilder
        {
            {
                "RunId", BigQueryDbType.String,
                BigQueryFieldMode.Required
            },

            {
                "SiteId", BigQueryDbType.String,
                BigQueryFieldMode.Required
            },

            {
                "SnapshotAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },

            { "CapturedAtUtc", BigQueryDbType.Timestamp },

            {
                "TableId", BigQueryDbType.String,
                BigQueryFieldMode.Required
            },

            {
                "SiteAttemptNumber", BigQueryDbType.Int64,
                BigQueryFieldMode.Required
            },

            {
                "UploadAttemptNumber", BigQueryDbType.Int64,
                BigQueryFieldMode.Required
            },

            {
                "Status", BigQueryDbType.String,
                BigQueryFieldMode.Required
            },

            {
                "StartedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },

            { "CompletedAtUtc", BigQueryDbType.Timestamp },

            {
                "UpdatedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },

            { "BigQueryJobId", BigQueryDbType.String },
            { "BigQueryJobProjectId", BigQueryDbType.String },
            { "BigQueryJobLocation", BigQueryDbType.String },

            { "ExpectedRecordCount", BigQueryDbType.Int64 },
            { "UploadedRecordCount", BigQueryDbType.Int64 },

            { "DurationSeconds", BigQueryDbType.Float64 },

            { "ErrorMessage", BigQueryDbType.String }
        };

        return schema.Build();
    }


    public static TableSchema MigrationCleanupRuns()
    {
        return new TableSchemaBuilder
        {
            // Migration and recovery identifiers
            { "RunId", BigQueryDbType.String, BigQueryFieldMode.Required },
            { "SiteId", BigQueryDbType.String, BigQueryFieldMode.Required },
            { "PreviousSiteAttemptNumber", BigQueryDbType.Int64, BigQueryFieldMode.Required },
            { "NextSiteAttemptNumber", BigQueryDbType.Int64, BigQueryFieldMode.Required },
            { "CleanupAttemptNumber", BigQueryDbType.Int64, BigQueryFieldMode.Required },

            // Cleanup status
            { "Status", BigQueryDbType.String, BigQueryFieldMode.Required },

            // Execution timestamps
            { "StartedAtUtc", BigQueryDbType.Timestamp, BigQueryFieldMode.Required },
            { "UpdatedAtUtc", BigQueryDbType.Timestamp, BigQueryFieldMode.Required },
            { "CompletedAtUtc", BigQueryDbType.Timestamp },

            // Authorization timestamps
            { "AuthorizedAtUtc", BigQueryDbType.Timestamp },
            { "AuthorizationExpiresAtUtc", BigQueryDbType.Timestamp },

            // Record counts
            { "ExpectedRecordCount", BigQueryDbType.Int64, BigQueryFieldMode.Required },
            { "DeletedRecordCount", BigQueryDbType.Int64 },
            { "RemainingRecordCount", BigQueryDbType.Int64 },

            // Deterministic BigQuery job reference
            { "BigQueryJobId", BigQueryDbType.String },
            { "BigQueryJobProjectId", BigQueryDbType.String },
            { "BigQueryJobLocation", BigQueryDbType.String },

            // Individual table record counts
            { "ExpectedTableRecordCountsJson", BigQueryDbType.Json },
            { "DeletedTableRecordCountsJson", BigQueryDbType.Json },
            { "RemainingTableRecordCountsJson", BigQueryDbType.Json },

            // Error information
            { "ErrorMessage", BigQueryDbType.String }
        }.Build();
    }
}