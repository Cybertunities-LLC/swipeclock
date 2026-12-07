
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
            { "RunId", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "SnapshotAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

            { "StartedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

            { "CompletedAtUtc", BigQueryDbType.Timestamp },

            { "UpdatedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

            { "Status", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "TestMode", BigQueryDbType.Bool,
                BigQueryFieldMode.Required },

            { "TestSiteId", BigQueryDbType.String },

            { "TotalSites", BigQueryDbType.Int64 },
            { "CompletedSites", BigQueryDbType.Int64 },
            { "FailedSites", BigQueryDbType.Int64 },
            { "RemainingSites", BigQueryDbType.Int64 },

            { "TotalRecordsUploaded", BigQueryDbType.Int64 },
            { "DurationSeconds", BigQueryDbType.Float64 },

            { "ResumeCount", BigQueryDbType.Int64 },

            { "SelectedSiteIds", BigQueryDbType.String,
                BigQueryFieldMode.Repeated },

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
            { "RunId", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "SiteId", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "SnapshotAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

            { "CapturedAtUtc", BigQueryDbType.Timestamp },

            { "TableId", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "SiteAttemptNumber", BigQueryDbType.Int64,
                BigQueryFieldMode.Required },

            { "UploadAttemptNumber", BigQueryDbType.Int64,
                BigQueryFieldMode.Required },

            { "Status", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "StartedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

            { "CompletedAtUtc", BigQueryDbType.Timestamp },

            { "UpdatedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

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
}
