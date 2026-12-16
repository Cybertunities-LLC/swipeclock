using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

public sealed class BigQuerySharedBatchProcessor
{
    private readonly BigQueryBatchBuffer _buffer;
    private readonly BigQueryBatchUploadCoordinator _coordinator;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly Guid _runId;
    private readonly long _maxBytesPerBatch;

    private readonly Queue<PendingBatch> _pending = new();

    private readonly List<BigQueryBatchManifest> _preparedManifests =
        new();

    private bool _completed;

    public BigQuerySharedBatchProcessor(
        Guid runId,
        BigQueryBatchUploadCoordinator coordinator,
        int maxRecordsPerBatch = 10_000,
        long maxBytesPerBatch = 50 * 1024 * 1024)
    {
        if (runId == Guid.Empty)
            throw new ArgumentException(
                "RunId cannot be empty.", nameof(runId));

        if (maxRecordsPerBatch <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(maxRecordsPerBatch));

        if (maxBytesPerBatch <= 0)
            throw new ArgumentOutOfRangeException(
                nameof(maxBytesPerBatch));

        _runId = runId;

        _coordinator = coordinator ??
                       throw new ArgumentNullException(nameof(coordinator));

        _maxBytesPerBatch = maxBytesPerBatch;

        _buffer = new BigQueryBatchBuffer(
            maxRecordsPerBatch,
            maxBytesPerBatch);
    }

    // =========================================================
    // ADD RECORDS
    // =========================================================

    public async Task AddRecordsAsync(
        string tableId,
        string siteId,
        IEnumerable<JsonObject> records,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentNullException.ThrowIfNull(records);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            EnsureNotCompleted();
            EnsureNoPendingFailures();

            foreach (JsonObject record in records)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IReadOnlyList<BigQueryBufferedBatch> completed =
                    _buffer.AddRecord(tableId, siteId, record);

                foreach (BigQueryBufferedBatch batch in completed)
                {
                    QueueBatch(batch);
                }

                await PersistPendingAsync(cancellationToken);
            }
        }
        finally
        {
            _gate.Release();
        }
    }


    // =========================================================
// FLUSH ONE SITE TO DURABLE GCS BATCHES
// =========================================================

// Flush all buffered records for one site and persist
// their batches before returning.
    public async Task FlushSiteAsync(
        string siteId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            EnsureNotCompleted();
            EnsureNoPendingFailures();

            // Extract only this site's buffered records.
            IReadOnlyList<BigQueryBufferedBatch> batches =
                _buffer.FlushSite(siteId);

            foreach (BigQueryBufferedBatch batch in batches)
            {
                QueueBatch(batch);
            }

            // Prepare and persist every pending batch to GCS.
            // Exceptions prevent the caller from writing
            // a site-completion checkpoint.
            await PersistPendingAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }


    // =========================================================
    // FLUSH ONE TABLE
    // =========================================================

    public async Task FlushTableAsync(
        string tableId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            EnsureNotCompleted();
            EnsureNoPendingFailures();

// Each table may contain separate buffers for multiple sites.
            IReadOnlyList<BigQueryBufferedBatch> batches =
                _buffer.FlushTable(tableId);

            foreach (BigQueryBufferedBatch batch in batches)
            {
                QueueBatch(batch);
            }

            await PersistPendingAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    // =========================================================
    // COMPLETE ALL BUFFERS
    // =========================================================

    // Restore previously prepared manifests without generating
// new batch identities or resubmitting their payloads.
    public async Task RestorePreparedManifestsAsync(
        IReadOnlyList<BigQueryBatchManifest> manifests,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manifests);

        await _gate.WaitAsync(cancellationToken);

        try
        {
            EnsureNotCompleted();

            if (_preparedManifests.Count != 0 ||
                _pending.Count != 0 ||
                _buffer.HasBufferedRecords)
            {
                throw new InvalidOperationException(
                    "Recovery must occur before new records are added.");
            }

            var batchIds = new HashSet<Guid>();

            foreach (BigQueryBatchManifest manifest in manifests)
            {
                cancellationToken.ThrowIfCancellationRequested();

                // Reject mismatched, duplicate, or already submitted batches.
                if (manifest.RunId != _runId ||
                    manifest.BatchId == Guid.Empty ||
                    !batchIds.Add(manifest.BatchId) ||
                    manifest.Status != BigQueryBatchStatus.Planned ||
                    manifest.SiteRecordCounts.Count != 1)
                {
                    throw new InvalidOperationException(
                        $"Invalid preparation recovery batch {manifest.BatchId}.");
                }

                _preparedManifests.Add(manifest);
            }

            Console.WriteLine(
                $"Restored {_preparedManifests.Count:N0} prepared batch manifests.");
        }
        finally
        {
            _gate.Release();
        }
    }


    public async Task<IReadOnlyList<BigQueryBatchManifest>>
        CompleteAsync(
            CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            if (_completed)
                return _preparedManifests.ToArray();

            // Retry pending work before draining more records.
            await PersistPendingAsync(cancellationToken);

            IReadOnlyList<BigQueryBufferedBatch> remaining =
                _buffer.FlushAll();

            foreach (BigQueryBufferedBatch batch in remaining)
                QueueBatch(batch);

            await PersistPendingAsync(cancellationToken);

            _completed = true;

            return _preparedManifests.ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    // =========================================================
    // EXPLICIT RETRY OF FAILED PREPARATIONS
    // =========================================================

    public async Task RetryPendingAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            await PersistPendingAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    // =========================================================
    // QUEUE COMPLETED BUFFER
    // =========================================================

    private void QueueBatch(BigQueryBufferedBatch batch)
    {
        if (batch.RecordCount == 0)
            return;

        // Split before durable preparation.
        //
        // Every resulting batch receives its identity once.
        // Pending identities are retained across retries.

        IReadOnlyList<PendingBatch> parts = SplitBatch(batch);

        foreach (PendingBatch part in parts)
            _pending.Enqueue(part);
    }

    // =========================================================
    // SPLIT BATCH BY ACTUAL ENRICHED NDJSON SIZE
    // =========================================================

    private IReadOnlyList<PendingBatch> SplitBatch(
        BigQueryBufferedBatch source)
    {
        var result = new List<PendingBatch>();

        var records = new List<JsonObject>();
        var counts = new Dictionary<string, long>(
            StringComparer.Ordinal);

        long bytes = 0;

        // Reserve one byte per record for the NDJSON newline.
        //
        // BatchId is always a 36-character GUID string.
        // Its exact serialized overhead is measured below.

        foreach (JsonObject original in source.Records)
        {
            string siteId = ReadSiteId(original);

            if (!source.SiteRecordCounts.ContainsKey(siteId))
            {
                throw new InvalidOperationException(
                    $"Unexpected site {siteId} in batch.");
            }

            var measured = (JsonObject)original.DeepClone();

            // Use a valid temporary identity solely to
            // measure the final serialized record size.
            measured["BatchId"] = Guid.Empty.ToString("D");

            long recordBytes = checked(
                Encoding.UTF8.GetByteCount(
                    measured.ToJsonString()) + 1L);

            if (recordBytes > _maxBytesPerBatch)
            {
                throw new InvalidOperationException(
                    "A single record exceeds the maximum " +
                    "batch payload size.");
            }

            if (records.Count > 0 &&
                bytes + recordBytes > _maxBytesPerBatch)
            {
                result.Add(CreatePending(source.TableId, records, counts));

                records = new List<JsonObject>();

                counts = new Dictionary<string, long>(
                    StringComparer.Ordinal);

                bytes = 0;
            }

            records.Add((JsonObject)original.DeepClone());

            counts.TryGetValue(siteId, out long current);
            counts[siteId] = checked(current + 1);

            bytes = checked(bytes + recordBytes);
        }

        if (records.Count > 0)
            result.Add(CreatePending(source.TableId, records, counts));

        long total = result.Sum(item => item.Batch.RecordCount);

        if (total != source.RecordCount)
        {
            throw new InvalidOperationException(
                "Batch splitting changed the record count.");
        }

        var combinedCounts = new Dictionary<string, long>(
            StringComparer.Ordinal);

        foreach (PendingBatch part in result)
        {
            foreach (var entry in part.Batch.SiteRecordCounts)
            {
                combinedCounts.TryGetValue(
                    entry.Key,
                    out long current);

                combinedCounts[entry.Key] =
                    checked(current + entry.Value);
            }
        }

        if (combinedCounts.Count != source.SiteRecordCounts.Count ||
            source.SiteRecordCounts.Any(entry =>
                !combinedCounts.TryGetValue(
                    entry.Key,
                    out long count) ||
                count != entry.Value))
        {
            throw new InvalidOperationException(
                "Batch splitting changed site record counts.");
        }

        return result;
    }

    // =========================================================
    // CREATE IDENTIFIED PENDING BATCH
    // =========================================================

    private PendingBatch CreatePending(
        string tableId,
        List<JsonObject> records,
        Dictionary<string, long> counts)
    {
        Guid batchId = Guid.NewGuid();

        var raw = new BigQueryBufferedBatch(
            tableId: tableId,
            records: records,
            siteRecordCounts: counts,
            estimatedBytes: CalculateBytes(records));

        BigQueryBufferedBatch identified =
            BigQueryBatchIdentityHelper.AssignBatchIdentity(
                raw,
                _runId,
                batchId);

        BigQueryBatchIdentityHelper.ValidateBatchIdentity(
            identified,
            _runId,
            batchId);

        long actualBytes = checked(
            identified.EstimatedBytes +
            identified.RecordCount);

        if (actualBytes > _maxBytesPerBatch)
        {
            throw new InvalidOperationException(
                "Identified batch exceeds maximum payload size.");
        }

        return new PendingBatch(batchId, identified);
    }

    // =========================================================
    // PERSIST PENDING BATCHES
    // =========================================================

    private async Task PersistPendingAsync(
        CancellationToken cancellationToken)
    {
        while (_pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();

            PendingBatch pending = _pending.Peek();

            // Do not dequeue until durable preparation succeeds.
            //
            // If preparation fails, the same batch identity
            // remains available for an explicit retry.

            BigQueryBatchManifest manifest =
                await _coordinator.PrepareAsync(
                    pending.Batch,
                    _runId,
                    pending.BatchId,
                    cancellationToken);

            if (manifest.BatchId != pending.BatchId ||
                manifest.RunId != _runId ||
                manifest.ExpectedRecordCount !=
                pending.Batch.RecordCount)
            {
                throw new InvalidOperationException(
                    "Persisted manifest identity or count mismatch.");
            }

            if (manifest.PayloadSizeBytes > _maxBytesPerBatch)
            {
                throw new InvalidOperationException(
                    "Persisted payload exceeds configured limit.");
            }

            _preparedManifests.Add(manifest);

            _pending.Dequeue();

            Console.WriteLine(
                $"Prepared batch {manifest.BatchId:N}: " +
                $"{manifest.TableId}, " +
                $"{manifest.ExpectedRecordCount:N0} records.");
        }
    }

    // =========================================================
    // STATISTICS
    // =========================================================

    public async Task<BigQuerySharedBatchStatistics>
        GetStatisticsAsync(
            CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);

        try
        {
            int pendingRecords = _pending.Sum(item => item.Batch.Records.Count);

            long pendingBytes = _pending.Sum(item => item.Batch.EstimatedBytes);

            return new BigQuerySharedBatchStatistics(
                checked(
                    _buffer.BufferedRecordCount +
                    pendingRecords),
                checked(
                    _buffer.EstimatedBufferedBytes +
                    pendingBytes),
                _preparedManifests.Count,
                _completed);
        }
        finally
        {
            _gate.Release();
        }
    }

    // =========================================================
    // VALIDATION HELPERS
    // =========================================================

    private void EnsureNotCompleted()
    {
        if (_completed)
        {
            throw new InvalidOperationException(
                "Shared batch processing is already complete.");
        }
    }

    private void EnsureNoPendingFailures()
    {
        if (_pending.Count > 0)
        {
            throw new InvalidOperationException(
                "Unresolved batch preparations exist. " +
                "Call RetryPendingAsync before accepting " +
                "additional records.");
        }
    }

    private static string ReadSiteId(JsonObject record)
    {
        if (record["SiteId"] is not JsonValue value ||
            !value.TryGetValue<string>(out string? siteId) ||
            string.IsNullOrWhiteSpace(siteId))
        {
            throw new InvalidOperationException(
                "Record has no valid SiteId.");
        }

        return siteId;
    }

    private static long CalculateBytes(
        IEnumerable<JsonObject> records)
    {
        long total = 0;

        foreach (JsonObject record in records)
        {
            total = checked(
                total +
                Encoding.UTF8.GetByteCount(
                    record.ToJsonString()));
        }

        return total;
    }

    // =========================================================
    // INTERNAL PENDING BATCH
    // =========================================================

    private sealed class PendingBatch
    {
        public Guid BatchId { get; }

        public BigQueryBufferedBatch Batch { get; }

        public PendingBatch(
            Guid batchId,
            BigQueryBufferedBatch batch)
        {
            BatchId = batchId;
            Batch = batch;
        }
    }
}

// =============================================================
// SHARED BATCH STATISTICS
// =============================================================

public sealed class BigQuerySharedBatchStatistics
{
    public int BufferedRecordCount { get; }

    public long EstimatedBufferedBytes { get; }

    public int PreparedBatchCount { get; }

    public bool IsCompleted { get; }

    public BigQuerySharedBatchStatistics(
        int bufferedRecordCount,
        long estimatedBufferedBytes,
        int preparedBatchCount,
        bool isCompleted)
    {
        BufferedRecordCount = bufferedRecordCount;
        EstimatedBufferedBytes = estimatedBufferedBytes;
        PreparedBatchCount = preparedBatchCount;
        IsCompleted = isCompleted;
    }
}