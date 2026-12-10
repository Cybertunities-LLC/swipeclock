using Google.Apis.Bigquery.v2.Data;
using Google.Cloud.BigQuery.V2;

public static class BigQueryBatchSchemas
{
    public static TableSchema MigrationBatchRuns()
    {
        return new TableSchemaBuilder
        {
            { "RunId", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "BatchId", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "TableId", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "UploadAttemptNumber", BigQueryDbType.Int64,
                BigQueryFieldMode.Required },

            { "SiteIds", BigQueryDbType.String,
                BigQueryFieldMode.Repeated },

            { "SiteRecordCounts", BigQueryDbType.Json },

            { "ExpectedRecordCount", BigQueryDbType.Int64 },

            { "UploadedRecordCount", BigQueryDbType.Int64 },

            { "PayloadSizeBytes", BigQueryDbType.Int64 },

            { "PayloadHash", BigQueryDbType.String },

            { "PayloadLocation", BigQueryDbType.String },

            { "BigQueryJobId", BigQueryDbType.String },

            { "BigQueryJobProjectId", BigQueryDbType.String },

            { "BigQueryJobLocation", BigQueryDbType.String },

            { "Status", BigQueryDbType.String,
                BigQueryFieldMode.Required },

            { "CreatedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

            { "UpdatedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required },

            { "SubmittedAtUtc", BigQueryDbType.Timestamp },

            { "CompletedAtUtc", BigQueryDbType.Timestamp },

            { "VerifiedAtUtc", BigQueryDbType.Timestamp },

            { "ErrorMessage", BigQueryDbType.String }

        }.Build();
    }
}