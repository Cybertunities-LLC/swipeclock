using System.Threading;
using System.Net.Http.Headers;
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

MigrationExecutionMode executionMode =
    MigrationExecutionMode.Migration;

Console.WriteLine($"Execution mode: {executionMode}");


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

    case MigrationExecutionMode.CleanupPreviewTest:

        await BigQueryMigrationTests
            .RunCleanupPreviewAsync();

        return;

    case MigrationExecutionMode.ExecutionLockTest:

        await BigQueryMigrationTests
            .RunExecutionLockAsync(
                executionLock ??
                throw new InvalidOperationException(
                    "Execution lock was not acquired."));

        return;


    default:

        throw new ArgumentOutOfRangeException(
            nameof(executionMode),
            executionMode,
            "Unsupported execution mode.");
}

// =========================================================
// MIGRATION CONFIGURATION
// =========================================================

bool testMode = true;

// WARNING: Deletes all existing migration records.
bool clearExistingData = false;

// Set to null to select the first testSiteCount distinct sites from the CSV.
string? testSiteId = "97197";
int testSiteCount = 4;
int maxConcurrentSites = 4;

if (testSiteCount < 1 || maxConcurrentSites < 1)
    throw new ArgumentOutOfRangeException(
        testSiteCount < 1 ? nameof(testSiteCount) : nameof(maxConcurrentSites),
        "Site counts must be positive.");

// Historical data retrieval configuration.
bool retrieveHistoricalData = true;

// Enable optimized BigQuery tracking writes.
BigQueryTrackingWriter.UseStreamingInserts = true;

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

// Maximum historical pay periods retrieved in test mode.
// Null means no additional limit.
int? testMaxHistoricalPayPeriods = 5;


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
        selectedSiteIds = siteIds
            .Distinct(StringComparer.Ordinal)
            .Take(testSiteCount)
            .ToList();
    }
}
else
{
    selectedSiteIds = siteIds.Distinct(StringComparer.Ordinal).ToList();
}

int sitesToProcess = selectedSiteIds.Count;
Console.WriteLine($"Maximum concurrent sites: {maxConcurrentSites}");

Console.WriteLine($"Test mode: {testMode}");

Console.WriteLine(
    $"Sites selected for processing: {sitesToProcess:N0}");

if (testMode)
{
    Console.WriteLine(
        $"Test sites: {string.Join(", ", selectedSiteIds)}");
}


// =========================================================
// INITIALIZE BIGQUERY CLIENT
// =========================================================

using var bigQueryClient =
    await BigQueryHelper.CreateClientAsync();

// Resolve the job location from the actual destination dataset.
var migrationDataset = await bigQueryClient.GetDatasetAsync(
    BigQueryHelper.DatasetId);

string jobLocation = migrationDataset.Resource.Location
                     ?? throw new InvalidOperationException(
                         "BigQuery dataset location was not returned.");

ArgumentException.ThrowIfNullOrWhiteSpace(jobLocation);

Console.WriteLine($"BigQuery job location: {jobLocation}");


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
// OPTIONAL DATA RESET
// =========================================================

if (clearExistingData)
{
    await BigQueryDataReset.ClearAllDataAsync(
        bigQueryClient);
}
else
{
    Console.WriteLine(
        "Data reset disabled. Existing records preserved.");
}


// =========================================================
// INITIALIZE MIGRATION RUN
// =========================================================

DateTimeOffset snapshotTime = DateTimeOffset.UtcNow;

Guid runId = Guid.NewGuid();

Console.WriteLine($"Migration Run ID: {runId}");

int successfulSites = 0;
int failedSites = 0;

long totalRecordsUploaded = 0;

// Persist the original run configuration before processing any sites.
await BigQueryMigrationTracker.RecordStatusAsync(
    bigQueryClient,
    runId,
    snapshotTime,
    snapshotTime,
    "RUNNING",
    testMode,
    testSiteId,
    selectedSiteIds);


// Track successfully uploaded records by table.
var tableRecordCounts =
    BigQueryTableRegistry.CreateDataTableRecordCounts();
// =========================================================
// PROCESS SITES
// =========================================================

using var uploadSemaphore = new SemaphoreSlim(
    maxConcurrentBigQueryUploads,
    maxConcurrentBigQueryUploads);

var uploadCounterLock = new object();

async Task ProcessSiteAsync(string siteId, int i)
{
    DateTimeOffset siteStartedAt =
        DateTimeOffset.UtcNow;

    string currentOperation = "RECORD RUNNING";

    long recordsUploaded = 0;
    int tablesCompleted = 0;
    int tablesExpected;
    lock (uploadCounterLock)
    {
        tablesExpected = tableRecordCounts.Count;
    }

    // Set after all API responses for this site have been retrieved.
    DateTimeOffset? capturedAtUtc = null;

    Console.WriteLine();

    Console.WriteLine(
        $"Processing site {siteId} " +
        $"({i + 1}/{sitesToProcess})");

    // =====================================================
    // SITE-LOCAL MAPPER SYNCHRONIZATION
    // =====================================================

    var mapperLock = new object();


// =====================================================
// LOCAL UPLOAD AND RECORD COUNTING FUNCTION
// =====================================================

    async Task UploadRecordsAsync(
        string tableId,
        Func<IEnumerable<object>> recordsFactory)
    {
        await uploadSemaphore.WaitAsync();

        string uploadOperation = $"MAP {tableId}";

        try
        {
            // Prevent concurrent mapping of shared API models.
            List<object> rows;

            lock (mapperLock)
            {
                rows = recordsFactory().ToList();
            }

            DateTimeOffset captureTime = capturedAtUtc
                                         ?? throw new InvalidOperationException(
                                             "Site capture timestamp has not been initialized.");

            DateTimeOffset uploadStartedAt = DateTimeOffset.UtcNow;

            const int siteAttemptNumber = 1;
            const int uploadAttemptNumber = 1;


            // =================================================
            // GENERATE DETERMINISTIC JOB IDENTIFIERS
            // =================================================

            string? plannedJobId = rows.Count == 0
                ? null
                : BigQueryJobIdHelper.CreateUploadJobId(
                    runId,
                    siteId,
                    tableId,
                    siteAttemptNumber,
                    uploadAttemptNumber);

            string? plannedJobProjectId = plannedJobId == null
                ? null
                : BigQueryHelper.ProjectId;

            string? plannedJobLocation = plannedJobId == null
                ? null
                : jobLocation;


            // =================================================
            // PERSIST RUNNING STATUS BEFORE UPLOADING
            // =================================================

            uploadOperation = $"TRACK RUNNING {tableId}";

            Console.WriteLine(
                $"Site {siteId}: Starting upload to {tableId} " +
                $"({rows.Count:N0} records).");

            await BigQueryTableIngestionTracker.RecordStatusAsync(
                bigQueryClient,
                runId,
                siteId,
                snapshotTime,
                captureTime,
                tableId,
                uploadStartedAt,
                "RUNNING",
                siteAttemptNumber: siteAttemptNumber,
                uploadAttemptNumber: uploadAttemptNumber,
                expectedRecordCount: rows.Count,
                bigQueryJobId: plannedJobId,
                bigQueryJobProjectId: plannedJobProjectId,
                bigQueryJobLocation: plannedJobLocation);

            BigQueryUploadResult? result = null;

            try
            {
                // =============================================
                // UPLOAD DATA
                // =============================================

                uploadOperation = $"UPLOAD {tableId}";

                result = await BigQueryHelper.UploadBatchAsync(
                    bigQueryClient,
                    tableId,
                    rows,
                    runId: runId,
                    capturedAtUtc: captureTime,
                    jobId: plannedJobId,
                    jobLocation: plannedJobLocation);


                // =============================================
                // VERIFY JOB IDENTITY
                // =============================================

                if (plannedJobId != null &&
                    (!string.Equals(
                         result.JobId,
                         plannedJobId,
                         StringComparison.Ordinal) ||
                     !string.Equals(
                         result.JobProjectId,
                         plannedJobProjectId,
                         StringComparison.Ordinal) ||
                     !string.Equals(
                         result.JobLocation,
                         plannedJobLocation,
                         StringComparison.OrdinalIgnoreCase)))
                {
                    throw new InvalidOperationException(
                        $"Unexpected BigQuery job identity " +
                        $"for {tableId}.");
                }


                // =============================================
                // THREAD-SAFE RECORD COUNTING
                // =============================================

                if (result.UploadedRecordCount.HasValue)
                {
                    lock (uploadCounterLock)
                    {
                        recordsUploaded +=
                            result.UploadedRecordCount.Value;

                        tableRecordCounts[tableId] +=
                            result.UploadedRecordCount.Value;
                    }
                }


                // =============================================
                // VERIFY RECORD COUNTS
                // =============================================

                uploadOperation = $"VERIFY {tableId}";

                if (result.RecordCountsMatch != true)
                {
                    throw new InvalidOperationException(
                        $"Unable to verify record count for {tableId}. " +
                        $"Expected {rows.Count}, actual " +
                        $"{result.UploadedRecordCount?.ToString()
                           ?? "unknown"}.");
                }
            }
            catch (Exception uploadException)
            {
                // An ambiguous outcome may represent a job
                // that successfully committed.
                const string uploadStatus = "UNKNOWN";

                try
                {
                    await BigQueryTableIngestionTracker.RecordStatusAsync(
                        bigQueryClient,
                        runId,
                        siteId,
                        snapshotTime,
                        captureTime,
                        tableId,
                        uploadStartedAt,
                        uploadStatus,
                        siteAttemptNumber: siteAttemptNumber,
                        uploadAttemptNumber: uploadAttemptNumber,
                        expectedRecordCount: rows.Count,
                        uploadedRecordCount: result?.UploadedRecordCount,
                        bigQueryJobId: plannedJobId,
                        bigQueryJobProjectId: plannedJobProjectId,
                        bigQueryJobLocation: plannedJobLocation,
                        completedAt: DateTimeOffset.UtcNow,
                        errorMessage: uploadException.Message);
                }
                catch (Exception trackingException)
                {
                    Console.Error.WriteLine(
                        $"Unable to record upload outcome " +
                        $"for {tableId}: {trackingException}");
                }

                throw;
            }


            // =================================================
            // PERSIST TERMINAL TABLE STATUS
            // =================================================

            uploadOperation = $"TRACK COMPLETED {tableId}";

            await BigQueryTableIngestionTracker.RecordStatusAsync(
                bigQueryClient,
                runId,
                siteId,
                snapshotTime,
                captureTime,
                tableId,
                uploadStartedAt,
                result.IsEmpty ? "EMPTY" : "COMPLETED",
                siteAttemptNumber: siteAttemptNumber,
                uploadAttemptNumber: uploadAttemptNumber,
                expectedRecordCount: result.ExpectedRecordCount,
                uploadedRecordCount: result.UploadedRecordCount,
                bigQueryJobId: result.JobId,
                bigQueryJobProjectId: result.JobProjectId,
                bigQueryJobLocation: result.JobLocation,
                completedAt: result.CompletedAtUtc);


            // =================================================
            // THREAD-SAFE TABLE COMPLETION COUNT
            // =================================================

            lock (uploadCounterLock)
            {
                tablesCompleted++;
            }

            Console.WriteLine(
                $"Site {siteId}: Finished upload to {tableId}.");
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                $"Site {siteId}: Failed operation: {uploadOperation}");

            throw new InvalidOperationException(
                $"Site {siteId}: {uploadOperation} failed.",
                ex);
        }
        finally
        {
            uploadSemaphore.Release();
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

        currentOperation = "GET API token";

        string token =
            await SwipeclockHelper
                .GetSwipeclockApiToken(siteId);


// =================================================
// PARALLEL INDEPENDENT API REQUESTS
// =================================================

        currentOperation = "GET independent API endpoints";

        var apiStopwatch =
            System.Diagnostics.Stopwatch.StartNew();

        var groupsTask =
            SwipeclockHelper.GetSwipeclockApiResult<Groups>(
                siteId,
                token,
                "groups");

        var employeesTask =
            SwipeclockHelper.GetSwipeclockApiPagedResult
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
            SwipeclockHelper.GetSwipeclockApiPagedResult
                <ApiResponseLogins, Login>(
                    siteId,
                    token,
                    "logins");

        var rulesTask =
            SwipeclockHelper.GetSwipeclockApiResult<ApiResponseRules>(
                siteId,
                token,
                "rules");


// =================================================
// WAIT FOR ALL INDEPENDENT API REQUESTS
// =================================================

        Task independentApiTasks = Task.WhenAll(
            groupsTask,
            employeesTask,
            loginsTask,
            rulesTask);

        try
        {
            await independentApiTasks;
        }
        catch
        {
            var failures = independentApiTasks.Exception?
                .Flatten()
                .InnerExceptions;

            if (failures != null)
            {
                foreach (var failure in failures)
                {
                    Console.Error.WriteLine(failure.ToString());
                }
            }

            throw;
        }


// =================================================
// COLLECT AND VALIDATE API RESPONSES
// =================================================

        var groups = await groupsTask
                     ?? throw new InvalidOperationException(
                         $"Groups response is null for site {siteId}");

        var employees = await employeesTask;

        var logins = await loginsTask;

        var rules = await rulesTask
                    ?? throw new InvalidOperationException(
                        $"Rules response is null for site {siteId}");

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

        currentOperation = "GET timecards";

        IReadOnlyList<ApiResponseTimecards> timecardPeriods;
        string? historicalCoverageWarning = null;

        if (retrieveHistoricalData)
        {
            try
            {
                timecardPeriods =
                    await SwipeclockHistoricalTimecardHelper
                        .GetHistoricalTimecardsAsync(
                            siteId,
                            token,
                            snapshotTime,
                            maxPayPeriods: testMode
                                ? testMaxHistoricalPayPeriods
                                : null);
            }
            catch (MissingCurrentPayPeriodException ex)
                when (employees.Results.Count == 0)
            {
                historicalCoverageWarning = ex.Message;
                timecardPeriods = Array.Empty<ApiResponseTimecards>();
                Console.Error.WriteLine(
                    $"Site {siteId}: Historical coverage unverified. " +
                    "Continuing independent endpoint ingestion.");
            }
        }
        else
        {
            var currentTimecards =
                await SwipeclockHelper
                    .GetSwipeclockApiResult<ApiResponseTimecards>(
                        siteId,
                        token,
                        "timecards?includeAccrualBalances=true" +
                        "&includeMobilePunches=true")
                ?? throw new InvalidOperationException(
                    $"Timecards response is null for site {siteId}");

            currentTimecards.SetSnapshotAtUtc(snapshotTime);

            timecardPeriods = new[] { currentTimecards };
        }

        Console.WriteLine(
            $"Total timecard pay periods: {timecardPeriods.Count:N0}");

        Console.WriteLine(
            $"Total timecards retrieved: " +
            $"{timecardPeriods.Sum(p => (long)p.TimeCards.Count):N0}");


// =================================================
// PARALLEL REMAINING API REQUESTS
// =================================================

        currentOperation = "GET remaining API endpoints";

        var remainingApiStopwatch =
            System.Diagnostics.Stopwatch.StartNew();


// =================================================
// TIMECARD PUNCH STATUS
// =================================================

        var punchStatusTask =
            SwipeclockHelper
                .GetSwipeclockApiResult<ApiResponseTimecardPunchStatus>(
                    siteId,
                    token,
                    "timecards/punchstatus?onlyActive=false" +
                    "&includeNull=true");


// =================================================
// TIMEOFF REQUESTS
// =================================================

        var timeoffRequestsTask =
            SwipeclockHelper
                .GetSwipeclockApiPagedResult
                    <ApiResponseTimeoffRequests, TimeoffRequest>(
                        siteId,
                        token,
                        "timeoffrequests");


// =================================================
// TIMEOFF REQUEST CATEGORIES
// =================================================

        var categoriesTask =
            SwipeclockHelper
                .GetSwipeclockApiResult
                    <ApiResponseTimeoffRequestCategories>(
                        siteId,
                        token,
                        "timeoffrequests/categories");


// =================================================
// HISTORICAL TIMECARD SUMMARIES
// =================================================

        var summaryPeriodsTask = historicalCoverageWarning != null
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

        var remainingTasks = new List<Task>
        {
            punchStatusTask,
            timeoffRequestsTask,
            categoriesTask
        };

        if (summaryPeriodsTask != null)
            remainingTasks.Add(summaryPeriodsTask);

        Task remainingApiTasks = Task.WhenAll(remainingTasks);

        try
        {
            await remainingApiTasks;
        }
        catch
        {
            var failures = remainingApiTasks.Exception?
                .Flatten()
                .InnerExceptions;

            if (failures != null)
            {
                foreach (var failure in failures)
                {
                    Console.Error.WriteLine(failure.ToString());
                }
            }

            throw;
        }


// =================================================
// COLLECT AND VALIDATE API RESPONSES
// =================================================

        var punchStatus = await punchStatusTask
                          ?? throw new InvalidOperationException(
                              $"Punch status response is null for site {siteId}");

        var timeoffRequests = await timeoffRequestsTask;

        var categories = await categoriesTask
                         ?? throw new InvalidOperationException(
                             $"Categories response is null for site {siteId}");

        IReadOnlyList<ApiResponseTimecardSummary> summaryPeriods =
            summaryPeriodsTask == null
                ? Array.Empty<ApiResponseTimecardSummary>()
                : await summaryPeriodsTask;

        punchStatus.SetSnapshotAtUtc(snapshotTime);
        timeoffRequests.SetSnapshotAtUtc(snapshotTime);
        categories.SetSnapshotAtUtc(snapshotTime);

        Console.WriteLine(
            $"Total summary response pages: " +
            $"{summaryPeriods.Count:N0}");

        Console.WriteLine(
            $"Total employee summaries retrieved: " +
            $"{summaryPeriods.Sum(p => (long)p.TimeCards.Count):N0}");

        remainingApiStopwatch.Stop();

        Console.WriteLine(
            $"Site {siteId}: Remaining API retrieval " +
            $"completed in " +
            $"{remainingApiStopwatch.Elapsed.TotalSeconds:N3} seconds.");


        // Record the completion of this site-level data capture.
        capturedAtUtc = DateTimeOffset.UtcNow;

        Console.WriteLine(
            $"Site data captured at: {capturedAtUtc:O}");


        // =================================================
// PARALLEL BIGQUERY DATA UPLOADS
// =================================================

        currentOperation = "PARALLEL BIGQUERY UPLOADS";

        Console.WriteLine(
            $"Uploading data for site {siteId}");

        Console.WriteLine(
            $"Maximum concurrent BigQuery uploads: " +
            $"{maxConcurrentBigQueryUploads}");

        var uploadStopwatch =
            System.Diagnostics.Stopwatch.StartNew();

        var uploadTasks = new List<Task>
        {
            // GROUPS
            UploadRecordsAsync(
                "groups",
                () => BigQueryRecordMapper.MapGroups(
                    groups.Results)),

            // EMPLOYEES
            UploadRecordsAsync(
                "employees",
                () => BigQueryRecordMapper.MapEmployees(
                    employees.Results)),

            // LOGINS
            UploadRecordsAsync(
                "logins",
                () => BigQueryRecordMapper.MapLogins(
                    logins.Results)),

            // RULES
            UploadRecordsAsync(
                "rules",
                () => BigQueryRecordMapper.MapRules(
                    rules.Results)),

            // TIMECARD PUNCH STATUS
            UploadRecordsAsync(
                "timecard_punch_status",
                () => BigQueryRecordMapper
                    .MapTimecardPunchStatus(punchStatus)),

            // TIMEOFF REQUESTS
            UploadRecordsAsync(
                "timeoff_requests",
                () => BigQueryRecordMapper.MapTimeoffRequests(
                    timeoffRequests.Results)),

            // TIMEOFF REQUEST CATEGORIES
            UploadRecordsAsync(
                "timeoff_request_categories",
                () => BigQueryRecordMapper
                    .MapTimeoffRequestCategories(categories))
        };

        // Do not mark unverified historical tables EMPTY or COMPLETED.
        if (historicalCoverageWarning == null)
        {
            uploadTasks.AddRange(new Task[]
            {
                // HISTORICAL TIMECARDS
                UploadRecordsAsync(
                    "timecards",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryRecordMapper.MapTimecards(period))),

                // TIMECARD DATES
                UploadRecordsAsync(
                    "timecard_dates",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardRecordMapper
                            .MapTimecardDates(period))),

                // TIMECARD LINES
                UploadRecordsAsync(
                    "timecard_lines",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardRecordMapper
                            .MapTimecardLines(period))),

                // TIMECARD LINE VARIABLES
                UploadRecordsAsync(
                    "timecard_line_variables",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardVariableMapper
                            .MapTimecardLineVariables(period))),

                // TIMECARD LINE EDITS
                UploadRecordsAsync(
                    "timecard_line_edits",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardRecordMapper
                            .MapTimecardLineEdits(period))),

                // TIMECARD LINE EDIT VARIABLES
                UploadRecordsAsync(
                    "timecard_line_edit_variables",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardVariableMapper
                            .MapTimecardLineEditVariables(period))),

                // TIMECARD SUMMARY CATEGORIES
                UploadRecordsAsync(
                    "timecard_summary_categories",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardRecordMapper
                            .MapTimecardSummaryCategories(period))),

                // TIMECARD NOTIFICATIONS
                UploadRecordsAsync(
                    "timecard_notifications",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardRecordMapper
                            .MapTimecardNotifications(period))),

                // TIMECARD APPROVALS
                UploadRecordsAsync(
                    "timecard_approvals",
                    () => timecardPeriods.SelectMany(period =>
                        BigQueryTimecardApprovalMapper
                            .MapTimecardApprovals(period))),

                // HISTORICAL TIMECARD SUMMARIES
                UploadRecordsAsync(
                    "timecard_summary",
                    () => summaryPeriods.SelectMany(period =>
                        BigQueryRecordMapper
                            .MapTimecardSummary(period))),
            });
        }


// =================================================
// WAIT FOR ALL PARALLEL UPLOADS
// =================================================

        Task allUploads = Task.WhenAll(uploadTasks);

        try
        {
            await allUploads;
        }
        catch
        {
            // Task.WhenAll waits until every scheduled task
            // reaches a terminal state, including failed tasks.

            var failures = allUploads.Exception?
                .Flatten()
                .InnerExceptions;

            if (failures != null)
            {
                foreach (var failure in failures)
                {
                    Console.Error.WriteLine(failure.ToString());
                }
            }

            currentOperation = "PARALLEL BIGQUERY UPLOAD FAILURE";

            throw new InvalidOperationException(
                $"One or more BigQuery uploads failed for site {siteId}.",
                allUploads.Exception);
        }


// =================================================
// UPLOAD API RESPONSE METADATA
// =================================================

        currentOperation = "MAP api_response_metadata";

        var metadata = BigQueryUploader.CollectMetadata(
            groups,
            rules,
            logins,
            employees,
            timecardPeriods,
            punchStatus,
            summaryPeriods,
            timeoffRequests,
            categories);

        currentOperation = "UPLOAD api_response_metadata";

        await UploadRecordsAsync(
            "api_response_metadata",
            () => metadata);


// =================================================
// VERIFY SITE UPLOAD COMPLETENESS
// =================================================

        if (historicalCoverageWarning != null)
        {
            currentOperation = "HISTORICAL COVERAGE UNVERIFIED";
            uploadStopwatch.Stop();

            Console.Error.WriteLine(
                $"Site {siteId}: Partial ingestion completed. " +
                $"{tablesCompleted}/{tablesExpected} tables tracked. " +
                $"{recordsUploaded:N0} records uploaded.");

            // Existing failure handler persists the reason and keeps
            // the site eligible for recovery rather than marking it complete.
            throw new InvalidOperationException(historicalCoverageWarning);
        }

        currentOperation = "VERIFY SITE UPLOAD COMPLETENESS";

        if (tablesCompleted != tablesExpected)
        {
            throw new InvalidOperationException(
                $"Site {siteId}: Expected {tablesExpected} " +
                $"completed tables, but found {tablesCompleted}.");
        }

        uploadStopwatch.Stop();

        Console.WriteLine(
            $"Site {siteId}: Total BigQuery upload duration: " +
            $"{uploadStopwatch.Elapsed.TotalSeconds:N2} seconds.");

        Console.WriteLine(
            $"Site {siteId}: Tables completed: " +
            $"{tablesCompleted}/{tablesExpected}");

        // =================================================
        // RECORD SUCCESSFUL COMPLETION
        // =================================================

        currentOperation = "RECORD COMPLETED";

        await BigQueryIngestionTracker.RecordStatusAsync(
            bigQueryClient,
            runId,
            siteId,
            snapshotTime,
            siteStartedAt,
            "COMPLETED",
            completedAt: DateTimeOffset.UtcNow,
            recordsUploaded: recordsUploaded,
            siteAttemptNumber: 1,
            capturedAtUtc: capturedAtUtc,
            recoveryRequired: false,
            tablesCompleted: tablesCompleted,
            tablesExpected: tablesExpected);

        Interlocked.Increment(ref successfulSites);

        Console.WriteLine(
            $"Completed site {siteId}");

        Console.WriteLine(
            $"Records uploaded: {recordsUploaded:N0}");
    }
    catch (Exception ex)
    {
        // =================================================
        // HANDLE MIGRATION FAILURE
        // =================================================

        Interlocked.Increment(ref failedSites);

        Console.Error.WriteLine();

        Console.Error.WriteLine(
            $"Migration failed for site {siteId}");

        Console.Error.WriteLine(
            $"Failed operation: {currentOperation}");

        Console.Error.WriteLine(
            $"Records uploaded before failure: " +
            $"{recordsUploaded:N0}");

        Console.Error.WriteLine(ex.ToString());


        // =================================================
        // RECORD FAILURE IN BIGQUERY
        // =================================================

        try
        {
            await BigQueryIngestionTracker.RecordStatusAsync(
                bigQueryClient,
                runId,
                siteId,
                snapshotTime,
                siteStartedAt,
                "FAILED",
                completedAt: DateTimeOffset.UtcNow,
                failedEndpoint: currentOperation,
                errorMessage: ex.Message,
                recordsUploaded: recordsUploaded,
                siteAttemptNumber: 1,
                capturedAtUtc: capturedAtUtc,
                recoveryRequired: true,
                recoveryReason: currentOperation,
                tablesCompleted: tablesCompleted,
                tablesExpected: tablesExpected);
        }
        catch (Exception trackingException)
        {
            Console.Error.WriteLine(
                $"Unable to record failure for site {siteId}");

            Console.Error.WriteLine(
                trackingException.ToString());
        }
    }
    finally
    {
        Interlocked.Add(ref totalRecordsUploaded, recordsUploaded);
    }
}

// Process bounded waves. All site tasks in a wave settle before
// persisting a consistent migration-level progress snapshot.
for (int offset = 0; offset < sitesToProcess; offset += maxConcurrentSites)
{
    int count = Math.Min(maxConcurrentSites, sitesToProcess - offset);
    var siteTasks = new Task[count];

    for (int j = 0; j < count; j++)
    {
        int index = offset + j;
        siteTasks[j] = ProcessSiteAsync(selectedSiteIds[index], index);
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
            completedSites: successfulSites,
            failedSites: failedSites,
            totalRecordsUploaded: totalRecordsUploaded);
    }
}

await BigQueryMigrationTracker.RecordStatusAsync(
    bigQueryClient,
    runId,
    snapshotTime,
    snapshotTime,
    failedSites == 0 ? "COMPLETED" : "COMPLETED_WITH_ERRORS",
    testMode,
    testSiteId,
    selectedSiteIds,
    completedSites: successfulSites,
    failedSites: failedSites,
    totalRecordsUploaded: totalRecordsUploaded,
    completedAt: DateTimeOffset.UtcNow);


// =========================================================
// MIGRATION SUMMARY
// =========================================================

Console.WriteLine();

Console.WriteLine("========================================");
Console.WriteLine("SWIPECLOCK MIGRATION SUMMARY");
Console.WriteLine("========================================");

Console.WriteLine($"Run ID: {runId}");

Console.WriteLine(
    $"Snapshot timestamp: {snapshotTime:O}");

Console.WriteLine($"Test mode: {testMode}");

Console.WriteLine(
    $"Available sites: {siteIds.Count:N0}");

Console.WriteLine(
    $"Sites processed: {sitesToProcess:N0}");

Console.WriteLine(
    $"Successful sites: {successfulSites:N0}");

Console.WriteLine(
    $"Failed sites: {failedSites:N0}");

Console.WriteLine(
    $"Total records uploaded: {totalRecordsUploaded:N0}");

Console.WriteLine(
    $"Duration: {DateTimeOffset.UtcNow - snapshotTime}");


Console.WriteLine();
Console.WriteLine("SWIPECLOCK API STATISTICS");
Console.WriteLine("----------------------------------------");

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

Console.WriteLine("RECORDS UPLOADED BY TABLE");
Console.WriteLine("----------------------------------------");

foreach (var table in tableRecordCounts)
{
    Console.WriteLine(
        $"{table.Key,-32} {table.Value,10:N0}");
}

Console.WriteLine("----------------------------------------");

Console.WriteLine(
    $"{"TOTAL",-32} " +
    $"{tableRecordCounts.Values.Sum(),10:N0}");

Console.WriteLine("========================================");

Environment.ExitCode = failedSites > 0 ? 1 : 0;

// Specific response condition; not a general API or parsing failure.
public sealed class MissingCurrentPayPeriodException : Exception
{
    public MissingCurrentPayPeriodException(string message)
        : base(message)
    {
    }
}