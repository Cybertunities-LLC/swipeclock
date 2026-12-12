using Google.Apis.Bigquery.v2.Data;
using Google.Cloud.BigQuery.V2;

public static class BigQueryTimecardSchemas
{
    // =========================================================
    // COMMON TIMECARD IDENTIFIERS
    // =========================================================

    private static TableSchemaBuilder CreateBaseSchema()
    {
        return new TableSchemaBuilder
        {
            {
                "SiteId", BigQueryDbType.String,
                BigQueryFieldMode.Required
            },

            {
                "SnapshotAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },

            {
                "RunId", BigQueryDbType.String,
                BigQueryFieldMode.Nullable
            },

            {
                "CapturedAtUtc", BigQueryDbType.Timestamp,
                BigQueryFieldMode.Nullable
            },

            { "EmployeeUniqueId", BigQueryDbType.Int64 },
            { "EmployeeCode", BigQueryDbType.String },

            { "PayPeriodBeginDate", BigQueryDbType.Date },
            { "PayPeriodEndDate", BigQueryDbType.Date }
        };
    }


    // =========================================================
    // COMMON VARIABLE SCHEMA
    // =========================================================

    private static TableSchemaBuilder CreateVariableSchema()
    {
        var schema = CreateBaseSchema();

        schema.Add("WorkDate", BigQueryDbType.Date);

        schema.Add("LineIndex", BigQueryDbType.Int64);
        schema.Add("LineEditReference", BigQueryDbType.Int64);

        return schema;
    }


    // =========================================================
    // COMMON VARIABLE VALUE FIELDS
    // =========================================================

    private static void AddVariableValueFields(
        TableSchemaBuilder schema)
    {
        schema.Add("VariableIndex", BigQueryDbType.Int64);

        schema.Add("VariableName", BigQueryDbType.String);
        schema.Add("VariableType", BigQueryDbType.String);
        schema.Add("VariableValue", BigQueryDbType.String);

        schema.Add("VariableNumericValue", BigQueryDbType.Numeric);
        schema.Add("VariableBooleanValue", BigQueryDbType.Bool);

        // Preserve the complete original variable.
        schema.Add("RawVariable", BigQueryDbType.Json);
    }


    // =========================================================
    // TIMECARD DATES
    // =========================================================

    public static TableSchema TimecardDates()
    {
        var schema = CreateBaseSchema();

        schema.Add("WorkDate", BigQueryDbType.Date);
        schema.Add("FirstDayOfWeek", BigQueryDbType.Date);

        schema.Add("IsFromFinal", BigQueryDbType.Bool);
        schema.Add("IsSoftLocked", BigQueryDbType.Bool);
        schema.Add("SoftLocked", BigQueryDbType.Bool);

        // Daily totals
        schema.Add("TotalSeconds", BigQueryDbType.Int64);
        schema.Add("NonOTSeconds", BigQueryDbType.Int64);
        schema.Add("OT1Seconds", BigQueryDbType.Int64);
        schema.Add("OT2Seconds", BigQueryDbType.Int64);
        schema.Add("BreakSeconds", BigQueryDbType.Int64);
        schema.Add("UnpaidSeconds", BigQueryDbType.Int64);

        schema.Add("LineCount", BigQueryDbType.Int64);
        schema.Add("CategoryCount", BigQueryDbType.Int64);

        // Employee approval
        schema.Add("EmployeeApprovalsEnabled", BigQueryDbType.Bool);
        schema.Add("EmployeeApprovalValid", BigQueryDbType.Bool);
        schema.Add("EmployeeApprovalLacking", BigQueryDbType.Bool);
        schema.Add("EmployeeApprovalWasInvalidated", BigQueryDbType.Bool);

        // Supervisor approval
        schema.Add("SupervisorApprovalsEnabled", BigQueryDbType.Bool);
        schema.Add("SupervisorApprovalValid", BigQueryDbType.Bool);
        schema.Add("SupervisorApprovalLacking", BigQueryDbType.Bool);
        schema.Add("SupervisorApprovalWasInvalidated", BigQueryDbType.Bool);
        schema.Add("SupervisorCanApproveTimeCard", BigQueryDbType.Bool);

        // Management approval
        schema.Add("ManagementApprovalsEnabled", BigQueryDbType.Bool);
        schema.Add("ManagementApprovalValid", BigQueryDbType.Bool);
        schema.Add("ManagementApprovalLacking", BigQueryDbType.Bool);
        schema.Add("ManagementApprovalWasInvalidated", BigQueryDbType.Bool);

        schema.Add("ApprovalDescription", BigQueryDbType.String);

        // Preserve nested JSON
        schema.Add("ApprovalStatus", BigQueryDbType.Json);
        schema.Add("Alerts", BigQueryDbType.Json);
        schema.Add("Categories", BigQueryDbType.Json);
        schema.Add("Lines", BigQueryDbType.Json);
        schema.Add("DatedNote", BigQueryDbType.Json);
        schema.Add("AdditionalData", BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD LINES
    // =========================================================

    public static TableSchema TimecardLines()
    {
        var schema = CreateBaseSchema();

        schema.Add("WorkDate", BigQueryDbType.Date);
        schema.Add("ReportingDate", BigQueryDbType.Date);

        schema.Add("LineIndex", BigQueryDbType.Int64);
        schema.Add("LineEditReference", BigQueryDbType.Int64);
        schema.Add("LineEditReferenceAsString", BigQueryDbType.String);

        schema.Add("TimeCardLineKind", BigQueryDbType.Int64);

        // Local punch timestamps
        schema.Add("InDT", BigQueryDbType.DateTime);
        schema.Add("OutDT", BigQueryDbType.DateTime);
        schema.Add("InDTNotRounded", BigQueryDbType.DateTime);
        schema.Add("OutDTNotRounded", BigQueryDbType.DateTime);

        // UTC punch timestamps
        schema.Add("InUTC", BigQueryDbType.Timestamp);
        schema.Add("OutUTC", BigQueryDbType.Timestamp);
        schema.Add("InUTCNotRounded", BigQueryDbType.Timestamp);
        schema.Add("OutUTCNotRounded", BigQueryDbType.Timestamp);

        // Scheduled timestamps
        schema.Add("ScheduledInDT", BigQueryDbType.DateTime);
        schema.Add("ScheduledOutDT", BigQueryDbType.DateTime);

        schema.Add("InDTSeconds", BigQueryDbType.Int64);
        schema.Add("OutDTSeconds", BigQueryDbType.Int64);

        // Payroll categories
        schema.Add("BaseCategory", BigQueryDbType.String);
        schema.Add("BaseCategoryR", BigQueryDbType.String);
        schema.Add("BaseAmount", BigQueryDbType.Numeric);

        // Time measurements
        schema.Add("Seconds", BigQueryDbType.Int64);
        schema.Add("NonOTSeconds", BigQueryDbType.Int64);
        schema.Add("OT1Seconds", BigQueryDbType.Int64);
        schema.Add("OT2Seconds", BigQueryDbType.Int64);
        schema.Add("BreakSeconds", BigQueryDbType.Int64);
        schema.Add("UnpaidSeconds", BigQueryDbType.Int64);
        schema.Add("ScheduledSeconds", BigQueryDbType.Int64);
        schema.Add("OT1DayIndexSeconds", BigQueryDbType.Int64);
        schema.Add("OTEligible", BigQueryDbType.Int64);

        // Timecard status flags
        schema.Add("IsDeleted", BigQueryDbType.Bool);
        schema.Add("IsFromFinal", BigQueryDbType.Bool);
        schema.Add("IsClockedInNow", BigQueryDbType.Bool);
        schema.Add("IsClockedInNowVoid", BigQueryDbType.Bool);
        schema.Add("TimeOffIsEditable", BigQueryDbType.Bool);

        // Punch status flags
        schema.Add("InIsMissing", BigQueryDbType.Bool);
        schema.Add("InIsRounded", BigQueryDbType.Bool);
        schema.Add("InIsShadow", BigQueryDbType.Bool);

        schema.Add("OutIsMissing", BigQueryDbType.Bool);
        schema.Add("OutIsRounded", BigQueryDbType.Bool);
        schema.Add("OutIsShadow", BigQueryDbType.Bool);
        schema.Add("OutIsAutoCompleted", BigQueryDbType.Bool);

        // TEAM-specific labor prompts
        schema.Add("ShiftLocation", BigQueryDbType.String);
        schema.Add("Injury", BigQueryDbType.String);
        schema.Add("Position", BigQueryDbType.String);
        schema.Add("Location", BigQueryDbType.String);
        schema.Add("HoursLimit", BigQueryDbType.String);

        // Collection counts
        schema.Add("EditEventCount", BigQueryDbType.Int64);
        schema.Add("AlertCount", BigQueryDbType.Int64);

        // Expanded variable fields
        schema.Add("VariableEditsCount", BigQueryDbType.Int64);
        schema.Add("VariableSeconds", BigQueryDbType.Int64);
        schema.Add("VariableCount", BigQueryDbType.Int64);

        // Preserve complex structures
        schema.Add("Variables", BigQueryDbType.Json);
        schema.Add("InPunchEvent", BigQueryDbType.Json);
        schema.Add("OutPunchEvent", BigQueryDbType.Json);

        // =========================================================
// EXPANDED PUNCH EVENT FIELDS
// =========================================================

// Unique punch event identifiers
        schema.Add("InPunchEventId", BigQueryDbType.String);
        schema.Add("OutPunchEventId", BigQueryDbType.String);

// Origin of each punch event
        schema.Add("InPunchEventSource", BigQueryDbType.String);
        schema.Add("OutPunchEventSource", BigQueryDbType.String);

// Punch classifications
        schema.Add("InPunchType", BigQueryDbType.Int64);
        schema.Add("OutPunchType", BigQueryDbType.Int64);

// Biometric flags
        schema.Add("InPunchBioflag", BigQueryDbType.Int64);
        schema.Add("OutPunchBioflag", BigQueryDbType.Int64);

        schema.Add("EditEvents", BigQueryDbType.Json);
        schema.Add("Alerts", BigQueryDbType.Json);
        schema.Add("ChangeLog", BigQueryDbType.Json);
        schema.Add("AccrualBalanceChanges", BigQueryDbType.Json);
        schema.Add("OrgData", BigQueryDbType.Json);
        schema.Add("ScheduledPlace", BigQueryDbType.Json);

        // Preserve the entire original line
        schema.Add("RawLine", BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD LINE VARIABLES
    // =========================================================

    public static TableSchema TimecardLineVariables()
    {
        var schema = CreateVariableSchema();

        AddVariableValueFields(schema);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD LINE EDITS
    // =========================================================

    public static TableSchema TimecardLineEdits()
    {
        var schema = CreateBaseSchema();

        schema.Add("WorkDate", BigQueryDbType.Date);
        schema.Add("ReportingDate", BigQueryDbType.Date);
        schema.Add("OriginalDate", BigQueryDbType.Date);

        schema.Add("LineIndex", BigQueryDbType.Int64);
        schema.Add("LineEditReference", BigQueryDbType.Int64);

        schema.Add("EditEventIndex", BigQueryDbType.Int64);
        schema.Add("RecordNumber", BigQueryDbType.Int64);
        schema.Add("EditEventKind", BigQueryDbType.Int64);

        schema.Add("EmployeeId", BigQueryDbType.Int64);
        schema.Add("ClockNumber", BigQueryDbType.String);

        schema.Add("SavedUTC", BigQueryDbType.Timestamp);
        schema.Add("SavedBy", BigQueryDbType.String);
        schema.Add("SavedFrom", BigQueryDbType.String);

        schema.Add("EditComment", BigQueryDbType.String);
        schema.Add("OriginalPunchEvent", BigQueryDbType.String);
        schema.Add("OriginalTimeCardLine", BigQueryDbType.String);

        schema.Add("VariableEdits", BigQueryDbType.Json);

        // Preserve complete edit event
        schema.Add("RawEditEvent", BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD LINE EDIT VARIABLES
    // =========================================================

    public static TableSchema TimecardLineEditVariables()
    {
        var schema = CreateVariableSchema();

        // Identify the parent edit event
        schema.Add("EditEventIndex", BigQueryDbType.Int64);
        schema.Add("RecordNumber", BigQueryDbType.Int64);

        AddVariableValueFields(schema);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD SUMMARY CATEGORIES
    // =========================================================

    public static TableSchema TimecardSummaryCategories()
    {
        var schema = CreateBaseSchema();

        schema.Add("CategoryIndex", BigQueryDbType.Int64);

        schema.Add("BaseCategory", BigQueryDbType.String);
        schema.Add("OT1Category", BigQueryDbType.String);
        schema.Add("OT2Category", BigQueryDbType.String);
        schema.Add("UnpaidCategory", BigQueryDbType.String);

        // Pay-period totals
        schema.Add("TotalSeconds", BigQueryDbType.Numeric);
        schema.Add("TotalBaseSeconds", BigQueryDbType.Int64);
        schema.Add("TotalOT1Seconds", BigQueryDbType.Int64);
        schema.Add("TotalOT2Seconds", BigQueryDbType.Int64);
        schema.Add("TotalUnpaidSeconds", BigQueryDbType.Int64);

        schema.Add("TotalBaseAmount", BigQueryDbType.Numeric);

        // Timecard value fields
        schema.Add("Mileage", BigQueryDbType.Numeric);
        schema.Add("MissingPunches", BigQueryDbType.Numeric);
        schema.Add("EditedPunches", BigQueryDbType.Numeric);
        schema.Add("AdditionalPay", BigQueryDbType.Numeric);

        schema.Add("TotalTimeCardValueFields", BigQueryDbType.Json);

        // Preserve complete summary category
        schema.Add("RawCategory", BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD NOTIFICATIONS
    // =========================================================

    public static TableSchema TimecardNotifications()
    {
        var schema = CreateBaseSchema();

        schema.Add("NotificationIndex", BigQueryDbType.Int64);

        schema.Add("NotificationDate", BigQueryDbType.Date);
        schema.Add("StartDate", BigQueryDbType.Date);
        schema.Add("EndDate", BigQueryDbType.Date);

        schema.Add("Subject", BigQueryDbType.String);
        schema.Add("Message", BigQueryDbType.String);
        schema.Add("ShortMessage", BigQueryDbType.String);

        schema.Add("Seconds", BigQueryDbType.Numeric);

        schema.Add(
            "NotConsideredOtInSeconds",
            BigQueryDbType.Numeric);

        schema.Add("AdditionalData", BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD APPROVALS
    // =========================================================

    public static TableSchema TimecardApprovals()
    {
        var schema = CreateBaseSchema();

        schema.Add("ApprovalHash", BigQueryDbType.String);
        schema.Add("IssuableApprovalKind", BigQueryDbType.String);

        // Decoded XML attributes
        schema.Add("ApprovedAtUtc", BigQueryDbType.Timestamp);
        schema.Add("ApprovalKind", BigQueryDbType.String);
        schema.Add("ApprovedBy", BigQueryDbType.String);

        schema.Add("BeginDate", BigQueryDbType.Date);
        schema.Add("EndDate", BigQueryDbType.Date);

        schema.Add(
            "ApprovedDates",
            BigQueryDbType.Date,
            BigQueryFieldMode.Repeated);

        schema.Add("ApprovedDayCount", BigQueryDbType.Int64);

        // Preserve references to approved objects
        schema.Add("ApprovedDays", BigQueryDbType.Json);

        // Actual approval validity
        schema.Add("EmployeeApprovalValid", BigQueryDbType.Bool);
        schema.Add("SupervisorApprovalValid", BigQueryDbType.Bool);
        schema.Add("ManagementApprovalValid", BigQueryDbType.Bool);

        // Preserve both encoded and decoded data
        schema.Add("ApprovalSetBase64", BigQueryDbType.String);
        schema.Add("ApprovalSetXml", BigQueryDbType.String);

        schema.Add("DecodeSucceeded", BigQueryDbType.Bool);
        schema.Add("DecodeError", BigQueryDbType.String);

        schema.Add("RawApprovals", BigQueryDbType.Json);

        return schema.Build();
    }
}