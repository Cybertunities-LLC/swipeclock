using System.Text.Json;
using Swipeclock.Models;

public class ApiResponseRules : ApiResponseBaseList<Rule>
{
}

public class Rule : SwipeClockSiteRecordBase
{
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Category { get; set; }
    public string? Status { get; set; }
    public string? EmpSelectorConfiguration { get; set; }
    public DateTime? EnableOnOrAfterDate { get; set; }
    public string? ConfigPageTitle { get; set; }

    public JsonElement? XmlConfiguration { get; set; }
}