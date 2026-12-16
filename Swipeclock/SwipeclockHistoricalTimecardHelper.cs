using System.Globalization;

public static class SwipeclockHistoricalTimecardHelper
{
    public static async Task<IReadOnlyList<ApiResponseTimecards>>
        GetHistoricalTimecardsAsync(
            string siteId,
            string token,
            DateTimeOffset snapshotTime,
            int? maxPayPeriods = null,
            DateOnly? historicalStartDate = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        if (maxPayPeriods.HasValue)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(
                maxPayPeriods.Value);
        }

        var responses = new List<ApiResponseTimecards>();

        var visitedPeriods = new HashSet<DateOnly>();

        DateOnly? requestedPeriodDate = null;
        DateOnly? newerPeriodStart = null;

        int periodCount = 0;

        Console.WriteLine();


        // =====================================================
        // RETRIEVE HISTORICAL PAY PERIODS
        // =====================================================

        while (true)
        {
            string endpoint =
                "timecards?includeAccrualBalances=true" +
                "&includeMobilePunches=true";

            if (requestedPeriodDate.HasValue)
            {
                endpoint += "&periodDate=" +
                            requestedPeriodDate.Value.ToString(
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
                    $"Timecard response is null for site {siteId}.");

            response.SetSnapshotAtUtc(snapshotTime);

            if (response.AdditionalData != null)
            {
                Console.WriteLine(
                    $"Site {siteId}: Additional response properties: " +
                    string.Join(", ", response.AdditionalData.Keys));
            }

// =====================================================
// DETECT MISSING CURRENT PAY PERIOD
// =====================================================

            if (!requestedPeriodDate.HasValue &&
                response.TimeCards is { Count: 0 } &&
                string.IsNullOrWhiteSpace(response.PayPeriodBeginDate) &&
                string.IsNullOrWhiteSpace(response.PayPeriodEndDate) &&
                string.IsNullOrWhiteSpace(response.PayPeriodPrevBeginDate) &&
                string.IsNullOrWhiteSpace(response.PayPeriodNextBeginDate))
            {
                throw new MissingCurrentPayPeriodException(
                    $"Site {siteId}: Swipeclock returned no current " +
                    "pay period information or timecards. " +
                    "Historical coverage remains unverified.");
            }


            // =================================================
            // VALIDATE PAY PERIOD BOUNDARIES
            // =================================================

            DateOnly periodStart = ParseRequiredDate(
                response.PayPeriodBeginDate,
                nameof(response.PayPeriodBeginDate));

            DateOnly periodEnd = ParseRequiredDate(
                response.PayPeriodEndDate,
                nameof(response.PayPeriodEndDate));

            if (periodEnd < periodStart)
            {
                throw new InvalidOperationException(
                    $"Invalid pay period for site {siteId}.");
            }

            if (requestedPeriodDate.HasValue &&
                (requestedPeriodDate.Value < periodStart ||
                 requestedPeriodDate.Value > periodEnd))
            {
                throw new InvalidOperationException(
                    $"Requested historical date " +
                    $"{requestedPeriodDate:yyyy-MM-dd}, " +
                    $"but Swipeclock returned period " +
                    $"{periodStart:yyyy-MM-dd} through " +
                    $"{periodEnd:yyyy-MM-dd}.");
            }

            if (!visitedPeriods.Add(periodStart))
            {
                throw new InvalidOperationException(
                    $"Repeated pay period detected for site {siteId}: " +
                    $"{periodStart:yyyy-MM-dd}.");
            }

            if (newerPeriodStart.HasValue &&
                periodEnd.AddDays(1) != newerPeriodStart.Value)
            {
                throw new InvalidOperationException(
                    $"Pay period gap or overlap detected " +
                    $"for site {siteId}.");
            }


            // =================================================
            // PRESERVE COMPLETE PAY PERIOD RESPONSE
            // =================================================

            responses.Add(response);

            periodCount++;

            Console.WriteLine(
                $"Site {siteId}: Period {periodCount:N0} - " +
                $"{periodStart:yyyy-MM-dd} through " +
                $"{periodEnd:yyyy-MM-dd}: " +
                $"{response.TimeCards.Count:N0} timecards.");


            // =================================================
            // CHECK HISTORICAL RETRIEVAL BOUNDARY
            // =================================================

            if (maxPayPeriods.HasValue &&
                periodCount >= maxPayPeriods.Value)
            {
                Console.WriteLine(
                    $"TEST LIMIT: Retrieved {periodCount} pay periods. " +
                    "Older historical periods intentionally excluded.");

                break;
            }

// Use the configured historical cutoff when provided.
// Never retrieve dates earlier than the API's supported boundary.
            DateOnly apiBoundary =
                historicalStartDate.HasValue &&
                historicalStartDate.Value >
                SwipeclockHistoricalPolicy.EarliestSupportedDate
                    ? historicalStartDate.Value
                    : SwipeclockHistoricalPolicy.EarliestSupportedDate;

            if (periodStart <= apiBoundary)
            {
                if (periodEnd < apiBoundary)
                {
                    throw new InvalidOperationException(
                        $"Site {siteId}: Swipeclock crossed the " +
                        $"supported API boundary without returning " +
                        $"the period containing {apiBoundary:yyyy-MM-dd}.");
                }

                Console.WriteLine(
                    $"Site {siteId}: Historical coverage reached " +
                    $"the supported API boundary " +
                    $"{apiBoundary:yyyy-MM-dd}.");
                break;
            }


            // =================================================
            // DETERMINE PREVIOUS PAY PERIOD
            // =================================================


            if (string.IsNullOrWhiteSpace(
                    response.PayPeriodPrevBeginDate))
            {
                throw new InvalidOperationException(
                    $"Site {siteId}: Historical pay period traversal " +
                    $"reached {periodStart:yyyy-MM-dd}, but Swipeclock " +
                    "did not provide an earlier pay period. " +
                    "The historical boundary must be verified before " +
                    "this site can be marked as complete.");
            }


            DateOnly previousPeriodStart = ParseRequiredDate(
                response.PayPeriodPrevBeginDate,
                nameof(response.PayPeriodPrevBeginDate));

            if (previousPeriodStart >= periodStart)
            {
                throw new InvalidOperationException(
                    $"Invalid previous pay period date " +
                    $"for site {siteId}.");
            }

// Stop before requesting a pay period earlier than the cutoff.
// Keep all successfully retrieved periods.
            if (previousPeriodStart < apiBoundary)
            {
                Console.WriteLine(
                    $"Site {siteId}: Historical cutoff reached at " +
                    $"{apiBoundary:yyyy-MM-dd}. " +
                    $"Retrieved {periodCount:N0} pay periods.");

                break;
            }

            newerPeriodStart = periodStart;
            requestedPeriodDate = previousPeriodStart;
        }


        // =====================================================
        // RETURN RESPONSES IN CHRONOLOGICAL ORDER
        // =====================================================

        responses.Reverse();

        Console.WriteLine();

        Console.WriteLine(
            $"Historical timecard retrieval completed " +
            $"for site {siteId}.");

        Console.WriteLine(
            $"Pay periods retrieved: {responses.Count:N0}");

        Console.WriteLine(
            $"Timecards retrieved: " +
            $"{responses.Sum(r => (long)r.TimeCards.Count):N0}");

        Console.WriteLine(
            $"Earliest retrieved pay period: " +
            $"{responses.First().PayPeriodBeginDate}");

        Console.WriteLine(
            $"Latest retrieved pay period: " +
            $"{responses.Last().PayPeriodEndDate}");

        return responses.AsReadOnly();
    }


    // =========================================================
    // PARSE REQUIRED API DATE
    // =========================================================

    private static DateOnly ParseRequiredDate(
        string? value,
        string propertyName)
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
            $"Invalid or missing Swipeclock date: " +
            $"{propertyName} = '{value}'.");
    }
}