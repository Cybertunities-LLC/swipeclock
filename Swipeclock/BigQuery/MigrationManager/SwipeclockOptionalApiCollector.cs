using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

// Optional API capture. Does not write to BigQuery; caller stages returned records.
// Historical windows must be supplied explicitly. No arbitrary 30-day cutoff.
public static class SwipeclockOptionalApiCollector
{
    private const string Host = "https://twpapi.payrollservers.us";
    private const int PageSize = 100;
    private const int MaxPagesPerWindow = 10000;

    private sealed record Route(string Path, bool Paged = false,
        bool DateRange = false, bool AsOfDate = false);

    // Integrated scheduling and the existing time-off endpoints are handled elsewhere.
    // Schema endpoints and payrollactivities are not business records.
    private static readonly Route[] Routes =
    {
        new("accruals", Paged: true, AsOfDate: true),
        new("accruals/activity", Paged: true, DateRange: true),
        new("employee/bulletins", Paged: true, DateRange: true),
        new("rules/wfhaccruals"),
        new("schedules")
    };

    public static async Task<IReadOnlyList<object>> CollectAsync(
        string siteId, string token, DateOnly historicalStart,
        DateOnly historicalEnd, DateTime snapshotAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (historicalStart > historicalEnd)
            throw new ArgumentException("Historical start must not exceed end.");

        var records = new List<object>();
        foreach (Route route in Routes)
        {
            // Accrual balance is a point-in-time snapshot; activity and bulletins
            // are windowed. Additional as-of snapshots require a separate policy.
            var windows = route.DateRange
                ? MonthWindows(historicalStart, historicalEnd)
                : new List<(DateOnly Start, DateOnly End)>
                    { (historicalStart, historicalEnd) };

            foreach (var window in windows)
            {
                var query = new Dictionary<string, string>();
                if (route.DateRange)
                {
                    query["startDate"] = window.Start.ToString("yyyy-MM-dd");
                    query["endDate"] = window.End.ToString("yyyy-MM-dd");
                }
                if (route.AsOfDate)
                    query["asOfDate"] = historicalEnd.ToString("yyyy-MM-dd");
                if (route.Paged)
                {
                    query["page"] = "1";
                    query["pageSize"] = PageSize.ToString();
                }

                string baseUrl = $"{Host}/api/{Uri.EscapeDataString(siteId)}/{route.Path}";
                string url = baseUrl;
                var visited = new HashSet<string>(StringComparer.Ordinal);
                int page = 1;
                while (true)
                {
                    if (page > MaxPagesPerWindow)
                        throw new InvalidOperationException($"Pagination limit reached: {route.Path}");
                    string visitKey = url + "?" + string.Join("&", query.OrderBy(x => x.Key)
                        .Select(x => Uri.EscapeDataString(x.Key) + "=" + Uri.EscapeDataString(x.Value)));
                    if (!visited.Add(visitKey))
                        throw new InvalidOperationException($"Repeated page: {route.Path}");

                    string json;
                    try
                    {
                        json = await SwipeclockHelper.HttpGetAsync(url, query, token);
                    }
                    catch (HttpRequestException ex) when (
                        ex.StatusCode == HttpStatusCode.NotFound ||
                        (ex.StatusCode == HttpStatusCode.BadRequest &&
                         route.Path.StartsWith("accruals", StringComparison.Ordinal)))
                    {
                        // 400 is NOT proof of missing accrual categories. Report
                        // it explicitly rather than silently treating as empty.
                        Console.Error.WriteLine($"Optional endpoint unavailable: site={siteId} " +
                            $"endpoint={route.Path} HTTP={(int)ex.StatusCode.Value}");
                        break;
                    }

                    using JsonDocument doc = JsonDocument.Parse(json);
                    JsonElement root = doc.RootElement;
                    JsonElement payload = root;
                    bool hasArray = root.ValueKind == JsonValueKind.Array;
                    if (root.ValueKind == JsonValueKind.Object)
                    {
                        foreach (string key in new[] { "Results", "results", "Items", "items", "Data", "data" })
                        {
                            if (root.TryGetProperty(key, out JsonElement candidate) &&
                                candidate.ValueKind == JsonValueKind.Array)
                            {
                                payload = candidate;
                                hasArray = true;
                                break;
                            }
                        }
                    }
                    int count = hasArray ? payload.GetArrayLength() :
                        root.ValueKind == JsonValueKind.Null ? 0 : 1;
                    if (count > 0)
                    {
                        // Serialize JSON as a nested element, not an escaped string.
                        records.Add(new Dictionary<string, object?>
                        {
                            ["SiteId"] = siteId,
                            ["SnapshotAtUtc"] = snapshotAtUtc.ToUniversalTime().ToString("O"),
                            ["Endpoint"] = route.Path,
                            ["RequestParameters"] = JsonSerializer.SerializeToElement(query),
                            ["ResponseData"] = root.Clone(),
                            ["PageNumber"] = page,
                            ["RecordCount"] = count
                        });
                    }

                    if (!route.Paged) break;
                    string? next = NextPage(root);
                    if (!string.IsNullOrWhiteSpace(next))
                    {
                        Uri nextUri = new(new Uri(baseUrl), next);
                        if (nextUri.Scheme != Uri.UriSchemeHttps ||
                            !string.Equals(nextUri.Host, "twpapi.payrollservers.us", StringComparison.OrdinalIgnoreCase) ||
                            !nextUri.AbsolutePath.Equals(new Uri(baseUrl).AbsolutePath, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("Unsafe pagination URL.");
                        url = nextUri.GetLeftPart(UriPartial.Path);
                        query = ParseQuery(nextUri.Query);
                        page++;
                        continue;
                    }

                    // When metadata is absent, only a short page proves the end
                    // under conventional page-size semantics. Full pages are
                    // ambiguous: fail closed rather than silently lose data.
                    if (count >= PageSize)
                        throw new InvalidOperationException(
                            $"Pagination unverified for {route.Path}, site {siteId}, page {page}.");
                    break;
                }
            }
        }
        return records;
    }

    private static string? NextPage(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        foreach (string key in new[] { "NextPageLink", "nextPageLink", "next", "Next" })
            if (root.TryGetProperty(key, out JsonElement v) &&
                v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString()))
                return v.GetString();
        return null;
    }

    private static Dictionary<string, string> ParseQuery(string raw)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in raw.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=', 2);
            result[Uri.UnescapeDataString(parts[0])] =
                parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : "";
        }
        return result;
    }

    private static List<(DateOnly Start, DateOnly End)> MonthWindows(DateOnly start, DateOnly end)
    {
        var windows = new List<(DateOnly, DateOnly)>();
        DateOnly cursor = start;
        while (cursor <= end)
        {
            DateOnly monthEnd = new(cursor.Year, cursor.Month,
                DateTime.DaysInMonth(cursor.Year, cursor.Month));
            DateOnly stop = monthEnd < end ? monthEnd : end;
            windows.Add((cursor, stop));
            if (stop == DateOnly.MaxValue) break;
            cursor = stop.AddDays(1);
        }
        return windows;
    }
}
