
using Google.Cloud.BigQuery.V2;

public static class BigQuerySiteMigrationStateReader
{
    // =========================================================
    // RETRIEVE LATEST STATE FOR EACH SITE
    // =========================================================

    public static async Task<IReadOnlyList<BigQuerySiteMigrationState>>
        GetAsync(
            BigQueryClient client,
            Guid runId)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        string sql = $"""
            SELECT
                RunId,
                SiteId,
                SnapshotAtUtc,
                StartedAtUtc,
                UpdatedAtUtc,
                CompletedAtUtc,
                CapturedAtUtc,
                Status,
                SiteAttemptNumber,
                RecordsUploaded,
                TablesCompleted,
                TablesExpected,
                FailedEndpoint,
                ErrorMessage,
                RecoveryRequired,
                RecoveryReason
            FROM
                `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.ingestion_runs`
            WHERE
                RunId = @runId
            QUALIFY
                ROW_NUMBER() OVER (
                    PARTITION BY SiteId
                    ORDER BY
                        SiteAttemptNumber DESC,
                        COALESCE(
                            UpdatedAtUtc,
                            CompletedAtUtc,
                            StartedAtUtc
                        ) DESC
                ) = 1
            ORDER BY
                SiteId
            """;

        var parameters = new[]
        {
            new BigQueryParameter(
                "runId",
                BigQueryDbType.String,
                runId.ToString("D"))
        };

        Console.WriteLine(
            $"Retrieving site migration states for {runId}");

        var results = await client.ExecuteQueryAsync(
            sql,
            parameters);

        var states = new List<BigQuerySiteMigrationState>();


        // =====================================================
        // RECONSTRUCT INDIVIDUAL SITE STATES
        // =====================================================

        foreach (BigQueryRow row in results)
        {
            var state = new BigQuerySiteMigrationState
            {
                RunId = Guid.Parse((string)row["RunId"]),

                SiteId = (string)row["SiteId"],

                SnapshotAtUtc =
                    ReadTimestamp(row, "SnapshotAtUtc"),

                StartedAtUtc =
                    ReadTimestamp(row, "StartedAtUtc"),

                UpdatedAtUtc =
                    ReadNullableTimestamp(row, "UpdatedAtUtc"),

                CompletedAtUtc =
                    ReadNullableTimestamp(row, "CompletedAtUtc"),

                CapturedAtUtc =
                    ReadNullableTimestamp(row, "CapturedAtUtc"),

                Status = (string)row["Status"],

                SiteAttemptNumber =
                    ReadNullableInt32(
                        row, "SiteAttemptNumber") ?? 1,

                RecordsUploaded =
                    ReadNullableInt64(row, "RecordsUploaded"),

                TablesCompleted =
                    ReadNullableInt32(row, "TablesCompleted"),

                TablesExpected =
                    ReadNullableInt32(row, "TablesExpected"),

                FailedEndpoint =
                    row["FailedEndpoint"] as string,

                ErrorMessage =
                    row["ErrorMessage"] as string,

                RecoveryRequired =
                    row["RecoveryRequired"] as bool?,

                RecoveryReason =
                    row["RecoveryReason"] as string
            };

            ValidateState(state, runId);

            states.Add(state);
        }


        // =====================================================
        // DISPLAY SITE MIGRATION SUMMARY
        // =====================================================

        Console.WriteLine();

        Console.WriteLine(
            $"Site migration states retrieved: {states.Count:N0}");

        Console.WriteLine(
            $"  Completed: " +
            $"{states.Count(s => s.IsCompleted):N0}");

        Console.WriteLine(
            $"  Running: " +
            $"{states.Count(s => s.Status == "RUNNING"):N0}");

        Console.WriteLine(
            $"  Failed: " +
            $"{states.Count(s => s.Status == "FAILED"):N0}");

        Console.WriteLine(
            $"  Requiring recovery: " +
            $"{states.Count(s => s.RequiresRecovery):N0}");

        return states.AsReadOnly();
    }


    // =========================================================
    // VALIDATE SITE MIGRATION STATE
    // =========================================================

    private static void ValidateState(
        BigQuerySiteMigrationState state,
        Guid requestedRunId)
    {
        if (state.RunId != requestedRunId)
        {
            throw new InvalidOperationException(
                "Site migration RunId does not match " +
                "the requested RunId.");
        }

        if (string.IsNullOrWhiteSpace(state.SiteId))
        {
            throw new InvalidOperationException(
                "Site migration state contains an empty SiteId.");
        }

        if (state.Status is not
            ("RUNNING" or "COMPLETED" or "FAILED"))
        {
            throw new InvalidOperationException(
                $"Unexpected migration status '{state.Status}' " +
                $"for site {state.SiteId}.");
        }

        if (state.SiteAttemptNumber < 1)
        {
            throw new InvalidOperationException(
                $"Invalid site attempt number for {state.SiteId}.");
        }

        if (state.RecordsUploaded is < 0 ||
            state.TablesCompleted is < 0 ||
            state.TablesExpected is < 0)
        {
            throw new InvalidOperationException(
                $"Negative migration counts for site {state.SiteId}.");
        }

        if (state.TablesCompleted.HasValue &&
            state.TablesExpected.HasValue &&
            state.TablesCompleted.Value >
                state.TablesExpected.Value)
        {
            throw new InvalidOperationException(
                $"Completed table count exceeds expected " +
                $"table count for site {state.SiteId}.");
        }

        if (state.IsCompleted &&
            state.RecoveryRequired == true)
        {
            throw new InvalidOperationException(
                $"Site {state.SiteId} is marked completed " +
                $"but also requires recovery.");
        }

        if (state.IsCompleted &&
            state.TablesCompleted.HasValue &&
            state.TablesExpected.HasValue &&
            state.TablesCompleted.Value !=
                state.TablesExpected.Value)
        {
            throw new InvalidOperationException(
                $"Site {state.SiteId} is marked completed " +
                $"but its table counts do not reconcile.");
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
    // READ OPTIONAL INT32
    // =========================================================

    private static int? ReadNullableInt32(
        BigQueryRow row,
        string fieldName)
    {
        object? value = row[fieldName];

        return value == null
            ? null
            : Convert.ToInt32(value);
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
}
