using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Google.Cloud.BigQuery.V2;

// =============================================================
// DESTINATION VERIFICATION OUTCOMES
// =============================================================

public enum BigQueryBatchDestinationVerificationOutcome
{
    CountMatched,
    CountMismatch,
    AmbiguousBatchMembership,
    NotCommitted,
    VerificationFailed
}

// =============================================================
// DESTINATION VERIFICATION RESULT
// =============================================================

public sealed record BigQueryBatchDestinationVerificationResult(
    Guid RunId,
    Guid BatchId,
    string TableId,
    BigQueryBatchDestinationVerificationOutcome Outcome,
    long ExpectedRecordCount,
    long? ActualRecordCount,
    string DiagnosticMessage
);

// =============================================================
// BIGQUERY BATCH DESTINATION VERIFIER
// =============================================================

public sealed class BigQueryBatchDestinationVerifier
{
    private readonly BigQueryBatchManifestStore _store;

    public BigQueryBatchDestinationVerifier(
        BigQueryBatchManifestStore store)
    {
        _store = store ??
            throw new ArgumentNullException(nameof(store));
    }

    // =========================================================
    // VERIFY ALL BATCHES
    // =========================================================

    public async Task<IReadOnlyList<
        BigQueryBatchDestinationVerificationResult>>
        VerifyRunAsync(
            BigQueryClient client,
            Guid runId,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (runId == Guid.Empty)
        {
            throw new ArgumentException(
                "RunId cannot be empty.",
                nameof(runId));
        }

        IReadOnlyList<BigQueryBatchManifest> manifests =
            await _store.LoadRunAsync(
                runId,
                cancellationToken);

        var results = new List<
            BigQueryBatchDestinationVerificationResult>();

        foreach (BigQueryBatchManifest manifest in manifests)
        {
            cancellationToken.ThrowIfCancellationRequested();

            results.Add(
                await VerifyBatchAsync(
                    client,
                    manifest,
                    manifests,
                    cancellationToken));
        }

        return results;
    }

    // =========================================================
    // VERIFY INDIVIDUAL BATCH
    // =========================================================

    public async Task<
        BigQueryBatchDestinationVerificationResult>
        VerifyBatchAsync(
            BigQueryClient client,
            BigQueryBatchManifest manifest,
            IReadOnlyList<BigQueryBatchManifest> runManifests,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(runManifests);

        cancellationToken.ThrowIfCancellationRequested();

        BigQueryBatchDestinationVerificationResult Result(
            BigQueryBatchDestinationVerificationOutcome outcome,
            long? actualCount,
            string message)
        {
            return new BigQueryBatchDestinationVerificationResult(
                manifest.RunId,
                manifest.BatchId,
                manifest.TableId,
                outcome,
                manifest.ExpectedRecordCount,
                actualCount,
                message);
        }

        // =====================================================
        // REQUIRE COMMITTED OR VERIFIED
        // =====================================================

        if (manifest.Status != BigQueryBatchStatus.Committed &&
            manifest.Status != BigQueryBatchStatus.Verified)
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .NotCommitted,
                null,
                "Batch has not reached Committed status.");
        }

        // =====================================================
        // VALIDATE IDENTIFIERS
        // =====================================================

        if (manifest.RunId == Guid.Empty ||
            manifest.BatchId == Guid.Empty)
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .VerificationFailed,
                null,
                "Manifest contains invalid identifiers.");
        }

        if (!Regex.IsMatch(
                manifest.TableId,
                @"\A[A-Za-z0-9_]+\z"))
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .VerificationFailed,
                null,
                "Invalid destination table identifier.");
        }

        // =====================================================
        // VALIDATE MANIFEST MEMBERSHIP
        // =====================================================

        if (runManifests.Any(
                item => item.RunId != manifest.RunId))
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .VerificationFailed,
                null,
                "Manifest collection contains another run.");
        }

        if (runManifests.Count(
                item => item.BatchId == manifest.BatchId) != 1)
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .VerificationFailed,
                null,
                "Batch identity is missing or duplicated.");
        }

        // =====================================================
        // VERIFY ORIGINAL PAYLOAD
        // =====================================================

        try
        {
            await BigQueryBatchPayloadIdentityValidator.ValidateAsync(
                manifest,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .VerificationFailed,
                null,
                "Payload validation failed: " + ex.Message);
        }

        // =====================================================
        // VALIDATE DESTINATION SCHEMA
        // =====================================================

        try
        {
            BigQueryTable table =
                await client.GetTableAsync(
                    BigQueryHelper.DatasetId,
                    manifest.TableId);

            BigQueryBatchSchemaInitializer.ValidateBatchIdSchema(
                manifest.TableId,
                table.Resource.Schema);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .VerificationFailed,
                null,
                "Destination schema validation failed: " +
                ex.Message);
        }

        // =====================================================
        // QUERY DESTINATION RECORDS BY BATCH
        // =====================================================

        Dictionary<string, long> actualSiteCounts;

        try
        {
            actualSiteCounts =
                await QueryBatchSiteCountsAsync(
                    client,
                    manifest,
                    cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .VerificationFailed,
                null,
                "Destination query failed: " + ex.Message);
        }

        // =====================================================
        // CALCULATE ACTUAL TOTAL
        // =====================================================

        long actualTotal = 0;

        foreach (long count in actualSiteCounts.Values)
        {
            actualTotal = checked(actualTotal + count);
        }

        // =====================================================
        // DETECT UNEXPECTED SITES
        // =====================================================

        foreach (var actual in actualSiteCounts)
        {
            if (!manifest.SiteRecordCounts.ContainsKey(
                    actual.Key))
            {
                return Result(
                    BigQueryBatchDestinationVerificationOutcome
                        .CountMismatch,
                    actualTotal,
                    $"Unexpected site {actual.Key} contains " +
                    $"{actual.Value:N0} records in batch.");
            }
        }

        // =====================================================
        // VALIDATE PER-SITE COUNTS
        // =====================================================

        foreach (var expected in manifest.SiteRecordCounts)
        {
            actualSiteCounts.TryGetValue(
                expected.Key,
                out long actualCount);

            if (actualCount != expected.Value)
            {
                return Result(
                    BigQueryBatchDestinationVerificationOutcome
                        .CountMismatch,
                    actualTotal,
                    $"Site {expected.Key}: expected " +
                    $"{expected.Value:N0} records, " +
                    $"found {actualCount:N0}.");
            }
        }

        // =====================================================
        // VALIDATE TOTAL COUNT
        // =====================================================

        if (actualTotal != manifest.ExpectedRecordCount)
        {
            return Result(
                BigQueryBatchDestinationVerificationOutcome
                    .CountMismatch,
                actualTotal,
                "Total destination record count mismatch.");
        }

        // =====================================================
        // REPORT SUCCESSFUL COUNT VERIFICATION
        // =====================================================

        return Result(
            BigQueryBatchDestinationVerificationOutcome
                .CountMatched,
            actualTotal,
            "Destination records match the expected " +
            "batch and per-site record counts. " +
            "Exact record contents have not yet been verified.");
    }

    // =========================================================
    // QUERY BIGQUERY RECORD COUNTS BY SITE
    // =========================================================

    private static async Task<Dictionary<string, long>>
        QueryBatchSiteCountsAsync(
            BigQueryClient client,
            BigQueryBatchManifest manifest,
            CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!Regex.IsMatch(
                manifest.TableId,
                @"\A[A-Za-z0-9_]+\z"))
        {
            throw new ArgumentException(
                "Invalid BigQuery table identifier.");
        }

        string sql =
            $"""
             SELECT
                 SiteId,
                 COUNT(*) AS RecordCount
             FROM `{BigQueryHelper.ProjectId}.{BigQueryHelper.DatasetId}.{manifest.TableId}`
             WHERE RunId = @runId
               AND BatchId = @batchId
             GROUP BY SiteId
             """;

        var parameters = new[]
        {
            new BigQueryParameter(
                "runId",
                BigQueryDbType.String,
                manifest.RunId.ToString("D")),

            new BigQueryParameter(
                "batchId",
                BigQueryDbType.String,
                manifest.BatchId.ToString("D"))
        };

        BigQueryResults results =
            await client.ExecuteQueryAsync(
                sql,
                parameters);

        cancellationToken.ThrowIfCancellationRequested();

        var counts = new Dictionary<string, long>(
            StringComparer.Ordinal);

        foreach (BigQueryRow row in results)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string siteId = Convert.ToString(
                row["SiteId"])
                ?? throw new InvalidOperationException(
                    "Destination record has a null SiteId.");

            if (string.IsNullOrWhiteSpace(siteId))
            {
                throw new InvalidOperationException(
                    "Destination record has an empty SiteId.");
            }

            long count = Convert.ToInt64(
                row["RecordCount"]);

            if (count <= 0)
            {
                throw new InvalidOperationException(
                    "Destination returned an invalid count.");
            }

            if (!counts.TryAdd(siteId, count))
            {
                throw new InvalidOperationException(
                    "Destination returned duplicate site groups.");
            }
        }

        return counts;
    }
}