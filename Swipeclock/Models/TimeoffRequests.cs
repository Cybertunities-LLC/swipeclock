using System.Text.Json;
using System.Text.Json.Serialization;
using Swipeclock.Models;

public class ApiResponseTimeoffRequests
    : ApiResponsePaged<TimeoffRequest>
{
}

public class TimeoffRequest : SwipeClockSiteRecordBase
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement> AdditionalData
    { get; set; } = new();
}