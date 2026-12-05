
using System.Text.Json;
using System.Text.Json.Serialization;
using Swipeclock.Models;

public class ApiResponseTimecards : ApiResponseBase
{
    public TimecardSiteTimeZone? SiteTimeZone { get; set; }
    public TimecardLocalizationInfo? LocalizationInfo { get; set; }

    public string? PayPeriodBeginDate { get; set; }
    public string? PayPeriodEndDate { get; set; }
    public string? PayPeriodPrevBeginDate { get; set; }
    public string? PayPeriodNextBeginDate { get; set; }

    public Dictionary<string, TimecardClockPrompt> ClockPrompts
        { get; set; } = new();

    public List<string> PunchInOutTypes
        { get; set; } = new();

    public Dictionary<string, TimecardClockPrompt> ClockPromptsG
        { get; set; } = new();

    public Dictionary<string, TimecardPunchCategory> PunchCategories
        { get; set; } = new();

    public bool IntelligentClock { get; set; }

    public List<Timecard> TimeCards
        { get; set; } = new();

    public string? SignatureText { get; set; }

    public List<TimecardField> TimeCardFields
        { get; set; } = new();

    public List<string> UserPermissions
        { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }

    public override void SetSiteId(string siteId)
    {
        base.SetSiteId(siteId);

        foreach (var timecard in TimeCards)
            timecard.SiteId = siteId;
    }

    public override void SetSnapshotAtUtc(DateTimeOffset timestamp)
    {
        base.SetSnapshotAtUtc(timestamp);

        foreach (var timecard in TimeCards)
            timecard.SnapshotAtUtc = timestamp;
    }
}


// =============================================================
// TIMECARD
// =============================================================

public class Timecard : SwipeClockSiteRecordBase
{
    public TimecardEmployee? Employee { get; set; }
    public TimecardApprovals? Approvals { get; set; }
    public TimecardSummary? Summary { get; set; }

    public List<TimecardDay> Dates
        { get; set; } = new();

    public List<TimecardNotification> Notifications
        { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// EMPLOYEE
// =============================================================

public class TimecardEmployee
{
    public List<string> ClockNumbers
        { get; set; } = new();

    public TimecardEmployeeVariables? Variables { get; set; }

    [JsonPropertyName("siteNumber")]
    public long SiteNumber { get; set; }

    public bool EnforceSchedule { get; set; }

    public long UniqueID { get; set; }
    public long RevisionID { get; set; }

    public string? EmployeeCode { get; set; }
    public string? LastName { get; set; }
    public string? FirstName { get; set; }
    public string? MiddleName { get; set; }
    public string? Designation { get; set; }
    public string? TimeZone { get; set; }

    public TimecardDate? StartDate { get; set; }
    public TimecardDate? EndDate { get; set; }

    public string? Email { get; set; }
    public string? Phone { get; set; }

    public bool WebClockEnabled { get; set; }
    public string? Supervisor { get; set; }

    public bool EssRuleEditingRights { get; set; }

    public bool TimeCardApprovalRuleEmployeesApprovalRights
        { get; set; }

    public string? TimeCardApprovalRuleEmployeeEditsAfterApproval
        { get; set; }

    public TimecardNoteOptions? NoteOptions { get; set; }

    public double PunchJoinSpan { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// EMPLOYEE VARIABLES
// =============================================================

public class TimecardEmployeeVariables
{
    public List<JsonElement> Items
        { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// NOTE OPTIONS
// =============================================================

public class TimecardNoteOptions
{
    public bool View { get; set; }
    public bool Edit { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// APPROVALS
// =============================================================

public class TimecardApprovals
{
    public TimecardApprovalStatus? Status { get; set; }

    public string? Hash { get; set; }
    public string? ApprovalSet { get; set; }
    public string? IssuableApprovalKind { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// APPROVAL STATUS
// =============================================================

public class TimecardApprovalStatus
{
    public bool SupervisorCanApproveTimeCard { get; set; }

    public bool EmployeeApprovalsEnabled { get; set; }
    public bool EmployeeApprovalValid { get; set; }
    public bool EmployeeApprovalLacking { get; set; }
    public bool EmployeeApprovalWasInvalidated { get; set; }

    public bool SupervisorApprovalsEnabled { get; set; }
    public bool SupervisorApprovalValid { get; set; }
    public bool SupervisorApprovalLacking { get; set; }
    public bool SupervisorApprovalWasInvalidated { get; set; }

    public bool ManagementApprovalsEnabled { get; set; }
    public bool ManagementApprovalValid { get; set; }
    public bool ManagementApprovalLacking { get; set; }
    public bool ManagementApprovalWasInvalidated { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// TIMECARD DAY
// =============================================================

public class TimecardDay
{
    public JsonElement? Alerts { get; set; }

    public TimecardApprovalStatus? ApprovalStatus { get; set; }

    public JsonElement? DatedNote { get; set; }

    [JsonPropertyName("approvalDesc")]
    public string? ApprovalDesc { get; set; }

    [JsonPropertyName("softLocked")]
    public bool SoftLocked { get; set; }

    public TimecardDate? Date { get; set; }
    public TimecardDate? PayPeriodBeginDate { get; set; }
    public TimecardDate? PayPeriodEndDate { get; set; }
    public TimecardDate? FirstDayOfWeek { get; set; }

    public bool IsFromFinal { get; set; }
    public bool IsSoftLocked { get; set; }

    public List<JsonElement> Lines
        { get; set; } = new();

    public List<JsonElement> Categories
        { get; set; } = new();

    public TimecardLinesTotal? LinesTotal { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// DATE
// =============================================================

public class TimecardDate
{
    public int Year { get; set; }
    public int Month { get; set; }
    public int Day { get; set; }

    public string? Value { get; set; }

    public int DayOfWeek { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// DAILY LINE TOTALS
// =============================================================

public class TimecardLinesTotal
{
    public long Seconds { get; set; }
    public long NonOTSeconds { get; set; }
    public long OT1Seconds { get; set; }
    public long OT2Seconds { get; set; }
    public long UnpaidSeconds { get; set; }
    public long BreakSeconds { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// TIMECARD SUMMARY
// =============================================================

public class TimecardSummary
{
    public JsonElement? CategoryLaborPromptGrouping
        { get; set; }

    public List<JsonElement> Lines
        { get; set; } = new();

    public List<JsonElement> Categories
        { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// NOTIFICATIONS
// =============================================================

public class TimecardNotification
{
    public string? Date { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }

    public decimal? Seconds { get; set; }
    public decimal? NotConsideredOtInSeconds { get; set; }

    public string? Message { get; set; }
    public string? ShortMessage { get; set; }
    public string? Subject { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// TIMECARD FIELD
// =============================================================

public class TimecardField
{
    public string? VariableName { get; set; }

    public bool PermissionToSee { get; set; }
    public bool PermissionToEdit { get; set; }
    public bool IsPayColumn { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// CLOCK PROMPT
// =============================================================

public class TimecardClockPrompt
{
    public string? DisplayText { get; set; }
    public string? HeaderName { get; set; }
    public string? VariableName { get; set; }
    public string? Name { get; set; }
    public string? Assignment { get; set; }

    public List<string> List
        { get; set; } = new();

    public int LengthMinimum { get; set; }
    public int LengthMaximum { get; set; }

    public bool Visible { get; set; }
    public bool Required { get; set; }
    public bool Editable { get; set; }

    public string? DataType { get; set; }
    public string? DataCollectionMode { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// PUNCH CATEGORY
// =============================================================

public class TimecardPunchCategory
{
    public bool Accruable { get; set; }

    [JsonPropertyName("_baseCategory")]
    public string? BaseCategory { get; set; }

    [JsonPropertyName("_ot1Name")]
    public string? OT1Name { get; set; }

    [JsonPropertyName("_ot2Name")]
    public string? OT2Name { get; set; }

    public bool IsRegular { get; set; }
    public int OTEligible { get; set; }
    public string? OutputValueColumn { get; set; }

    public bool SelectableAmount { get; set; }
    public bool SelectableHours { get; set; }
    public bool SelectableTimes { get; set; }

    public int SortKey { get; set; }

    public bool TimeOffRequestable { get; set; }
    public string? UnpaidName { get; set; }
    public bool UserSelectable { get; set; }

    [JsonPropertyName("m_BaseCategoryLong")]
    public string? BaseCategoryLong { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// SITE TIME ZONE
// =============================================================

public class TimecardSiteTimeZone
{
    public string? TimeZoneID { get; set; }

    public bool Popular { get; set; }
    public bool HasDST { get; set; }

    public JsonElement? TimeZoneInfo { get; set; }

    public string? AbbreviationNow { get; set; }
    public int OffsetMinutes { get; set; }
    public double OffsetHours { get; set; }
    public string? FriendlyTimeZone { get; set; }
    public string? Now { get; set; }

    public TimecardDate? Today { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}


// =============================================================
// LOCALIZATION INFORMATION
// =============================================================

public class TimecardLocalizationInfo
{
    public int CurrencyDecimalPlaces { get; set; }

    public string? CurrencySymbol { get; set; }

    public bool DayBeforeMonth { get; set; }

    public string? DecimalPoint { get; set; }
    public string? ThousandsSeparator { get; set; }

    public int TimeUnits { get; set; }

    public bool RoundSecondsToTimeUnitSetting { get; set; }
    public bool Use24HourTime { get; set; }
    public bool YearBeforeDate { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData
        { get; set; }
}
