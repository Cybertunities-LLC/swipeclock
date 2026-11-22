using Swipeclock.Models;

public class ApiResponseLogins : ApiResponsePaged<Login>
{
}

public class Login : SwipeClockSiteRecordBase
{
    public string? LoginName { get; set; }
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }

    public Guid Guid { get; set; }

    public string? SiteNumber { get; set; }
    public string? SiteName { get; set; }

    public string? AccountType { get; set; }
    public int AccountTypeNumber { get; set; }

    public bool HasLinkedEmployee { get; set; }
}