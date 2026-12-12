using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

public static class BigQueryBatchIdentityHelper
{
    // =========================================================
    // ADD BATCH IDENTITY TO BUFFERED RECORDS
    // =========================================================

    public static BigQueryBufferedBatch AssignBatchIdentity(
        BigQueryBufferedBatch batch,
        Guid runId,
        Guid batchId)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        if (batchId == Guid.Empty)
        {
            throw new ArgumentException(
                "BatchId cannot be empty.",
                nameof(batchId));
        }

        if (batch.RecordCount == 0)
        {
            throw new InvalidOperationException(
                "Cannot assign identity to an empty batch.");
        }

        string expectedRunId = runId.ToString("D");
        string expectedBatchId = batchId.ToString("D");

        var records = new List<JsonObject>();

        var actualSiteCounts =
            new Dictionary<string, long>(
                StringComparer.Ordinal);

        long estimatedBytes = 0;

        // =====================================================
        // VALIDATE AND ENRICH EACH RECORD
        // =====================================================

        foreach (JsonObject original in batch.Records)
        {
            if (original == null)
            {
                throw new InvalidOperationException(
                    "Batch contains a null record.");
            }

            // Clone the original record.
            // Never modify the caller's buffered data.

            var record =
                (JsonObject)original.DeepClone();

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
                parsedRunId != runId)
            {
                throw new InvalidOperationException(
                    "Record RunId does not match " +
                    "the batch migration RunId.");
            }

            // =================================================
            // VALIDATE SITE ID
            // =================================================

            string siteId =
                GetRequiredString(
                    record,
                    "SiteId");

            if (!batch.SiteRecordCounts.ContainsKey(siteId))
            {
                throw new InvalidOperationException(
                    $"Record contains unexpected SiteId: " +
                    siteId);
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
                    "Record contains an invalid " +
                    "CapturedAtUtc timestamp.");
            }

            // =================================================
            // VALIDATE EXISTING BATCH IDENTITY
            // =================================================

            if (record.ContainsKey("BatchId"))
            {
                string existingBatchId =
                    GetRequiredString(
                        record,
                        "BatchId");

                if (!Guid.TryParse(
                        existingBatchId,
                        out Guid parsedBatchId) ||
                    parsedBatchId != batchId)
                {
                    throw new InvalidOperationException(
                        "Record already contains a " +
                        "conflicting BatchId.");
                }
            }
            else
            {
                record.Add(
                    "BatchId",
                    expectedBatchId);
            }

            // =================================================
            // NORMALIZE IDENTITY REPRESENTATION
            // =================================================

            record["RunId"] = expectedRunId;
            record["BatchId"] = expectedBatchId;

            // =================================================
            // UPDATE SITE COUNTS
            // =================================================

            if (actualSiteCounts.TryGetValue(
                    siteId,
                    out long currentCount))
            {
                actualSiteCounts[siteId] =
                    checked(currentCount + 1);
            }
            else
            {
                actualSiteCounts.Add(siteId, 1);
            }

            // =================================================
            // MEASURE SERIALIZED RECORD SIZE
            // =================================================

            string json = record.ToJsonString();

            estimatedBytes = checked(
                estimatedBytes +
                Encoding.UTF8.GetByteCount(json));

            records.Add(record);
        }

        // =====================================================
        // VALIDATE TOTAL RECORD COUNT
        // =====================================================

        if (records.Count != batch.RecordCount)
        {
            throw new InvalidOperationException(
                "Batch record count changed during " +
                "identity assignment.");
        }

        // =====================================================
        // VALIDATE SITE CONTRIBUTIONS
        // =====================================================

        if (actualSiteCounts.Count !=
            batch.SiteRecordCounts.Count)
        {
            throw new InvalidOperationException(
                "Actual site count does not match " +
                "the batch site manifest.");
        }

        foreach (var expected in batch.SiteRecordCounts)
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
                    $"{expected.Value} records but found " +
                    $"{actualCount}.");
            }
        }

        // =====================================================
        // RETURN NEW BATCH
        // =====================================================

        return new BigQueryBufferedBatch(
            batch.TableId,
            records,
            actualSiteCounts,
            estimatedBytes);
    }

    // =========================================================
    // VALIDATE EXISTING BATCH IDENTITY
    // =========================================================

    public static void ValidateBatchIdentity(
        BigQueryBufferedBatch batch,
        Guid runId,
        Guid batchId)
    {
        ArgumentNullException.ThrowIfNull(batch);

        if (runId == Guid.Empty ||
            batchId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId and BatchId must not be empty.");
        }

        foreach (JsonObject record in batch.Records)
        {
            string recordRunId =
                GetRequiredString(
                    record,
                    "RunId");

            string recordBatchId =
                GetRequiredString(
                    record,
                    "BatchId");

            if (!Guid.TryParse(
                    recordRunId,
                    out Guid parsedRunId) ||
                parsedRunId != runId)
            {
                throw new InvalidOperationException(
                    "Record RunId mismatch.");
            }

            if (!Guid.TryParse(
                    recordBatchId,
                    out Guid parsedBatchId) ||
                parsedBatchId != batchId)
            {
                throw new InvalidOperationException(
                    "Record BatchId mismatch.");
            }
        }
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
                $"Record is missing required string " +
                $"property '{propertyName}'.");
        }

        return text;
    }
}