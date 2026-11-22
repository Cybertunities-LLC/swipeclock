using System.Net.Http.Headers;
using Swipeclock;

// SEE: https://twpapi.payrollservers.us/swagger/ui/index

using var client = new HttpClient();

// Parse Site IDs
var csvPath = Path.Combine( AppContext.BaseDirectory, "Swipeclock-Sites.csv" );

var siteIds = CsvHelper.GetSiteIdsFromCsv(csvPath);

if (siteIds.Count == 0)
{
    throw new InvalidOperationException($"No site IDs were found in '{csvPath}'.");
}

for (int i = 0; i < siteIds.Count; i++)
{
    string token = await SwipeclockHelper.GetSwipeclockApiToken(siteIds[i]);
    
    // TODO: get accruals
    // TODO: why is this returning a 400
    // var accruals = await SwipeclockHelper.GetSwipeclockApiResult(siteIds[i], token, "accruals");
    // Console.WriteLine(accruals);
    
    // TODO: get groups
    // TODO: finish this by serializing it to a class
    var groups = await SwipeclockHelper.GetSwipeclockApiResult(siteIds[i], token, "groups");
    Console.WriteLine(groups);

    // TODO: get accrual activity

    // TODO: get accrual schema

    // get employees
    ApiResponseEmployee? employees = await SwipeclockHelper.GetSwipeclockApiResult<ApiResponseEmployee>(siteIds[i], token, "employees");

    // TODO: get timecards

    // TODO: get timecard punch status

    // TODO: get timecard summary

    // TODO: get time off requests

    // TODO: get Payroll Activities

    // TODO: get Payroll Activities Schemas

    // TODO: get rules

    // TODO: get integrated scheduling rule

    // TODO: Get WFH Accrual Rules

    // TODO: get logins

    // TODO: get schedules

    // TODO: ensure I got timecard approval info

    // TODO: anything else ?

    // TODO: repeat for each employee

    // TODO: push data to Big Query
}