using System.Net;
using System.Net.Http;
using System.Text.Json;

// Captures every optional endpoint with explicit coverage evidence.
// Date-range endpoints are traversed from the 1999 API boundary in
// bounded monthly windows; snapshot-only endpoints are never presented
// as historical data.
public static class SwipeclockOptionalApiCollector
{
    private const string Host = "https://twpapi.payrollservers.us";
    private const int PageSize = 100;
    private const int MaxPagesPerWindow = 10000;

    private enum CoverageMode
    {
        HistoricalDateRange,
        AsOfSnapshot,
        CurrentSnapshot
    }

    private sealed record Route(
        string Path,
        CoverageMode Coverage,
        bool Paged = false);

    private static readonly Route[] Routes =
    {
        new("accruals", CoverageMode.AsOfSnapshot, Paged: true),
        new("accruals/activity", CoverageMode.HistoricalDateRange, Paged: true),
        new("employee/bulletins", CoverageMode.HistoricalDateRange, Paged: true),
        new("rules/wfhaccruals", CoverageMode.CurrentSnapshot),
        new("schedules", CoverageMode.CurrentSnapshot)
    };

    public static async Task<IReadOnlyList<object>> CollectAsync(
        string siteId,
        string token,
        DateOnly historicalStart,
        DateOnly historicalEnd,
        DateTime snapshotAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (historicalStart < SwipeclockHistoricalPolicy.EarliestSupportedDate)
            throw new ArgumentOutOfRangeException(
                nameof(historicalStart),
                $"Optional history cannot begin before " +
                $"{SwipeclockHistoricalPolicy.EarliestSupportedDate:yyyy-MM-dd}.");
        if (historicalStart > historicalEnd)
            throw new ArgumentException("Historical start must not exceed end.");

        var records = new List<object>();
        foreach (Route route in Routes)
        {
            IReadOnlyList<(DateOnly Start, DateOnly End)> windows =
                route.Coverage == CoverageMode.HistoricalDateRange
                    ? MonthWindows(historicalStart, historicalEnd)
                    : new[] { (historicalStart, historicalEnd) };

            bool available = true;
            int pagesRetrieved = 0;
            long recordsRetrieved = 0;

            foreach ((DateOnly start, DateOnly end) in windows)
            {
                var query = new Dictionary<string, string>(StringComparer.Ordinal);
                if (route.Coverage == CoverageMode.HistoricalDateRange)
                {
                    query["startDate"] = start.ToString("yyyy-MM-dd");
                    query["endDate"] = end.ToString("yyyy-MM-dd");
                }
                else if (route.Coverage == CoverageMode.AsOfSnapshot)
                {
                    query["asOfDate"] = historicalEnd.ToString("yyyy-MM-dd");
                }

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
                        throw new InvalidOperationException(
                            $"Pagination limit reached for {route.Path}.");

                    string visitKey = url + "?" + string.Join(
                        "&",
                        query.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                            .Select(pair => Uri.EscapeDataString(pair.Key) + "=" +
                                            Uri.EscapeDataString(pair.Value)));
                    if (!visited.Add(visitKey))
                        throw new InvalidOperationException(
                            $"Repeated optional API page for {route.Path}.");

                    string json;
                    try
                    {
                        json = await SwipeclockHelper.HttpGetAsync(url, query, token);
                    }
                    catch (HttpRequestException ex) when (
                        ex.StatusCode == HttpStatusCode.NotFound &&
                        pagesRetrieved == 0)
                    {
                        available = false;
                        break;
                    }
                    catch (HttpRequestException ex) when (
                        ex.StatusCode == HttpStatusCode.BadRequest &&
                        pagesRetrieved == 0 &&
                        (
                            string.Equals(
                                route.Path,
                                "accruals",
                                StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(
                                route.Path,
                                "accruals/activity",
                                StringComparison.OrdinalIgnoreCase)
                        ) &&
                        string.Equals(
                            ex.Data["SwipeclockErrorCode"] as string,
                            "ACCRUAL_CATEGORIES_NOT_CONFIGURED",
                            StringComparison.Ordinal))
                    {
                        Console.WriteLine(
                            $"Optional accrual endpoint unavailable: " +
                            $"site={siteId}, endpoint={route.Path}, " +
                            "reason=no accrual categories configured.");

                        available = false;
                        break;
                    }

                    using JsonDocument document = JsonDocument.Parse(json);
                    JsonElement root = document.RootElement;
                    JsonElement payload = FindPayload(root, out bool hasArray);
                    if (route.Paged && !hasArray)
                        throw new InvalidOperationException(
                            $"Paged optional endpoint {route.Path} returned " +
                            "no recognizable result array.");
                    int count = hasArray
                        ? payload.GetArrayLength()
                        : root.ValueKind == JsonValueKind.Null ? 0 : 1;

                    records.Add(CreateResponseRecord(
                        siteId,
                        snapshotAtUtc,
                        route.Path,
                        query,
                        root.Clone(),
                        page,
                        count));
                    pagesRetrieved++;
                    recordsRetrieved = checked(recordsRetrieved + count);

                    if (!route.Paged)
                        break;

                    string? next = NextPage(root);
                    if (!string.IsNullOrWhiteSpace(next))
                    {
                        Uri nextUri = new(new Uri(baseUrl), next);
                        ValidateNextPage(baseUrl, nextUri);
                        url = nextUri.GetLeftPart(UriPartial.Path);
                        query = ParseQuery(nextUri.Query);
                        page++;
                        continue;
                    }

                    // A short page is the only safe terminal signal when
                    // the service omits explicit next-page metadata.
                    if (count >= PageSize)
                        throw new InvalidOperationException(
                            $"Pagination is unverified for {route.Path}, " +
                            $"site {siteId}, page {page}.");
                    break;
                }

                if (!available)
                    break;
            }

            object coverage = new
            {
                Kind = "Coverage",
                Endpoint = route.Path,
                Availability = available ? "Available" : "NotAvailable",
                CoverageMode = route.Coverage.ToString(),
                CoverageStartDate = route.Coverage == CoverageMode.HistoricalDateRange
                    ? historicalStart.ToString("yyyy-MM-dd") : null,
                CoverageEndDate = route.Coverage == CoverageMode.HistoricalDateRange
                    ? historicalEnd.ToString("yyyy-MM-dd") : null,
                AsOfDate = route.Coverage == CoverageMode.AsOfSnapshot
                    ? historicalEnd.ToString("yyyy-MM-dd") : null,
                PagesRetrieved = pagesRetrieved,
                RecordsRetrieved = recordsRetrieved,
                Complete = true
            };

            records.Add(CreateResponseRecord(
                siteId,
                snapshotAtUtc,
                route.Path + "#coverage",
                new Dictionary<string, string>(),
                JsonSerializer.SerializeToElement(coverage),
                pageNumber: 0,
                recordCount: 0));
        }

        return records.AsReadOnly();
    }

    private static object CreateResponseRecord(
        string siteId,
        DateTime snapshotAtUtc,
        string endpoint,
        IReadOnlyDictionary<string, string> query,
        JsonElement response,
        int pageNumber,
        int recordCount) =>
        new Dictionary<string, object?>
        {
            ["SiteId"] = siteId,
            ["SnapshotAtUtc"] = snapshotAtUtc.ToUniversalTime().ToString("O"),
            ["Endpoint"] = endpoint,
            ["RequestParameters"] = JsonSerializer.SerializeToElement(query),
            ["ResponseData"] = response,
            ["PageNumber"] = pageNumber,
            ["RecordCount"] = recordCount
        };

    private static JsonElement FindPayload(JsonElement root, out bool hasArray)
    {
        hasArray = root.ValueKind == JsonValueKind.Array;
        if (hasArray)
            return root;

        if (root.ValueKind == JsonValueKind.Object)
        {
            foreach (string key in new[] { "Results", "results", "Items", "items", "Data", "data" })
            {
                if (root.TryGetProperty(key, out JsonElement candidate) &&
                    candidate.ValueKind == JsonValueKind.Array)
                {
                    hasArray = true;
                    return candidate;
                }
            }
        }

        return root;
    }

    private static string? NextPage(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return null;
        foreach (string key in new[] { "NextPageLink", "nextPageLink", "next", "Next" })
        {
            if (root.TryGetProperty(key, out JsonElement value) &&
                value.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(value.GetString()))
                return value.GetString();
        }
        return null;
    }

    private static void ValidateNextPage(string baseUrl, Uri nextUri)
    {
        Uri expected = new(baseUrl);
        if (nextUri.Scheme != Uri.UriSchemeHttps ||
            !string.Equals(nextUri.Host, expected.Host, StringComparison.OrdinalIgnoreCase) ||
            !nextUri.AbsolutePath.Equals(expected.AbsolutePath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unsafe optional API pagination URL.");
    }

    private static Dictionary<string, string> ParseQuery(string raw)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string pair in raw.TrimStart('?')
                     .Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] parts = pair.Split('=', 2);
            result[Uri.UnescapeDataString(parts[0])] =
                parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : "";
        }
        return result;
    }

    private static IReadOnlyList<(DateOnly Start, DateOnly End)> MonthWindows(
        DateOnly start,
        DateOnly end)
    {
        var windows = new List<(DateOnly, DateOnly)>();
        DateOnly cursor = start;
        while (cursor <= end)
        {
            DateOnly monthEnd = new(
                cursor.Year,
                cursor.Month,
                DateTime.DaysInMonth(cursor.Year, cursor.Month));
            DateOnly stop = monthEnd < end ? monthEnd : end;
            windows.Add((cursor, stop));
            if (stop == DateOnly.MaxValue)
                break;
            cursor = stop.AddDays(1);
        }
        return windows.AsReadOnly();
    }
}
