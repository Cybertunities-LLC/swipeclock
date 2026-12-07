using System.Net.Http.Headers;
using Swipeclock;

// Swipeclock API:
// https://twpapi.payrollservers.us/swagger/ui/index


// =========================================================
// MIGRATION CONFIGURATION
// =========================================================

bool testMode = true;

// WARNING: Deletes all existing migration records.
bool clearExistingData = false;

// Set to null to use the first site from the CSV.
string? testSiteId = "109549";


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
            .Take(1)
            .ToList();
    }
}
else
{
    selectedSiteIds = siteIds.ToList();
}

int sitesToProcess = selectedSiteIds.Count;

Console.WriteLine($"Test mode: {testMode}");

Console.WriteLine(
    $"Sites selected for processing: {sitesToProcess:N0}");

if (testMode)
{
    Console.WriteLine(
        $"Test site: {selectedSiteIds.First()}");
}


// =========================================================
// INITIALIZE BIGQUERY CLIENT
// =========================================================

using var bigQueryClient =
    await BigQueryHelper.CreateClientAsync();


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
var tableRecordCounts = new Dictionary<string, long>
{
    ["groups"] = 0,
    ["employees"] = 0,
    ["logins"] = 0,
    ["rules"] = 0,
    ["timecards"] = 0,
    ["timecard_dates"] = 0,
    ["timecard_lines"] = 0,
    ["timecard_line_variables"] = 0,
    ["timecard_line_edits"] = 0,
    ["timecard_line_edit_variables"] = 0,
    ["timecard_summary_categories"] = 0,
    ["timecard_notifications"] = 0,
    ["timecard_approvals"] = 0,
    ["timecard_punch_status"] = 0,
    ["timecard_summary"] = 0,
    ["timeoff_requests"] = 0,
    ["timeoff_request_categories"] = 0,
    ["api_response_metadata"] = 0
};


// =========================================================
// PROCESS SITES
// =========================================================

for (int i = 0; i < sitesToProcess; i++)
{
    string siteId = selectedSiteIds[i];

    DateTimeOffset siteStartedAt =
        DateTimeOffset.UtcNow;

    string currentOperation = "RECORD RUNNING";

    long recordsUploaded = 0;
    int tablesCompleted = 0;
    int tablesExpected = tableRecordCounts.Count;

    // Set after all API responses for this site have been retrieved.
    DateTimeOffset? capturedAtUtc = null;

    Console.WriteLine();

    Console.WriteLine(
        $"Processing site {siteId} " +
        $"({i + 1}/{sitesToProcess})");


    // =====================================================
    // LOCAL UPLOAD AND RECORD COUNTING FUNCTION
    // =====================================================

    async Task UploadRecordsAsync(
        string tableId,
        IEnumerable<object> records)
    {
        currentOperation = $"MAP {tableId}";
        var rows = records.ToList();

        DateTimeOffset captureTime = capturedAtUtc
            ?? throw new InvalidOperationException(
                "Site capture timestamp has not been initialized.");

        DateTimeOffset uploadStartedAt = DateTimeOffset.UtcNow;
        const int siteAttemptNumber = 1;
        const int uploadAttemptNumber = 1;

        currentOperation = $"TRACK RUNNING {tableId}";

        await BigQueryTableIngestionTracker.RecordStatusAsync(
            bigQueryClient, runId, siteId, snapshotTime,
            captureTime, tableId, uploadStartedAt, "RUNNING",
            siteAttemptNumber: siteAttemptNumber,
            uploadAttemptNumber: uploadAttemptNumber,
            expectedRecordCount: rows.Count);

        BigQueryUploadResult? result = null;

        try
        {
            currentOperation = $"UPLOAD {tableId}";

            result = await BigQueryHelper.UploadBatchAsync(
                bigQueryClient, tableId, rows,
                runId: runId,
                capturedAtUtc: captureTime);

            // Count acknowledged rows, never assumed rows.
            if (result.UploadedRecordCount.HasValue)
            {
                recordsUploaded += result.UploadedRecordCount.Value;
                tableRecordCounts[tableId] += result.UploadedRecordCount.Value;
            }

            currentOperation = $"VERIFY {tableId}";

            if (result.RecordCountsMatch != true)
            {
                throw new InvalidOperationException(
                    $"Unable to verify record count for {tableId}. " +
                    $"Expected {rows.Count}, actual " +
                    $"{result.UploadedRecordCount?.ToString() ?? "unknown"}.");
            }
        }
        catch (Exception uploadException)
        {
            // Without a returned result, the job may have committed.
            // Never classify an ambiguous outcome as a definite failure.
            const string uploadStatus = "UNKNOWN";

            try
            {
                await BigQueryTableIngestionTracker.RecordStatusAsync(
                    bigQueryClient, runId, siteId, snapshotTime,
                    captureTime, tableId, uploadStartedAt, uploadStatus,
                    siteAttemptNumber: siteAttemptNumber,
                    uploadAttemptNumber: uploadAttemptNumber,
                    expectedRecordCount: rows.Count,
                    uploadedRecordCount: result?.UploadedRecordCount,
                    bigQueryJobId: result?.JobId,
                    bigQueryJobProjectId: result?.JobProjectId,
                    bigQueryJobLocation: result?.JobLocation,
                    completedAt: DateTimeOffset.UtcNow,
                    errorMessage: uploadException.Message);
            }
            catch (Exception trackingException)
            {
                Console.Error.WriteLine(
                    $"Unable to record upload outcome for {tableId}: " +
                    trackingException);
            }

            throw;
        }

        // Keep terminal tracking outside the upload exception handler.
        // A tracking failure must not rewrite a known upload outcome.
        currentOperation = $"TRACK COMPLETED {tableId}";

        await BigQueryTableIngestionTracker.RecordStatusAsync(
            bigQueryClient, runId, siteId, snapshotTime,
            captureTime, tableId, uploadStartedAt,
            result.IsEmpty ? "EMPTY" : "COMPLETED",
            siteAttemptNumber: siteAttemptNumber,
            uploadAttemptNumber: uploadAttemptNumber,
            expectedRecordCount: result.ExpectedRecordCount,
            uploadedRecordCount: result.UploadedRecordCount,
            bigQueryJobId: result.JobId,
            bigQueryJobProjectId: result.JobProjectId,
            bigQueryJobLocation: result.JobLocation,
            completedAt: result.CompletedAtUtc);

        tablesCompleted++;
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
        // GROUPS
        // =================================================

        currentOperation = "GET groups";

        var groups = await SwipeclockHelper
                         .GetSwipeclockApiResult<Groups>(
                             siteId,
                             token,
                             "groups")
                     ?? throw new InvalidOperationException(
                         $"Groups response is null for site {siteId}");

        groups.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // EMPLOYEES
        // =================================================

        currentOperation = "GET employees";

        var employees = await SwipeclockHelper
            .GetSwipeclockApiPagedResult
                <ApiResponseBaseEmployee, Employee>(
                    siteId,
                    token,
                    "employees");

        employees.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // LOGINS
        // =================================================

        currentOperation = "GET logins";

        var logins = await SwipeclockHelper
            .GetSwipeclockApiPagedResult
                <ApiResponseLogins, Login>(
                    siteId,
                    token,
                    "logins");

        logins.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // RULES
        // =================================================

        currentOperation = "GET rules";

        var rules = await SwipeclockHelper
                        .GetSwipeclockApiResult<ApiResponseRules>(
                            siteId,
                            token,
                            "rules")
                    ?? throw new InvalidOperationException(
                        $"Rules response is null for site {siteId}");

        rules.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // TIMECARDS
        // =================================================

        currentOperation = "GET timecards";

        var timecards = await SwipeclockHelper
                            .GetSwipeclockApiResult<ApiResponseTimecards>(
                                siteId,
                                token,
                                "timecards")
                        ?? throw new InvalidOperationException(
                            $"Timecards response is null for site {siteId}");

        timecards.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // TIMECARD PUNCH STATUS
        // =================================================

        currentOperation = "GET timecards/punchstatus";

        var punchStatus = await SwipeclockHelper
                              .GetSwipeclockApiResult
                                  <ApiResponseTimecardPunchStatus>(
                                      siteId,
                                      token,
                                      "timecards/punchstatus")
                          ?? throw new InvalidOperationException(
                              $"Punch status response is null " +
                              $"for site {siteId}");

        punchStatus.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // TIMECARD SUMMARY
        // =================================================

        currentOperation = "GET timecards/summary";

        var summary = await SwipeclockHelper
                          .GetSwipeclockApiResult
                              <ApiResponseTimecardSummary>(
                                  siteId,
                                  token,
                                  "timecards/summary")
                      ?? throw new InvalidOperationException(
                          $"Timecard summary is null for site {siteId}");

        summary.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // TIMEOFF REQUESTS
        // =================================================

        currentOperation = "GET timeoffrequests";

        var timeoffRequests = await SwipeclockHelper
            .GetSwipeclockApiPagedResult
                <ApiResponseTimeoffRequests, TimeoffRequest>(
                    siteId,
                    token,
                    "timeoffrequests");

        timeoffRequests.SetSnapshotAtUtc(snapshotTime);


        // =================================================
        // TIMEOFF REQUEST CATEGORIES
        // =================================================

        currentOperation =
            "GET timeoffrequests/categories";

        var categories = await SwipeclockHelper
                             .GetSwipeclockApiResult
                                 <ApiResponseTimeoffRequestCategories>(
                                     siteId,
                                     token,
                                     "timeoffrequests/categories")
                         ?? throw new InvalidOperationException(
                             $"Categories response is null for site {siteId}");

        categories.SetSnapshotAtUtc(snapshotTime);

        // Record the completion of this site-level data capture.
        capturedAtUtc = DateTimeOffset.UtcNow;

        Console.WriteLine(
            $"Site data captured at: {capturedAtUtc:O}");


        // =================================================
        // UPLOAD GROUPS
        // =================================================

        Console.WriteLine(
            $"Uploading data for site {siteId}");

        await UploadRecordsAsync(
            "groups",
            BigQueryRecordMapper.MapGroups(
                groups.Results));


        // =================================================
        // UPLOAD EMPLOYEES
        // =================================================

        await UploadRecordsAsync(
            "employees",
            BigQueryRecordMapper.MapEmployees(
                employees.Results));


        // =================================================
        // UPLOAD LOGINS
        // =================================================

        await UploadRecordsAsync(
            "logins",
            BigQueryRecordMapper.MapLogins(
                logins.Results));


        // =================================================
        // UPLOAD RULES
        // =================================================

        await UploadRecordsAsync(
            "rules",
            BigQueryRecordMapper.MapRules(
                rules.Results));


        // =================================================
        // UPLOAD TIMECARDS
        // =================================================

        await UploadRecordsAsync(
            "timecards",
            BigQueryRecordMapper.MapTimecards(
                timecards));


        // =================================================
        // UPLOAD TIMECARD DATES
        // =================================================

        await UploadRecordsAsync(
            "timecard_dates",
            BigQueryTimecardRecordMapper
                .MapTimecardDates(timecards));


        // =================================================
        // UPLOAD TIMECARD LINES
        // =================================================

        await UploadRecordsAsync(
            "timecard_lines",
            BigQueryTimecardRecordMapper
                .MapTimecardLines(timecards));


        // =================================================
        // UPLOAD TIMECARD LINE VARIABLES
        // =================================================

        await UploadRecordsAsync(
            "timecard_line_variables",
            BigQueryTimecardVariableMapper
                .MapTimecardLineVariables(timecards));


        // =================================================
        // UPLOAD TIMECARD LINE EDITS
        // =================================================

        await UploadRecordsAsync(
            "timecard_line_edits",
            BigQueryTimecardRecordMapper
                .MapTimecardLineEdits(timecards));


        // =================================================
        // UPLOAD TIMECARD LINE EDIT VARIABLES
        // =================================================

        await UploadRecordsAsync(
            "timecard_line_edit_variables",
            BigQueryTimecardVariableMapper
                .MapTimecardLineEditVariables(timecards));


        // =================================================
        // UPLOAD TIMECARD SUMMARY CATEGORIES
        // =================================================

        await UploadRecordsAsync(
            "timecard_summary_categories",
            BigQueryTimecardRecordMapper
                .MapTimecardSummaryCategories(timecards));


        // =================================================
        // UPLOAD TIMECARD NOTIFICATIONS
        // =================================================

        await UploadRecordsAsync(
            "timecard_notifications",
            BigQueryTimecardRecordMapper
                .MapTimecardNotifications(timecards));


        // =================================================
        // UPLOAD TIMECARD APPROVALS
        // =================================================

        await UploadRecordsAsync(
            "timecard_approvals",
            BigQueryTimecardApprovalMapper
                .MapTimecardApprovals(timecards));


        // =================================================
        // UPLOAD TIMECARD PUNCH STATUS
        // =================================================

        await UploadRecordsAsync(
            "timecard_punch_status",
            BigQueryRecordMapper
                .MapTimecardPunchStatus(punchStatus));


        // =================================================
        // UPLOAD TIMECARD SUMMARY
        // =================================================

        await UploadRecordsAsync(
            "timecard_summary",
            BigQueryRecordMapper
                .MapTimecardSummary(summary));


        // =================================================
        // UPLOAD TIMEOFF REQUESTS
        // =================================================

        await UploadRecordsAsync(
            "timeoff_requests",
            BigQueryRecordMapper.MapTimeoffRequests(
                timeoffRequests.Results));


        // =================================================
        // UPLOAD TIMEOFF REQUEST CATEGORIES
        // =================================================

        await UploadRecordsAsync(
            "timeoff_request_categories",
            BigQueryRecordMapper
                .MapTimeoffRequestCategories(categories));


        // =================================================
        // UPLOAD API RESPONSE METADATA
        // =================================================

        currentOperation = "MAP api_response_metadata";

        var metadata = BigQueryUploader.CollectMetadata(
            groups,
            rules,
            logins,
            employees,
            timecards,
            punchStatus,
            summary,
            timeoffRequests,
            categories);

        await UploadRecordsAsync(
            "api_response_metadata",
            metadata);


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

        successfulSites++;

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

        failedSites++;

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
        totalRecordsUploaded += recordsUploaded;
    }

    // Keep migration-level tracking outside the site failure handler.
    // A failed progress write must not turn a completed site into a failed site.
    if (i + 1 < sitesToProcess)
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