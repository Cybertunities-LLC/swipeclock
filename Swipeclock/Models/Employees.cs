
using Swipeclock.Models;

public class ApiResponseBaseEmployee : ApiResponsePaged<Employee>
{
}

public class Employee : SwipeClockSiteRecordBase
{
    public long RecordNumber { get; set; }
    public string? EmployeeCode { get; set; }
    public string? FirstName { get; set; }
    public string? MiddleName { get; set; }
    public string? LastName { get; set; }
    public string? Designation { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? StartDate { get; set; }
    public string? EndDate { get; set; }
    public bool ExportBlock { get; set; }
    public bool WebClockEnabled { get; set; }
    public bool EnforceSchedule { get; set; }
    public string? Name2 { get; set; }
    public bool MobilePunchEnabled { get; set; }
    public bool MobileEnabled { get; set; }
    public List<object> Groups { get; set; } = new();
    public Guid EmployeeGuid { get; set; }
    public List<EmployeeIdentifier> Identifiers { get; set; } = new();
    public EmployeeLoginInfo? LoginInfo { get; set; }
    public List<EmployeeState> States { get; set; } = new();
}

public class EmployeeIdentifier
{
    public string? Id { get; set; }
}

public class EmployeeLoginInfo
{
    public Guid? LoginGuid { get; set; }
    public bool UnifiedLoginEnabled { get; set; }
}

public class EmployeeState
{
    public string? EffectiveDate { get; set; }
    public Dictionary<string, string> Variables { get; set; } = new();
}