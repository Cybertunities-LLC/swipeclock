using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;

public static class SwipeclockHistoricalBoundaryProbe
{
    public static async Task RunAsync(string siteId)
    {
        const int maxPeriods = 10000;

        string token =
            await SwipeclockHelper.GetSwipeclockApiToken(siteId);

        DateOnly? requestedDate = null;
        DateOnly? newerPeriodStart = null;

        var visited = new HashSet<DateOnly>();

        for (int count = 1; count <= maxPeriods; count++)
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

            if (end < start)
                throw new InvalidOperationException(
                    "Invalid pay period boundaries.");

            if (requestedDate.HasValue &&
                (requestedDate.Value < start ||
                 requestedDate.Value > end))
                throw new InvalidOperationException(
                    "API returned an unexpected pay period.");

            if (!visited.Add(start))
                throw new InvalidOperationException(
                    "Repeated historical pay period.");

            if (newerPeriodStart.HasValue &&
                end.AddDays(1) != newerPeriodStart.Value)
                throw new InvalidOperationException(
                    "Historical pay-period gap or overlap.");

            Console.WriteLine(
                $"Period {count}: {start:yyyy-MM-dd} " +
                $"through {end:yyyy-MM-dd}");

            DateOnly apiBoundary =
                SwipeclockHistoricalPolicy.EarliestSupportedDate;

            if (start <= apiBoundary && end >= apiBoundary)
            {
                Console.WriteLine();
                Console.WriteLine("SUPPORTED HISTORICAL BOUNDARY REACHED");
                Console.WriteLine($"Site: {siteId}");
                Console.WriteLine($"API boundary: {apiBoundary:yyyy-MM-dd}");
                Console.WriteLine($"Oldest required period: {start} through {end}");
                Console.WriteLine($"Periods retrieved: {count}");
                Console.WriteLine("Historical completeness: VERIFIED TO API BOUNDARY");
                return;
            }

            if (string.IsNullOrWhiteSpace(
                    response.PayPeriodPrevBeginDate))
            {
                Console.WriteLine();
                Console.WriteLine(
                    "HISTORICAL NAVIGATION BOUNDARY FOUND");

                Console.WriteLine($"Site: {siteId}");
                Console.WriteLine($"Oldest reachable start: {start}");
                Console.WriteLine($"Oldest reachable end: {end}");
                Console.WriteLine($"Periods retrieved: {count}");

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
                throw new InvalidOperationException(
                    "Previous period is not earlier.");

            newerPeriodStart = start;
            requestedDate = previous < apiBoundary
                ? apiBoundary
                : previous;
        }

        throw new InvalidOperationException(
            "Safety limit reached before finding " +
            "the historical boundary.");
    }
}
