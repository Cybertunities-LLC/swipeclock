using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

// Diagnostic only: GET requests, no BigQuery writes, no response bodies printed.
public static class SwipeclockEndpointProbe
{
    private const string Host = "https://twpapi.payrollservers.us";

    private sealed record ProbeRoute(string Name, string Path, bool Paged = false,
        bool DateRange = false, bool AsOfDate = false);

    private static readonly ProbeRoute[] Routes =
    {
        new("Accrual balances", "accruals", Paged: true, AsOfDate: true),
        new("Accrual activity", "accruals/activity", Paged: true, DateRange: true),
        new("Accrual schema", "accruals/schema"),
        new("Employee bulletins", "employee/bulletins", Paged: true, DateRange: true),
        new("Bulletin schema", "employee/bulletins/schema"),
        new("Payroll activities", "payrollactivities"),
        new("Payroll schema", "payrollactivities/schema"),
        new("Integrated scheduling rules", "rules/integratedscheduling"),
        new("WFH accrual rules", "rules/wfhaccruals"),
        new("Schedules", "schedules"),
        new("Time-off schema", "timeoffrequests/schema")
    };

    private sealed record ProbeResult(string Site, string Endpoint, string Status,
        long Milliseconds, string Shape, int? FirstPageItems, string Note);

    public static async Task RunAsync()
    {
        
        var csvPath = Path.Combine(
            AppContext.BaseDirectory,
            "Swipeclock-Sites.csv");
        
// =========================================================
// LOAD SITE IDS FROM CSV
// =========================================================

        // string[] sites = File.ReadAllLines(csvPath)
        //     .Skip(1) // Skip CSV header
        //     .Select(line => line.Split(','))
        //     .Where(columns => columns.Length > 9)
        //     .Select(columns => columns[9].Trim().Trim('"'))
        //     .Where(id =>
        //         !string.IsNullOrWhiteSpace(id) &&
        //         id.All(char.IsDigit))
        //     .Distinct(StringComparer.Ordinal)
        //     .Take(15)
        //     .ToArray();
        
        // string[] sites = { "105495", "118552", "134683", "129121" };
        string[] sites = { "118552" };
        var results = new List<ProbeResult>();
        DateTime today = DateTime.UtcNow.Date;
        string start = today.AddDays(-30).ToString("yyyy-MM-dd");
        string end = today.ToString("yyyy-MM-dd");

        Console.WriteLine("SWIPECLOCK OPTIONAL GET ENDPOINT PROBE");
        Console.WriteLine("Read-only; one request per endpoint per site; first page only.");

        // Sequential on purpose. Existing SwipeclockHelper handles retries,
        // request timeout, and global API rate-limit cooldown.
        foreach (string site in sites)
        {
            string token;
            try
            {
                token = await SwipeclockHelper.GetSwipeclockApiToken(site);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Site {site}: TOKEN ERROR {SafeError(ex)}");
                continue;
            }

            foreach (ProbeRoute route in Routes)
            {
                var query = new Dictionary<string, string>();
                if (route.Paged)
                {
                    query["page"] = "1";
                    query["pageSize"] = "50";
                }
                if (route.DateRange)
                {
                    query["startDate"] = start;
                    query["endDate"] = end;
                }
                if (route.AsOfDate)
                    query["asOfDate"] = end;

                string url = $"{Host}/api/{Uri.EscapeDataString(site)}/{route.Path}";
                var watch = Stopwatch.StartNew();
                try
                {
                    string json = await SwipeclockHelper.HttpGetAsync(url, query, token);
                    watch.Stop();
                    var (shape, items, note) = InspectJson(json);
                    results.Add(new(site, route.Path, "200", watch.ElapsedMilliseconds,
                        shape, items, note));
                }
                catch (HttpRequestException ex)
                {
                    watch.Stop();
                    string status = ex.StatusCode.HasValue
                        ? ((int)ex.StatusCode.Value).ToString() : "NETWORK";
                    results.Add(new(site, route.Path, status, watch.ElapsedMilliseconds,
                        "-", null, SafeError(ex)));
                }
                catch (Exception ex)
                {
                    watch.Stop();
                    results.Add(new(site, route.Path, "ERROR", watch.ElapsedMilliseconds,
                        "-", null, SafeError(ex)));
                }
            }
        }

        Console.WriteLine();
        Console.WriteLine("SITE     HTTP     MS     ITEMS  ENDPOINT  RESPONSE SHAPE / NOTE");
        foreach (ProbeResult r in results)
            Console.WriteLine($"{r.Site,-8} {r.Status,-7} {r.Milliseconds,6} " +
                $"{(r.FirstPageItems?.ToString() ?? "?"),6}  {r.Endpoint}  {r.Shape} {r.Note}");

        Console.WriteLine();
        Console.WriteLine("Not probed: timeoffrequests/{id}, " +
            "timeoffrequests/department/{id}, timeoffrequests/supervisor/{loginId}.");
        Console.WriteLine("These require real request, department, or login IDs; " +
            "do not substitute arbitrary values.");
        Console.WriteLine("Existing endpoints timeoffrequests and " +
            "timeoffrequests/categories were not re-probed.");
        Console.WriteLine("A 200 result confirms only this first-page request. " +
            "Pagination and full historical coverage require separate testing.");
    }

    private static (string Shape, int? Items, string Note) InspectJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return ("empty body", 0, "");
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Array)
                return ("array", root.GetArrayLength(), "");
            if (root.ValueKind != JsonValueKind.Object)
                return (root.ValueKind.ToString(), null, "");

            string[] candidateNames = { "Results", "results", "Items", "items", "Data", "data" };
            foreach (string name in candidateNames)
                if (root.TryGetProperty(name, out JsonElement value) &&
                    value.ValueKind == JsonValueKind.Array)
                    return ("object/" + name, value.GetArrayLength(), PaginationHint(root));

            string keys = string.Join(",", root.EnumerateObject().Take(8).Select(p => p.Name));
            return ("object", null, "keys=" + keys);
        }
        catch (JsonException)
        {
            return ("non-JSON", null, "");
        }
    }

    private static string PaginationHint(JsonElement root)
    {
        foreach (string name in new[] { "NextPageLink", "nextPageLink", "next", "Next" })
            if (root.TryGetProperty(name, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(value.GetString()))
                return "next-page-present";
        return "pagination-not-confirmed";
    }

    private static string SafeError(Exception ex)
    {
        // Do not log exception messages, which could contain URLs or query values.
        return ex.GetType().Name;
    }
}
