using System.Globalization;
using System.Text.Json;

public static class BigQueryDataConverter
{
    // Convert a string to a BigQuery DATE.
    public static string? ToDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return DateOnly.ParseExact(
                value.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    // Convert a nullable DateTime to a BigQuery DATE.
    public static string? ToDate(DateTime? value)
    {
        return value?.ToString(
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture);
    }

    // Convert a timestamp to UTC.
    public static string ToTimestamp(DateTimeOffset? value)
    {
        if (!value.HasValue)
        {
            throw new InvalidOperationException(
                "Snapshot timestamp has not been initialized.");
        }

        return value.Value.UtcDateTime.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'",
            CultureInfo.InvariantCulture);
    }

    // Convert a GUID to a BigQuery STRING.
    public static string? ToGuid(Guid? value)
    {
        return value?.ToString("D");
    }

    // Convert an object to native JSON.
    public static JsonElement? ToJson<T>(T value)
    {
        if (value is null)
            return null;

        if (value is JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Undefined ||
                element.ValueKind == JsonValueKind.Null)
                return null;

            return element.Clone();
        }

        return JsonSerializer.SerializeToElement(value);
    }
}