using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Swipeclock.Models;
using static BigQueryDataConverter;

public static class BigQueryTimecardRecordMapper
{
    // =========================================================
    // COMMON TIMECARD FIELDS
    // =========================================================

    private static Dictionary<string, object?> CreateBaseRecord(
        ApiResponseTimecards response,
        Timecard timecard)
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
                ToDate(response.PayPeriodEndDate)
        };
    }


    // =========================================================
    // APPROVAL STATUS FIELDS
    // =========================================================

    private static void AddApprovalStatus(
        Dictionary<string, object?> record,
        TimecardApprovalStatus? status)
    {
        record["EmployeeApprovalsEnabled"] =
            status?.EmployeeApprovalsEnabled;

        record["EmployeeApprovalValid"] =
            status?.EmployeeApprovalValid;

        record["EmployeeApprovalLacking"] =
            status?.EmployeeApprovalLacking;

        record["EmployeeApprovalWasInvalidated"] =
            status?.EmployeeApprovalWasInvalidated;

        record["SupervisorApprovalsEnabled"] =
            status?.SupervisorApprovalsEnabled;

        record["SupervisorApprovalValid"] =
            status?.SupervisorApprovalValid;

        record["SupervisorApprovalLacking"] =
            status?.SupervisorApprovalLacking;

        record["SupervisorApprovalWasInvalidated"] =
            status?.SupervisorApprovalWasInvalidated;

        record["SupervisorCanApproveTimeCard"] =
            status?.SupervisorCanApproveTimeCard;

        record["ManagementApprovalsEnabled"] =
            status?.ManagementApprovalsEnabled;

        record["ManagementApprovalValid"] =
            status?.ManagementApprovalValid;

        record["ManagementApprovalLacking"] =
            status?.ManagementApprovalLacking;

        record["ManagementApprovalWasInvalidated"] =
            status?.ManagementApprovalWasInvalidated;
    }


    // =========================================================
    // TIMECARD DATES
    // =========================================================

    public static IEnumerable<object> MapTimecardDates(
        ApiResponseTimecards response)
    {
        foreach (var timecard in response.TimeCards)
        {
            if (timecard.Dates == null)
                continue;

            foreach (var day in timecard.Dates)
            {
                if (day == null)
                    continue;

                var record = CreateBaseRecord(
                    response, timecard);

                record["WorkDate"] =
                    ToTimecardDate(day.Date);

                record["FirstDayOfWeek"] =
                    ToTimecardDate(day.FirstDayOfWeek);

                record["IsFromFinal"] =
                    day.IsFromFinal;

                record["IsSoftLocked"] =
                    day.IsSoftLocked;

                record["SoftLocked"] =
                    day.SoftLocked;

                // Daily time totals
                var totals = day.LinesTotal;

                record["TotalSeconds"] =
                    totals?.Seconds;

                record["NonOTSeconds"] =
                    totals?.NonOTSeconds;

                record["OT1Seconds"] =
                    totals?.OT1Seconds;

                record["OT2Seconds"] =
                    totals?.OT2Seconds;

                record["BreakSeconds"] =
                    totals?.BreakSeconds;

                record["UnpaidSeconds"] =
                    totals?.UnpaidSeconds;

                // Collection counts
                record["LineCount"] =
                    day.Lines?.Count;

                record["CategoryCount"] =
                    day.Categories?.Count;

                // Approval fields
                AddApprovalStatus(
                    record, day.ApprovalStatus);

                record["ApprovalDescription"] =
                    day.ApprovalDesc;

                // Preserve JSON
                record["ApprovalStatus"] =
                    ToJson(day.ApprovalStatus);

                record["Alerts"] =
                    ToJson(day.Alerts);

                record["Categories"] =
                    ToJson(day.Categories);

                record["Lines"] =
                    ToJson(day.Lines);

                record["DatedNote"] =
                    ToJson(day.DatedNote);

                record["AdditionalData"] =
                    ToJson(day.AdditionalData);

                yield return record;
            }
        }
    }


    // =========================================================
    // TIMECARD LINES
    // =========================================================

    public static IEnumerable<object> MapTimecardLines(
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

                for (int lineIndex = 0;
                     lineIndex < day.Lines.Count;
                     lineIndex++)
                {
                    JsonElement line = day.Lines[lineIndex];

                    if (IsNull(line))
                        continue;

                    var record = CreateBaseRecord(
                        response, timecard);

                    record["WorkDate"] =
                        ToTimecardDate(day.Date);

                    record["ReportingDate"] =
                        GetDate(line, "ReportingDate");

                    record["LineIndex"] =
                        lineIndex;

                    record["LineEditReference"] =
                        GetInt64(line, "LineEditReference");

                    record["LineEditReferenceAsString"] =
                        GetIdentifierString(
                            line,
                            "LineEditReferenceAsString")
                        ?? GetIdentifierString(
                            line,
                            "LineEditReference");

                    record["TimeCardLineKind"] =
                        GetInt64(line, "TimeCardLineKind");

                    // -----------------------------------------
                    // LOCAL PUNCH TIMESTAMPS
                    // -----------------------------------------

                    record["InDT"] =
                        GetDateTime(line, "InDT");

                    record["OutDT"] =
                        GetDateTime(line, "OutDT");

                    record["InDTNotRounded"] =
                        GetDateTime(line, "inDTNotRounded");

                    record["OutDTNotRounded"] =
                        GetDateTime(line, "outDTNotRounded");

                    // -----------------------------------------
                    // UTC PUNCH TIMESTAMPS
                    // -----------------------------------------

                    record["InUTC"] =
                        GetSwipeclockUtcTimestamp(line, "InUTC");

                    record["OutUTC"] =
                        GetSwipeclockUtcTimestamp(line, "OutUTC");

                    record["InUTCNotRounded"] =
                        GetSwipeclockUtcTimestamp(line, "inUTCNotRounded");

                    record["OutUTCNotRounded"] =
                        GetSwipeclockUtcTimestamp(line, "outUTCNotRounded");

                    // -----------------------------------------
                    // SCHEDULED TIMESTAMPS
                    // -----------------------------------------

                    record["ScheduledInDT"] =
                        GetDateTime(line, "ScheduledInDT");

                    record["ScheduledOutDT"] =
                        GetDateTime(line, "ScheduledOutDT");

                    record["InDTSeconds"] =
                        GetInt64(line, "InDTSeconds");

                    record["OutDTSeconds"] =
                        GetInt64(line, "OutDTSeconds");

                    // -----------------------------------------
                    // PAYROLL CATEGORIES
                    // -----------------------------------------

                    record["BaseCategory"] =
                        GetString(line, "BaseCategory");

                    record["BaseCategoryR"] =
                        GetString(line, "BaseCategoryR");

                    record["BaseAmount"] =
                        GetDecimal(line, "BaseAmount");

                    // -----------------------------------------
                    // TIME MEASUREMENTS
                    // -----------------------------------------

                    string[] timeFields =
                    {
                        "Seconds",
                        "NonOTSeconds",
                        "OT1Seconds",
                        "OT2Seconds",
                        "BreakSeconds",
                        "UnpaidSeconds",
                        "ScheduledSeconds",
                        "OT1DayIndexSeconds",
                        "OTEligible"
                    };

                    foreach (string field in timeFields)
                    {
                        record[field] =
                            GetInt64(line, field);
                    }

                    // -----------------------------------------
                    // TIMECARD AND PUNCH STATUS FLAGS
                    // -----------------------------------------

                    string[] booleanFields =
                    {
                        "IsDeleted",
                        "IsFromFinal",
                        "IsClockedInNow",
                        "IsClockedInNowVoid",
                        "TimeOffIsEditable",
                        "InIsMissing",
                        "InIsRounded",
                        "InIsShadow",
                        "OutIsMissing",
                        "OutIsRounded",
                        "OutIsShadow",
                        "OutIsAutoCompleted"
                    };

                    foreach (string field in booleanFields)
                    {
                        record[field] =
                            GetBoolean(line, field);
                    }

                    // -----------------------------------------
                    // CUSTOM LABOR PROMPTS
                    // -----------------------------------------

                    record["ShiftLocation"] =
                        GetLineVariable(line, "ShiftLocation");

                    record["Injury"] =
                        GetLineVariable(line, "Injury");

                    record["Position"] =
                        GetLineVariable(line, "PPOSITION");

                    record["Location"] =
                        GetLineVariable(line, "PLOCATION");

                    record["HoursLimit"] =
                        GetLineVariable(line, "HoursLimit");

                    // -----------------------------------------
                    // COLLECTION COUNTS
                    // -----------------------------------------

                    record["EditEventCount"] =
                        GetArrayCount(line, "EditEvents");

                    record["AlertCount"] =
                        GetArrayCount(line, "Alerts");

                    // Expanded variable fields
                    record["VariableEditsCount"] =
                        BigQueryVariableConverter
                            .GetLineVariableInt64(line, "EDITS");

                    record["VariableSeconds"] =
                        BigQueryVariableConverter
                            .GetLineVariableInt64(line, "SECONDS");

                    record["VariableCount"] =
                        BigQueryVariableConverter
                            .GetLineVariableCount(line);


                    // -----------------------------------------
                    // PRESERVE NESTED JSON
                    // -----------------------------------------

                    string[] jsonFields =
                    {
                        "Variables",
                        "InPunchEvent",
                        "OutPunchEvent",
                        "EditEvents",
                        "Alerts",
                        "ChangeLog",
                        "AccrualBalanceChanges",
                        "OrgData",
                        "ScheduledPlace"
                    };

                    foreach (string field in jsonFields)
                    {
                        record[field] =
                            GetJson(line, field);
                    }

                    // =========================================================
// EXPANDED PUNCH EVENT FIELDS
// =========================================================

                    JsonElement? inPunchEvent =
                        GetProperty(line, "InPunchEvent");

                    JsonElement? outPunchEvent =
                        GetProperty(line, "OutPunchEvent");

// Unique punch event identifiers
                    record["InPunchEventId"] =
                        GetIdentifierString(inPunchEvent, "UniqueID");

                    record["OutPunchEventId"] =
                        GetIdentifierString(outPunchEvent, "UniqueID");

// Punch event sources
                    record["InPunchEventSource"] =
                        GetString(inPunchEvent, "EventSource");

                    record["OutPunchEventSource"] =
                        GetString(outPunchEvent, "EventSource");

// Punch classifications
                    record["InPunchType"] =
                        GetInt64(inPunchEvent, "PunchType");

                    record["OutPunchType"] =
                        GetInt64(outPunchEvent, "PunchType");

// Biometric flags
                    record["InPunchBioflag"] =
                        GetInt64(inPunchEvent, "Bioflag");

                    record["OutPunchBioflag"] =
                        GetInt64(outPunchEvent, "Bioflag");

                    // Preserve the complete original line.
                    record["RawLine"] =
                        ToJson(line);

                    yield return record;
                }
            }
        }
    }


    // =========================================================
    // TIMECARD LINE EDITS
    // =========================================================

    public static IEnumerable<object> MapTimecardLineEdits(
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

                        var record = CreateBaseRecord(
                            response, timecard);

                        record["WorkDate"] =
                            ToTimecardDate(day.Date);

                        record["ReportingDate"] =
                            GetDate(edit, "ReportingDate")
                            ?? GetDate(line, "ReportingDate");

                        record["OriginalDate"] =
                            GetDate(edit, "OriginalDate");

                        // Parent line identifiers
                        record["LineIndex"] =
                            lineIndex;

                        record["LineEditReference"] =
                            GetInt64(
                                line,
                                "LineEditReference");

                        // Edit event identifiers
                        record["EditEventIndex"] =
                            editIndex;

                        record["RecordNumber"] =
                            GetInt64(edit, "RecordNumber");

                        record["EditEventKind"] =
                            GetInt64(edit, "EditEventKind");

                        record["EmployeeId"] =
                            GetInt64(edit, "EmployeeId");

                        record["ClockNumber"] =
                            GetString(edit, "ClockNumber");

                        // Audit information
                        record["SavedUTC"] =
                            GetSwipeclockUtcTimestamp(edit, "SavedUTC");

                        record["SavedBy"] =
                            GetString(edit, "SavedBy");

                        record["SavedFrom"] =
                            GetString(edit, "SavedFrom");

                        record["EditComment"] =
                            GetString(edit, "EditComment");

                        // Original identifiers
                        record["OriginalPunchEvent"] =
                            GetIdentifierString(
                                edit,
                                "OriginalPunchEvent");

                        record["OriginalTimeCardLine"] =
                            GetIdentifierString(
                                edit,
                                "OriginalTimeCardLine");

                        // Preserve changed variables.
                        record["VariableEdits"] =
                            GetJson(edit, "VariableEdits");

                        // Preserve complete edit event.
                        record["RawEditEvent"] =
                            ToJson(edit);

                        yield return record;
                    }
                }
            }
        }
    }


    // =========================================================
    // TIMECARD SUMMARY CATEGORIES
    // =========================================================

    public static IEnumerable<object>
        MapTimecardSummaryCategories(
            ApiResponseTimecards response)
    {
        foreach (var timecard in response.TimeCards)
        {
            var categories =
                timecard.Summary?.Categories;

            if (categories == null)
                continue;

            for (int categoryIndex = 0;
                 categoryIndex < categories.Count;
                 categoryIndex++)
            {
                JsonElement category =
                    categories[categoryIndex];

                if (IsNull(category))
                    continue;

                var record = CreateBaseRecord(
                    response, timecard);

                record["CategoryIndex"] =
                    categoryIndex;

                // Payroll category names
                record["BaseCategory"] =
                    GetString(category, "BaseCategory");

                record["OT1Category"] =
                    GetString(category, "OT1Category");

                record["OT2Category"] =
                    GetString(category, "OT2Category");

                record["UnpaidCategory"] =
                    GetString(category, "UnpaidCategory");

                // Pay-period totals
                record["TotalSeconds"] =
                    GetDecimal(category, "TotalSeconds");

                record["TotalBaseSeconds"] =
                    GetInt64(category, "TotalBaseSeconds");

                record["TotalOT1Seconds"] =
                    GetInt64(category, "TotalOT1Seconds");

                record["TotalOT2Seconds"] =
                    GetInt64(category, "TotalOT2Seconds");

                record["TotalUnpaidSeconds"] =
                    GetInt64(
                        category, "TotalUnpaidSeconds");

                record["TotalBaseAmount"] =
                    GetDecimal(category, "TotalBaseAmount");

                // Additional payroll measurements
                var valueFields = GetProperty(
                    category,
                    "TotalTimeCardValueFields");

                record["Mileage"] =
                    GetDecimal(valueFields, "Mileage");

                record["MissingPunches"] =
                    GetDecimal(
                        valueFields, "MissingPunches");

                record["EditedPunches"] =
                    GetDecimal(
                        valueFields, "EditedPunches");

                record["AdditionalPay"] =
                    GetDecimal(
                        valueFields, "AdditionalPay");

                // Preserve nested value fields.
                record["TotalTimeCardValueFields"] =
                    ToJson(valueFields);

                // Preserve complete summary category.
                record["RawCategory"] =
                    ToJson(category);

                yield return record;
            }
        }
    }


    // =========================================================
    // TIMECARD NOTIFICATIONS
    // =========================================================

    public static IEnumerable<object>
        MapTimecardNotifications(
            ApiResponseTimecards response)
    {
        foreach (var timecard in response.TimeCards)
        {
            var notifications =
                timecard.Notifications;

            if (notifications == null)
                continue;

            for (int notificationIndex = 0;
                 notificationIndex < notifications.Count;
                 notificationIndex++)
            {
                var notification =
                    notifications[notificationIndex];

                if (notification == null)
                    continue;

                var record = CreateBaseRecord(
                    response, timecard);

                record["NotificationIndex"] =
                    notificationIndex;

                record["NotificationDate"] =
                    ToDate(notification.Date);

                record["StartDate"] =
                    ToDate(notification.StartDate);

                record["EndDate"] =
                    ToDate(notification.EndDate);

                record["Subject"] =
                    notification.Subject;

                record["Message"] =
                    notification.Message;

                record["ShortMessage"] =
                    notification.ShortMessage;

                record["Seconds"] =
                    notification.Seconds;

                record["NotConsideredOtInSeconds"] =
                    notification.NotConsideredOtInSeconds;

                record["AdditionalData"] =
                    ToJson(notification.AdditionalData);

                yield return record;
            }
        }
    }
}