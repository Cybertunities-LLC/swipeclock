using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Google.Apis.Bigquery.v2.Data;

public static class BigQueryRecordNormalizationHelper
{
    // =========================================================
    // NORMALIZE RECORD USING BIGQUERY SCHEMA
    // =========================================================

    public static JsonObject Normalize(
        JsonObject record,
        TableSchema schema)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(schema);

        if (schema.Fields == null)
        {
            throw new InvalidOperationException(
                "BigQuery schema contains no fields.");
        }

        var normalized = new JsonObject();

        foreach (TableFieldSchema field in schema.Fields)
        {
            if (string.IsNullOrWhiteSpace(field.Name))
            {
                throw new InvalidOperationException(
                    "BigQuery schema contains an unnamed field.");
            }

            // Missing fields remain missing.
            // Null fields remain explicitly null.

            if (!record.TryGetPropertyValue(
                    field.Name,
                    out JsonNode? value))
            {
                continue;
            }

            normalized[field.Name] =
                NormalizeValue(value, field);
        }

        // Reject unexpected fields rather than silently
        // excluding them from record verification.

        var knownFields = new HashSet<string>(
            schema.Fields.Select(field => field.Name),
            StringComparer.Ordinal);

        foreach (var property in record)
        {
            if (!knownFields.Contains(property.Key))
            {
                throw new InvalidOperationException(
                    $"Record contains a field absent from " +
                    $"the BigQuery schema: {property.Key}");
            }
        }

        return normalized;
    }

    // =========================================================
    // NORMALIZE FIELD VALUE
    // =========================================================

    private static JsonNode? NormalizeValue(
        JsonNode? value,
        TableFieldSchema field)
    {
        if (value == null)
        {
            return null;
        }

        string mode =
            field.Mode?.ToUpperInvariant() ?? "NULLABLE";

        if (mode == "REPEATED")
        {
            if (value is not JsonArray array)
            {
                throw new InvalidOperationException(
                    $"Repeated field {field.Name} is not an array.");
            }

            var normalizedArray = new JsonArray();

            foreach (JsonNode? item in array)
            {
                normalizedArray.Add(
                    NormalizeScalarOrRecord(item, field));
            }

            return normalizedArray;
        }

        return NormalizeScalarOrRecord(value, field);
    }

    // =========================================================
    // NORMALIZE SCALAR OR RECORD
    // =========================================================

    private static JsonNode? NormalizeScalarOrRecord(
        JsonNode? value,
        TableFieldSchema field)
    {
        if (value == null)
        {
            return null;
        }

        string type =
            field.Type?.ToUpperInvariant()
            ?? throw new InvalidOperationException(
                $"Field {field.Name} has no type.");

        switch (type)
        {
            case "RECORD":
            case "STRUCT":
                return NormalizeRecord(value, field);

            case "TIMESTAMP":
                return NormalizeTimestamp(value, field.Name);

            case "DATE":
                return NormalizeDate(value, field.Name);

            case "DATETIME":
                return NormalizeDateTime(value, field.Name);

            case "TIME":
                return NormalizeTime(value, field.Name);

            case "INTEGER":
            case "INT64":
                return NormalizeInteger(value, field.Name);

            case "FLOAT":
            case "FLOAT64":
                return NormalizeFloat(value, field.Name);

            case "NUMERIC":
            case "BIGNUMERIC":
                return NormalizeDecimal(value, field.Name);

            case "BOOLEAN":
            case "BOOL":
                return NormalizeBoolean(value, field.Name);

            case "STRING":
                return NormalizeString(value, field.Name);

            case "JSON":
                return NormalizeJson(value);

            default:
                // Unknown types are not silently converted.
                // Preserve the original JSON representation.
                return value.DeepClone();
        }
    }

    // =========================================================
    // NORMALIZE NESTED RECORD
    // =========================================================

    private static JsonNode NormalizeRecord(
        JsonNode value,
        TableFieldSchema field)
    {
        if (value is not JsonObject obj)
        {
            throw new InvalidOperationException(
                $"Record field {field.Name} is not an object.");
        }

        if (field.Fields == null)
        {
            throw new InvalidOperationException(
                $"Nested record {field.Name} has no schema.");
        }

        return Normalize(
            obj,
            new TableSchema
            {
                Fields = field.Fields
            });
    }

    // =========================================================
    // NORMALIZE TIMESTAMP
    // =========================================================

    private static JsonNode NormalizeTimestamp(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal |
                DateTimeStyles.AdjustToUniversal,
                out DateTimeOffset timestamp))
        {
            throw new InvalidOperationException(
                $"Invalid timestamp in field {fieldName}.");
        }

        return JsonValue.Create(
            timestamp.UtcDateTime.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'",
                CultureInfo.InvariantCulture))!;
    }

    // =========================================================
    // NORMALIZE DATE
    // =========================================================

    private static JsonNode NormalizeDate(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!DateOnly.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateOnly date))
        {
            throw new InvalidOperationException(
                $"Invalid date in field {fieldName}.");
        }

        return JsonValue.Create(
            date.ToString(
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture))!;
    }

    // =========================================================
    // NORMALIZE DATETIME
    // =========================================================

    private static JsonNode NormalizeDateTime(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!DateTime.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out DateTime dateTime))
        {
            throw new InvalidOperationException(
                $"Invalid datetime in field {fieldName}.");
        }

        return JsonValue.Create(
            dateTime.ToString(
                "yyyy-MM-dd'T'HH:mm:ss.ffffff",
                CultureInfo.InvariantCulture))!;
    }

    // =========================================================
    // NORMALIZE TIME
    // =========================================================

    private static JsonNode NormalizeTime(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!TimeOnly.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out TimeOnly time))
        {
            throw new InvalidOperationException(
                $"Invalid time in field {fieldName}.");
        }

        return JsonValue.Create(
            time.ToString(
                "HH:mm:ss.ffffff",
                CultureInfo.InvariantCulture))!;
    }

    // =========================================================
    // NORMALIZE INTEGER
    // =========================================================

    private static JsonNode NormalizeInteger(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!long.TryParse(
                text,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out long number))
        {
            throw new InvalidOperationException(
                $"Invalid integer in field {fieldName}.");
        }

        return JsonValue.Create(number)!;
    }

    // =========================================================
    // NORMALIZE FLOAT
    // =========================================================

    private static JsonNode NormalizeFloat(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!double.TryParse(
                text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double number))
        {
            throw new InvalidOperationException(
                $"Invalid float in field {fieldName}.");
        }

        if (double.IsNaN(number) ||
            double.IsInfinity(number))
        {
            throw new InvalidOperationException(
                $"Non-finite float in field {fieldName}.");
        }

        return JsonValue.Create(number)!;
    }

    // =========================================================
    // NORMALIZE DECIMAL
    // =========================================================

    private static JsonNode NormalizeDecimal(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!decimal.TryParse(
                text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out decimal number))
        {
            throw new InvalidOperationException(
                $"Invalid decimal in field {fieldName}.");
        }

        return JsonValue.Create(
            number.ToString(
                "G29",
                CultureInfo.InvariantCulture))!;
    }

    // =========================================================
    // NORMALIZE BOOLEAN
    // =========================================================

    private static JsonNode NormalizeBoolean(
        JsonNode value,
        string fieldName)
    {
        string text = ReadScalarText(value, fieldName);

        if (!bool.TryParse(
                text,
                out bool result))
        {
            throw new InvalidOperationException(
                $"Invalid boolean in field {fieldName}.");
        }

        return JsonValue.Create(result)!;
    }

    // =========================================================
    // NORMALIZE STRING
    // =========================================================

    private static JsonNode NormalizeString(
        JsonNode value,
        string fieldName)
    {
        if (value is not JsonValue jsonValue ||
            !jsonValue.TryGetValue<string>(
                out string? text))
        {
            throw new InvalidOperationException(
                $"Invalid string in field {fieldName}.");
        }

        return JsonValue.Create(text)!;
    }

    // =========================================================
    // NORMALIZE JSON FIELD
    // =========================================================

    private static JsonNode NormalizeJson(JsonNode value)
    {
        // JSON fields may contain arbitrary nested objects
        // and arrays. Their property ordering is handled
        // later by BigQueryRecordHashHelper.

        return value.DeepClone();
    }

    // =========================================================
    // READ SCALAR AS TEXT
    // =========================================================

    private static string ReadScalarText(
        JsonNode value,
        string fieldName)
    {
        if (value is not JsonValue jsonValue)
        {
            throw new InvalidOperationException(
                $"Field {fieldName} is not a scalar value.");
        }

        JsonElement element =
            JsonSerializer.SerializeToElement(jsonValue);

        return element.ValueKind switch
        {
            JsonValueKind.String =>
                element.GetString() ?? string.Empty,

            JsonValueKind.Number =>
                element.GetRawText(),

            JsonValueKind.True => "true",

            JsonValueKind.False => "false",

            _ => throw new InvalidOperationException(
                $"Unsupported scalar value in {fieldName}.")
        };
    }
}