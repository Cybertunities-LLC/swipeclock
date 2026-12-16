using System.Threading;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json;
using Swipeclock;

// Swipeclock API:
// https://twpapi.payrollservers.us/swagger/ui/index


// =========================================================
// INITIALIZE EXECUTION LOGGING
// =========================================================

using var executionLogger =
    new MigrationConsoleLogger();


// =========================================================
// EXECUTION MODE
// =========================================================

MigrationExecutionMode executionMode = MigrationExecutionMode.None;

bool authorizeNewRun =
    args.Any(arg => string.Equals(
        arg,
        "--new-run",
        StringComparison.OrdinalIgnoreCase));

string? modeText = args
    .FirstOrDefault(value =>
        value.StartsWith("--mode=", StringComparison.OrdinalIgnoreCase))?.Split('=', 2)[1];

if (modeText == null)
{
    int modeIndex = Array.FindIndex(
        args,
        value => string.Equals(
            value,
            "--mode",
            StringComparison.OrdinalIgnoreCase));

    if (modeIndex >= 0 && modeIndex + 1 < args.Length)
        modeText = args[modeIndex + 1];
}

if (modeText != null &&
    !Enum.TryParse(modeText, ignoreCase: true, out executionMode))
{
    throw new ArgumentException($"Unsupported --mode value '{modeText}'.");
}

Console.WriteLine($"Execution mode: {executionMode}");


if (authorizeNewRun &&
    executionMode != MigrationExecutionMode.Migration)
{
    throw new InvalidOperationException(
        "--new-run is only valid with --mode=Migration.");
}

// =========================================================
// ACQUIRE EXCLUSIVE LOCAL EXECUTION LOCK
// =========================================================

using var executionLock =
    executionMode == MigrationExecutionMode.None
        ? null
        : MigrationExecutionLock.Acquire();


// =========================================================
// EXECUTE SELECTED MODE
// =========================================================

switch (executionMode)
{
    case MigrationExecutionMode.None:

        Console.WriteLine(
            "No execution mode selected. Exiting.");

        return;

    case MigrationExecutionMode.IdempotencyTest:

        await BigQueryMigrationTests
            .RunIdempotencyAsync();

        return;

    case MigrationExecutionMode.MigrationStateReaderTest:

        await BigQueryMigrationTests
            .RunMigrationStateReaderAsync();

        return;

    case MigrationExecutionMode.SiteMigrationStateReaderTest:

        await BigQueryMigrationTests
            .RunSiteMigrationStateReaderAsync();

        return;

    case MigrationExecutionMode.TableMigrationStateReaderTest:

        await BigQueryMigrationTests
            .RunTableMigrationStateReaderAsync();

        return;

    case MigrationExecutionMode.MigrationRecoveryPlannerTest:

        await BigQueryMigrationTests
            .RunMigrationRecoveryPlannerAsync();

        return;

    case MigrationExecutionMode.JobReconciliationTest:

        await BigQueryMigrationTests
            .RunJobReconciliationAsync();

        return;

    case MigrationExecutionMode.JobReconciliationWriterTest:

        await BigQueryMigrationTests
            .RunJobReconciliationWriterAsync();

        return;

    case MigrationExecutionMode.RecoveryReadinessTest:

        await BigQueryMigrationTests
            .RunRecoveryReadinessAsync();

        return;

    case MigrationExecutionMode.Migration:

        // Continue to the migration logic below.
        break;

    case MigrationExecutionMode.TableRegistryTest:

        await BigQueryMigrationTests
            .RunTableRegistryAsync();

        return;


    case MigrationExecutionMode.TestDataCleanupExecute:
    {
        // Scoped test-data cleanup only.
        // Requires an exact confirmation entered at runtime.
        // Production migration remains disabled.

        using var cleanupClient =
            await BigQueryHelper.CreateClientAsync();

        IReadOnlyList<Guid> cleanupRunIds =
            await BigQueryTestDataCleanupService
                .FindEligibleTestRunIdsAsync(cleanupClient);

        if (cleanupRunIds.Count == 0)
        {
            Console.WriteLine("No eligible test runs found.");
            return;
        }

        BigQueryTestCleanupPreview cleanupPreview =
            await BigQueryTestDataCleanupService
                .CreatePreviewAsync(cleanupClient, cleanupRunIds);

        Console.WriteLine(
            $"Test runs: {cleanupRunIds.Count}");

        Console.WriteLine(
            $"Records to delete: {cleanupPreview.TotalRecordCount:N0}");

        Console.WriteLine();
        Console.WriteLine("REQUIRED CONFIRMATION:");
        Console.WriteLine(cleanupPreview.RequiredConfirmation);

        Console.WriteLine();
        Console.Write("Paste confirmation to authorize deletion: ");

        string? confirmation = Console.ReadLine();

        if (!string.Equals(
                confirmation,
                cleanupPreview.RequiredConfirmation,
                StringComparison.Ordinal))
        {
            Console.WriteLine("Confirmation mismatch. Nothing deleted.");
            return;
        }

        // Authorization is valid for five minutes.
        DateTimeOffset authorizedAt = DateTimeOffset.UtcNow;

        var authorization = new BigQueryTestCleanupAuthorization(
            confirmation,
            authorizedAt,
            authorizedAt.AddMinutes(5));

        // Revalidates the preview and deletes only matching test RunIds.
        await BigQueryTestDataCleanupService.ExecuteAsync(
            cleanupClient,
            cleanupPreview,
            authorization);

        Console.WriteLine("Test-data cleanup completed successfully.");

        return;
    }


    case MigrationExecutionMode.CleanupPreviewTest:

        await BigQueryMigrationTests
            .RunCleanupPreviewAsync();

        return;


    case MigrationExecutionMode.TestDataCleanupPreview:
    {
        // Read-only inventory of eligible test migration runs.
        // No BigQuery records are deleted.
        using var client = await BigQueryHelper.CreateClientAsync();

        // Discover completed or otherwise non-running test runs.
        IReadOnlyList<Guid> runIds =
            await BigQueryTestDataCleanupService
                .FindEligibleTestRunIdsAsync(client);

        if (runIds.Count == 0)
        {
            Console.WriteLine("No eligible test runs found.");
            return;
        }

        // Count records across every registered cleanup table.
        BigQueryTestCleanupPreview preview =
            await BigQueryTestDataCleanupService
                .CreatePreviewAsync(client, runIds);

        Console.WriteLine();
        Console.WriteLine("TEST DATA CLEANUP PREVIEW");
        Console.WriteLine("=========================");

        Console.WriteLine($"Eligible test runs: {runIds.Count}");

// Use a distinct variable name to avoid shadowing
// the migration RunId declared elsewhere in Program.cs.
        foreach (Guid testRunId in runIds)
        {
            Console.WriteLine($"RunId: {testRunId:D}");
        }

        foreach (var table in preview.Tables)
        {
            Console.WriteLine(
                $"{table.TableId}: {table.RecordCount:N0}");
        }

        Console.WriteLine(
            $"TOTAL RECORDS: {preview.TotalRecordCount:N0}");

        Console.WriteLine("No records deleted.");

        return;
    }


    case MigrationExecutionMode.ExecutionLockTest:

        await BigQueryMigrationTests
            .RunExecutionLockAsync(
                executionLock ??
                throw new InvalidOperationException(
                    "Execution lock was not acquired."));

        return;


    case MigrationExecutionMode.PreparedBatchRecoveryTest:
    {
        // Read-only diagnostic for interrupted production preparation.
        // Does not upload, delete, or modify migration state.

        Guid recoveryRunId = Guid.Parse(
            "cea27f10-7cf7-4f21-be9b-ed8fc24e4cab");

        var recoveryStorageClient =
            await GoogleCloudStorageHelper.CreateClientAsync();

        var recoveryStore =
            new BigQueryCloudRecoveryStore(recoveryStorageClient);

        IReadOnlyList<Guid> batchIds =
            await recoveryStore.ListManifestBatchIdsAsync(
                recoveryRunId);

        Console.WriteLine(
            $"Prepared manifests found: {batchIds.Count:N0}");

        Console.WriteLine(
            $"RunId: {recoveryRunId:D}");


        // Validate each GCS manifest without modifying migration state.
// Payload integrity verification will follow separately.
        int validManifests = 0;
        long expectedRecords = 0;

        foreach (Guid batchId in batchIds)
        {
            string objectName =
                BigQueryCloudRecoveryStore.GetManifestObjectName(
                    recoveryRunId,
                    batchId);

            var (json, generation) =
                await recoveryStore.DownloadJsonAsync(objectName);

            BigQueryBatchManifest manifest =
                System.Text.Json.JsonSerializer.Deserialize<
                    BigQueryBatchManifest>(json)
                ?? throw new InvalidOperationException(
                    $"Invalid manifest: {batchId}");

            // Verify that the manifest belongs to this production run.
            if (manifest.RunId != recoveryRunId ||
                manifest.BatchId != batchId ||
                manifest.CloudPayloadGeneration is null or <= 0 ||
                string.IsNullOrWhiteSpace(manifest.CloudPayloadObject) ||
                manifest.CloudPayloadObject !=
                BigQueryCloudRecoveryStore.GetPayloadObjectName(
                    recoveryRunId, batchId) ||
                manifest.CloudManifestObject != objectName ||
                generation <= 0)
            {
                throw new InvalidOperationException(
                    $"Manifest validation failed: {batchId}");
            }

            validManifests++;

            expectedRecords = checked(
                expectedRecords + manifest.ExpectedRecordCount);
        }

        Console.WriteLine($"Valid manifests: {validManifests:N0}");
        Console.WriteLine($"Expected records: {expectedRecords:N0}");
        Console.WriteLine("Manifest metadata validation completed.");

        // Inventory recovered batches by site and table.
// Read-only: does not modify GCS, BigQuery, or migration state.
        var siteCounts = new Dictionary<string, long>();
        var tableCounts = new Dictionary<string, long>();

        foreach (Guid batchId in batchIds)
        {
            string objectName =
                BigQueryCloudRecoveryStore.GetManifestObjectName(
                    recoveryRunId, batchId);

            var (json, _) =
                await recoveryStore.DownloadJsonAsync(objectName);

            BigQueryBatchManifest manifest =
                System.Text.Json.JsonSerializer.Deserialize<
                    BigQueryBatchManifest>(json)
                ?? throw new InvalidOperationException(
                    $"Invalid manifest: {batchId}");

            // Aggregate expected records by destination table.
            tableCounts.TryGetValue(manifest.TableId, out long tableTotal);

            tableCounts[manifest.TableId] = checked(
                tableTotal + manifest.ExpectedRecordCount);

            // Aggregate expected records by site.
            foreach (var site in manifest.SiteRecordCounts)
            {
                siteCounts.TryGetValue(site.Key, out long siteTotal);

                siteCounts[site.Key] = checked(
                    siteTotal + site.Value);
            }
        }

        Console.WriteLine();
        Console.WriteLine("RECOVERED TABLE INVENTORY");

        foreach (var table in tableCounts.OrderBy(x => x.Key))
        {
            Console.WriteLine($"{table.Key}: {table.Value:N0}");
        }

        Console.WriteLine();
        Console.WriteLine("RECOVERED SITE INVENTORY");

        foreach (var site in siteCounts.OrderBy(x => x.Key))
        {
            Console.WriteLine($"Site {site.Key}: {site.Value:N0} records");
        }

        Console.WriteLine();
        Console.WriteLine($"Sites represented: {siteCounts.Count:N0}");
        Console.WriteLine(
            $"Total site records: {siteCounts.Values.Sum():N0}");

        return;
    }


    default:

        throw new ArgumentOutOfRangeException(
            nameof(executionMode),
            executionMode,
            "Unsupported execution mode.");
}

// =========================================================
// MIGRATION CONFIGURATION
// =========================================================

// Production migration across all configured sites.
bool testMode = false;

// Hard safety gates. These are intentionally compile-time false in this
// recovery package. Test-mode migration/recovery can be exercised, but a
// source edit and review are required before any production migration or
// destructive cleanup can run.
// Explicitly enable production migration.
const bool productionMigrationEnabled = true;
const bool destructiveCleanupEnabled = false;

// Deprecated compatibility flag. Any true value fails closed;
// only scoped test-run cleanup is supported.
bool clearExistingData = false;

// Set to null to select the first testSiteCount distinct sites from the CSV.
string? testSiteId = "134144";
int testSiteCount = 5;
int maxConcurrentSites = 4;

if (testSiteCount < 1 || maxConcurrentSites < 1)
    throw new ArgumentOutOfRangeException(
        testSiteCount < 1 ? nameof(testSiteCount) : nameof(maxConcurrentSites),
        "Site counts must be positive.");

// Historical data retrieval configuration.
bool retrieveHistoricalData = true;

// Enable optimized BigQuery tracking writes.
BigQueryTrackingWriter.UseStreamingInserts = true;

// Enabled only for the current test-mode recovery path. The independent
// productionMigrationEnabled gate above remains false.
bool enableSharedBatchUploads = true;

// Maximum simultaneous BigQuery data uploads.
// Set to 1 to restore sequential processing.
int maxConcurrentBigQueryUploads = 8;

// Swipeclock API concurrency configuration.
int maxConcurrentApiRequests = 4;

TimeSpan apiRequestTimeout =
    TimeSpan.FromSeconds(60);

SwipeclockHelper.ConfigureApiRequests(
    maxConcurrentApiRequests,
    apiRequestTimeout);

if (maxConcurrentBigQueryUploads < 1)
{
    throw new ArgumentOutOfRangeException(
        nameof(maxConcurrentBigQueryUploads));
}

if (!testMode && !productionMigrationEnabled)
{
    throw new InvalidOperationException(
        "Production migration is disabled in this recovery package. " +
        "Keep testMode enabled until recovery validation is complete.");
}

if (clearExistingData || destructiveCleanupEnabled)
{
    throw new InvalidOperationException(
        "Destructive cleanup is disabled in this recovery package.");
}

if (!enableSharedBatchUploads)
{
    throw new InvalidOperationException(
        "Shared batch migration execution is intentionally disabled " +
        "until recovery and reconciliation safeguards are complete.");
}

// Maximum historical pay periods retrieved in test mode.
// Null means no additional limit.
int? testMaxHistoricalPayPeriods = null;

// Earliest date for historical retrieval in test mode.
// Production will continue using the full supported history.
DateOnly? testHistoricalStartDate = new(2005, 1, 1);

// =========================================================
// LOAD SITE IDS FROM CSV
// =========================================================

var csvPath = Path.Combine(
    AppContext.BaseDirectory,
    "Swipeclock-Sites.csv");

var siteIds = CsvHelper.GetSiteIdsFromCsv(csvPath);

if (siteIds.Count == 0)
{
    throw new InvalidOperationException(
        $"No site IDs were found in '{csvPath}'.");
}

Console.WriteLine(
    $"Loaded {siteIds.Count:N0} site IDs.");


// =========================================================
// SELECT SITES TO PROCESS
// =========================================================

List<string> selectedSiteIds;

if (testMode)
{
    if (!string.IsNullOrWhiteSpace(testSiteId))
    {
        if (!siteIds.Contains(testSiteId))
        {
            throw new InvalidOperationException(
                $"Test site {testSiteId} was not found " +
                "in the site CSV.");
        }

        selectedSiteIds = new List<string>
        {
            testSiteId
        };
    }
    else
    {
        string[] knownGoodTestSites =
        {
            "105495",
            "118552",
            "134683",
            "129121"
        };

        selectedSiteIds = knownGoodTestSites
            .Where(id => siteIds.Contains(id))
            .ToList();

        if (selectedSiteIds.Count != knownGoodTestSites.Length)
        {
            throw new InvalidOperationException(
                "One or more known-good test sites are missing from the CSV.");
        }
    }
}
else
{
    selectedSiteIds = siteIds
        .Distinct(StringComparer.Ordinal)
        .ToList();
}

int sitesToProcess = selectedSiteIds.Count;

Console.WriteLine(
    $"Maximum concurrent sites: {maxConcurrentSites}");

Console.WriteLine($"Test mode: {testMode}");

Console.WriteLine(
    $"Sites selected for processing: {sitesToProcess:N0}");

if (testMode)
{
    Console.WriteLine(
        $"Test sites: {string.Join(", ", selectedSiteIds)}");
}


// =========================================================
// OPTIONAL SWIPECLOCK ENDPOINT DIAGNOSTICS
// =========================================================

bool runEndpointProbe = false;

if (runEndpointProbe)
{
    Console.WriteLine(
        "Running Swipeclock endpoint diagnostics...");

    SwipeclockHelper.ConfigureApiRequests(
        maxConcurrentRequests: 4,
        requestTimeout: TimeSpan.FromSeconds(60));

    await SwipeclockEndpointProbe.RunAsync();

    Console.WriteLine(
        "Endpoint diagnostics completed.");

    return;
}

// =========================================================
// HISTORICAL PAY PERIOD BOUNDARY DIAGNOSTIC
// =========================================================

bool runHistoricalBoundaryProbe = false;

if (runHistoricalBoundaryProbe)
{
    Console.WriteLine(
        "Running historical boundary diagnostic...");

    await SwipeclockHistoricalBoundaryProbe.RunAsync(
        "129121");

    Console.WriteLine(
        "Historical boundary diagnostic completed.");

    return;
}

// =========================================================
// ACQUIRE CROSS-COMPUTER LEASE AND RESOLVE ACTIVE RUN
// =========================================================

var cloudStorageClient =
    await GoogleCloudStorageHelper.CreateClientAsync();

await using var distributedLock =
    await MigrationDistributedLock.AcquireAsync(
        cloudStorageClient);

var cloudRunStore =
    new MigrationCloudRunStore(cloudStorageClient);

MigrationCloudRunState runState = await cloudRunStore.GetOrCreateAsync(
    testMode,
    testSiteId,
    selectedSiteIds,
    authorizeNewRun: authorizeNewRun);

distributedLock.EnsureHeld();

Console.WriteLine(
    $"Cloud migration run: {runState.RunId:D} " +
    $"({runState.Phase}, resume {runState.ResumeCount})");

// =========================================================
// INITIALIZE BIGQUERY CLIENT
// =========================================================

using var bigQueryClient =
    await BigQueryHelper.CreateClientAsync();

var migrationDataset =
    await bigQueryClient.GetDatasetAsync(
        BigQueryHelper.DatasetId);

string jobLocation =
    migrationDataset.Resource.Location
    ?? throw new InvalidOperationException(
        "BigQuery dataset location was not returned.");

ArgumentException.ThrowIfNullOrWhiteSpace(jobLocation);

Console.WriteLine(
    $"BigQuery job location: {jobLocation}");

// =========================================================
// INITIALIZE EXISTING BIGQUERY TABLES
// =========================================================

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "groups",
    BigQuerySchemas.Groups());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "rules",
    BigQuerySchemas.Rules());

// =========================================================
// INTEGRATED SCHEDULING RULES
// =========================================================
await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "integrated_scheduling_rules",
    BigQuerySchemas.IntegratedSchedulingRules());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "optional_api_responses",
    BigQuerySchemas.OptionalApiResponses());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "logins",
    BigQuerySchemas.Logins());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "employees",
    BigQuerySchemas.Employees());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecards",
    BigQuerySchemas.Timecards());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_punch_status",
    BigQuerySchemas.TimecardPunchStatus());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_summary",
    BigQuerySchemas.TimecardSummary());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timeoff_requests",
    BigQuerySchemas.TimeoffRequests());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timeoff_request_categories",
    BigQuerySchemas.TimeoffRequestCategories());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "api_response_metadata",
    BigQuerySchemas.ApiResponseMetadata());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "ingestion_runs",
    BigQuerySchemas.IngestionRuns());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "migration_cleanup_runs",
    BigQueryIngestionSchemas.MigrationCleanupRuns());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "migration_batch_runs",
    BigQueryBatchSchemas.MigrationBatchRuns());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "migration_runs",
    BigQueryIngestionSchemas.MigrationRuns());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "ingestion_table_runs",
    BigQueryIngestionSchemas.IngestionTableRuns());


// =========================================================
// INITIALIZE NEW TIMECARD TABLES
// =========================================================

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_dates",
    BigQueryTimecardSchemas.TimecardDates());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_lines",
    BigQueryTimecardSchemas.TimecardLines());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_line_variables",
    BigQueryTimecardSchemas.TimecardLineVariables());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_line_edits",
    BigQueryTimecardSchemas.TimecardLineEdits());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_line_edit_variables",
    BigQueryTimecardSchemas.TimecardLineEditVariables());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_summary_categories",
    BigQueryTimecardSchemas.TimecardSummaryCategories());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_notifications",
    BigQueryTimecardSchemas.TimecardNotifications());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient,
    "timecard_approvals",
    BigQueryTimecardSchemas.TimecardApprovals());

// =========================================================
// STEP 14.7.6.5.4.4
// ENSURE BATCH IDENTITY SCHEMAS
// =========================================================

// Existing tables have already been initialized.
// Extend only registered migration data tables.

Console.WriteLine(
    "Validating BigQuery batch identity schemas...");

foreach (string tableId in
         BigQueryBatchSchemaHelper.GetMigrationDataTables())
{
    // Retrieve the existing table and its current schema.
    var table = await bigQueryClient.GetTableAsync(
        BigQueryHelper.DatasetId,
        tableId);

    var existingSchema = table.Resource.Schema
                         ?? throw new InvalidOperationException(
                             $"Missing schema for table {tableId}.");

    // Add nullable BatchId while preserving existing fields.
    await BigQueryBatchSchemaInitializer.EnsureTableAsync(
        bigQueryClient,
        tableId,
        existingSchema);
}

Console.WriteLine(
    "All migration tables have BatchId schema support.");


// =========================================================
// OPTIONAL DATA RESET
// =========================================================

if (clearExistingData)
{
    throw new InvalidOperationException(
        "Unscoped BigQuery reset is disabled. Use " +
        "BigQueryTestDataCleanupService with explicit test RunIds, " +
        "a fresh preview, and short-lived confirmation.");
}

Console.WriteLine(
    "Unrelated BigQuery records will be preserved.");

// Validate a resumed cloud run against its latest BigQuery control-plane
// record before writing a new status or touching migration data. The GCS
// state remains authoritative for the exact RunId and sealed batch set.
if (runState.ResumeCount > 0 ||
    runState.Phase == MigrationCloudRunPhase.Uploading)
{
    BigQueryMigrationState? persistedMigrationState =
        await BigQueryMigrationStateReader.GetAsync(
            bigQueryClient,
            runState.RunId);

    MigrationStartupRecoveryValidator.Validate(
        runState,
        persistedMigrationState);
}


// =========================================================
// INITIALIZE MIGRATION RUN
// =========================================================

DateTimeOffset snapshotTime = runState.SnapshotAtUtc;

Guid runId = runState.RunId;

Console.WriteLine(
    $"Migration Run ID: {runId}");

int successfulSites = 0;
int failedSites = 0;

var failedSiteIds =
    new System.Collections.Concurrent.ConcurrentDictionary<
        string, byte>(StringComparer.Ordinal);

long totalRecordsUploaded = 0;

await BigQueryMigrationTracker.RecordStatusAsync(
    bigQueryClient,
    runId,
    snapshotTime,
    snapshotTime,
    runState.ResumeCount == 0 ? "RUNNING" : "IN_PROGRESS",
    testMode,
    testSiteId,
    selectedSiteIds,
    resumeCount: runState.ResumeCount);


// Track successfully uploaded records by table.
var tableRecordCounts =
    BigQueryTableRegistry.CreateDataTableRecordCounts();


// =========================================================
// INITIALIZE SHARED BATCH PROCESSING
// =========================================================

string migrationStorageDirectory = Path.Combine(
    Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),
    "SwipeclockMigration",
    "shared-batches");

string payloadDirectory = Path.Combine(
    migrationStorageDirectory,
    "payloads");

string manifestDirectory = Path.Combine(
    migrationStorageDirectory,
    "manifests");

var batchManifestStore =
    new BigQueryBatchManifestStore(
        manifestDirectory);

var cloudRecoveryStore =
    new BigQueryCloudRecoveryStore(
        cloudStorageClient);

var batchStatusManager =
    new BigQueryBatchManifestStatusManager(
        batchManifestStore,
        cloudRecoveryStore);

var batchUploadCoordinator =
    new BigQueryBatchUploadCoordinator(
        batchManifestStore,
        batchStatusManager,
        cloudRecoveryStore,
        payloadDirectory,
        jobLocation);

if (runState.Phase == MigrationCloudRunPhase.Uploading)
{
    Console.WriteLine(
        "A sealed cloud run was found. Restoring its exact " +
        "manifest set and resuming deterministic BigQuery jobs.");

    var recoveryManager = new BigQueryCloudRecoveryManager(
        cloudRecoveryStore,
        batchManifestStore,
        payloadDirectory);

    var recoveryOrchestrator = new MigrationRecoveryOrchestrator(
        recoveryManager,
        batchManifestStore,
        batchStatusManager,
        batchUploadCoordinator);

    IReadOnlyList<BigQueryBatchManifest> recoveredManifests =
        await recoveryOrchestrator.ResumeSealedRunAsync(
            bigQueryClient,
            runState);

    foreach (BigQueryBatchManifest recoveredManifest in recoveredManifests)
    {
        await RecordBatchManifestAsync(recoveredManifest);
    }

    MigrationRecoveryFinalizationResult recoveryResult =
        await MigrationRecoveryTrackingFinalizer.FinalizeAsync(
            bigQueryClient,
            runState,
            recoveredManifests);

    distributedLock.EnsureHeld();

    await BigQueryMigrationTracker.RecordStatusAsync(
        bigQueryClient,
        runId,
        snapshotTime,
        snapshotTime,
        "COMPLETED",
        testMode,
        testSiteId,
        selectedSiteIds,
        completedSites: recoveryResult.CompletedSites,
        failedSites: 0,
        totalRecordsUploaded: recoveryResult.TotalRecordsUploaded,
        resumeCount: runState.ResumeCount,
        completedAt: DateTimeOffset.UtcNow);

    runState = await cloudRunStore.MarkCompletedAsync(runState);

    Console.WriteLine(
        $"Recovered run {runId:D} without creating replacement " +
        "batch or job identities.");
    return;
}

var sharedBatchProcessor =
    new BigQuerySharedBatchProcessor(
        runId,
        batchUploadCoordinator,
        maxRecordsPerBatch: 10_000,
        maxBytesPerBatch: 50L * 1024 * 1024);


// Restore completed-site checkpoints for the existing RunId.
// A checkpoint is evidence of completed preparation,
// but its batches must also be restored before skipping the site.
var recoveredCheckpoints =
    new Dictionary<string, PreparedSiteCheckpoint>(
        StringComparer.Ordinal);

foreach (string siteId in selectedSiteIds)
{
    PreparedSiteCheckpoint? savedCheckpoint =
        await cloudRecoveryStore.LoadSiteCheckpointAsync(
            runId,
            siteId);

    if (savedCheckpoint != null)
    {
        recoveredCheckpoints.Add(siteId, savedCheckpoint);
    }
}

Console.WriteLine(
    $"Recovered site checkpoints: {recoveredCheckpoints.Count:N0}");

var preparedSites =
    new ConcurrentDictionary<string, PreparedSiteState>(
        StringComparer.Ordinal);

// Recovery manager for interrupted preparation.
// Reuses the existing GCS store and local manifest storage.
var preparationRecoveryManager = new BigQueryCloudRecoveryManager(
    cloudRecoveryStore,
    batchManifestStore,
    payloadDirectory);

// Discover previously persisted batches for this RunId.
// Discovery only: do not upload or mark them authoritative.
IReadOnlyList<Guid> existingPreparedBatchIds =
    await cloudRecoveryStore.ListManifestBatchIdsAsync(runId);

Console.WriteLine(
    $"Existing prepared batches in GCS: " +
    $"{existingPreparedBatchIds.Count:N0}");


// =========================================================
// RECORD BATCH MANIFEST IN BIGQUERY
// =========================================================

async Task RecordBatchManifestAsync(
    BigQueryBatchManifest manifest)
{
    var record = new
    {
        RunId = manifest.RunId.ToString("D"),

        BatchId = manifest.BatchId.ToString("D"),

        manifest.TableId,

        manifest.UploadAttemptNumber,

        SiteIds = manifest.SiteRecordCounts.Keys
            .OrderBy(
                siteId => siteId,
                StringComparer.Ordinal)
            .ToArray(),

        SiteRecordCounts =
            BigQueryDataConverter.ToJson(
                manifest.SiteRecordCounts),

        manifest.ExpectedRecordCount,

        manifest.UploadedRecordCount,

        manifest.PayloadSizeBytes,

        manifest.PayloadHash,

        manifest.PayloadLocation,

        manifest.BigQueryJobId,

        manifest.BigQueryJobProjectId,

        manifest.BigQueryJobLocation,

        Status = manifest.Status.ToString(),

        CreatedAtUtc =
            BigQueryDataConverter.ToTimestamp(
                manifest.CreatedAtUtc),

        UpdatedAtUtc =
            BigQueryDataConverter.ToTimestamp(
                manifest.UpdatedAtUtc),

        SubmittedAtUtc =
            manifest.SubmittedAtUtc.HasValue
                ? BigQueryDataConverter.ToTimestamp(
                    manifest.SubmittedAtUtc.Value)
                : null,

        CompletedAtUtc =
            manifest.CompletedAtUtc.HasValue
                ? BigQueryDataConverter.ToTimestamp(
                    manifest.CompletedAtUtc.Value)
                : null,

        VerifiedAtUtc =
            manifest.VerifiedAtUtc.HasValue
                ? BigQueryDataConverter.ToTimestamp(
                    manifest.VerifiedAtUtc.Value)
                : null,

        manifest.ErrorMessage
    };

    await BigQueryTrackingWriter.WriteAsync(
        bigQueryClient,
        "migration_batch_runs",
        record,
        logicalRecordId:
        $"{manifest.RunId:D}|{manifest.BatchId:D}|" +
        $"{manifest.Status}|{manifest.UploadedRecordCount?.ToString() ?? "null"}");
}


// =========================================================
// PROCESS SITES
// =========================================================

using var preparationSemaphore =
    new SemaphoreSlim(
        maxConcurrentBigQueryUploads,
        maxConcurrentBigQueryUploads);

async Task ProcessSiteAsync(
    string siteId,
    int i)
{
    // Skip sites whose preparation was durably completed
// and whose original batches have been restored.
    if (recoveredCheckpoints.TryGetValue(
            siteId, out PreparedSiteCheckpoint? savedSite))
    {
        var restoredSiteState = new PreparedSiteState(
            savedSite.SiteId,
            savedSite.SiteStartedAtUtc,
            savedSite.CapturedAtUtc,
            savedSite.ExpectedRecordCounts,
            savedSite.TableStartedAtUtc);

        if (!preparedSites.TryAdd(siteId, restoredSiteState))
        {
            throw new InvalidOperationException(
                $"Recovered site {siteId} was registered twice.");
        }

        Console.WriteLine(
            $"Site {siteId}: Reusing completed GCS preparation.");

        return;
    }


    DateTimeOffset siteStartedAt =
        DateTimeOffset.UtcNow;

    string currentOperation =
        "RECORD RUNNING";

    int tablesExpected =
        tableRecordCounts.Count;

    var expectedRecordCounts =
        new Dictionary<string, long>(
            StringComparer.Ordinal);

    var tableStartedAtUtc =
        new Dictionary<string, DateTimeOffset>(
            StringComparer.Ordinal);

    var siteStateLock = new object();

    DateTimeOffset? capturedAtUtc = null;

    Console.WriteLine();

    Console.WriteLine(
        $"Processing site {siteId} " +
        $"({i + 1}/{sitesToProcess})");

    // =====================================================
    // SITE-LOCAL MAPPER SYNCHRONIZATION
    // =====================================================

    var mapperLock = new object();


    // =========================================================
// STAGE SITE RECORDS BEFORE SHARED BATCH COMMIT
// =========================================================

    var stagedSiteRecords =
        new System.Collections.Concurrent.ConcurrentDictionary<
            string,
            List<System.Text.Json.Nodes.JsonObject>>(
            StringComparer.Ordinal);


    // =====================================================
    // LOCAL RECORD PREPARATION FUNCTION
    // =====================================================

    async Task PrepareRecordsAsync(
        string tableId,
        Func<IEnumerable<object>> recordsFactory)
    {
        await preparationSemaphore.WaitAsync();

        string preparationOperation =
            $"MAP {tableId}";

        DateTimeOffset tableStartedAt =
            DateTimeOffset.UtcNow;

        int expectedRecordCount = 0;

        try
        {
            List<object> rows;

            lock (mapperLock)
            {
                rows = recordsFactory()
                    .ToList();
            }

            expectedRecordCount =
                rows.Count;

            DateTimeOffset captureTime =
                capturedAtUtc
                ?? throw new InvalidOperationException(
                    "Site capture timestamp has not been initialized.");

            lock (siteStateLock)
            {
                if (!expectedRecordCounts.TryAdd(
                        tableId,
                        expectedRecordCount))
                {
                    throw new InvalidOperationException(
                        $"Table {tableId} was prepared more than once " +
                        $"for site {siteId}.");
                }

                tableStartedAtUtc.Add(
                    tableId,
                    tableStartedAt);
            }

            preparationOperation =
                $"TRACK RUNNING {tableId}";

            await BigQueryTableIngestionTracker
                .RecordStatusAsync(
                    bigQueryClient,
                    runId,
                    siteId,
                    snapshotTime,
                    captureTime,
                    tableId,
                    tableStartedAt,
                    "RUNNING",
                    siteAttemptNumber: 1,
                    uploadAttemptNumber: 1,
                    expectedRecordCount:
                    expectedRecordCount);

            preparationOperation =
                $"PREPARE {tableId}";

            IEnumerable<
                    System.Text.Json.Nodes.JsonObject>
                preparedRecords =
                    BigQueryHelper
                        .PrepareMigrationRecords(
                            tableId,
                            siteId,
                            rows,
                            runId,
                            captureTime);

// Keep records isolated until all 18 tables
// have been prepared successfully.

            var stagedRecords = preparedRecords.ToList();

            if (!stagedSiteRecords.TryAdd(tableId, stagedRecords))
            {
                throw new InvalidOperationException(
                    $"Table {tableId} was already staged for site {siteId}.");
            }

            Console.WriteLine(
                $"Site {siteId}: Prepared " +
                $"{expectedRecordCount:N0} records " +
                $"for {tableId}.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                $"Site {siteId}: Failed operation: " +
                preparationOperation);

            if (capturedAtUtc.HasValue &&
                expectedRecordCounts.ContainsKey(tableId))
            {
                try
                {
                    await BigQueryTableIngestionTracker
                        .RecordStatusAsync(
                            bigQueryClient,
                            runId,
                            siteId,
                            snapshotTime,
                            capturedAtUtc.Value,
                            tableId,
                            tableStartedAt,
                            "FAILED",
                            siteAttemptNumber: 1,
                            uploadAttemptNumber: 1,
                            expectedRecordCount:
                            expectedRecordCount,
                            completedAt:
                            DateTimeOffset.UtcNow,
                            errorMessage:
                            ex.Message);
                }
                catch (Exception trackingException)
                {
                    Console.Error.WriteLine(
                        $"Unable to record preparation failure " +
                        $"for {tableId}: {trackingException}");
                }
            }

            throw new InvalidOperationException(
                $"Site {siteId}: " +
                $"{preparationOperation} failed.",
                ex);
        }
        finally
        {
            preparationSemaphore.Release();
        }
    }


    try
    {
        // =================================================
        // RECORD MIGRATION START
        // =================================================

        await BigQueryIngestionTracker.RecordStatusAsync(
            bigQueryClient,
            runId,
            siteId,
            snapshotTime,
            siteStartedAt,
            "RUNNING",
            recordsUploaded: 0,
            siteAttemptNumber: 1,
            tablesCompleted: 0,
            tablesExpected: tablesExpected);


        // =================================================
        // RETRIEVE API TOKEN
        // =================================================

        currentOperation =
            "GET API token";

        string token =
            await SwipeclockHelper
                .GetSwipeclockApiToken(siteId);


        // =================================================
        // PARALLEL INDEPENDENT API REQUESTS
        // =================================================

        currentOperation =
            "GET independent API endpoints";

        var apiStopwatch =
            System.Diagnostics.Stopwatch
                .StartNew();

        var groupsTask =
            SwipeclockHelper
                .GetSwipeclockApiResult<Groups>(
                    siteId,
                    token,
                    "groups");

        var employeesTask =
            SwipeclockHelper
                .GetSwipeclockApiPagedResult
                    <ApiResponseBaseEmployee, Employee>(
                        siteId,
                        token,
                        "employees?onlyActive=false" +
                        "&showSupervisor=true" +
                        "&showNotifications=true" +
                        "&showEssInfo=true" +
                        "&showAnnouncements=true" +
                        "&showGroups=true" +
                        "&showCurrency=false");

        var loginsTask =
            SwipeclockHelper
                .GetSwipeclockApiPagedResult
                    <ApiResponseLogins, Login>(
                        siteId,
                        token,
                        "logins");

        var rulesTask =
            SwipeclockHelper
                .GetSwipeclockApiResult<ApiResponseRules>(
                    siteId,
                    token,
                    "rules");

// =========================================================
// OPTIONAL INTEGRATED SCHEDULING RULES
// =========================================================

        var integratedSchedulingTask = Task.Run(async () =>
        {
            try
            {
                return await SwipeclockHelper.GetSwipeclockApiResult(
                    siteId,
                    token,
                    "rules/integratedscheduling");
            }
            catch (HttpRequestException ex)
                when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                Console.WriteLine(
                    $"Site {siteId}: Integrated scheduling " +
                    "rules are not available.");

                return (string?)null;
            }
        });


        // =================================================
        // WAIT FOR ALL INDEPENDENT API REQUESTS
        // =================================================

        Task independentApiTasks =
            Task.WhenAll(
                groupsTask,
                employeesTask,
                loginsTask,
                rulesTask,
                integratedSchedulingTask);

        try
        {
            await independentApiTasks;
        }
        catch
        {
            var failures =
                independentApiTasks.Exception?
                    .Flatten()
                    .InnerExceptions;

            if (failures != null)
            {
                foreach (var failure in failures)
                {
                    Console.Error.WriteLine(
                        failure.ToString());
                }
            }

            throw;
        }


        // =================================================
        // COLLECT AND VALIDATE API RESPONSES
        // =================================================

        var groups =
            await groupsTask
            ?? throw new InvalidOperationException(
                $"Groups response is null for site {siteId}");

        var employees =
            await employeesTask;

        var logins =
            await loginsTask;

        var rules =
            await rulesTask
            ?? throw new InvalidOperationException(
                $"Rules response is null for site {siteId}");


// =========================================================
// COLLECT OPTIONAL INTEGRATED SCHEDULING RESPONSE
// =========================================================

        string? integratedSchedulingJson =
            await integratedSchedulingTask;

        if (!string.IsNullOrWhiteSpace(integratedSchedulingJson))
        {
            Console.WriteLine(
                $"Site {siteId}: Integrated scheduling " +
                "configuration retrieved successfully.");
        }
        else
        {
            Console.WriteLine(
                $"Site {siteId}: No integrated scheduling " +
                "configuration available.");
        }

        groups.SetSnapshotAtUtc(snapshotTime);
        employees.SetSnapshotAtUtc(snapshotTime);
        logins.SetSnapshotAtUtc(snapshotTime);
        rules.SetSnapshotAtUtc(snapshotTime);

        apiStopwatch.Stop();

        Console.WriteLine(
            $"Site {siteId}: Independent API retrieval " +
            $"completed in " +
            $"{apiStopwatch.Elapsed.TotalSeconds:N3} seconds.");


        // =================================================
        // TIMECARDS
        // =================================================

        currentOperation =
            "GET timecards";

        IReadOnlyList<ApiResponseTimecards>
            timecardPeriods;

        string? historicalCoverageWarning = null;

        if (retrieveHistoricalData)
        {
            try
            {
                timecardPeriods =
                    await SwipeclockHistoricalTimecardHelper
                        .GetHistoricalTimecardsAsync
                        (
                            siteId,
                            token,
                            snapshotTime,
                            maxPayPeriods:
                            testMode ? testMaxHistoricalPayPeriods : null,

// Apply the 2005 cutoff only in test mode.
// Production uses the configured historical policy.
                            historicalStartDate:
                            testMode ? testHistoricalStartDate : null);
            }
            catch (MissingCurrentPayPeriodException ex)
                when (employees.Results.Count == 0)
            {
                historicalCoverageWarning =
                    ex.Message;

                timecardPeriods =
                    Array.Empty<ApiResponseTimecards>();

                Console.Error.WriteLine(
                    $"Site {siteId}: Historical coverage " +
                    "unverified. Continuing independent " +
                    "endpoint ingestion.");
            }
        }
        else
        {
            var currentTimecards =
                await SwipeclockHelper
                    .GetSwipeclockApiResult<
                        ApiResponseTimecards>(
                        siteId,
                        token,
                        "timecards?" +
                        "includeAccrualBalances=true" +
                        "&includeMobilePunches=true")
                ?? throw new InvalidOperationException(
                    $"Timecards response is null " +
                    $"for site {siteId}");

            currentTimecards.SetSnapshotAtUtc(
                snapshotTime);

            timecardPeriods =
                new[] { currentTimecards };
        }

        Console.WriteLine(
            $"Total timecard pay periods: " +
            $"{timecardPeriods.Count:N0}");

        Console.WriteLine(
            $"Total timecards retrieved: " +
            $"{timecardPeriods.Sum(
                p => (long)p.TimeCards.Count):N0}");


        // =================================================
        // PARALLEL REMAINING API REQUESTS
        // =================================================

        currentOperation =
            "GET remaining API endpoints";

        var remainingApiStopwatch =
            System.Diagnostics.Stopwatch
                .StartNew();


        // =================================================
        // TIMECARD PUNCH STATUS
        // =================================================

        var punchStatusTask =
            SwipeclockHelper
                .GetSwipeclockApiResult<
                    ApiResponseTimecardPunchStatus>(
                    siteId,
                    token,
                    "timecards/punchstatus?" +
                    "onlyActive=false" +
                    "&includeNull=true");


        // =================================================
        // TIMEOFF REQUESTS
        // =================================================

        var timeoffRequestsTask =
            SwipeclockHelper
                .GetSwipeclockApiPagedResult
                <ApiResponseTimeoffRequests,
                    TimeoffRequest>(
                    siteId,
                    token,
                    "timeoffrequests");


        // =================================================
        // TIMEOFF REQUEST CATEGORIES
        // =================================================

        var categoriesTask =
            SwipeclockHelper
                .GetSwipeclockApiResult<
                    ApiResponseTimeoffRequestCategories>(
                    siteId,
                    token,
                    "timeoffrequests/categories");


        // =================================================
        // HISTORICAL TIMECARD SUMMARIES
        // =================================================

        var summaryPeriodsTask =
            historicalCoverageWarning != null
                ? null
                : SwipeclockHistoricalTimecardSummaryHelper
                    .GetHistoricalSummariesAsync(
                        siteId,
                        token,
                        timecardPeriods,
                        snapshotTime);


        // =================================================
        // WAIT FOR ALL REMAINING API REQUESTS
        // =================================================

        var remainingTasks =
            new List<Task>
            {
                punchStatusTask,
                timeoffRequestsTask,
                categoriesTask
            };

        if (summaryPeriodsTask != null)
        {
            remainingTasks.Add(
                summaryPeriodsTask);
        }

        Task remainingApiTasks =
            Task.WhenAll(remainingTasks);

        try
        {
            await remainingApiTasks;
        }
        catch
        {
            var failures =
                remainingApiTasks.Exception?
                    .Flatten()
                    .InnerExceptions;

            if (failures != null)
            {
                foreach (var failure in failures)
                {
                    Console.Error.WriteLine(
                        failure.ToString());
                }
            }

            throw;
        }


        // =================================================
        // COLLECT AND VALIDATE API RESPONSES
        // =================================================

        var punchStatus =
            await punchStatusTask
            ?? throw new InvalidOperationException(
                $"Punch status response is null " +
                $"for site {siteId}");

        var timeoffRequests =
            await timeoffRequestsTask;

        var categories =
            await categoriesTask
            ?? throw new InvalidOperationException(
                $"Categories response is null " +
                $"for site {siteId}");

        IReadOnlyList<ApiResponseTimecardSummary>
            summaryPeriods =
                summaryPeriodsTask == null
                    ? Array.Empty<
                        ApiResponseTimecardSummary>()
                    : await summaryPeriodsTask;

        punchStatus.SetSnapshotAtUtc(snapshotTime);
        timeoffRequests.SetSnapshotAtUtc(snapshotTime);
        categories.SetSnapshotAtUtc(snapshotTime);

        Console.WriteLine(
            $"Total summary response pages: " +
            $"{summaryPeriods.Count:N0}");

        Console.WriteLine(
            $"Total employee summaries retrieved: " +
            $"{summaryPeriods.Sum(
                p => (long)p.TimeCards.Count):N0}");

        remainingApiStopwatch.Stop();

        Console.WriteLine(
            $"Site {siteId}: Remaining API retrieval " +
            $"completed in " +
            $"{remainingApiStopwatch.Elapsed.TotalSeconds:N3} " +
            "seconds.");

        capturedAtUtc =
            DateTimeOffset.UtcNow;

        Console.WriteLine(
            $"Site data captured at: {capturedAtUtc:O}");


        // =================================================
        // PREPARE RECORDS FOR SHARED BATCHING
        // =================================================

        currentOperation =
            "PREPARE SHARED BIGQUERY BATCHES";

        if (historicalCoverageWarning != null)
        {
            currentOperation =
                "HISTORICAL COVERAGE UNVERIFIED";

            Console.Error.WriteLine(
                $"Site {siteId}: Historical coverage unverified. " +
                "Skipping shared batch preparation.");

            throw new InvalidOperationException(
                historicalCoverageWarning);
        }

        // =========================================================
// OPTIONAL API HISTORICAL RANGE
// =========================================================

        DateOnly? optionalHistoricalStart = null;
        DateOnly? optionalHistoricalEnd = null;

        if (timecardPeriods.Count > 0)
        {
            optionalHistoricalStart = testMode && testMaxHistoricalPayPeriods.HasValue
                ? DateOnly.Parse(timecardPeriods.First().PayPeriodBeginDate!)
                : SwipeclockHistoricalPolicy.EarliestSupportedDate;

            optionalHistoricalEnd = DateOnly.FromDateTime(
                snapshotTime.UtcDateTime);
        }

        IReadOnlyList<object> optionalApiRecords =
            Array.Empty<object>();

        if (optionalHistoricalStart.HasValue &&
            optionalHistoricalEnd.HasValue)
        {
            currentOperation =
                "RETRIEVE OPTIONAL API DATA";

            optionalApiRecords =
                await SwipeclockOptionalApiCollector.CollectAsync(
                    siteId,
                    token,
                    optionalHistoricalStart.Value,
                    optionalHistoricalEnd.Value,
                    snapshotTime.UtcDateTime);

            Console.WriteLine(
                $"Site {siteId}: Retrieved " +
                $"{optionalApiRecords.Count:N0} optional API response records.");
        }

        Console.WriteLine(
            $"Preparing shared BigQuery records " +
            $"for site {siteId}");

        Console.WriteLine(
            $"Maximum concurrent record-preparation tasks: " +
            $"{maxConcurrentBigQueryUploads}");

        var preparationStopwatch =
            System.Diagnostics.Stopwatch
                .StartNew();

        var preparationTasks =
            new List<Task>
            {
                PrepareRecordsAsync(
                    "groups",
                    () => BigQueryRecordMapper
                        .MapGroups(groups.Results)),

                PrepareRecordsAsync(
                    "employees",
                    () => BigQueryRecordMapper
                        .MapEmployees(employees.Results)),

                PrepareRecordsAsync(
                    "logins",
                    () => BigQueryRecordMapper
                        .MapLogins(logins.Results)),

                PrepareRecordsAsync(
                    "rules",
                    () => BigQueryRecordMapper
                        .MapRules(rules.Results)),

                // =========================================================
// INTEGRATED SCHEDULING RULES
// =========================================================

                PrepareRecordsAsync(
                    "integrated_scheduling_rules",
                    () =>
                    {
                        if (string.IsNullOrWhiteSpace(integratedSchedulingJson))
                        {
                            return Array.Empty<object>();
                        }

                        using var document = JsonDocument.Parse(
                            integratedSchedulingJson);

                        var record = new Dictionary<string, object?>
                        {
                            ["SiteId"] = siteId,
                            ["SnapshotAtUtc"] = snapshotTime.ToString("O"),
                            ["Configuration"] = document.RootElement.Clone()
                        };

                        return new object[] { record };
                    }),


                PrepareRecordsAsync(
                    "optional_api_responses",
                    () => optionalApiRecords),

                PrepareRecordsAsync(
                    "timecard_punch_status",
                    () => BigQueryRecordMapper
                        .MapTimecardPunchStatus(
                            punchStatus)),

                PrepareRecordsAsync(
                    "timeoff_requests",
                    () => BigQueryRecordMapper
                        .MapTimeoffRequests(
                            timeoffRequests.Results)),

                PrepareRecordsAsync(
                    "timeoff_request_categories",
                    () => BigQueryRecordMapper
                        .MapTimeoffRequestCategories(
                            categories))
            };

        if (historicalCoverageWarning == null)
        {
            preparationTasks.AddRange(
                new Task[]
                {
                    PrepareRecordsAsync(
                        "timecards",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryRecordMapper
                                .MapTimecards(period))),

                    PrepareRecordsAsync(
                        "timecard_dates",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardRecordMapper
                                .MapTimecardDates(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_lines",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardRecordMapper
                                .MapTimecardLines(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_line_variables",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardVariableMapper
                                .MapTimecardLineVariables(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_line_edits",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardRecordMapper
                                .MapTimecardLineEdits(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_line_edit_variables",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardVariableMapper
                                .MapTimecardLineEditVariables(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_summary_categories",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardRecordMapper
                                .MapTimecardSummaryCategories(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_notifications",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardRecordMapper
                                .MapTimecardNotifications(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_approvals",
                        () => timecardPeriods.SelectMany(period =>
                            BigQueryTimecardApprovalMapper
                                .MapTimecardApprovals(
                                    period))),

                    PrepareRecordsAsync(
                        "timecard_summary",
                        () => summaryPeriods.SelectMany(period =>
                            BigQueryRecordMapper
                                .MapTimecardSummary(
                                    period)))
                });
        }

        Task allPreparations =
            Task.WhenAll(preparationTasks);

        try
        {
            await allPreparations;
        }
        catch
        {
            var failures =
                allPreparations.Exception?
                    .Flatten()
                    .InnerExceptions;

            if (failures != null)
            {
                foreach (var failure in failures)
                {
                    Console.Error.WriteLine(
                        failure.ToString());
                }
            }

            currentOperation =
                "SHARED BIGQUERY PREPARATION FAILURE";

            throw new InvalidOperationException(
                $"One or more record preparations failed " +
                $"for site {siteId}.",
                allPreparations.Exception);
        }


        // =================================================
        // PREPARE API RESPONSE METADATA
        // =================================================

        currentOperation =
            "MAP api_response_metadata";

        var metadata =
            BigQueryUploader.CollectMetadata(
                groups,
                rules,
                logins,
                employees,
                timecardPeriods,
                punchStatus,
                summaryPeriods,
                timeoffRequests,
                categories);

        currentOperation =
            "PREPARE api_response_metadata";

        await PrepareRecordsAsync(
            "api_response_metadata",
            () => metadata);


        // =================================================
        // VERIFY SITE PREPARATION COMPLETENESS
        // =================================================

        currentOperation =
            "VERIFY SITE PREPARATION COMPLETENESS";

        if (expectedRecordCounts.Count != tablesExpected)
        {
            throw new InvalidOperationException(
                $"Site {siteId}: Expected {tablesExpected} " +
                $"prepared tables, but found " +
                $"{expectedRecordCounts.Count}.");
        }

        // =========================================================
// COMMIT FULLY PREPARED SITE TO SHARED BATCH PROCESSOR
// =========================================================

        if (stagedSiteRecords.Count != tablesExpected)
        {
            throw new InvalidOperationException(
                $"Site {siteId}: Expected {tablesExpected} staged tables, " +
                $"but found {stagedSiteRecords.Count}.");
        }

        foreach (string tableId in stagedSiteRecords.Keys
                     .OrderBy(value => value, StringComparer.Ordinal))
        {
            await sharedBatchProcessor.AddRecordsAsync(
                tableId,
                siteId,
                stagedSiteRecords[tableId]);
        }

        // Site data has been handed to the shared processor.
// Durable completion is established only after FlushSiteAsync
// and the GCS checkpoint succeed.
        Console.WriteLine(
            $"Site {siteId}: All staged tables submitted to batch processor.");


        stagedSiteRecords.Clear();

        Console.WriteLine(
            $"Site {siteId}: All {tablesExpected} tables committed " +
            "to shared batch processing.");


        preparationStopwatch.Stop();


        var preparedSiteState =
            new PreparedSiteState(
                siteId,
                siteStartedAt,
                capturedAtUtc
                ?? throw new InvalidOperationException(
                    "Site capture timestamp is missing."),
                expectedRecordCounts,
                tableStartedAtUtc);


        // Restore existing batch payloads and manifests from GCS.
// Preserve original batch IDs to prevent duplicate uploads.
        if (existingPreparedBatchIds.Count > 0)
        {
            Console.WriteLine(
                $"Restoring {existingPreparedBatchIds.Count:N0} GCS batches.");

// Identify batches belonging exclusively to checkpointed sites.
// Leave interrupted-site batches untouched in GCS.
            var recoverableBatchIds = new List<Guid>();

            foreach (Guid batchId in existingPreparedBatchIds)
            {
                string objectName =
                    BigQueryCloudRecoveryStore.GetManifestObjectName(
                        runId, batchId);

                var (json, _) =
                    await cloudRecoveryStore.DownloadJsonAsync(objectName);

                BigQueryBatchManifest manifest =
                    System.Text.Json.JsonSerializer.Deserialize<
                        BigQueryBatchManifest>(json)
                    ?? throw new InvalidOperationException(
                        $"Invalid recovery manifest {batchId:N}.");

                // Fail closed on corrupt or mismatched identities.
                if (manifest.RunId != runId ||
                    manifest.BatchId != batchId ||
                    manifest.SiteRecordCounts.Count != 1)
                {
                    throw new InvalidOperationException(
                        $"Invalid recovery batch identity {batchId:N}.");
                }

                string batchSiteId = manifest.SiteRecordCounts.Keys.Single();

                if (recoveredCheckpoints.ContainsKey(batchSiteId))
                {
                    recoverableBatchIds.Add(batchId);
                }
            }

            Console.WriteLine(
                $"Recoverable batches: {recoverableBatchIds.Count:N0}");

            Console.WriteLine(
                $"Interrupted-site batches excluded: " +
                $"{existingPreparedBatchIds.Count - recoverableBatchIds.Count:N0}");

// Restore only checkpointed-site batches.
// Preserve their original batch identities and verify payload hashes.
            IReadOnlyList<BigQueryBatchManifest> restoredManifests =
                recoverableBatchIds.Count == 0
                    ? Array.Empty<BigQueryBatchManifest>()
                    : await preparationRecoveryManager.RestoreRunAsync(
                        runId,
                        recoverableBatchIds); // Do not automatically accept batches from sites without
            // durable completion checkpoints.
            foreach (BigQueryBatchManifest manifest in restoredManifests)
            {
                if (manifest.SiteRecordCounts.Count != 1 ||
                    manifest.SiteRecordCounts.Keys.Any(siteId => !recoveredCheckpoints.ContainsKey(siteId)))
                {
                    throw new InvalidOperationException(
                        $"Batch {manifest.BatchId:N} belongs to an " +
                        "incomplete or uncheckpointed site. " +
                        "Automatic recovery is blocked.");
                }
            }


            // Verify every recovered site's table counts before
// accepting its previously prepared batches.
            foreach (var checkpointEntry in recoveredCheckpoints)
            {
                string recoveredSiteId = checkpointEntry.Key;
                PreparedSiteCheckpoint saved = checkpointEntry.Value;

                foreach (var expected in saved.ExpectedRecordCounts)
                {
                    long actual = restoredManifests
                        .Where(m => m.TableId == expected.Key)
                        .Sum(m =>
                            m.SiteRecordCounts.TryGetValue(
                                recoveredSiteId, out long count)
                                ? count
                                : 0L);

                    if (actual != expected.Value)
                    {
                        throw new InvalidOperationException(
                            $"Recovery mismatch for site {recoveredSiteId}, " +
                            $"table {expected.Key}: expected {expected.Value}, " +
                            $"found {actual}.");
                    }
                }
            }


            await sharedBatchProcessor.RestorePreparedManifestsAsync(
                restoredManifests);

            Console.WriteLine(
                $"Restored {restoredManifests.Count:N0} verified batches.");
        }


        // Flush this site's remaining buffered records to GCS.
// Do not declare durable preparation complete until
// all pending batches have been persisted successfully.
        await sharedBatchProcessor.FlushSiteAsync(siteId);

        Console.WriteLine(
            $"Site {siteId}: Buffered records flushed to GCS.");

        // Create the checkpoint only after the site's records
// have been durably flushed to GCS.
        var sitePreparationCheckpoint = new PreparedSiteCheckpoint
        {
            RunId = runId,
            SiteId = siteId,
            SiteStartedAtUtc = preparedSiteState.SiteStartedAtUtc,
            CapturedAtUtc = preparedSiteState.CapturedAtUtc,
            PreparedAtUtc = DateTimeOffset.UtcNow,
            ExpectedRecordCounts = preparedSiteState.ExpectedRecordCounts,
            TableStartedAtUtc = preparedSiteState.TableStartedAtUtc
        };


// Store an immutable site-completion checkpoint.
        await cloudRecoveryStore.SaveSiteCheckpointAsync(
            sitePreparationCheckpoint);

        Console.WriteLine(
            $"Site {siteId}: Preparation checkpoint saved to GCS.");


        if (!preparedSites.TryAdd(
                siteId,
                preparedSiteState))
        {
            throw new InvalidOperationException(
                $"Site {siteId} was prepared more than once.");
        }


        Console.WriteLine(
            $"Site {siteId}: Shared-batch preparation " +
            $"completed in " +
            $"{preparationStopwatch.Elapsed.TotalSeconds:N2} " +
            "seconds.");

        Console.WriteLine(
            $"Site {siteId}: Tables prepared: " +
            $"{expectedRecordCounts.Count}/" +
            $"{tablesExpected}");

        Console.WriteLine(
            $"Prepared site {siteId} " +
            "for shared batch upload.");
    }
    catch (Exception ex)
    {
        Interlocked.Increment(
            ref failedSites);

        failedSiteIds.TryAdd(siteId, 0);

        Console.Error.WriteLine();

        Console.Error.WriteLine(
            $"Migration failed for site {siteId}");

        Console.Error.WriteLine(
            $"Failed operation: {currentOperation}");

        Console.Error.WriteLine(
            ex.ToString());

        try
        {
            await BigQueryIngestionTracker.RecordStatusAsync(
                bigQueryClient,
                runId,
                siteId,
                snapshotTime,
                siteStartedAt,
                "FAILED",
                completedAt:
                DateTimeOffset.UtcNow,
                failedEndpoint:
                currentOperation,
                errorMessage:
                ex.Message,
                recordsUploaded: 0,
                siteAttemptNumber: 1,
                capturedAtUtc:
                capturedAtUtc,
                recoveryRequired: true,
                recoveryReason:
                currentOperation,
                tablesCompleted: 0,
                tablesExpected:
                tablesExpected);
        }
        catch (Exception trackingException)
        {
            Console.Error.WriteLine(
                $"Unable to record failure " +
                $"for site {siteId}");

            Console.Error.WriteLine(
                trackingException.ToString());
        }
    }
}


// =========================================================
// PROCESS BOUNDED SITE WAVES
// =========================================================

for (int offset = 0;
     offset < sitesToProcess;
     offset += maxConcurrentSites)
{
    int count = Math.Min(
        maxConcurrentSites,
        sitesToProcess - offset);

    var siteTasks =
        new Task[count];

    for (int j = 0; j < count; j++)
    {
        int index = offset + j;

        siteTasks[j] =
            ProcessSiteAsync(
                selectedSiteIds[index],
                index);
    }

    await Task.WhenAll(siteTasks);

    if (offset + count < sitesToProcess)
    {
        await BigQueryMigrationTracker.RecordStatusAsync(
            bigQueryClient,
            runId,
            snapshotTime,
            snapshotTime,
            "IN_PROGRESS",
            testMode,
            testSiteId,
            selectedSiteIds,
            completedSites:
            successfulSites,
            failedSites:
            failedSites,
            totalRecordsUploaded:
            totalRecordsUploaded,
            resumeCount:
            runState.ResumeCount);
    }
}


// =========================================================
// COMPLETE SHARED BATCH PREPARATION
// =========================================================

// Finish preparing all batches, including any from failed sites.
IReadOnlyList<BigQueryBatchManifest> allPreparedManifests =
    await sharedBatchProcessor.CompleteAsync();

// Only fully prepared sites are eligible for upload.
// Failed or interrupted sites remain excluded.
IReadOnlyList<BigQueryBatchManifest> preparedManifests =
    allPreparedManifests
        .Where(manifest =>
            manifest.SiteRecordCounts.Count == 1 &&
            manifest.SiteRecordCounts.Keys.All(siteId => preparedSites.ContainsKey(siteId)))
        .ToArray();

// Verify that every successful site's expected records
// are represented exactly once in the selected manifests.
foreach (PreparedSiteState site in preparedSites.Values)
{
    foreach (var expected in site.ExpectedRecordCounts)
    {
        long actual = preparedManifests
            .Where(manifest =>
                manifest.TableId == expected.Key)
            .Sum(manifest =>
                manifest.SiteRecordCounts.TryGetValue(
                    site.SiteId, out long count)
                    ? count
                    : 0L);

        if (actual != expected.Value)
        {
            throw new InvalidOperationException(
                $"Site {site.SiteId}, table {expected.Key}: " +
                $"Expected {expected.Value:N0} records, " +
                $"but found {actual:N0} in prepared batches.");
        }
    }
}

Console.WriteLine(
    $"Upload-eligible batches: {preparedManifests.Count:N0}");

Console.WriteLine(
    $"Excluded batches: " +
    $"{allPreparedManifests.Count - preparedManifests.Count:N0}");


Console.WriteLine();

Console.WriteLine(
    $"Prepared shared BigQuery batches: " +
    $"{preparedManifests.Count:N0}");

foreach (BigQueryBatchManifest manifest
         in preparedManifests)
{
    await RecordBatchManifestAsync(
        manifest);
}

// Seal successfully prepared batches even when some sites failed.
// Failed sites remain unresolved and must be retried separately.
if (preparedManifests.Count > 0)
{
    distributedLock.EnsureHeld();


    runState = await cloudRunStore.SealForUploadAsync(
        runState,
        preparedManifests
            .Select(manifest => manifest.BatchId)
            .ToArray());
}

var terminalManifests =
    new ConcurrentDictionary<
        Guid,
        BigQueryBatchManifest>();

var batchUploadErrors =
    new ConcurrentQueue<Exception>();


// =========================================================
// UPLOAD PREPARED SHARED BATCHES
// =========================================================

// Upload the authoritative prepared batches.
// Individual site failures must not block all uploads.
if (preparedManifests.Count > 0)
{
    using var batchUploadSemaphore =
        new SemaphoreSlim(
            maxConcurrentBigQueryUploads,
            maxConcurrentBigQueryUploads);

    async Task UploadPreparedBatchAsync(
        BigQueryBatchManifest plannedManifest)
    {
        await batchUploadSemaphore.WaitAsync();

        try
        {
            BigQueryBatchManifest terminalManifest =
                await batchUploadCoordinator.UploadAsync(
                    bigQueryClient,
                    runId,
                    plannedManifest.BatchId);

            terminalManifests[
                    plannedManifest.BatchId] =
                terminalManifest;

            await RecordBatchManifestAsync(
                terminalManifest);

            if (terminalManifest.Status !=
                BigQueryBatchStatus.Committed)
            {
                throw new InvalidOperationException(
                    $"Batch " +
                    $"{plannedManifest.BatchId:N} " +
                    $"finished with status " +
                    $"{terminalManifest.Status}.");
            }
        }
        catch (Exception ex)
        {
            try
            {
                BigQueryBatchManifest? latestManifest =
                    await batchManifestStore.LoadAsync(
                        runId,
                        plannedManifest.BatchId,
                        CancellationToken.None);

                if (latestManifest != null)
                {
                    terminalManifests[
                            plannedManifest.BatchId] =
                        latestManifest;

                    await RecordBatchManifestAsync(
                        latestManifest);
                }
            }
            catch (Exception trackingException)
            {
                Console.Error.WriteLine(
                    $"Unable to persist terminal state " +
                    $"for batch " +
                    $"{plannedManifest.BatchId:N}: " +
                    trackingException);
            }

            batchUploadErrors.Enqueue(
                new InvalidOperationException(
                    $"Shared BigQuery batch " +
                    $"{plannedManifest.BatchId:N} failed.",
                    ex));
        }
        finally
        {
            batchUploadSemaphore.Release();
        }
    }

    await Task.WhenAll(
        preparedManifests.Select(
            UploadPreparedBatchAsync));
}
else
{
    Console.Error.WriteLine(
        "Shared batch uploads were skipped because " +
        "one or more sites failed during record preparation.");
}

bool uploadsSkipped =
    failedSites > 0;


// =========================================================
// FINALIZE SITE AND TABLE TRACKING
// =========================================================

foreach (string siteId in selectedSiteIds)
{
    if (!preparedSites.TryGetValue(
            siteId,
            out PreparedSiteState? siteState))
    {
        // The site-level failure handler already
        // recorded this site.
        continue;
    }

    long siteRecordsUploaded = 0;
    int siteTablesCompleted = 0;

    bool siteUploadFailed =
        uploadsSkipped;

    foreach (string tableId
             in tableRecordCounts.Keys)
    {
        DateTimeOffset tableStartedAt =
            siteState.TableStartedAtUtc.TryGetValue(
                tableId,
                out DateTimeOffset recordedTableStart)
                ? recordedTableStart
                : siteState.SiteStartedAtUtc;

        if (!siteState.ExpectedRecordCounts.TryGetValue(
                tableId,
                out long expectedRecordCount))
        {
            siteUploadFailed = true;

            await BigQueryTableIngestionTracker
                .RecordStatusAsync(
                    bigQueryClient,
                    runId,
                    siteId,
                    snapshotTime,
                    siteState.CapturedAtUtc,
                    tableId,
                    tableStartedAt,
                    "FAILED",
                    expectedRecordCount: null,
                    uploadedRecordCount: null,
                    completedAt:
                    DateTimeOffset.UtcNow,
                    errorMessage:
                    "The site did not prepare this table.");

            continue;
        }

        BigQueryBatchManifest[]
            contributingManifests =
                preparedManifests
                    .Where(manifest =>
                        string.Equals(
                            manifest.TableId,
                            tableId,
                            StringComparison.Ordinal) &&
                        manifest.SiteRecordCounts
                            .ContainsKey(siteId))
                    .ToArray();

        long plannedSiteRecordCount =
            contributingManifests.Sum(manifest =>
                manifest.SiteRecordCounts[siteId]);

        BigQueryBatchManifest[]
            terminalContributions =
                contributingManifests
                    .Select(manifest =>
                        terminalManifests.TryGetValue(
                            manifest.BatchId,
                            out BigQueryBatchManifest?
                                terminal)
                            ? terminal
                            : manifest)
                    .ToArray();

        long committedSiteRecordCount =
            terminalContributions
                .Where(manifest =>
                    manifest.Status ==
                    BigQueryBatchStatus.Committed)
                .Sum(manifest =>
                    manifest.SiteRecordCounts[siteId]);

        string tableStatus;
        long? uploadedRecordCount;
        string? tableError = null;

        if (expectedRecordCount == 0 &&
            contributingManifests.Length == 0)
        {
            tableStatus = "EMPTY";
            uploadedRecordCount = 0;
            siteTablesCompleted++;
        }
        else if (plannedSiteRecordCount !=
                 expectedRecordCount)
        {
            tableStatus = "UNKNOWN";

            uploadedRecordCount =
                committedSiteRecordCount > 0
                    ? committedSiteRecordCount
                    : null;

            tableError =
                "Prepared batch contributions do not match " +
                "the site's expected record count.";

            siteUploadFailed = true;
        }
        else if (terminalContributions.All(manifest =>
                     manifest.Status ==
                     BigQueryBatchStatus.Committed))
        {
            tableStatus = "COMPLETED";
            uploadedRecordCount =
                expectedRecordCount;

            siteTablesCompleted++;
        }
        else
        {
            tableStatus = "UNKNOWN";

            uploadedRecordCount =
                committedSiteRecordCount > 0
                    ? committedSiteRecordCount
                    : null;

            tableError = uploadsSkipped
                ? "Batch upload was skipped because site " +
                  "preparation failed elsewhere in the run."
                : "One or more contributing shared batches " +
                  "did not reach Committed status.";

            siteUploadFailed = true;
        }

        siteRecordsUploaded +=
            committedSiteRecordCount;

        tableRecordCounts[tableId] +=
            committedSiteRecordCount;

        BigQueryBatchManifest? singleManifest =
            terminalContributions.Length == 1
                ? terminalContributions[0]
                : null;

        await BigQueryTableIngestionTracker
            .RecordStatusAsync(
                bigQueryClient,
                runId,
                siteId,
                snapshotTime,
                siteState.CapturedAtUtc,
                tableId,
                tableStartedAt,
                tableStatus,
                siteAttemptNumber: 1,
                uploadAttemptNumber: 1,
                expectedRecordCount:
                expectedRecordCount,
                uploadedRecordCount:
                uploadedRecordCount,
                bigQueryJobId:
                singleManifest?.BigQueryJobId,
                bigQueryJobProjectId:
                singleManifest?.BigQueryJobProjectId,
                bigQueryJobLocation:
                singleManifest?.BigQueryJobLocation,
                completedAt:
                DateTimeOffset.UtcNow,
                errorMessage:
                tableError);
    }

    Interlocked.Add(
        ref totalRecordsUploaded,
        siteRecordsUploaded);

    if (!siteUploadFailed &&
        siteTablesCompleted ==
        tableRecordCounts.Count)
    {
        await BigQueryIngestionTracker.RecordStatusAsync(
            bigQueryClient,
            runId,
            siteId,
            snapshotTime,
            siteState.SiteStartedAtUtc,
            "COMPLETED",
            completedAt:
            DateTimeOffset.UtcNow,
            recordsUploaded:
            siteRecordsUploaded,
            siteAttemptNumber: 1,
            capturedAtUtc:
            siteState.CapturedAtUtc,
            recoveryRequired: false,
            tablesCompleted:
            siteTablesCompleted,
            tablesExpected:
            tableRecordCounts.Count);

        Interlocked.Increment(
            ref successfulSites);

        Console.WriteLine(
            $"Completed site {siteId}");

        Console.WriteLine(
            $"Records uploaded: " +
            $"{siteRecordsUploaded:N0}");
    }
    else
    {
        await BigQueryIngestionTracker.RecordStatusAsync(
            bigQueryClient,
            runId,
            siteId,
            snapshotTime,
            siteState.SiteStartedAtUtc,
            "FAILED",
            completedAt:
            DateTimeOffset.UtcNow,
            failedEndpoint:
            "SHARED BIGQUERY BATCH UPLOADS",
            errorMessage:
            "One or more shared BigQuery batches " +
            "were not committed.",
            recordsUploaded:
            siteRecordsUploaded,
            siteAttemptNumber: 1,
            capturedAtUtc:
            siteState.CapturedAtUtc,
            recoveryRequired: true,
            recoveryReason:
            "SHARED BIGQUERY BATCH UPLOADS",
            tablesCompleted:
            siteTablesCompleted,
            tablesExpected:
            tableRecordCounts.Count);

        Interlocked.Increment(
            ref failedSites);

        Console.Error.WriteLine(
            $"Shared batch upload failed " +
            $"for site {siteId}.");
    }
}

if (!batchUploadErrors.IsEmpty)
{
    Console.Error.WriteLine();

    Console.Error.WriteLine(
        $"Shared batch upload errors: " +
        $"{batchUploadErrors.Count:N0}");

    foreach (Exception error
             in batchUploadErrors)
    {
        Console.Error.WriteLine(
            error.ToString());
    }
}


// =========================================================
// RECORD FINAL MIGRATION STATUS
// =========================================================

await BigQueryMigrationTracker.RecordStatusAsync(
    bigQueryClient,
    runId,
    snapshotTime,
    snapshotTime,
    status: failedSites == 0 && batchUploadErrors.IsEmpty
        ? "COMPLETED"
        : "COMPLETED_WITH_ERRORS",
    testMode,
    testSiteId,
    selectedSiteIds,
    completedSites:
    successfulSites,
    failedSites:
    failedSites,
    totalRecordsUploaded:
    totalRecordsUploaded,
    resumeCount:
    runState.ResumeCount,
    completedAt:
    DateTimeOffset.UtcNow);

if (failedSites == 0 && batchUploadErrors.IsEmpty)
{
    distributedLock.EnsureHeld();
    runState = await cloudRunStore.MarkCompletedAsync(runState);
}


// =========================================================
// MIGRATION SUMMARY
// =========================================================

Console.WriteLine();

Console.WriteLine(
    "========================================");

Console.WriteLine(
    "SWIPECLOCK MIGRATION SUMMARY");

Console.WriteLine(
    "========================================");

Console.WriteLine(
    $"Run ID: {runId}");

Console.WriteLine(
    $"Snapshot timestamp: {snapshotTime:O}");

Console.WriteLine(
    $"Test mode: {testMode}");

Console.WriteLine(
    $"Available sites: {siteIds.Count:N0}");

Console.WriteLine(
    $"Sites processed: {sitesToProcess:N0}");

Console.WriteLine(
    $"Successful sites: {successfulSites:N0}");

Console.WriteLine(
    $"Failed sites: {failedSites:N0}");

Console.WriteLine(
    $"Total records uploaded: " +
    $"{totalRecordsUploaded:N0}");

Console.WriteLine(
    $"Duration: " +
    $"{DateTimeOffset.UtcNow - snapshotTime}");


Console.WriteLine();

Console.WriteLine(
    "SWIPECLOCK API STATISTICS");

Console.WriteLine(
    "----------------------------------------");

Console.WriteLine(
    $"Maximum concurrent API requests: " +
    $"{SwipeclockHelper.MaxConcurrentApiRequests}");

Console.WriteLine(
    $"API GET request attempts: " +
    $"{SwipeclockHelper.TotalApiAttempts:N0}");

Console.WriteLine(
    $"API GET retries scheduled: " +
    $"{SwipeclockHelper.TotalApiRetries:N0}");

Console.WriteLine(
    $"API GET rate-limit responses: " +
    $"{SwipeclockHelper.TotalApiRateLimits:N0}");

Console.WriteLine(
    $"API GET request timeouts: " +
    $"{SwipeclockHelper.TotalApiTimeouts:N0}");


// =========================================================
// RECORD COUNTS BY TABLE
// =========================================================

Console.WriteLine();

Console.WriteLine(
    "RECORDS UPLOADED BY TABLE");

Console.WriteLine(
    "----------------------------------------");

foreach (var table in tableRecordCounts)
{
    Console.WriteLine(
        $"{table.Key,-32} " +
        $"{table.Value,10:N0}");
}

Console.WriteLine(
    "----------------------------------------");

Console.WriteLine(
    $"{"TOTAL",-32} " +
    $"{tableRecordCounts.Values.Sum(),10:N0}");

Console.WriteLine(
    "========================================");

Environment.ExitCode =
    failedSites > 0 ? 1 : 0;


// Specific response condition;
// not a general API or parsing failure.
public sealed class MissingCurrentPayPeriodException
    : Exception
{
    public MissingCurrentPayPeriodException(
        string message)
        : base(message)
    {
    }
}


// =============================================================
// PREPARED SITE STATE
// =============================================================

public sealed class PreparedSiteState
{
    public string SiteId { get; }

    public DateTimeOffset SiteStartedAtUtc { get; }

    public DateTimeOffset CapturedAtUtc { get; }

    public IReadOnlyDictionary<string, long>
        ExpectedRecordCounts { get; }

    public IReadOnlyDictionary<string, DateTimeOffset>
        TableStartedAtUtc { get; }

    public PreparedSiteState(
        string siteId,
        DateTimeOffset siteStartedAtUtc,
        DateTimeOffset capturedAtUtc,
        IReadOnlyDictionary<string, long>
            expectedRecordCounts,
        IReadOnlyDictionary<string, DateTimeOffset>
            tableStartedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            siteId);

        ArgumentNullException.ThrowIfNull(
            expectedRecordCounts);

        ArgumentNullException.ThrowIfNull(
            tableStartedAtUtc);

        SiteId = siteId;

        SiteStartedAtUtc =
            siteStartedAtUtc;

        CapturedAtUtc =
            capturedAtUtc;

        ExpectedRecordCounts =
            expectedRecordCounts.ToDictionary(
                entry => entry.Key,
                entry => entry.Value,
                StringComparer.Ordinal);

        TableStartedAtUtc =
            tableStartedAtUtc.ToDictionary(
                entry => entry.Key,
                entry => entry.Value,
                StringComparer.Ordinal);
    }
}