using System.Text.Json;
using Swipeclock.Models;

public class ApiResponseTimeoffRequestCategories : ApiResponseBase
{
    public List<string> Results { get; set; } = new();

    public override void Deserialize(string json)
    {
        Results = JsonSerializer.Deserialize<List<string>>(json)
                  ?? new();
    }
}