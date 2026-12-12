using Google.Cloud.BigQuery.V2;

public sealed record BigQueryTestCleanupTablePreview(
    string TableId,
    long RecordCount);

public sealed record BigQueryTestCleanupPreview(
    IReadOnlyList<Guid> RunIds,
    IReadOnlyList<BigQueryTestCleanupTablePreview> Tables,
    DateTimeOffset CheckedAtUtc)
{
    public long TotalRecordCount => Tables.Sum(table => table.RecordCount);

    public string RequiredConfirmation =>
        $"DELETE {TotalRecordCount} TEST RECORDS FOR RUNS " +
        string.Join(",", RunIds.OrderBy(value => value).Select(value => value.ToString("D")));
}

public sealed record BigQueryTestCleanupAuthorization(
    string ConfirmationText,
    DateTimeOffset AuthorizedAtUtc,
    DateTimeOffset ExpiresAtUtc);

public static class BigQueryTestDataCleanupService
{
    private static readonly IReadOnlyList<string> TablesWithRunId =
        BigQueryTableRegistry.DataTableIds
            .Concat(new[]
            {
                "migration_batch_runs",
                "migration_cleanup_runs",
                "ingestion_table_runs",
                "ingestion_runs",
                "migration_runs"
            })
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    public static async Task<IReadOnlyList<Guid>>
        FindEligibleTestRunIdsAsync(
            BigQueryClient client,
            Guid? protectedRunId = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        if (protectedRunId == Guid.Empty)
            throw new ArgumentException(
                "Protected RunId cannot be empty.",
                nameof(protectedRunId));

        string protectedPredicate = protectedRunId.HasValue
            ? $"AND RunId <> '{protectedRunId.Value:D}'"
            : string.Empty;

        string sql = $"""
            SELECT RunId
            FROM (
                SELECT RunId, TestMode, Status,
                    ROW_NUMBER() OVER (
                        PARTITION BY RunId ORDER BY UpdatedAtUtc DESC) AS row_number
                FROM `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.migration_runs`
            )
            WHERE row_number = 1
                AND TestMode = TRUE
                AND Status NOT IN ('RUNNING', 'IN_PROGRESS')
                {protectedPredicate}
            ORDER BY RunId
            """;

        var results = await client.ExecuteQueryAsync(sql, parameters: null);
        var runIds = new List<Guid>();
        foreach (BigQueryRow row in results)
            runIds.Add(Guid.Parse((string)row["RunId"]));

        if (runIds.Distinct().Count() != runIds.Count)
            throw new InvalidOperationException(
                "Eligible test-run discovery returned duplicate RunIds.");

        return runIds.AsReadOnly();
    }

    public static async Task<BigQueryTestCleanupPreview> CreatePreviewAsync(
        BigQueryClient client,
        IReadOnlyCollection<Guid> runIds)
    {
        ArgumentNullException.ThrowIfNull(client);
        Guid[] ids = ValidateRunIds(runIds);
        await VerifyTestRunsAsync(client, ids);

        string predicate = CreateRunIdPredicate(ids);
        string sql = string.Join(
            "\nUNION ALL\n",
            TablesWithRunId.Select(tableId => $"""
                SELECT '{tableId}' AS TableId, COUNT(*) AS RecordCount
                FROM `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.{tableId}`
                WHERE RunId IN ({predicate})
                """));

        var results = await client.ExecuteQueryAsync(sql, parameters: null);
        var counts = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (BigQueryRow row in results)
        {
            string tableId = Convert.ToString(row["TableId"]) ??
                throw new InvalidOperationException("Cleanup preview returned no table ID.");
            long count = Convert.ToInt64(row["RecordCount"]);
            if (!TablesWithRunId.Contains(tableId, StringComparer.Ordinal) ||
                count < 0 || !counts.TryAdd(tableId, count))
                throw new InvalidOperationException("Cleanup preview returned invalid results.");
        }

        if (counts.Count != TablesWithRunId.Count)
            throw new InvalidOperationException("Cleanup preview did not cover every scoped table.");

        return new BigQueryTestCleanupPreview(
            ids,
            TablesWithRunId.Select(tableId =>
                    new BigQueryTestCleanupTablePreview(tableId, counts[tableId]))
                .ToArray(),
            DateTimeOffset.UtcNow);
    }

    public static async Task ExecuteAsync(
        BigQueryClient client,
        BigQueryTestCleanupPreview preview,
        BigQueryTestCleanupAuthorization authorization)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(preview);
        ArgumentNullException.ThrowIfNull(authorization);

        DateTimeOffset now = DateTimeOffset.UtcNow;
        if (authorization.AuthorizedAtUtc > now ||
            authorization.ExpiresAtUtc <= now ||
            authorization.ExpiresAtUtc <= authorization.AuthorizedAtUtc ||
            authorization.ExpiresAtUtc - authorization.AuthorizedAtUtc > TimeSpan.FromMinutes(15) ||
            !string.Equals(
                authorization.ConfirmationText,
                preview.RequiredConfirmation,
                StringComparison.Ordinal))
            throw new InvalidOperationException("Test-data cleanup authorization is invalid or expired.");

        Guid[] ids = ValidateRunIds(preview.RunIds);
        await VerifyTestRunsAsync(client, ids);

        BigQueryTestCleanupPreview current = await CreatePreviewAsync(client, ids);
        if (current.TotalRecordCount != preview.TotalRecordCount ||
            current.Tables.Any(table =>
                preview.Tables.Single(item => item.TableId == table.TableId).RecordCount !=
                table.RecordCount))
            throw new InvalidOperationException(
                "Cleanup scope changed after preview. Generate a new preview and authorization.");

        string predicate = CreateRunIdPredicate(ids);

        // Tracking tables are deleted last so test-mode proof remains
        // available throughout deletion of the data tables.
        foreach (string tableId in TablesWithRunId)
        {
            string sql = $"""
                DELETE FROM `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.{tableId}`
                WHERE RunId IN ({predicate})
                """;
            await client.ExecuteQueryAsync(sql, parameters: null);
        }

        BigQueryTestCleanupPreview verification = await CountWithoutRunValidationAsync(client, ids);
        if (verification.TotalRecordCount != 0)
            throw new InvalidOperationException(
                $"Cleanup verification found {verification.TotalRecordCount} remaining scoped records.");
    }

    private static async Task VerifyTestRunsAsync(
        BigQueryClient client,
        IReadOnlyCollection<Guid> runIds)
    {
        string predicate = CreateRunIdPredicate(runIds);
        string sql = $"""
            SELECT RunId, TestMode
            FROM `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.migration_runs`
            WHERE RunId IN ({predicate})
            QUALIFY ROW_NUMBER() OVER (
                PARTITION BY RunId ORDER BY UpdatedAtUtc DESC) = 1
            """;

        var results = await client.ExecuteQueryAsync(sql, parameters: null);
        var found = new Dictionary<Guid, bool>();
        foreach (BigQueryRow row in results)
            found.Add(Guid.Parse((string)row["RunId"]), (bool)row["TestMode"]);

        if (found.Count != runIds.Count ||
            runIds.Any(runId => !found.TryGetValue(runId, out bool testMode) || !testMode))
            throw new InvalidOperationException(
                "Cleanup is limited to explicitly identified runs whose latest migration record has TestMode=true.");
    }

    private static async Task<BigQueryTestCleanupPreview> CountWithoutRunValidationAsync(
        BigQueryClient client,
        IReadOnlyCollection<Guid> runIds)
    {
        string predicate = CreateRunIdPredicate(runIds);
        string sql = string.Join(
            "\nUNION ALL\n",
            TablesWithRunId.Select(tableId => $"""
                SELECT '{tableId}' AS TableId, COUNT(*) AS RecordCount
                FROM `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.{tableId}`
                WHERE RunId IN ({predicate})
                """));
        var results = await client.ExecuteQueryAsync(sql, parameters: null);
        var tables = new List<BigQueryTestCleanupTablePreview>();
        foreach (BigQueryRow row in results)
            tables.Add(new BigQueryTestCleanupTablePreview(
                (string)row["TableId"],
                Convert.ToInt64(row["RecordCount"])));
        return new BigQueryTestCleanupPreview(
            runIds.OrderBy(value => value).ToArray(),
            tables.AsReadOnly(),
            DateTimeOffset.UtcNow);
    }

    private static Guid[] ValidateRunIds(IReadOnlyCollection<Guid> runIds)
    {
        ArgumentNullException.ThrowIfNull(runIds);
        Guid[] ids = runIds.OrderBy(value => value).ToArray();
        if (ids.Length == 0 || ids.Any(value => value == Guid.Empty) ||
            ids.Distinct().Count() != ids.Length)
            throw new InvalidOperationException("Cleanup RunIds are invalid.");
        return ids;
    }

    private static string CreateRunIdPredicate(IEnumerable<Guid> runIds) =>
        string.Join(",", runIds.Select(value => $"'{value:D}'"));
}
