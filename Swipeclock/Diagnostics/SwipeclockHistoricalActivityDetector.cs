using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

// Classification of historical timecard activity.
public enum HistoricalActivityStatus
{
    NoActivity,
    ActivityFound,
    Uncertain
}

// Summary of one historical pay period.
public sealed record HistoricalActivityResult
{
    public HistoricalActivityStatus Status { get; init; }

    public int EmployeeCount { get; init; }
    public int DaysWithHours { get; init; }
    public int TimecardLineCount { get; init; }
    public int SummaryLineCount { get; init; }

    public int InjuryResponseCount { get; init; }
    public int EditEventCount { get; init; }

    public long TotalSeconds { get; init; }

    public IReadOnlyList<string> Reasons { get; init; } =
        Array.Empty<string>();
}

public static class SwipeclockHistoricalActivityDetector
{
    // Examine a retrieved pay period without modifying it.
    public static HistoricalActivityResult Analyze(
        ApiResponseTimecards response)
    {
        ArgumentNullException.ThrowIfNull(response);

        int daysWithHours = 0;
        int lineCount = 0;
        int summaryLineCount = 0;
        int injuryCount = 0;
        int editCount = 0;

        long totalSeconds = 0;

        bool uncertain = false;

        var reasons = new HashSet<string>();

        foreach (Timecard timecard in response.TimeCards)
        {
            // Check summary lines independently.
            if (timecard.Summary?.Lines != null)
            {
                summaryLineCount += timecard.Summary.Lines.Count;
            }

            foreach (TimecardDay day in timecard.Dates)
            {
                // Daily hours are evidence of activity.
                long seconds = day.LinesTotal?.Seconds ?? 0;

                if (seconds != 0)
                {
                    daysWithHours++;
                    totalSeconds = checked(totalSeconds + seconds);
                }

                // Actual timecard lines are meaningful even when
                // no punch timestamps or hours are present.
                lineCount += day.Lines.Count;

                foreach (JsonElement line in day.Lines)
                {
                    // Preserve injury responses, including "No".
                    if (HasMeaningfulProperty(line, "Injury"))
                    {
                        injuryCount++;
                    }

                    // Count recorded edit events.
                    if (line.ValueKind == JsonValueKind.Object &&
                        line.TryGetProperty(
                            "EditEvents",
                            out JsonElement edits) &&
                        edits.ValueKind == JsonValueKind.Array)
                    {
                        editCount += edits.GetArrayLength();
                    }
                }

                // Notes or alerts can contain historical evidence.
                if (HasMeaningfulJson(day.DatedNote) ||
                    HasMeaningfulJson(day.Alerts))
                {
                    uncertain = true;
                }
            }
        }

        if (daysWithHours > 0)
            reasons.Add("Recorded hours");

        if (lineCount > 0)
            reasons.Add("Timecard lines");

        if (summaryLineCount > 0)
            reasons.Add("Summary lines");

        if (injuryCount > 0)
            reasons.Add("Injury responses");

        if (editCount > 0)
            reasons.Add("Edit history");

        HistoricalActivityStatus status;

        if (daysWithHours > 0 ||
            lineCount > 0 ||
            summaryLineCount > 0 ||
            injuryCount > 0 ||
            editCount > 0)
        {
            status = HistoricalActivityStatus.ActivityFound;
        }
        else if (uncertain)
        {
            status = HistoricalActivityStatus.Uncertain;
            reasons.Add("Notes or alerts require inspection");
        }
        else
        {
            status = HistoricalActivityStatus.NoActivity;
        }

        return new HistoricalActivityResult
        {
            Status = status,
            EmployeeCount = response.TimeCards.Count,
            DaysWithHours = daysWithHours,
            TimecardLineCount = lineCount,
            SummaryLineCount = summaryLineCount,
            InjuryResponseCount = injuryCount,
            EditEventCount = editCount,
            TotalSeconds = totalSeconds,
            Reasons = reasons.OrderBy(x => x).ToArray()
        };
    }

    // Determine whether a JSON property contains a value.
    private static bool HasMeaningfulProperty(
        JsonElement element,
        string propertyName)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.TryGetProperty(propertyName, out JsonElement value))
        {
            return false;
        }

        return HasMeaningfulJson(value);
    }

    // Empty objects, arrays, nulls and blank strings are
    // not treated as meaningful data.
    private static bool HasMeaningfulJson(JsonElement? element)
    {
        if (!element.HasValue)
            return false;

        JsonElement value = element.Value;

        return value.ValueKind switch
        {
            JsonValueKind.Null => false,
            JsonValueKind.Undefined => false,

            JsonValueKind.String =>
                !string.IsNullOrWhiteSpace(value.GetString()),

            JsonValueKind.Array =>
                value.GetArrayLength() > 0,

            JsonValueKind.Object =>
                value.EnumerateObject().Any(),

            JsonValueKind.False => false,

            _ => true
        };
    }
}