using System.Net.Http.Headers;
using Swipeclock;

// Swipeclock API SEE: https://twpapi.payrollservers.us/swagger/ui/index

// Retain any existing project-specific using statements.

// =========================================================
// LOAD SITE IDS FROM CSV
// =========================================================

var csvPath = Path.Combine(
    AppContext.BaseDirectory, "Swipeclock-Sites.csv");

var siteIds = CsvHelper.GetSiteIdsFromCsv(csvPath);

if (siteIds.Count == 0)
{
    throw new InvalidOperationException(
        $"No site IDs were found in '{csvPath}'.");
}


Console.WriteLine($"Loaded {siteIds.Count:N0} site IDs.");

// =========================================================
// INITIALIZE BIGQUERY CLIENT
// =========================================================

using var bigQueryClient =
    await BigQueryHelper.CreateClientAsync();

// =========================================================
// INITIALIZE BIGQUERY TABLES
// =========================================================

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "groups", BigQuerySchemas.Groups());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "rules", BigQuerySchemas.Rules());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "logins", BigQuerySchemas.Logins());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "employees", BigQuerySchemas.Employees());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "timecards", BigQuerySchemas.Timecards());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "timecard_punch_status",
    BigQuerySchemas.TimecardPunchStatus());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "timecard_summary",
    BigQuerySchemas.TimecardSummary());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "timeoff_requests",
    BigQuerySchemas.TimeoffRequests());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "timeoff_request_categories",
    BigQuerySchemas.TimeoffRequestCategories());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "api_response_metadata",
    BigQuerySchemas.ApiResponseMetadata());

await BigQueryHelper.EnsureTableExistsAsync(
    bigQueryClient, "ingestion_runs",
    BigQuerySchemas.IngestionRuns());

// =========================================================
// INITIALIZE MIGRATION RUN
// =========================================================

DateTimeOffset snapshotTime = DateTimeOffset.UtcNow;
Guid runId = Guid.NewGuid();

Console.WriteLine($"Migration Run ID: {runId}");

bool testMode = true;

int sitesToProcess = testMode
    ? Math.Min(1, siteIds.Count)
    : siteIds.Count;

int successfulSites = 0;
int failedSites = 0;

long totalRecordsUploaded = 0;

// =========================================================
// PROCESS SITES
// =========================================================

for (int i = 0; i < sitesToProcess; i++)
{
    string siteId = siteIds[i];

    DateTimeOffset siteStartedAt = DateTimeOffset.UtcNow;

    string currentOperation = "RECORD RUNNING";
    long recordsUploaded = 0;

    Console.WriteLine();
    Console.WriteLine(
        $"Processing site {siteId} ({i + 1}/{sitesToProcess})");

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
            "RUNNING");

        // =================================================
        // RETRIEVE API TOKEN
        // =================================================

        currentOperation = "GET API token";

        string token =
            await SwipeclockHelper.GetSwipeclockApiToken(siteId);

        // =================================================
        // GROUPS
        // =================================================

        currentOperation = "GET groups";

        var groups = await SwipeclockHelper
                         .GetSwipeclockApiResult<Groups>(
                             siteId, token, "groups")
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
                    siteId, token, "employees");

        employees.SetSnapshotAtUtc(snapshotTime);

        // =================================================
        // LOGINS
        // =================================================

        currentOperation = "GET logins";

        var logins = await SwipeclockHelper
            .GetSwipeclockApiPagedResult
                <ApiResponseLogins, Login>(
                    siteId, token, "logins");

        logins.SetSnapshotAtUtc(snapshotTime);

        // =================================================
        // RULES
        // =================================================

        currentOperation = "GET rules";

        var rules = await SwipeclockHelper
                        .GetSwipeclockApiResult<ApiResponseRules>(
                            siteId, token, "rules")
                    ?? throw new InvalidOperationException(
                        $"Rules response is null for site {siteId}");

        rules.SetSnapshotAtUtc(snapshotTime);

        // =================================================
        // TIMECARDS
        // =================================================

        currentOperation = "GET timecards";

        var timecards = await SwipeclockHelper
                            .GetSwipeclockApiResult<ApiResponseTimecards>(
                                siteId, token, "timecards")
                        ?? throw new InvalidOperationException(
                            $"Timecards response is null for site {siteId}");

        timecards.SetSnapshotAtUtc(snapshotTime);

        // =================================================
        // TIMECARD PUNCH STATUS
        // =================================================

        currentOperation = "GET timecards/punchstatus";

        var punchStatus = await SwipeclockHelper
                              .GetSwipeclockApiResult<ApiResponseTimecardPunchStatus>(
                                  siteId, token, "timecards/punchstatus")
                          ?? throw new InvalidOperationException(
                              $"Punch status response is null for site {siteId}");

        punchStatus.SetSnapshotAtUtc(snapshotTime);

        // =================================================
        // TIMECARD SUMMARY
        // =================================================

        currentOperation = "GET timecards/summary";

        var summary = await SwipeclockHelper
                          .GetSwipeclockApiResult<ApiResponseTimecardSummary>(
                              siteId, token, "timecards/summary")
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
                    siteId, token, "timeoffrequests");

        timeoffRequests.SetSnapshotAtUtc(snapshotTime);

        // =================================================
        // TIMEOFF REQUEST CATEGORIES
        // =================================================

        currentOperation = "GET timeoffrequests/categories";

        var categories = await SwipeclockHelper
                             .GetSwipeclockApiResult
                                 <ApiResponseTimeoffRequestCategories>(
                                     siteId, token, "timeoffrequests/categories")
                         ?? throw new InvalidOperationException(
                             $"Categories response is null for site {siteId}");

        categories.SetSnapshotAtUtc(snapshotTime);

        // =================================================
        // UPLOAD GROUPS
        // =================================================

        Console.WriteLine($"Uploading data for site {siteId}");

        currentOperation = "UPLOAD groups";

        await BigQueryUploader.UploadGroupsAsync(
            bigQueryClient, groups);

        recordsUploaded += groups.Results.Count;

        // =================================================
        // UPLOAD EMPLOYEES
        // =================================================

        currentOperation = "UPLOAD employees";

        await BigQueryUploader.UploadEmployeesAsync(
            bigQueryClient, employees);

        recordsUploaded += employees.Results.Count;

        // =================================================
        // UPLOAD LOGINS
        // =================================================

        currentOperation = "UPLOAD logins";

        await BigQueryUploader.UploadLoginsAsync(
            bigQueryClient, logins);

        recordsUploaded += logins.Results.Count;

        // =================================================
        // UPLOAD RULES
        // =================================================

        currentOperation = "UPLOAD rules";

        await BigQueryUploader.UploadRulesAsync(
            bigQueryClient, rules);

        recordsUploaded += rules.Results.Count;

        // =================================================
        // UPLOAD TIMECARDS
        // =================================================

        currentOperation = "UPLOAD timecards";

        await BigQueryUploader.UploadTimecardsAsync(
            bigQueryClient, timecards);

        recordsUploaded += timecards.TimeCards.Count;

        // =================================================
        // UPLOAD TIMECARD PUNCH STATUS
        // =================================================

        currentOperation = "UPLOAD timecard_punch_status";

        await BigQueryUploader.UploadTimecardPunchStatusAsync(
            bigQueryClient, punchStatus);

        recordsUploaded += 1;

        // =================================================
        // UPLOAD TIMECARD SUMMARY
        // =================================================

        currentOperation = "UPLOAD timecard_summary";

        await BigQueryUploader.UploadTimecardSummaryAsync(
            bigQueryClient, summary);

        recordsUploaded += summary.TimeCards.Count;

        // =================================================
        // UPLOAD TIMEOFF REQUESTS
        // =================================================

        currentOperation = "UPLOAD timeoff_requests";

        await BigQueryUploader.UploadTimeoffRequestsAsync(
            bigQueryClient, timeoffRequests);

        recordsUploaded += timeoffRequests.Results.Count;

        // =================================================
        // UPLOAD TIMEOFF REQUEST CATEGORIES
        // =================================================

        currentOperation = "UPLOAD timeoff_request_categories";

        await BigQueryUploader.UploadTimeoffRequestCategoriesAsync(
            bigQueryClient, categories);

        recordsUploaded += categories.Results.Count;

        // =================================================
        // UPLOAD API RESPONSE METADATA
        // =================================================

        currentOperation = "UPLOAD api_response_metadata";

        var metadata = BigQueryUploader.CollectMetadata(
            groups,
            rules,
            logins,
            employees,
            timecards,
            punchStatus,
            summary,
            timeoffRequests,
            categories).ToList();

        await BigQueryUploader.UploadMetadataAsync(
            bigQueryClient, metadata);

        recordsUploaded += metadata.Count;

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
            recordsUploaded: recordsUploaded);

        successfulSites++;

        Console.WriteLine($"Completed site {siteId}");
        Console.WriteLine($"Records uploaded: {recordsUploaded:N0}");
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
            $"Records uploaded before failure: {recordsUploaded:N0}");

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
                recordsUploaded: recordsUploaded);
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
}

// =========================================================
// MIGRATION SUMMARY
// =========================================================

Console.WriteLine();
Console.WriteLine("========================================");
Console.WriteLine("SWIPECLOCK MIGRATION SUMMARY");
Console.WriteLine("========================================");
Console.WriteLine($"Run ID: {runId}");
Console.WriteLine($"Snapshot timestamp: {snapshotTime:O}");
Console.WriteLine($"Test mode: {testMode}");
Console.WriteLine($"Available sites: {siteIds.Count:N0}");
Console.WriteLine($"Sites processed: {sitesToProcess:N0}");
Console.WriteLine($"Successful sites: {successfulSites:N0}");
Console.WriteLine($"Failed sites: {failedSites:N0}");
Console.WriteLine($"Total records uploaded: {totalRecordsUploaded:N0}");
Console.WriteLine(
    $"Duration: {DateTimeOffset.UtcNow - snapshotTime}");
Console.WriteLine("========================================");

Environment.ExitCode = failedSites > 0 ? 1 : 0;