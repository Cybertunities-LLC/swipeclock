using System.Net.Http.Headers;
using Swipeclock;

// SEE: https://twpapi.payrollservers.us/swagger/ui/index

using var client = new HttpClient();

// Parse Site IDs
var csvPath = Path.Combine(AppContext.BaseDirectory, "Swipeclock-Sites.csv");

var siteIds = CsvHelper.GetSiteIdsFromCsv(csvPath);

if (siteIds.Count == 0)
{
    throw new InvalidOperationException($"No site IDs were found in '{csvPath}'.");
}

DateTimeOffset snapshotTime = DateTimeOffset.UtcNow;

// NOTE: API calls to get Swipeclock accruals, bulletins, payroll activities return a 404 error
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

    // TODO: get integrated scheduling rule

    // TODO: Get WFH Accrual Rules

    // TODO: get timecards

    // TODO: get timecard punch status

    // TODO: get timecard summary

    // TODO: get time off requests

    // TODO: get schedules

    // TODO: ensure I got timecard approval info

    // TODO: anything else ?

    // TODO: repeat for each employee

    // TODO: push data to Big Query
}