public static class SwipeclockHistoricalPolicy
{
    // Swipeclock's supported historical API contract begins here.
    // Requests before this date are neither required nor permitted.
// Earliest historical date supported by our migration policy.
// December 1999 returned HTTP 400 during testing.
// Preserve all available pay periods from January 2000 onward.
    public static readonly DateOnly EarliestSupportedDate =
        new(year: 2000, month: 1, day: 1);
}