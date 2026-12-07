
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;

public static class BigQueryTimecardMappingValidator
{
    public static void Validate(string filePath)
    {
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("TIMECARD MAPPING VALIDATION");
        Console.WriteLine("========================================");

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException(
                "Sample timecard file not found.",
                filePath);
        }

        string json = File.ReadAllText(filePath);

        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        var timecard =
            JsonSerializer.Deserialize<Timecard>(
                json, options)
            ?? throw new InvalidOperationException(
                "Unable to deserialize sample timecard.");

        // Construct the parent API response.
        var response = new ApiResponseTimecards
        {
            PayPeriodBeginDate =
                timecard.Dates.FirstOrDefault()?
                    .PayPeriodBeginDate?.Value,

            PayPeriodEndDate =
                timecard.Dates.FirstOrDefault()?
                    .PayPeriodEndDate?.Value,

            TimeCards = new List<Timecard>
            {
                timecard
            }
        };

        string siteId =
            timecard.Employee?.SiteNumber.ToString()
            ?? throw new InvalidOperationException(
                "Sample employee site number is missing.");

        response.SetSiteId(siteId);
        response.SetSnapshotAtUtc(DateTimeOffset.UtcNow);

        Console.WriteLine($"Site: {siteId}");
        Console.WriteLine(
            $"Pay period: {response.PayPeriodBeginDate} " +
            $"to {response.PayPeriodEndDate}");

        // Execute all seven mappings.
        var tables = new Dictionary<string, List<object>>
        {
            ["timecards"] =
                BigQueryRecordMapper
                    .MapTimecards(response)
                    .ToList(),

            ["timecard_dates"] =
                BigQueryTimecardRecordMapper
                    .MapTimecardDates(response)
                    .ToList(),

            ["timecard_lines"] =
                BigQueryTimecardRecordMapper
                    .MapTimecardLines(response)
                    .ToList(),

            ["timecard_line_edits"] =
                BigQueryTimecardRecordMapper
                    .MapTimecardLineEdits(response)
                    .ToList(),

            ["timecard_summary_categories"] =
                BigQueryTimecardRecordMapper
                    .MapTimecardSummaryCategories(response)
                    .ToList(),

            ["timecard_notifications"] =
                BigQueryTimecardRecordMapper
                    .MapTimecardNotifications(response)
                    .ToList(),

            ["timecard_approvals"] =
                BigQueryTimecardApprovalMapper
                    .MapTimecardApprovals(response)
                    .ToList()
        };

        // Expected counts for the supplied sample.
        var expectedCounts = new Dictionary<string, int>
        {
            ["timecards"] = 1,
            ["timecard_dates"] = 14,
            ["timecard_lines"] = 7,
            ["timecard_line_edits"] = 7,
            ["timecard_summary_categories"] = 1,
            ["timecard_notifications"] = 2,
            ["timecard_approvals"] = 1
        };

        int passed = 0;
        int failed = 0;

        Console.WriteLine();
        Console.WriteLine("RECORD COUNT VALIDATION");
        Console.WriteLine("----------------------------------------");

        foreach (var table in tables)
        {
            Check(
                $"{table.Key} record count",
                expectedCounts[table.Key],
                table.Value.Count,
                ref passed,
                ref failed);
        }

        // Validate the parent timecard totals.
        JsonElement parent =
            JsonSerializer.SerializeToElement(
                tables["timecards"].Single());

        Console.WriteLine();
        Console.WriteLine("PAY PERIOD TOTALS VALIDATION");
        Console.WriteLine("----------------------------------------");

        var expectedTotals = new Dictionary<string, long>
        {
            ["TotalSeconds"] = 604800,
            ["NonOTSeconds"] = 144000,
            ["OT1Seconds"] = 460800,
            ["OT2Seconds"] = 0,
            ["BreakSeconds"] = 0,
            ["UnpaidSeconds"] = 0,
            ["DayCount"] = 14,
            ["LineCount"] = 7,
            ["NotificationCount"] = 2
        };

        foreach (var expected in expectedTotals)
        {
            long? actual =
                BigQueryDataConverter.GetInt64(
                    parent,
                    expected.Key);

            Check<long?>(
                expected.Key,
                expected.Value,
                actual,
                ref passed,
                ref failed);
        }

        // Validate the sum of the individual timecard lines.
        var lineRows = tables["timecard_lines"]
            .Select(row =>
                JsonSerializer.SerializeToElement(row))
            .ToList();

        long lineTotalSeconds = lineRows.Sum(row =>
            BigQueryDataConverter.GetInt64(
                row, "Seconds")
            ?? throw new InvalidOperationException(
                "A timecard line is missing Seconds."));

        Check(
            "Individual line seconds total",
            604800L,
            lineTotalSeconds,
            ref passed,
            ref failed);

        // Validate the precision of large identifiers.
        Console.WriteLine();
        Console.WriteLine("IDENTIFIER PRECISION VALIDATION");
        Console.WriteLine("----------------------------------------");

        JsonElement firstLine = lineRows.First();

        Check<long?>(
            "LineEditReference",
            6804751751686500000L,
            BigQueryDataConverter.GetInt64(
                firstLine,
                "LineEditReference"),
            ref passed,
            ref failed);

        Check(
            "LineEditReferenceAsString",
            "6804751751686500000",
            BigQueryDataConverter.GetString(
                firstLine,
                "LineEditReferenceAsString"),
            ref passed,
            ref failed);

        JsonElement firstEdit =
            JsonSerializer.SerializeToElement(
                tables["timecard_line_edits"].First());

        Check<long?>(
            "Edit RecordNumber",
            6804751751686500000L,
            BigQueryDataConverter.GetInt64(
                firstEdit,
                "RecordNumber"),
            ref passed,
            ref failed);

        // Validate custom labor prompts.
        Console.WriteLine();
        Console.WriteLine("CUSTOM VARIABLE VALIDATION");
        Console.WriteLine("----------------------------------------");

        Check(
            "ShiftLocation",
            "Florida",
            BigQueryDataConverter.GetString(
                firstLine, "ShiftLocation"),
            ref passed,
            ref failed);

        Check(
            "Position",
            "GOVERNESS",
            BigQueryDataConverter.GetString(
                firstLine, "Position"),
            ref passed,
            ref failed);

        Check(
            "Location",
            "1",
            BigQueryDataConverter.GetString(
                firstLine, "Location"),
            ref passed,
            ref failed);

        // Validate nullable punch timestamps.
        Check<string?>(
            "Missing InUTC",
            null,
            BigQueryDataConverter.GetString(
                firstLine, "InUTC"),
            ref passed,
            ref failed);

        Check<string?>(
            "Missing OutUTC",
            null,
            BigQueryDataConverter.GetString(
                firstLine, "OutUTC"),
            ref passed,
            ref failed);

        // Validate approval XML decoding.
        Console.WriteLine();
        Console.WriteLine("APPROVAL XML VALIDATION");
        Console.WriteLine("----------------------------------------");

        JsonElement approval =
            JsonSerializer.SerializeToElement(
                tables["timecard_approvals"].Single());

        Check<bool?>(
            "DecodeSucceeded",
            true,
            BigQueryDataConverter.GetBoolean(
                approval, "DecodeSucceeded"),
            ref passed,
            ref failed);

        Check(
            "ApprovalKind",
            "None",
            BigQueryDataConverter.GetString(
                approval, "ApprovalKind"),
            ref passed,
            ref failed);

        Check<long?>(
            "ApprovedDayCount",
            14L,
            BigQueryDataConverter.GetInt64(
                approval, "ApprovedDayCount"),
            ref passed,
            ref failed);

        Check<int?>(
            "ApprovedDates count",
            14,
            BigQueryDataConverter.GetArrayCount(
                approval, "ApprovedDates"),
            ref passed,
            ref failed);

        Check(
            "ApprovedAtUtc",
            "2026-12-05T00:20:16.135872Z",
            BigQueryDataConverter.GetString(
                approval, "ApprovedAtUtc"),
            ref passed,
            ref failed);

        Check<bool?>(
            "EmployeeApprovalValid",
            false,
            BigQueryDataConverter.GetBoolean(
                approval, "EmployeeApprovalValid"),
            ref passed,
            ref failed);

        // Final summary.
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("VALIDATION SUMMARY");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Tables validated: {tables.Count}");

        Console.WriteLine(
            $"Total mapped records: " +
            $"{tables.Values.Sum(rows => rows.Count)}");

        Console.WriteLine($"Tests passed: {passed}");
        Console.WriteLine($"Tests failed: {failed}");

        Console.WriteLine(
            $"Result: {(failed == 0 ? "PASSED" : "FAILED")}");

        Console.WriteLine("========================================");

        if (failed > 0)
        {
            throw new InvalidOperationException(
                $"{failed} mapping validation tests failed.");
        }
    }


    private static void Check<T>(
        string testName,
        T expected,
        T actual,
        ref int passed,
        ref int failed)
    {
        bool matches =
            EqualityComparer<T>.Default.Equals(
                expected, actual);

        if (matches)
        {
            passed++;

            Console.WriteLine(
                $"PASS: {testName} = {actual}");
        }
        else
        {
            failed++;

            Console.WriteLine(
                $"FAIL: {testName}");

            Console.WriteLine(
                $"  Expected: {expected}");

            Console.WriteLine(
                $"  Actual:   {actual}");
        }
    }
}
