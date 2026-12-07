
using System;
using System.Globalization;
using System.Text.Json;
using System.Collections.Generic;

public static class BigQueryVariableConverter
{
    // =========================================================
    // VARIABLE TYPE IDENTIFICATION
    // =========================================================

    public static string? GetVariableType(
        JsonElement? variable)
    {
        return BigQueryDataConverter.GetString(
            variable, "type");
    }


    public static bool IsNumericType(string? type)
    {
        return type?.Trim().ToLowerInvariant() switch
        {
            "number" => true,
            "numeric" => true,
            "decimal" => true,
            "integer" => true,
            "int" => true,
            "int64" => true,
            "float" => true,
            "double" => true,
            _ => false
        };
    }


    public static bool IsBooleanType(string? type)
    {
        return type?.Trim().ToLowerInvariant() switch
        {
            "boolean" => true,
            "bool" => true,
            _ => false
        };
    }


    // =========================================================
    // VARIABLE NAME
    // =========================================================

    public static string? GetVariableName(
        JsonElement? variable)
    {
        return BigQueryDataConverter.GetString(
            variable, "name");
    }


    // =========================================================
    // ORIGINAL VARIABLE VALUE
    // =========================================================

    public static string? GetVariableValue(
        JsonElement? variable)
    {
        JsonElement? value =
            BigQueryDataConverter.GetProperty(
                variable, "value");

        if (BigQueryDataConverter.IsNull(value))
            return null;

        // Preserve unexpected complex variable values
        // as JSON text instead of throwing an exception.
        if (value!.Value.ValueKind == JsonValueKind.Object ||
            value.Value.ValueKind == JsonValueKind.Array)
        {
            return value.Value.GetRawText();
        }

        return BigQueryDataConverter.GetString(value);
    }


    // =========================================================
    // NUMERIC VARIABLE VALUE
    // =========================================================

    public static decimal? GetNumericValue(
        JsonElement? variable)
    {
        string? type = GetVariableType(variable);

        // Never convert a declared string variable
        // simply because its value looks numeric.
        if (!IsNumericType(type))
            return null;

        string? value = GetVariableValue(variable);

        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (!decimal.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out decimal result))
        {
            return null;
        }

        // BigQuery NUMERIC supports nine fractional digits.
        // Avoid silently rounding values that exceed this.
        if (decimal.Round(result, 9) != result)
            return null;

        return result;
    }


    // =========================================================
    // BOOLEAN VARIABLE VALUE
    // =========================================================

    public static bool? GetBooleanValue(
        JsonElement? variable)
    {
        string? type = GetVariableType(variable);

        if (!IsBooleanType(type))
            return null;

        JsonElement? value =
            BigQueryDataConverter.GetProperty(
                variable, "value");

        try
        {
            return BigQueryDataConverter.GetBoolean(value);
        }
        catch (FormatException)
        {
            // Retain the raw variable but leave the
            // typed Boolean column null.
            return null;
        }
    }


    // =========================================================
    // VARIABLE COLLECTION
    // =========================================================

    public static IReadOnlyList<JsonElement> GetVariableItems(
        JsonElement? variables)
    {
        return BigQueryDataConverter.GetArray(
            variables, "Items");
    }


    public static int? GetVariableCount(
        JsonElement? variables)
    {
        return BigQueryDataConverter.GetArrayCount(
            variables, "Items");
    }


    // =========================================================
    // FIND A VARIABLE BY NAME
    // =========================================================

    public static JsonElement? FindVariable(
        JsonElement? variables,
        string variableName)
    {
        var items = GetVariableItems(variables);

        foreach (JsonElement item in items)
        {
            string? name = GetVariableName(item);

            if (string.Equals(
                    name,
                    variableName,
                    StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return null;
    }


    // =========================================================
    // EXTRACT AN INT64 VARIABLE BY NAME
    // =========================================================

    public static long? GetVariableInt64(
        JsonElement? variables,
        string variableName)
    {
        JsonElement? variable =
            FindVariable(
                variables,
                variableName);

        if (BigQueryDataConverter.IsNull(variable))
            return null;

        if (!IsNumericType(GetVariableType(variable)))
            return null;

        JsonElement? value =
            BigQueryDataConverter.GetProperty(
                variable, "value");

        try
        {
            return BigQueryDataConverter.GetInt64(value);
        }
        catch (FormatException)
        {
            return null;
        }
        catch (OverflowException)
        {
            return null;
        }
    }


    // =========================================================
    // TIMECARD LINE VARIABLE HELPERS
    // =========================================================

    public static JsonElement? GetLineVariables(
        JsonElement? line)
    {
        return BigQueryDataConverter.GetProperty(
            line, "Variables");
    }


    public static long? GetLineVariableInt64(
        JsonElement? line,
        string variableName)
    {
        return GetVariableInt64(
            GetLineVariables(line),
            variableName);
    }


    public static int? GetLineVariableCount(
        JsonElement? line)
    {
        return GetVariableCount(
            GetLineVariables(line));
    }


    // =========================================================
    // EDIT EVENT VARIABLE HELPERS
    // =========================================================

    public static JsonElement? GetEditVariables(
        JsonElement? editEvent)
    {
        return BigQueryDataConverter.GetProperty(
            editEvent, "VariableEdits");
    }


    public static IReadOnlyList<JsonElement>
        GetEditVariableItems(JsonElement? editEvent)
    {
        return GetVariableItems(
            GetEditVariables(editEvent));
    }
}
