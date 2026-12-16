using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

public static class SwipeclockHistoricalBoundaryProbe
{
    // Maximum number of periods allowed during sequential
    // historical-boundary discovery.
    private const int MaxPeriods = 10000;

    // =====================================================
    // EXISTING HISTORICAL BOUNDARY DIAGNOSTIC
    // =====================================================

    public static async Task RunAsync(string siteId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);

        string token =
            await SwipeclockHelper.GetSwipeclockApiToken(siteId);

        DateOnly? requestedDate = null;
        DateOnly? newerPeriodStart = null;

        var visited = new HashSet<DateOnly>();

        for (int count = 1; count <= MaxPeriods; count++)
        {
            string endpoint =
                "timecards?includeAccrualBalances=true" +
                "&includeMobilePunches=true";

            if (requestedDate.HasValue)
            {
                endpoint += "&periodDate=" +
                    requestedDate.Value.ToString(
                        "yyyy-MM-dd",
                        CultureInfo.InvariantCulture);
            }

            var response =
                await SwipeclockHelper
                    .GetSwipeclockApiResult<ApiResponseTimecards>(
                        siteId,
                        token,
                        endpoint)
                ?? throw new InvalidOperationException(
                    "Null timecard response.");

            DateOnly start = DateOnly.Parse(
                response.PayPeriodBeginDate!,
                CultureInfo.InvariantCulture);

            DateOnly end = DateOnly.Parse(
                response.PayPeriodEndDate!,
                CultureInfo.InvariantCulture);

            // Validate the returned period.
            if (end < start)
            {
                throw new InvalidOperationException(
                    "Invalid pay period boundaries.");
            }

            if (requestedDate.HasValue &&
                (requestedDate.Value < start ||
                 requestedDate.Value > end))
            {
                throw new InvalidOperationException(
                    "API returned an unexpected pay period.");
            }

            if (!visited.Add(start))
            {
                throw new InvalidOperationException(
                    "Repeated historical pay period.");
            }

            if (newerPeriodStart.HasValue &&
                end.AddDays(1) != newerPeriodStart.Value)
            {
                throw new InvalidOperationException(
                    "Historical pay-period gap or overlap.");
            }

            Console.WriteLine(
                $"Period {count}: {start:yyyy-MM-dd} " +
                $"through {end:yyyy-MM-dd}");

            DateOnly apiBoundary =
                SwipeclockHistoricalPolicy.EarliestSupportedDate;

            // Stop when the configured boundary is reached.
            if (start <= apiBoundary && end >= apiBoundary)
            {
                Console.WriteLine();
                Console.WriteLine(
                    "SUPPORTED HISTORICAL BOUNDARY REACHED");

                Console.WriteLine($"Site: {siteId}");
                Console.WriteLine(
                    $"API boundary: {apiBoundary:yyyy-MM-dd}");

                Console.WriteLine(
                    $"Oldest required period: {start} through {end}");

                Console.WriteLine(
                    $"Periods retrieved: {count}");

                Console.WriteLine(
                    "Historical completeness: VERIFIED TO API BOUNDARY");

                return;
            }

            if (string.IsNullOrWhiteSpace(
                    response.PayPeriodPrevBeginDate))
            {
                Console.WriteLine();
                Console.WriteLine(
                    "HISTORICAL NAVIGATION BOUNDARY FOUND");

                Console.WriteLine($"Site: {siteId}");
                Console.WriteLine(
                    $"Oldest reachable start: {start}");

                Console.WriteLine(
                    $"Oldest reachable end: {end}");

                Console.WriteLine(
                    $"Periods retrieved: {count}");

                Console.WriteLine(
                    "Previous period link: MISSING");

                Console.WriteLine(
                    "Historical completeness: UNVERIFIED");

                return;
            }

            DateOnly previous = DateOnly.Parse(
                response.PayPeriodPrevBeginDate,
                CultureInfo.InvariantCulture);

            if (previous >= start)
            {
                throw new InvalidOperationException(
                    "Previous period is not earlier.");
            }

            // Stop before requesting a period entirely
            // earlier than the configured API boundary.
            if (previous < apiBoundary)
            {
                Console.WriteLine();
                Console.WriteLine(
                    $"Configured historical boundary reached: " +
                    $"{apiBoundary:yyyy-MM-dd}");

                Console.WriteLine(
                    $"Oldest retrieved period: " +
                    $"{start:yyyy-MM-dd} through {end:yyyy-MM-dd}");

                Console.WriteLine(
                    "Historical completeness: " +
                    "VERIFIED TO CONFIGURED CUTOFF");

                return;
            }

            newerPeriodStart = start;
            requestedDate = previous;
        }

        throw new InvalidOperationException(
            "Safety limit reached before finding " +
            "the historical boundary.");
    }

    // =====================================================
    // TARGETED HISTORICAL PERIOD PROBE
    // =====================================================

    public static async Task ProbePeriodAsync(
        string siteId,
        DateOnly periodDate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);

        // This diagnostic reads Swipeclock data only.
        // It does not create migration runs or upload to BigQuery.
        string token =
            await SwipeclockHelper.GetSwipeclockApiToken(siteId);

        string endpoint =
            "timecards?includeAccrualBalances=true" +
            "&includeMobilePunches=true" +
            "&periodDate=" +
            periodDate.ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture);

        var response =
            await SwipeclockHelper
                .GetSwipeclockApiResult<ApiResponseTimecards>(
                    siteId,
                    token,
                    endpoint)
            ?? throw new InvalidOperationException(
                "Null timecard response.");

        DateOnly start = DateOnly.Parse(
            response.PayPeriodBeginDate!,
            CultureInfo.InvariantCulture);

        DateOnly end = DateOnly.Parse(
            response.PayPeriodEndDate!,
            CultureInfo.InvariantCulture);

        // Ensure Swipeclock returned the requested period.
        if (end < start ||
            periodDate < start ||
            periodDate > end)
        {
            throw new InvalidOperationException(
                $"Unexpected pay period returned for " +
                $"requested date {periodDate:yyyy-MM-dd}.");
        }

        Console.WriteLine();
        Console.WriteLine(
            "========================================");

        Console.WriteLine(
            "SWIPECLOCK HISTORICAL PERIOD PROBE");

        Console.WriteLine(
            "========================================");

        Console.WriteLine($"Site: {siteId}");

        Console.WriteLine(
            $"Requested date: {periodDate:yyyy-MM-dd}");

        Console.WriteLine(
            $"Pay period: {start:yyyy-MM-dd} " +
            $"through {end:yyyy-MM-dd}");

        Console.WriteLine(
            $"Timecards returned: {response.TimeCards.Count}");

// Analyze the returned pay period for meaningful activity.
// This diagnostic does not modify or upload any data.
        HistoricalActivityResult activity =
            SwipeclockHistoricalActivityDetector.Analyze(response);

        Console.WriteLine($"Activity status: {activity.Status}");
        Console.WriteLine($"Days with hours: {activity.DaysWithHours}");
        Console.WriteLine($"Timecard lines: {activity.TimecardLineCount}");
        Console.WriteLine($"Summary lines: {activity.SummaryLineCount}");
        Console.WriteLine($"Injury responses: {activity.InjuryResponseCount}");
        Console.WriteLine($"Edit events: {activity.EditEventCount}");
        Console.WriteLine($"Total hours: {activity.TotalSeconds / 3600.0:N2}");

        Console.WriteLine(
            $"Activity indicators: {string.Join(", ", activity.Reasons)}");

        Console.WriteLine(
            "Note: Timecard count alone does not prove " +
            "that employees worked during this period.");

        Console.WriteLine(
            "No BigQuery records were written.");

        Console.WriteLine(
            "========================================");
    }
}