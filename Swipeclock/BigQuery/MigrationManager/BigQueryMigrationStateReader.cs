
using Google.Cloud.BigQuery.V2;
using System.Text.Json;

public static class BigQueryMigrationStateReader
{
    // =========================================================
    // RETRIEVE LATEST MIGRATION STATE
    // =========================================================

    public static async Task<BigQueryMigrationState?> GetAsync(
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
                SnapshotAtUtc,
                StartedAtUtc,
                UpdatedAtUtc,
                CompletedAtUtc,
                Status,
                TestMode,
                TestSiteId,
                TO_JSON_STRING(SelectedSiteIds)
                    AS SelectedSiteIdsJson,
                TotalSites,
                CompletedSites,
                FailedSites,
                RemainingSites,
                TotalRecordsUploaded,
                ResumeCount,
                ErrorMessage
            FROM
                `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.migration_runs`
            WHERE
                RunId = @runId
            ORDER BY
                UpdatedAtUtc DESC
            LIMIT 1
            """;

        var parameters = new[]
        {
            new BigQueryParameter(
                "runId",
                BigQueryDbType.String,
                runId.ToString("D"))
        };

        Console.WriteLine(
            $"Retrieving migration state for {runId}");

        var results = await client.ExecuteQueryAsync(
            sql,
            parameters);

        BigQueryRow? row = results.SingleOrDefault();

        if (row == null)
        {
            Console.WriteLine(
                $"Migration run not found: {runId}");

            return null;
        }


        // =====================================================
        // RESTORE SELECTED SITE IDS
        // =====================================================

        string selectedSiteIdsJson =
            (string)row["SelectedSiteIdsJson"];

        var selectedSiteIds =
            JsonSerializer.Deserialize<List<string>>(
                selectedSiteIdsJson)
            ?? throw new InvalidOperationException(
                "Unable to restore selected site IDs.");


        // =====================================================
        // RECONSTRUCT MIGRATION STATE
        // =====================================================

        var state = new BigQueryMigrationState
        {
            RunId = Guid.Parse((string)row["RunId"]),

            SnapshotAtUtc =
                ReadTimestamp(row, "SnapshotAtUtc"),

            StartedAtUtc =
                ReadTimestamp(row, "StartedAtUtc"),

            UpdatedAtUtc =
                ReadTimestamp(row, "UpdatedAtUtc"),

            CompletedAtUtc =
                ReadNullableTimestamp(row, "CompletedAtUtc"),

            Status = (string)row["Status"],

            TestMode = (bool)row["TestMode"],

            TestSiteId = row["TestSiteId"] as string,

            SelectedSiteIds = selectedSiteIds.AsReadOnly(),

            TotalSites = Convert.ToInt32(row["TotalSites"]),

            CompletedSites =
                Convert.ToInt32(row["CompletedSites"]),

            FailedSites =
                Convert.ToInt32(row["FailedSites"]),

            RemainingSites =
                Convert.ToInt32(row["RemainingSites"]),

            TotalRecordsUploaded =
                Convert.ToInt64(row["TotalRecordsUploaded"]),

            ResumeCount =
                Convert.ToInt32(row["ResumeCount"]),

            ErrorMessage = row["ErrorMessage"] as string
        };


        // =====================================================
        // VALIDATE RESTORED STATE
        // =====================================================

        ValidateState(state, runId);


        // =====================================================
        // DISPLAY MIGRATION STATE
        // =====================================================

        Console.WriteLine();
        Console.WriteLine("Migration state retrieved:");

        Console.WriteLine($"  Run ID: {state.RunId}");
        Console.WriteLine($"  Status: {state.Status}");

        Console.WriteLine(
            $"  Snapshot: {state.SnapshotAtUtc:O}");

        Console.WriteLine(
            $"  Started: {state.StartedAtUtc:O}");

        Console.WriteLine(
            $"  Last updated: {state.UpdatedAtUtc:O}");

        Console.WriteLine(
            $"  Test mode: {state.TestMode}");

        Console.WriteLine(
            $"  Test site: {state.TestSiteId ?? "None"}");

        Console.WriteLine(
            $"  Total sites: {state.TotalSites:N0}");

        Console.WriteLine(
            $"  Completed sites: {state.CompletedSites:N0}");

        Console.WriteLine(
            $"  Failed sites: {state.FailedSites:N0}");

        Console.WriteLine(
            $"  Remaining sites: {state.RemainingSites:N0}");

        Console.WriteLine(
            $"  Recorded uploaded records: " +
            $"{state.TotalRecordsUploaded:N0}");

        Console.WriteLine(
            $"  Resume count: {state.ResumeCount:N0}");

        Console.WriteLine(
            $"  Can resume: {state.CanResume}");

        return state;
    }


    // =========================================================
    // VALIDATE MIGRATION STATE
    // =========================================================

    private static void ValidateState(
        BigQueryMigrationState state,
        Guid requestedRunId)
    {
        if (state.RunId != requestedRunId)
        {
            throw new InvalidOperationException(
                "Retrieved migration RunId does not match " +
                "the requested RunId.");
        }

        if (string.IsNullOrWhiteSpace(state.Status))
        {
            throw new InvalidOperationException(
                "Migration status is missing.");
        }

        if (state.SelectedSiteIds.Count == 0)
        {
            throw new InvalidOperationException(
                "Migration contains no selected sites.");
        }

        if (state.SelectedSiteIds.Any(
                string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException(
                "Migration contains an empty site ID.");
        }

        if (state.SelectedSiteIds.Distinct(
                StringComparer.Ordinal).Count()
            != state.SelectedSiteIds.Count)
        {
            throw new InvalidOperationException(
                "Migration contains duplicate site IDs.");
        }

        if (state.SelectedSiteIds.Count != state.TotalSites)
        {
            throw new InvalidOperationException(
                "Selected site count does not match TotalSites.");
        }

        if (state.TestMode && state.TotalSites != 1)
        {
            throw new InvalidOperationException(
                "Test-mode migration must contain exactly one site.");
        }

        if (state.TestMode &&
            !string.IsNullOrWhiteSpace(state.TestSiteId) &&
            !state.SelectedSiteIds.Contains(
                state.TestSiteId,
                StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                "Test site does not match the selected site.");
        }

        if (state.CompletedSites < 0 ||
            state.FailedSites < 0 ||
            state.RemainingSites < 0 ||
            state.TotalRecordsUploaded < 0 ||
            state.ResumeCount < 0)
        {
            throw new InvalidOperationException(
                "Migration contains invalid negative counts.");
        }

        if ((long)state.CompletedSites +
            state.FailedSites +
            state.RemainingSites != state.TotalSites)
        {
            throw new InvalidOperationException(
                "Migration site counts do not reconcile.");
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
}
