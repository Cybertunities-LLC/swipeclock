using System;
using System.Collections.Generic;
using System.Text.Json;
using Swipeclock.Models;
using static BigQueryDataConverter;

public static class BigQueryTimecardVariableMapper
{
    // =========================================================
    // COMMON VARIABLE RECORD FIELDS
    // =========================================================

    private static Dictionary<string, object?> CreateBaseRecord(
        ApiResponseTimecards response,
        Timecard timecard,
        string? workDate,
        int lineIndex,
        JsonElement line)
    {
        return new Dictionary<string, object?>
        {
            ["SiteId"] = timecard.SiteId,

            ["SnapshotAtUtc"] =
                ToTimestamp(timecard.SnapshotAtUtc),

            ["EmployeeUniqueId"] =
                timecard.Employee?.UniqueID,

            ["EmployeeCode"] =
                timecard.Employee?.EmployeeCode,

            ["PayPeriodBeginDate"] =
                ToDate(response.PayPeriodBeginDate),

            ["PayPeriodEndDate"] =
                ToDate(response.PayPeriodEndDate),

            ["WorkDate"] = workDate,

            ["LineIndex"] = lineIndex,

            ["LineEditReference"] =
                GetInt64(line, "LineEditReference")
        };
    }


    // =========================================================
    // COMMON VARIABLE VALUE FIELDS
    // =========================================================

    private static void AddVariableFields(
        Dictionary<string, object?> record,
        JsonElement variable,
        int variableIndex)
    {
        record["VariableIndex"] =
            variableIndex;

        record["VariableName"] =
            BigQueryVariableConverter
                .GetVariableName(variable);

        record["VariableType"] =
            BigQueryVariableConverter
                .GetVariableType(variable);

        record["VariableValue"] =
            BigQueryVariableConverter
                .GetVariableValue(variable);

        record["VariableNumericValue"] =
            BigQueryVariableConverter
                .GetNumericValue(variable);

        record["VariableBooleanValue"] =
            BigQueryVariableConverter
                .GetBooleanValue(variable);

        record["RawVariable"] =
            ToJson(variable);
    }


    // =========================================================
    // TIMECARD LINE VARIABLES
    // =========================================================

    public static IEnumerable<object>
        MapTimecardLineVariables(
            ApiResponseTimecards response)
    {
        foreach (var timecard in response.TimeCards)
        {
            if (timecard.Dates == null)
                continue;

            foreach (var day in timecard.Dates)
            {
                if (day?.Lines == null)
                    continue;

                string? workDate =
                    ToTimecardDate(day.Date);

                for (int lineIndex = 0;
                     lineIndex < day.Lines.Count;
                     lineIndex++)
                {
                    JsonElement line =
                        day.Lines[lineIndex];

                    if (IsNull(line))
                        continue;

                    var variables =
                        BigQueryVariableConverter
                            .GetLineVariables(line);

                    var items =
                        BigQueryVariableConverter
                            .GetVariableItems(variables);

                    for (int variableIndex = 0;
                         variableIndex < items.Count;
                         variableIndex++)
                    {
                        JsonElement variable =
                            items[variableIndex];

                        if (IsNull(variable))
                            continue;

                        var record = CreateBaseRecord(
                            response,
                            timecard,
                            workDate,
                            lineIndex,
                            line);

                        AddVariableFields(
                            record,
                            variable,
                            variableIndex);

                        yield return record;
                    }
                }
            }
        }
    }


    // =========================================================
    // TIMECARD LINE EDIT VARIABLES
    // =========================================================

    public static IEnumerable<object>
        MapTimecardLineEditVariables(
            ApiResponseTimecards response)
    {
        foreach (var timecard in response.TimeCards)
        {
            if (timecard.Dates == null)
                continue;

            foreach (var day in timecard.Dates)
            {
                if (day?.Lines == null)
                    continue;

                string? workDate =
                    ToTimecardDate(day.Date);

                for (int lineIndex = 0;
                     lineIndex < day.Lines.Count;
                     lineIndex++)
                {
                    JsonElement line =
                        day.Lines[lineIndex];

                    if (IsNull(line))
                        continue;

                    var editEvents =
                        GetArray(line, "EditEvents");

                    for (int editIndex = 0;
                         editIndex < editEvents.Count;
                         editIndex++)
                    {
                        JsonElement edit =
                            editEvents[editIndex];

                        if (IsNull(edit))
                            continue;

                        var items =
                            BigQueryVariableConverter
                                .GetEditVariableItems(edit);

                        for (int variableIndex = 0;
                             variableIndex < items.Count;
                             variableIndex++)
                        {
                            JsonElement variable =
                                items[variableIndex];

                            if (IsNull(variable))
                                continue;

                            var record = CreateBaseRecord(
                                response,
                                timecard,
                                workDate,
                                lineIndex,
                                line);

                            // Parent edit event identifiers
                            record["EditEventIndex"] =
                                editIndex;

                            record["RecordNumber"] =
                                GetInt64(
                                    edit, "RecordNumber");

                            AddVariableFields(
                                record,
                                variable,
                                variableIndex);

                            yield return record;
                        }
                    }
                }
            }
        }
    }
}