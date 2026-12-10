
using Google.Cloud.BigQuery.V2;

public static class BigQueryTableMigrationStateReader
{
    // =========================================================
    // RETRIEVE TABLE MIGRATION STATES
    // =========================================================

    public static async Task<IReadOnlyList<BigQueryTableMigrationState>>
        GetAsync(
            BigQueryClient client,
            Guid runId,
            string? siteId = null)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        if (siteId != null &&
            string.IsNullOrWhiteSpace(siteId))
        {
            throw new ArgumentException(
                "SiteId cannot be empty.",
                nameof(siteId));
        }

        string sql = $"""
            SELECT
                RunId,
                SiteId,
                TableId,
                SnapshotAtUtc,
                CapturedAtUtc,
                StartedAtUtc,
                UpdatedAtUtc,
                CompletedAtUtc,
                Status,
                SiteAttemptNumber,
                UploadAttemptNumber,
                ExpectedRecordCount,
                UploadedRecordCount,
                BigQueryJobId,
                BigQueryJobProjectId,
                BigQueryJobLocation,
                DurationSeconds,
                ErrorMessage
            FROM
                `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.ingestion_table_runs`
            WHERE
                RunId = @runId
                AND (@siteId IS NULL OR SiteId = @siteId)
            QUALIFY
                ROW_NUMBER() OVER (
                    PARTITION BY
                        SiteId,
                        TableId,
                        SiteAttemptNumber,
                        UploadAttemptNumber
                    ORDER BY
                        UpdatedAtUtc DESC
                ) = 1
            ORDER BY
                SiteId,
                SiteAttemptNumber,
                StartedAtUtc,
                TableId,
                UploadAttemptNumber
            """;

        var parameters = new[]
        {
            new BigQueryParameter(
                "runId",
                BigQueryDbType.String,
                runId.ToString("D")),

            new BigQueryParameter(
                "siteId",
                BigQueryDbType.String,
                siteId)
        };

        Console.WriteLine(
            $"Retrieving table migration states for {runId}");

        if (siteId != null)
        {
            Console.WriteLine($"  Site ID: {siteId}");
        }

        var results = await client.ExecuteQueryAsync(
            sql,
            parameters);

        var states = new List<BigQueryTableMigrationState>();


        // =====================================================
        // RECONSTRUCT TABLE MIGRATION STATES
        // =====================================================

        foreach (BigQueryRow row in results)
        {
            var state = new BigQueryTableMigrationState
            {
                RunId = Guid.Parse((string)row["RunId"]),

                SiteId = (string)row["SiteId"],

                TableId = (string)row["TableId"],

                SnapshotAtUtc =
                    ReadTimestamp(row, "SnapshotAtUtc"),

                CapturedAtUtc =
                    ReadNullableTimestamp(row, "CapturedAtUtc"),

                StartedAtUtc =
                    ReadTimestamp(row, "StartedAtUtc"),

                UpdatedAtUtc =
                    ReadTimestamp(row, "UpdatedAtUtc"),

                CompletedAtUtc =
                    ReadNullableTimestamp(row, "CompletedAtUtc"),

                Status = (string)row["Status"],

                SiteAttemptNumber =
                    Convert.ToInt32(row["SiteAttemptNumber"]),

                UploadAttemptNumber =
                    Convert.ToInt32(row["UploadAttemptNumber"]),

                ExpectedRecordCount =
                    ReadNullableInt64(row, "ExpectedRecordCount"),

                UploadedRecordCount =
                    ReadNullableInt64(row, "UploadedRecordCount"),

                BigQueryJobId =
                    row["BigQueryJobId"] as string,

                BigQueryJobProjectId =
                    row["BigQueryJobProjectId"] as string,

                BigQueryJobLocation =
                    row["BigQueryJobLocation"] as string,

                DurationSeconds =
                    ReadNullableDouble(row, "DurationSeconds"),

                ErrorMessage =
                    row["ErrorMessage"] as string
            };

            ValidateState(state, runId, siteId);

            states.Add(state);
        }


        // =====================================================
        // DISPLAY TABLE MIGRATION SUMMARY
        // =====================================================

        Console.WriteLine();

        Console.WriteLine(
            $"Table upload attempt states retrieved: " +
            $"{states.Count:N0}");

        Console.WriteLine(
            $"  Completed: " +
            $"{states.Count(s => s.Status == "COMPLETED"):N0}");

        Console.WriteLine(
            $"  Empty: " +
            $"{states.Count(s => s.IsEmpty):N0}");

        Console.WriteLine(
            $"  Running: " +
            $"{states.Count(s => s.Status == "RUNNING"):N0}");

        Console.WriteLine(
            $"  Submitted: " +
            $"{states.Count(s => s.Status == "SUBMITTED"):N0}");

        Console.WriteLine(
            $"  Failed: " +
            $"{states.Count(s => s.IsFailed):N0}");

        Console.WriteLine(
            $"  Unknown: " +
            $"{states.Count(s => s.Status == "UNKNOWN"):N0}");

        Console.WriteLine(
            $"  Requiring reconciliation: " +
            $"{states.Count(s => s.RequiresReconciliation):N0}");

        Console.WriteLine(
            $"  With complete job reference: " +
            $"{states.Count(s => s.HasJobReference):N0}");

        return states.AsReadOnly();
    }


    // =========================================================
    // VALIDATE TABLE MIGRATION STATE
    // =========================================================

    private static void ValidateState(
        BigQueryTableMigrationState state,
        Guid requestedRunId,
        string? requestedSiteId)
    {
        string context =
            $"site {state.SiteId}, " +
            $"table {state.TableId}, " +
            $"site attempt {state.SiteAttemptNumber}, " +
            $"upload attempt {state.UploadAttemptNumber}";

        if (state.RunId != requestedRunId)
        {
            throw new InvalidOperationException(
                $"Unexpected RunId for {context}.");
        }

        if (string.IsNullOrWhiteSpace(state.SiteId) ||
            string.IsNullOrWhiteSpace(state.TableId))
        {
            throw new InvalidOperationException(
                "Table migration state contains an empty identifier.");
        }

        if (requestedSiteId != null &&
            !string.Equals(
                state.SiteId,
                requestedSiteId,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Unexpected SiteId for {context}.");
        }

        if (state.SiteAttemptNumber < 1 ||
            state.UploadAttemptNumber < 1)
        {
            throw new InvalidOperationException(
                $"Invalid attempt number for {context}.");
        }

        if (state.Status is not
            ("RUNNING" or
             "SUBMITTED" or
             "COMPLETED" or
             "EMPTY" or
             "FAILED" or
             "UNKNOWN"))
        {
            throw new InvalidOperationException(
                $"Unexpected status '{state.Status}' for {context}.");
        }

        if (state.ExpectedRecordCount is < 0 ||
            state.UploadedRecordCount is < 0 ||
            state.DurationSeconds is < 0)
        {
            throw new InvalidOperationException(
                $"Negative upload statistics for {context}.");
        }


        // =====================================================
        // VALIDATE COMPLETED UPLOADS
        // =====================================================

        if (state.Status == "COMPLETED")
        {
            if (state.RecordCountsMatch != true)
            {
                throw new InvalidOperationException(
                    $"Completed upload record counts do not " +
                    $"reconcile for {context}.");
            }

            if (state.ExpectedRecordCount is null or <= 0)
            {
                throw new InvalidOperationException(
                    $"Completed upload contains an invalid " +
                    $"expected record count for {context}.");
            }

            if (!state.HasJobReference)
            {
                throw new InvalidOperationException(
                    $"Completed upload is missing its " +
                    $"BigQuery job reference for {context}.");
            }
        }


        // =====================================================
        // VALIDATE EMPTY UPLOADS
        // =====================================================

        if (state.IsEmpty)
        {
            if (state.ExpectedRecordCount != 0 ||
                state.UploadedRecordCount != 0)
            {
                throw new InvalidOperationException(
                    $"Empty upload contains nonzero or missing " +
                    $"record counts for {context}.");
            }

            if (!string.IsNullOrWhiteSpace(state.BigQueryJobId) ||
                !string.IsNullOrWhiteSpace(state.BigQueryJobProjectId) ||
                !string.IsNullOrWhiteSpace(state.BigQueryJobLocation))
            {
                throw new InvalidOperationException(
                    $"Empty upload unexpectedly contains " +
                    $"BigQuery job information for {context}.");
            }
        }


        // =====================================================
        // FLAG UNRESOLVED UPLOADS WITHOUT JOB REFERENCES
        // =====================================================

        if (state.RequiresReconciliation &&
            state.ExpectedRecordCount != 0 &&
            !state.HasJobReference)
        {
            Console.Error.WriteLine(
                $"WARNING: Unresolved upload is missing a " +
                $"complete BigQuery job reference for {context}. " +
                $"Automatic recovery must not proceed until " +
                $"the upload outcome has been established.");
        }
    }


    // =========================================================
    // READ REQUIRED UTC TIMESTAMP
    // =========================================================

    private static DateTimeOffset ReadTimestamp(
        BigQueryRow row,
        string fieldName)
    {
        return ReadNullableTimestamp(row, fieldName)
            ?? throw new InvalidOperationException(
                $"Required timestamp {fieldName} is missing.");
    }


    // =========================================================
    // READ OPTIONAL UTC TIMESTAMP
    // =========================================================

    private static DateTimeOffset? ReadNullableTimestamp(
        BigQueryRow row,
        string fieldName)
    {
        object? value = row[fieldName];

        return value switch
        {
            null => null,

            DateTimeOffset timestamp =>
                timestamp.ToUniversalTime(),

            DateTime timestamp =>
                new DateTimeOffset(
                    DateTime.SpecifyKind(
                        timestamp,
                        DateTimeKind.Utc)),

            _ => throw new InvalidOperationException(
                $"Unexpected timestamp type for {fieldName}: " +
                $"{value.GetType().FullName}")
        };
    }


    // =========================================================
    // READ OPTIONAL INT64
    // =========================================================

    private static long? ReadNullableInt64(
        BigQueryRow row,
        string fieldName)
    {
        object? value = row[fieldName];

        return value == null
            ? null
            : Convert.ToInt64(value);
    }


    // =========================================================
    // READ OPTIONAL DOUBLE
    // =========================================================

    private static double? ReadNullableDouble(
        BigQueryRow row,
        string fieldName)
    {
        object? value = row[fieldName];

        return value == null
            ? null
            : Convert.ToDouble(value);
    }
}
