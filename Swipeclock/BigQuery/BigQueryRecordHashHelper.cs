using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

public static class BigQueryRecordHashHelper
{
    // =========================================================
    // GENERATE SHA-256 HASH FOR JSON RECORD
    // =========================================================

    public static string ComputeHash(JsonObject record)
    {
        ArgumentNullException.ThrowIfNull(record);

        string canonicalJson = Canonicalize(record);

        byte[] bytes = Encoding.UTF8.GetBytes(
            canonicalJson);

        return Convert.ToHexString(
            SHA256.HashData(bytes))
            .ToLowerInvariant();
    }

    // =========================================================
    // CANONICALIZE JSON RECORD
    // =========================================================

    public static string Canonicalize(JsonNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        using var stream = new MemoryStream();

        using (var writer = new Utf8JsonWriter(
                   stream,
                   new JsonWriterOptions
                   {
                       Indented = false
                   }))
        {
            WriteCanonicalNode(writer, node);
            writer.Flush();
        }

        return Encoding.UTF8.GetString(
            stream.ToArray());
    }

    // =========================================================
    // WRITE CANONICAL JSON NODE
    // =========================================================

    private static void WriteCanonicalNode(
        Utf8JsonWriter writer,
        JsonNode? node)
    {
        if (node == null)
        {
            writer.WriteNullValue();
            return;
        }

        switch (node)
        {
            case JsonObject obj:
                WriteCanonicalObject(writer, obj);
                break;

            case JsonArray array:
                WriteCanonicalArray(writer, array);
                break;

            case JsonValue value:
                WriteCanonicalValue(writer, value);
                break;

            default:
                throw new InvalidOperationException(
                    "Unsupported JSON node type.");
        }
    }

    // =========================================================
    // WRITE OBJECT WITH SORTED PROPERTIES
    // =========================================================

    private static void WriteCanonicalObject(
        Utf8JsonWriter writer,
        JsonObject obj)
    {
        writer.WriteStartObject();

        var properties =
            new List<KeyValuePair<string, JsonNode?>>();

        foreach (var property in obj)
        {
            properties.Add(property);
        }

        properties.Sort(
            (left, right) =>
                StringComparer.Ordinal.Compare(
                    left.Key,
                    right.Key));

        foreach (var property in properties)
        {
            writer.WritePropertyName(property.Key);

            WriteCanonicalNode(
                writer,
                property.Value);
        }

        writer.WriteEndObject();
    }

    // =========================================================
    // WRITE ARRAY IN ORIGINAL ORDER
    // =========================================================

    private static void WriteCanonicalArray(
        Utf8JsonWriter writer,
        JsonArray array)
    {
        writer.WriteStartArray();

        foreach (JsonNode? item in array)
        {
            WriteCanonicalNode(writer, item);
        }

        writer.WriteEndArray();
    }

    // =========================================================
    // WRITE JSON VALUE
    // =========================================================

    private static void WriteCanonicalValue(
        Utf8JsonWriter writer,
        JsonValue value)
    {
        // Preserve the JSON value's underlying type.
        //
        // Do not convert numbers or timestamps into
        // strings during canonicalization.

        JsonElement element =
            JsonSerializer.SerializeToElement(value);

        element.WriteTo(writer);
    }
}