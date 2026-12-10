using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Collections.Generic;

public static class BigQueryDataConverter
{
    // =========================================================
    // EXISTING CONVERSION METHODS
    // =========================================================

    // Convert a string to a BigQuery DATE.
    public static string? ToDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return DateOnly.ParseExact(
                value.Trim(),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture)
            .ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture);
    }


    // Convert a nullable DateTime to a BigQuery DATE.
    public static string? ToDate(DateTime? value)
    {
        return value?.ToString(
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture);
    }


    // Convert a required timestamp to UTC.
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


    // =========================================================
    // NULL AND PROPERTY HANDLING
    // =========================================================

    public static bool IsNull(JsonElement? element)
    {
        return !element.HasValue ||
               element.Value.ValueKind == JsonValueKind.Null ||
               element.Value.ValueKind == JsonValueKind.Undefined;
    }


    // Retrieve a JSON property, allowing case-insensitive
    // matching when an exact match does not exist.
    public static JsonElement? GetProperty(
        JsonElement? element,
        string propertyName)
    {
        if (IsNull(element))
            return null;

        JsonElement value = element!.Value;

        if (value.ValueKind != JsonValueKind.Object)
            return null;

        if (value.TryGetProperty(propertyName, out var property))
        {
            return IsNull(property)
                ? null
                : property;
        }

        JsonElement? match = null;
        bool found = false;

        foreach (var candidate in value.EnumerateObject())
        {
            if (!string.Equals(
                    candidate.Name,
                    propertyName,
                    StringComparison.OrdinalIgnoreCase))
                continue;

            if (found)
            {
                throw new InvalidOperationException(
                    $"Ambiguous JSON property: {propertyName}");
            }

            found = true;
            match = candidate.Value;
        }

        return IsNull(match) ? null : match;
    }


    // Retrieve a nested JSON property using a sequence
    // of property names.
    public static JsonElement? GetNestedProperty(
        JsonElement? element,
        params string[] propertyNames)
    {
        JsonElement? current = element;

        foreach (string propertyName in propertyNames)
        {
            current = GetProperty(current, propertyName);

            if (IsNull(current))
                return null;
        }

        return current;
    }


    // =========================================================
    // STRING EXTRACTION
    // =========================================================

    public static string? GetString(JsonElement? element)
    {
        if (IsNull(element))
            return null;

        JsonElement value = element!.Value;

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),

            JsonValueKind.Number => value.GetRawText(),

            JsonValueKind.True => "true",

            JsonValueKind.False => "false",

            _ => throw new FormatException(
                $"Cannot convert JSON type {value.ValueKind} " +
                "to a string.")
        };
    }


    public static string? GetString(
        JsonElement? element,
        string propertyName)
    {
        return GetString(
            GetProperty(element, propertyName));
    }


    // =========================================================
    // INT64 EXTRACTION
    // =========================================================

    public static long? GetInt64(JsonElement? element)
    {
        if (IsNull(element))
            return null;

        JsonElement value = element!.Value;

        // Preserve large integers without converting
        // through floating-point values.
        if (value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt64(out long integer))
        {
            return integer;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            string? text = value.GetString();

            if (string.IsNullOrWhiteSpace(text))
                return null;

            if (long.TryParse(
                    text,
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out long parsedInteger))
            {
                return parsedInteger;
            }
        }

        // Support whole-number decimal representations,
        // such as 86400.0, without rounding fractional values.
        if (value.ValueKind == JsonValueKind.Number ||
            value.ValueKind == JsonValueKind.String)
        {
            decimal? decimalValue = GetDecimal(value);

            if (decimalValue.HasValue &&
                decimalValue.Value == decimal.Truncate(
                    decimalValue.Value) &&
                decimalValue.Value >= long.MinValue &&
                decimalValue.Value <= long.MaxValue)
            {
                return decimal.ToInt64(decimalValue.Value);
            }
        }

        throw new FormatException(
            "JSON value cannot be represented exactly as INT64.");
    }


    public static long? GetInt64(
        JsonElement? element,
        string propertyName)
    {
        return GetInt64(
            GetProperty(element, propertyName));
    }


    // =========================================================
    // DECIMAL EXTRACTION
    // =========================================================

    public static decimal? GetDecimal(JsonElement? element)
    {
        if (IsNull(element))
            return null;

        JsonElement value = element!.Value;

        if (value.ValueKind == JsonValueKind.Number &&
            value.TryGetDecimal(out decimal number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            string? text = value.GetString();

            if (string.IsNullOrWhiteSpace(text))
                return null;

            if (decimal.TryParse(
                    text,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out decimal parsedNumber))
            {
                return parsedNumber;
            }
        }

        throw new FormatException(
            "JSON value cannot be represented as a decimal.");
    }


    public static decimal? GetDecimal(
        JsonElement? element,
        string propertyName)
    {
        return GetDecimal(
            GetProperty(element, propertyName));
    }


    // =========================================================
    // BOOLEAN EXTRACTION
    // =========================================================

    public static bool? GetBoolean(JsonElement? element)
    {
        if (IsNull(element))
            return null;

        JsonElement value = element!.Value;

        if (value.ValueKind == JsonValueKind.True)
            return true;

        if (value.ValueKind == JsonValueKind.False)
            return false;

        if (value.ValueKind == JsonValueKind.String)
        {
            string? text = value.GetString();

            if (string.IsNullOrWhiteSpace(text))
                return null;

            if (bool.TryParse(text, out bool result))
                return result;

            if (text.Trim() == "1")
                return true;

            if (text.Trim() == "0")
                return false;
        }

        if (value.ValueKind == JsonValueKind.Number &&
            value.TryGetInt64(out long number))
        {
            if (number == 1)
                return true;

            if (number == 0)
                return false;
        }

        throw new FormatException(
            "JSON value cannot be represented as a Boolean.");
    }


    public static bool? GetBoolean(
        JsonElement? element,
        string propertyName)
    {
        return GetBoolean(
            GetProperty(element, propertyName));
    }


    // =========================================================
    // DATE EXTRACTION
    // =========================================================

    public static string? GetDate(JsonElement? element)
    {
        if (IsNull(element))
            return null;

        JsonElement value = element!.Value;

        // Swipeclock may return a date object containing
        // Year, Month, Day, Value and DayOfWeek.
        if (value.ValueKind == JsonValueKind.Object)
        {
            return ToDate(
                GetString(value, "Value"));
        }

        return ToDate(GetString(value));
    }


    public static string? GetDate(
        JsonElement? element,
        string propertyName)
    {
        return GetDate(
            GetProperty(element, propertyName));
    }


    // Convert an existing strongly typed Swipeclock date.
    public static string? ToTimecardDate(TimecardDate? value)
    {
        return ToDate(value?.Value);
    }


    // =========================================================
    // UTC TIMESTAMP EXTRACTION
    // =========================================================

    public static string? GetTimestamp(JsonElement? element)
    {
        return ToNullableTimestamp(GetString(element));
    }


    public static string? GetTimestamp(
        JsonElement? element,
        string propertyName)
    {
        return GetTimestamp(
            GetProperty(element, propertyName));
    }


    public static string? ToNullableTimestamp(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string text = value.Trim();

        // Require explicit timezone information.
        // Never assume the workstation's local timezone.
        if (!Regex.IsMatch(
                text,
                @"(?:Z|[+-]\d{2}:\d{2})$",
                RegexOptions.IgnoreCase |
                RegexOptions.CultureInvariant))
        {
            throw new FormatException(
                "UTC timestamp has no explicit timezone.");
        }

        if (!DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTimeOffset timestamp))
        {
            throw new FormatException(
                "Invalid UTC timestamp.");
        }

        return ToTimestamp(timestamp);
    }


// =========================================================
// SWIPECLOCK EXPLICIT UTC FIELD EXTRACTION
// =========================================================

    public static string? GetSwipeclockUtcTimestamp(
        JsonElement? element,
        string propertyName)
    {
        string? value = GetString(element, propertyName);

        if (string.IsNullOrWhiteSpace(value))
            return null;

        string text = value.Trim();

        // If an explicit timezone is present, use the
        // existing strict timestamp converter.
        if (Regex.IsMatch(
                text,
                @"(?:Z|[+-]\d{2}:\d{2})$",
                RegexOptions.IgnoreCase |
                RegexOptions.CultureInvariant))
        {
            return ToNullableTimestamp(text);
        }

        // Accept timezone-less values only for fields
        // explicitly designated as UTC.
        string[] acceptedFormats =
        {
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd'T'HH:mm:ss",
            "yyyy-MM-dd'T'HH:mm",
            "yyyy-MM-dd HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm"
        };

        if (!DateTime.TryParseExact(
                text,
                acceptedFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime dateTime))
        {
            throw new FormatException(
                $"Invalid Swipeclock UTC timestamp. " +
                $"Field: {propertyName}. Value: '{text}'.");
        }

        // The source field explicitly represents UTC.
        // Never use the workstation's local timezone.
        DateTime utcDateTime = DateTime.SpecifyKind(
            dateTime,
            DateTimeKind.Utc);

        return ToTimestamp(
            new DateTimeOffset(utcDateTime));
    }


    // =========================================================
    // LOCAL DATETIME EXTRACTION
    // =========================================================

    public static string? GetDateTime(JsonElement? element)
    {
        return ToLocalDateTime(GetString(element));
    }


    public static string? GetDateTime(
        JsonElement? element,
        string propertyName)
    {
        return GetDateTime(
            GetProperty(element, propertyName));
    }


    public static string? ToLocalDateTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string text = value.Trim();

        string[] acceptedFormats =
        {
            "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd'T'HH:mm:ss",
            "yyyy-MM-dd'T'HH:mm",
            "yyyy-MM-dd HH:mm:ss.FFFFFFF",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm"
        };

        if (!DateTime.TryParseExact(
                text,
                acceptedFormats,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime dateTime))
        {
            throw new FormatException(
                "Invalid local DATETIME value.");
        }

        // Preserve the original local wall-clock time.
        // Do not convert to UTC or workstation local time.
        return dateTime.ToString(
            "yyyy-MM-dd'T'HH:mm:ss.ffffff",
            CultureInfo.InvariantCulture);
    }


    // =========================================================
    // JSON OBJECT EXTRACTION
    // =========================================================

    public static JsonElement? GetJson(
        JsonElement? element,
        string propertyName)
    {
        return ToJson(
            GetProperty(element, propertyName));
    }


    // =========================================================
    // JSON ARRAY EXTRACTION
    // =========================================================

    public static IReadOnlyList<JsonElement> GetArray(
        JsonElement? element)
    {
        if (IsNull(element))
            return Array.Empty<JsonElement>();

        JsonElement value = element!.Value;

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException(
                "Expected a JSON array.");
        }

        var results = new List<JsonElement>();

        foreach (JsonElement item in value.EnumerateArray())
        {
            results.Add(item.Clone());
        }

        return results;
    }


    public static IReadOnlyList<JsonElement> GetArray(
        JsonElement? element,
        string propertyName)
    {
        return GetArray(
            GetProperty(element, propertyName));
    }


    // =========================================================
    // JSON ARRAY COUNTS
    // =========================================================

    public static int? GetArrayCount(JsonElement? element)
    {
        if (IsNull(element))
            return null;

        JsonElement value = element!.Value;

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException(
                "Expected a JSON array.");
        }

        return value.GetArrayLength();
    }


    public static int? GetArrayCount(
        JsonElement? element,
        string propertyName)
    {
        return GetArrayCount(
            GetProperty(element, propertyName));
    }


    // =========================================================
    // SWIPECLOCK CUSTOM VARIABLE EXTRACTION
    // =========================================================

    public static string? GetVariable(
        JsonElement? variables,
        string variableName)
    {
        var items = GetArray(variables, "Items");

        foreach (JsonElement item in items)
        {
            string? name = GetString(item, "name");

            if (string.Equals(
                    name,
                    variableName,
                    StringComparison.OrdinalIgnoreCase))
            {
                return GetString(item, "value");
            }
        }

        return null;
    }


    // Retrieve a variable directly from a timecard line.
    public static string? GetLineVariable(
        JsonElement? line,
        string variableName)
    {
        JsonElement? variables =
            GetProperty(line, "Variables");

        return GetVariable(
            variables,
            variableName);
    }


    // Retrieve a numeric Swipeclock variable.
    public static decimal? GetVariableDecimal(
        JsonElement? variables,
        string variableName)
    {
        string? value = GetVariable(
            variables,
            variableName);

        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (decimal.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out decimal result))
        {
            return result;
        }

        throw new FormatException(
            $"Swipeclock variable {variableName} " +
            "does not contain a valid decimal value.");
    }


    // =========================================================
    // EXACT IDENTIFIER EXTRACTION
    // =========================================================

    public static string? GetIdentifierString(
        JsonElement? element,
        string propertyName)
    {
        JsonElement? property =
            GetProperty(element, propertyName);

        if (IsNull(property))
            return null;

        JsonElement value = property!.Value;

        if (value.ValueKind == JsonValueKind.String)
            return value.GetString();

        if (value.ValueKind == JsonValueKind.Number)
            return value.GetRawText();

        throw new FormatException(
            $"Invalid identifier type for {propertyName}.");
    }
}