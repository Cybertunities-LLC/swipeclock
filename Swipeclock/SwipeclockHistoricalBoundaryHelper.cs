
using System.Globalization;

public static class SwipeclockHistoricalBoundaryHelper
{
    public static DateOnly DetermineEarliestDate(
        string siteId,
        IEnumerable<Employee> employees,
        DateOnly fallbackDate)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentNullException.ThrowIfNull(employees);

        DateOnly? earliestEmployeeDate = null;

        int validDates = 0;
        int missingDates = 0;
        int invalidDates = 0;

        foreach (var employee in employees)
        {
            if (string.IsNullOrWhiteSpace(employee.StartDate))
            {
                missingDates++;
                continue;
            }

            if (!DateOnly.TryParse(
                    employee.StartDate,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out DateOnly startDate))
            {
                invalidDates++;
                continue;
            }

            validDates++;

            if (!earliestEmployeeDate.HasValue ||
                startDate < earliestEmployeeDate.Value)
            {
                earliestEmployeeDate = startDate;
            }
        }

        // Use whichever date is earlier.
        // Never shorten the configured historical window
        // based solely on employee start dates.

        DateOnly historicalStartDate =
            earliestEmployeeDate.HasValue &&
            earliestEmployeeDate.Value < fallbackDate
                ? earliestEmployeeDate.Value
                : fallbackDate;

        Console.WriteLine();
        Console.WriteLine(
            $"Historical boundary analysis for site {siteId}");

        Console.WriteLine(
            $"Valid employee start dates: {validDates:N0}");

        Console.WriteLine(
            $"Missing employee start dates: {missingDates:N0}");

        Console.WriteLine(
            $"Invalid employee start dates: {invalidDates:N0}");

        Console.WriteLine(
            $"Earliest employee start date: " +
            $"{earliestEmployeeDate?.ToString("yyyy-MM-dd") ?? "Unknown"}");

        Console.WriteLine(
            $"Configured fallback date: {fallbackDate:yyyy-MM-dd}");

        Console.WriteLine(
            $"Selected historical start date: " +
            $"{historicalStartDate:yyyy-MM-dd}");

        if (missingDates > 0 || invalidDates > 0)
        {
            Console.WriteLine(
                "WARNING: Some employee start dates could " +
                "not be determined.");
        }

        Console.WriteLine(
            "Historical boundary is provisional. " +
            "Complete historical coverage is not yet verified.");

        return historicalStartDate;
    }
}
