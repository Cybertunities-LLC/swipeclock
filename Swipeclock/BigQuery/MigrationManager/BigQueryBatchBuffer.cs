using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

public sealed class BigQueryBatchBuffer
{
    // Keep each site's records isolated within its own table buffer.
// Prevents batches from mixing records from different sites.
    private readonly Dictionary<(string SiteId, string TableId), TableBuffer>
        _buffers = new();

    private readonly int _maxRecordsPerBatch;
    private readonly long _maxBytesPerBatch;

    public BigQueryBatchBuffer(
        int maxRecordsPerBatch = 10_000,
        long maxBytesPerBatch = 50 * 1024 * 1024)
    {
        if (maxRecordsPerBatch <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxRecordsPerBatch));
        }

        if (maxBytesPerBatch <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxBytesPerBatch));
        }

        _maxRecordsPerBatch = maxRecordsPerBatch;
        _maxBytesPerBatch = maxBytesPerBatch;
    }

    // =========================================================
    // ADD RECORD
    // =========================================================

    public IReadOnlyList<BigQueryBufferedBatch> AddRecord(
        string tableId,
        string siteId,
        JsonObject record)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);
        ArgumentNullException.ThrowIfNull(record);

        string json = record.ToJsonString();

        long recordBytes = Encoding.UTF8.GetByteCount(json);

        if (recordBytes > _maxBytesPerBatch)
        {
            throw new InvalidOperationException(
                $"A record for table {tableId} exceeds " +
                $"the maximum batch size of {_maxBytesPerBatch} bytes.");
        }

// Isolate each site's records within its own table buffer.
        var bufferKey = (SiteId: siteId, TableId: tableId);

        if (!_buffers.TryGetValue(bufferKey, out TableBuffer? buffer))
        {
            buffer = new TableBuffer(tableId);
            _buffers.Add(bufferKey, buffer);
        }

        var completed = new List<BigQueryBufferedBatch>();

        // Flush before adding a record that would exceed
        // the configured batch limits.
        if (buffer.Records.Count > 0 &&
            (buffer.Records.Count >= _maxRecordsPerBatch ||
             buffer.EstimatedBytes + recordBytes > _maxBytesPerBatch))
        {
            completed.Add(Drain(buffer));
        }

        // Store a snapshot so later changes to the caller's
        // JsonObject cannot modify buffered data.
        buffer.Records.Add(
            (JsonObject)record.DeepClone());

        buffer.EstimatedBytes += recordBytes;

        if (buffer.SiteRecordCounts.TryGetValue(
                siteId,
                out long currentCount))
        {
            buffer.SiteRecordCounts[siteId] = currentCount + 1;
        }
        else
        {
            buffer.SiteRecordCounts.Add(siteId, 1);
        }

        // Flush immediately when the record-count limit
        // has been reached.
        if (buffer.Records.Count >= _maxRecordsPerBatch)
        {
            completed.Add(Drain(buffer));
        }

        return completed;
    }

    // =========================================================
    // ADD MULTIPLE RECORDS
    // =========================================================

    public IReadOnlyList<BigQueryBufferedBatch> AddRecords(
        string tableId,
        string siteId,
        IEnumerable<JsonObject> records)
    {
        ArgumentNullException.ThrowIfNull(records);

        var completed = new List<BigQueryBufferedBatch>();

        foreach (JsonObject record in records)
        {
            completed.AddRange(
                AddRecord(tableId, siteId, record));
        }

        return completed;
    }

    // =========================================================
    // FLUSH ONE TABLE
    // =========================================================

// Flush all site-specific buffers for the requested table.
    public IReadOnlyList<BigQueryBufferedBatch> FlushTable(string tableId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);

        var completed = new List<BigQueryBufferedBatch>();

        foreach (var entry in _buffers)
        {
            if (entry.Key.TableId != tableId)
                continue;

            if (entry.Value.Records.Count > 0)
                completed.Add(Drain(entry.Value));
        }

        return completed;
    }

    
   // =========================================================
// FLUSH RECORDS FOR ONE SITE
// =========================================================

// Flush only buffers belonging to the specified site.
    public IReadOnlyList<BigQueryBufferedBatch> FlushSite(string siteId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(siteId);

        var completed = new List<BigQueryBufferedBatch>();

        foreach (var entry in _buffers)
        {
            if (entry.Key.SiteId != siteId)
                continue;

            if (entry.Value.Records.Count > 0)
                completed.Add(Drain(entry.Value));
        }

        return completed;
    }
    
    // =========================================================
    // FLUSH ALL TABLES
    // =========================================================

    public IReadOnlyList<BigQueryBufferedBatch> FlushAll()
    {
        var completed = new List<BigQueryBufferedBatch>();

        foreach (TableBuffer buffer in _buffers.Values)
        {
            if (buffer.Records.Count == 0)
            {
                continue;
            }

            completed.Add(Drain(buffer));
        }

        return completed;
    }

    // =========================================================
    // BUFFER STATISTICS
    // =========================================================

    public int BufferedRecordCount =>
        _buffers.Values.Sum(
            buffer => buffer.Records.Count);

    public long EstimatedBufferedBytes =>
        _buffers.Values.Sum(
            buffer => buffer.EstimatedBytes);

    public bool HasBufferedRecords =>
        BufferedRecordCount > 0;

    // =========================================================
    // DRAIN BUFFER
    // =========================================================

    private static BigQueryBufferedBatch Drain(
        TableBuffer buffer)
    {
        var batch = new BigQueryBufferedBatch(
            buffer.TableId,
            buffer.Records.ToArray(),
            new Dictionary<string, long>(
                buffer.SiteRecordCounts,
                StringComparer.Ordinal),
            buffer.EstimatedBytes);

        buffer.Records.Clear();
        buffer.SiteRecordCounts.Clear();
        buffer.EstimatedBytes = 0;

        return batch;
    }

    // =========================================================
    // INTERNAL TABLE BUFFER
    // =========================================================

    private sealed class TableBuffer
    {
        public string TableId { get; }

        public List<JsonObject> Records { get; } = new();

        public Dictionary<string, long> SiteRecordCounts { get; } =
            new(StringComparer.Ordinal);

        public long EstimatedBytes { get; set; }

        public TableBuffer(string tableId)
        {
            TableId = tableId;
        }
    }
}

// =============================================================
// COMPLETED BUFFERED BATCH
// =============================================================

public sealed class BigQueryBufferedBatch
{
    public string TableId { get; }

    public IReadOnlyList<JsonObject> Records { get; }

    public IReadOnlyDictionary<string, long> SiteRecordCounts
    {
        get;
    }

    public long EstimatedBytes { get; }

    public long RecordCount => Records.Count;

    public BigQueryBufferedBatch(
        string tableId,
        IReadOnlyList<JsonObject> records,
        IReadOnlyDictionary<string, long> siteRecordCounts,
        long estimatedBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tableId);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(siteRecordCounts);

        if (estimatedBytes < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(estimatedBytes));
        }

        TableId = tableId;

        // Own independent copies of the supplied records.
        Records = Array.AsReadOnly(
            records.Select(
                record => (JsonObject)record.DeepClone()
            ).ToArray());

        SiteRecordCounts =
            new System.Collections.ObjectModel
                .ReadOnlyDictionary<string, long>(
                    new Dictionary<string, long>(
                        siteRecordCounts,
                        StringComparer.Ordinal));

        EstimatedBytes = estimatedBytes;
    }
}