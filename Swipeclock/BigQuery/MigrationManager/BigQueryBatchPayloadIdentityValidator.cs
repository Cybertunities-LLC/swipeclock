using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

public static class BigQueryBatchPayloadIdentityValidator
{
    // =========================================================
    // VALIDATE PERSISTED BATCH PAYLOAD IDENTITIES
    // =========================================================

    public static async Task ValidateAsync(
        BigQueryBatchManifest manifest,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifest);

        cancellationToken.ThrowIfCancellationRequested();

        if (manifest.RunId == Guid.Empty ||
            manifest.BatchId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "Manifest contains invalid migration identifiers.");
        }

        if (manifest.ExpectedRecordCount <= 0)
        {
            throw new InvalidOperationException(
                "Manifest expected record count must be positive.");
        }

        if (manifest.SiteRecordCounts == null ||
            manifest.SiteRecordCounts.Count == 0)
        {
            throw new InvalidOperationException(
                "Manifest has no site record counts.");
        }

        // =====================================================
        // VERIFY PAYLOAD INTEGRITY
        // =====================================================

        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

        string payloadPath =
            manifest.PayloadLocation
            ?? throw new InvalidOperationException(
                "Manifest payload location is missing.");

        // =====================================================
        // PREPARE EXPECTED IDENTIFIERS
        // =====================================================

        Guid expectedRunId = manifest.RunId;
        Guid expectedBatchId = manifest.BatchId;

        var actualSiteCounts =
            new Dictionary<string, long>(
                StringComparer.Ordinal);

        long totalRecords = 0;

        // =====================================================
        // STREAM PAYLOAD RECORDS
        // =====================================================

        await using var stream = new FileStream(
            payloadPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            options: FileOptions.Asynchronous);

        using var reader = new StreamReader(
            stream,
            new UTF8Encoding(false, true),
            detectEncodingFromByteOrderMarks: true);

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string? line =
                await reader.ReadLineAsync(
                    cancellationToken);

            if (line == null)
            {
                break;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                throw new InvalidOperationException(
                    "Batch payload contains an empty record.");
            }

            // =================================================
            // PARSE JSON RECORD
            // =================================================

            JsonNode? node = JsonNode.Parse(line);

            if (node is not JsonObject record)
            {
                throw new InvalidOperationException(
                    "Batch payload contains a non-object record.");
            }

            // =================================================
            // VALIDATE RUN ID
            // =================================================

            string recordRunId =
                GetRequiredString(
                    record,
                    "RunId");

            if (!Guid.TryParse(
                    recordRunId,
                    out Guid parsedRunId) ||
                parsedRunId != expectedRunId)
            {
                throw new InvalidOperationException(
                    "Payload record RunId does not match " +
                    "the batch manifest.");
            }

            // =================================================
            // VALIDATE BATCH ID
            // =================================================

            string recordBatchId =
                GetRequiredString(
                    record,
                    "BatchId");

            if (!Guid.TryParse(
                    recordBatchId,
                    out Guid parsedBatchId) ||
                parsedBatchId != expectedBatchId)
            {
                throw new InvalidOperationException(
                    "Payload record BatchId does not match " +
                    "the batch manifest.");
            }

            // =================================================
            // VALIDATE SITE ID
            // =================================================

            string siteId =
                GetRequiredString(
                    record,
                    "SiteId");

            if (!manifest.SiteRecordCounts.ContainsKey(siteId))
            {
                throw new InvalidOperationException(
                    $"Unexpected SiteId in batch payload: {siteId}");
            }

            // =================================================
            // VALIDATE CAPTURE TIMESTAMP
            // =================================================

            string capturedAtUtc =
                GetRequiredString(
                    record,
                    "CapturedAtUtc");

            if (!DateTimeOffset.TryParse(
                    capturedAtUtc,
                    System.Globalization.CultureInfo
                        .InvariantCulture,
                    System.Globalization.DateTimeStyles
                        .AssumeUniversal,
                    out _))
            {
                throw new InvalidOperationException(
                    "Payload contains an invalid " +
                    "CapturedAtUtc timestamp.");
            }

            // =================================================
            // COUNT SITE RECORDS
            // =================================================

            actualSiteCounts.TryGetValue(
                siteId,
                out long currentCount);

            actualSiteCounts[siteId] =
                checked(currentCount + 1);

            totalRecords =
                checked(totalRecords + 1);

            if (totalRecords > manifest.ExpectedRecordCount)
            {
                throw new InvalidOperationException(
                    "Payload contains more records than expected.");
            }
        }

        // =====================================================
        // VALIDATE TOTAL RECORD COUNT
        // =====================================================

        if (totalRecords != manifest.ExpectedRecordCount)
        {
            throw new InvalidOperationException(
                $"Payload record count mismatch. " +
                $"Expected {manifest.ExpectedRecordCount}, " +
                $"found {totalRecords}.");
        }

        // =====================================================
        // VALIDATE PER-SITE COUNTS
        // =====================================================

        if (actualSiteCounts.Count !=
            manifest.SiteRecordCounts.Count)
        {
            throw new InvalidOperationException(
                "Payload site count does not match manifest.");
        }

        foreach (var expected in manifest.SiteRecordCounts)
        {
            if (!actualSiteCounts.TryGetValue(
                    expected.Key,
                    out long actualCount))
            {
                throw new InvalidOperationException(
                    $"Missing records for site {expected.Key}.");
            }

            if (actualCount != expected.Value)
            {
                throw new InvalidOperationException(
                    $"Site {expected.Key}: expected " +
                    $"{expected.Value} records, " +
                    $"found {actualCount}.");
            }
        }

        // =====================================================
        // VERIFY PAYLOAD INTEGRITY AGAIN
        // =====================================================

        // Detect modifications that may have occurred
        // while records were being inspected.

        await BigQueryBatchPayloadWriter.VerifyPayloadAsync(
            manifest,
            cancellationToken);

        Console.WriteLine(
            $"Batch {manifest.BatchId:N} payload identity validated.");

        Console.WriteLine(
            $"  Table: {manifest.TableId}");

        Console.WriteLine(
            $"  Records: {totalRecords:N0}");

        Console.WriteLine(
            $"  Sites: {actualSiteCounts.Count:N0}");
    }

    // =========================================================
    // READ REQUIRED STRING PROPERTY
    // =========================================================

    private static string GetRequiredString(
        JsonObject record,
        string propertyName)
    {
        if (!record.TryGetPropertyValue(
                propertyName,
                out JsonNode? node) ||
            node is not JsonValue value ||
            !value.TryGetValue<string>(
                out string? text) ||
            string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidOperationException(
                $"Payload record is missing required " +
                $"string property '{propertyName}'.");
        }

        return text;
    }
}