using Swipeclock.Models;

public class ApiResponseTimecardPunchStatus : ApiResponseBase
{
    public long Site { get; set; }
    public TimecardPunchPayPeriod? PayPeriod { get; set; }
    public TimecardPunchFinalization? Finalization { get; set; }

    public List<TimecardPunchEmployee> Employees { get; set; } = new();

    public override void SetSiteId(string siteId)
    {
        base.SetSiteId(siteId);

        foreach (var employee in Employees)
            employee.SiteId = siteId;
    }

    public override void SetSnapshotAtUtc(DateTimeOffset timestamp)
    {
        base.SetSnapshotAtUtc(timestamp);

        foreach (var employee in Employees)
            employee.SnapshotAtUtc = timestamp;
    }
}

public class TimecardPunchPayPeriod
{
    public string? Begin { get; set; }
    public string? End { get; set; }
}

public class TimecardPunchFinalization
{
    public string? Last { get; set; }
}

public class TimecardPunchEmployee : SwipeClockSiteRecordBase
{
    // Employee fields can be added when we have
    // a response containing populated Employees.
}