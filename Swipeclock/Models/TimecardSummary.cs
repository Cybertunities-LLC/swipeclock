using System.Text.Json;
using Swipeclock.Models;

public class ApiResponseTimecardSummary : ApiResponseBase
{
    public TimecardLocalizationInfo? LocalizationInfo { get; set; }
    public TimecardSummaryPayPeriod? PayPeriod { get; set; }

    public List<string> PunchInOutTypes { get; set; } = new();

    public Dictionary<string, TimecardPunchCategory> PunchCategories { get; set; } = new();

    public List<TimecardSummaryRecord> TimeCards { get; set; } = new();

    public TimecardSummaryTotals? Totals { get; set; }
    public TimecardSummaryCounts? Counts { get; set; }


// Pagination metadata
    public int? TotalCount { get; set; }

    public int? TotalPages { get; set; }

    public int? ResultCount { get; set; }

    public string? NextPageLink { get; set; }

    public string? PrevPageLink { get; set; }

// Preserve additional API response fields.
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string, JsonElement>? AdditionalData { get; set; }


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

public class TimecardSummaryRecord : SwipeClockSiteRecordBase
{
    public TimecardEmployee? Employee { get; set; }

    public int MissCount { get; set; }
    public int EditCount { get; set; }
    public int AlertCount { get; set; }
    public int LineCount { get; set; }

    public bool IsClockedInNow { get; set; }

    public TimecardSummaryApprovals? Approvals { get; set; }
    public TimecardSummaryDetails? Summary { get; set; }
}

public class TimecardSummaryApprovals
{
    public TimecardApprovalStatus? Status { get; set; }
}

public class TimecardSummaryDetails
{
    public Dictionary<string, JsonElement> NumericPrompts { get; set; } = new();

    public List<JsonElement> Categories { get; set; } = new();
}

public class TimecardSummaryPayPeriod
{
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
    public string? NextStartDate { get; set; }
    public string? PrevStartDate { get; set; }

    public bool IsFinalized { get; set; }
}

public class TimecardSummaryTotals
{
    public Dictionary<string, double> Regular { get; set; } = new();

    public Dictionary<string, double> Other { get; set; } = new();

    public Dictionary<string, double> Amount { get; set; } = new();

    public Dictionary<string, double> Overtime { get; set; } = new();

    public Dictionary<string, double> TimeOff { get; set; } = new();

    public Dictionary<string, double> NumericPrompts { get; set; } = new();
}

public class TimecardSummaryCounts
{
    public int Employee { get; set; }
}