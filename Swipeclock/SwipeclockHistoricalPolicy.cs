public static class SwipeclockHistoricalPolicy
{
    // Swipeclock's supported historical API contract begins here.
    // Requests before this date are neither required nor permitted.
    public static readonly DateOnly EarliestSupportedDate =
        new(1999, 1, 1);
}
