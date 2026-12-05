namespace Swipeclock.Models;

using System.Text.Json;

public interface ISwipeClockSiteRecord
{
    string SiteId { get; set; }
}

public abstract class SwipeClockSiteRecordBase : ISwipeClockSiteRecord
{
    private string? _siteId;
    public DateTimeOffset? SnapshotAtUtc { get; set; } 

    public string SiteId
    {
        get => _siteId ?? throw new InvalidOperationException(
            "SiteId has not been initialized.");

        set => _siteId = !string.IsNullOrWhiteSpace(value)
            ? value
            : throw new ArgumentException(
                "SiteId cannot be null or empty.", nameof(value));
    }
}

public abstract class ApiResponseBase : SwipeClockSiteRecordBase
{
    protected static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public virtual void Deserialize(string json)
    {
        var data = JsonSerializer.Deserialize(
                       json, GetType(), JsonOptions)
                   ?? throw new JsonException("Empty API response.");

        foreach (var property in GetType().GetProperties())
        {
            // SiteId is assigned separately after deserialization.
            if (property.Name == nameof(SiteId))
                continue;

            if (property.CanRead && property.CanWrite)
                property.SetValue(this, property.GetValue(data));
        }
    }

    public virtual void SetSiteId(string siteId)
    {
        SiteId = siteId;
    }
    
    public virtual void SetSnapshotAtUtc(DateTimeOffset timestamp)
    {
        SnapshotAtUtc = timestamp;
    }
}

// For endpoints returning raw JSON arrays.
public abstract class ApiResponseBaseList<TItem> : ApiResponseBase
    where TItem : SwipeClockSiteRecordBase
{
    public List<TItem> Results { get; set; } = new();

    public override void Deserialize(string json)
    {
        Results = JsonSerializer.Deserialize<List<TItem>>(
                      json, JsonOptions)
                  ?? throw new JsonException("Expected a JSON array.");
    }

    public override void SetSiteId(string siteId)
    {
        base.SetSiteId(siteId);

        foreach (TItem item in Results)
            item.SiteId = siteId;
    }
    
    public override void SetSnapshotAtUtc(DateTimeOffset timestamp)
    {
        base.SetSnapshotAtUtc(timestamp);

        foreach (TItem item in Results)
        {
            item.SnapshotAtUtc = timestamp;
        }
    }
}

// For endpoints returning paginated JSON objects.
public abstract class ApiResponsePaged<TItem> : ApiResponseBase
    where TItem : SwipeClockSiteRecordBase
{
    public int TotalCount { get; set; }
    public int TotalPages { get; set; }
    public string? PrevPageLink { get; set; }
    public string? NextPageLink { get; set; }
    public int ResultCount { get; set; }
    public DateTimeOffset? SnapshotAtUtc { get; set; } 

    public List<TItem> Results { get; set; } = new();

    public override void SetSiteId(string siteId)
    {
        base.SetSiteId(siteId);

        foreach (TItem item in Results)
            item.SiteId = siteId;
    }
    
    public override void SetSnapshotAtUtc(DateTimeOffset timestamp)
    {
        base.SetSnapshotAtUtc(timestamp);

        foreach (var item in Results)
        {
            item.SnapshotAtUtc = timestamp;
        }
    }
}