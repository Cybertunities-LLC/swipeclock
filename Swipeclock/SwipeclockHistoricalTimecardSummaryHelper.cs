
using System.Globalization;

public static class SwipeclockHistoricalTimecardSummaryHelper
{
    public static async Task<
        IReadOnlyList<ApiResponseTimecardSummary>>
        GetHistoricalSummariesAsync(
            string siteId,
            string token,
            IReadOnlyList<ApiResponseTimecards> timecardPeriods,
            DateTimeOffset snapshotTime)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(timecardPeriods);

        var summaries =
            new List<ApiResponseTimecardSummary>();

        Console.WriteLine();
        Console.WriteLine(
            $"Retrieving historical summaries for site {siteId}");

        foreach (var period in timecardPeriods)
        {
            DateOnly periodStart = ParseRequiredDate(
                period.PayPeriodBeginDate);

            DateOnly periodEnd = ParseRequiredDate(
                period.PayPeriodEndDate);

            string endpoint =
                "timecards/summary?onlyActive=false" +
                "&periodDate=" +
                periodStart.ToString(
                    "yyyy-MM-dd",
                    CultureInfo.InvariantCulture);

            string? nextPageLink = null;

            var visitedLinks = new HashSet<string>(
                StringComparer.Ordinal);

            var employeeIds = new HashSet<long>();

            int pageNumber = 0;

            long periodRecordCount = 0;

            int? expectedRecordCount = null;
            int? expectedPageCount = null;

            do
            {
                if (nextPageLink != null &&
                    !visitedLinks.Add(nextPageLink))
                {
                    throw new InvalidOperationException(
                        "Repeated summary pagination link.");
                }

                var response =
                    await SwipeclockHelper
                        .GetSwipeclockApiResult
                            <ApiResponseTimecardSummary>(
                                siteId,
                                token,
                                endpoint,
                                nextPageLink)
                    ?? throw new InvalidOperationException(
                        $"Summary response is null for site {siteId}.");

                response.SetSnapshotAtUtc(snapshotTime);

                pageNumber++;


                // =============================================
                // VALIDATE PAY PERIOD
                // =============================================

                if (response.PayPeriod == null)
                {
                    throw new InvalidOperationException(
                        "Summary response is missing pay period.");
                }

                DateOnly actualStart = ParseRequiredDate(
                    response.PayPeriod.StartDate);

                DateOnly actualEnd = ParseRequiredDate(
                    response.PayPeriod.EndDate);

                if (actualStart != periodStart ||
                    actualEnd != periodEnd)
                {
                    throw new InvalidOperationException(
                        $"Summary pay period mismatch " +
                        $"for site {siteId}.");
                }


                // =============================================
                // VALIDATE PAGINATION
                // =============================================

                if (pageNumber == 1)
                {
                    expectedRecordCount = response.TotalCount;
                    expectedPageCount = response.TotalPages;
                }
                else
                {
                    if (response.TotalCount.HasValue &&
                        response.TotalCount != expectedRecordCount)
                    {
                        throw new InvalidOperationException(
                            "Summary total count changed during pagination.");
                    }

                    if (response.TotalPages.HasValue &&
                        response.TotalPages != expectedPageCount)
                    {
                        throw new InvalidOperationException(
                            "Summary page count changed during pagination.");
                    }
                }

                if (response.ResultCount.HasValue &&
                    response.ResultCount.Value !=
                        response.TimeCards.Count)
                {
                    throw new InvalidOperationException(
                        "Summary page record count mismatch.");
                }


                // =============================================
                // PREVENT DUPLICATE EMPLOYEE SUMMARIES
                // =============================================

                foreach (var summary in response.TimeCards)
                {
                    if (summary.Employee == null ||
                        summary.Employee.UniqueID <= 0)
                    {
                        throw new InvalidOperationException(
                            "Summary is missing an employee identifier.");
                    }

                    if (!employeeIds.Add(
                            summary.Employee.UniqueID))
                    {
                        throw new InvalidOperationException(
                            $"Duplicate employee summary detected: " +
                            $"{summary.Employee.UniqueID}, " +
                            $"period {periodStart:yyyy-MM-dd}.");
                    }
                }


                // =============================================
                // PRESERVE INDIVIDUAL PAGE RESPONSE
                // =============================================

                summaries.Add(response);

                periodRecordCount += response.TimeCards.Count;

                Console.WriteLine(
                    $"Site {siteId}: Summary " +
                    $"{periodStart:yyyy-MM-dd} through " +
                    $"{periodEnd:yyyy-MM-dd}, " +
                    $"page {pageNumber}/" +
                    $"{expectedPageCount?.ToString() ?? "?"}, " +
                    $"{response.TimeCards.Count:N0} records.");

                nextPageLink = response.NextPageLink;

                if (expectedPageCount.HasValue &&
                    pageNumber >= expectedPageCount.Value &&
                    !string.IsNullOrWhiteSpace(nextPageLink))
                {
                    throw new InvalidOperationException(
                        "Unexpected additional summary page.");
                }

            } while (!string.IsNullOrWhiteSpace(nextPageLink));


            // =============================================
            // VERIFY PERIOD COMPLETENESS
            // =============================================

            if (expectedRecordCount.HasValue &&
                periodRecordCount != expectedRecordCount.Value)
            {
                throw new InvalidOperationException(
                    $"Expected {expectedRecordCount} summaries " +
                    $"but retrieved {periodRecordCount}.");
            }

            if (expectedPageCount.HasValue &&
                pageNumber != expectedPageCount.Value &&
                !(expectedPageCount.Value == 0 &&
                  periodRecordCount == 0 &&
                  pageNumber == 1))
            {
                throw new InvalidOperationException(
                    "Summary pagination is incomplete.");
            }

            if (!expectedPageCount.HasValue &&
                !expectedRecordCount.HasValue)
            {
                Console.WriteLine(
                    "WARNING: Summary pagination metadata " +
                    "was not returned. Completeness is unverified.");
            }
        }

        Console.WriteLine();
        Console.WriteLine(
            $"Historical summary retrieval completed " +
            $"for site {siteId}.");

        Console.WriteLine(
            $"Pay periods requested: {timecardPeriods.Count:N0}");

        Console.WriteLine(
            $"Summary response pages: {summaries.Count:N0}");

        Console.WriteLine(
            $"Total employee summaries: " +
            $"{summaries.Sum(s => (long)s.TimeCards.Count):N0}");

        return summaries.AsReadOnly();
    }


    // =========================================================
    // PARSE REQUIRED API DATE
    // =========================================================

    private static DateOnly ParseRequiredDate(string? value)
    {
        if (DateOnly.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly date))
        {
            return date;
        }

        if (DateTimeOffset.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTimeOffset timestamp))
        {
            return DateOnly.FromDateTime(timestamp.Date);
        }

        throw new InvalidOperationException(
            $"Invalid or missing pay period date: '{value}'.");
    }
}
