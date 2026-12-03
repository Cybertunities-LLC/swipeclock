using System.Net.Http.Headers;
using Swipeclock;

// Swipeclock API SEE: https://twpapi.payrollservers.us/swagger/ui/index

// Create BigQuery tables if they don't already exist

using var bigQueryClient = await BigQueryHelper.CreateClientAsync();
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

// TEMP:
return;

// Parse Site IDs
var csvPath = Path.Combine(AppContext.BaseDirectory, "Swipeclock-Sites.csv");

var siteIds = CsvHelper.GetSiteIdsFromCsv(csvPath);

if (siteIds.Count == 0)
{
    throw new InvalidOperationException($"No site IDs were found in '{csvPath}'.");
}

DateTimeOffset snapshotTime = DateTimeOffset.UtcNow;

using var client = new HttpClient();

// NOTE: API calls to get Swipeclock accruals, bulletins, payroll activities return a 404 error
// NOTE: Schedules returns all blanks
// NOTE: Timeoff request schema does not appear to return anything useful
for (int i = 0; i < siteIds.Count; i++)
{
    string token = await SwipeclockHelper.GetSwipeclockApiToken(siteIds[i]);

    // get groups
    var groups = await SwipeclockHelper.GetSwipeclockApiResult<Groups>(siteIds[i], token, "groups");
    groups?.SetSnapshotAtUtc(snapshotTime);

    // get employees
    var employees =
        await SwipeclockHelper.GetSwipeclockApiPagedResult
            <ApiResponseBaseEmployee, Employee>(siteIds[i], token, "employees");
    employees?.SetSnapshotAtUtc(snapshotTime);

    // get logins
    var logins =
        await SwipeclockHelper.GetSwipeclockApiPagedResult
            <ApiResponseLogins, Login>(siteIds[i], token, "logins");
    logins?.SetSnapshotAtUtc(snapshotTime);

    // get rules
    var rules = await SwipeclockHelper.GetSwipeclockApiResult<ApiResponseRules>(siteIds[i], token, "rules");
    rules?.SetSnapshotAtUtc(snapshotTime);

    // get timecards
    var timecards = await SwipeclockHelper.GetSwipeclockApiResult<ApiResponseTimecards>(siteIds[i], token, "timecards");
    timecards?.SetSnapshotAtUtc(snapshotTime);

    // timecard punch status
    var timecardPunchStatus =
        await SwipeclockHelper.GetSwipeclockApiResult<ApiResponseTimecardPunchStatus>(siteIds[i], token,
            "timecards/punchstatus");
    timecardPunchStatus?.SetSnapshotAtUtc(snapshotTime);

    // timecard summary
    var timecardSummary =
        await SwipeclockHelper.GetSwipeclockApiResult<ApiResponseTimecardSummary>(siteIds[i], token,
            "timecards/summary");
    timecardSummary?.SetSnapshotAtUtc(snapshotTime);

    // get timeoff requests
    var timeoffRequests =
        await SwipeclockHelper.GetSwipeclockApiResult<ApiResponseTimeoffRequests>(siteIds[i], token, "timeoffrequests");
    timeoffRequests?.SetSnapshotAtUtc(snapshotTime);

    // timeoff request categories
    var timeoffRequestCategories =
        await SwipeclockHelper.GetSwipeclockApiResult<ApiResponseTimeoffRequestCategories>(siteIds[i], token,
            "timeoffrequests/categories");
    timeoffRequestCategories?.SetSnapshotAtUtc(snapshotTime);

    // TODO: push data to Big Query
}