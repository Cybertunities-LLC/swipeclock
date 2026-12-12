using Google;
using Google.Cloud.Storage.V1;
using System.Net;
using System.Text;
using System.Text.Json;

public sealed class MigrationDistributedLock : IAsyncDisposable
{
    private const string ObjectName = "coordination/migration-execution.lock.json";
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RenewalInterval = TimeSpan.FromMinutes(1);

    private readonly StorageClient _client;
    private readonly string _ownerId;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _renewalCancellation = new();
    private Task? _renewalTask;
    private long _generation;
    private Exception? _leaseFailure;
    private bool _disposed;

    private sealed record LeaseDocument(
        string OwnerId,
        string MachineName,
        int ProcessId,
        DateTimeOffset AcquiredAtUtc,
        DateTimeOffset ExpiresAtUtc);

    private MigrationDistributedLock(
        StorageClient client,
        string ownerId,
        long generation)
    {
        _client = client;
        _ownerId = ownerId;
        _generation = generation;
    }

    public static async Task<MigrationDistributedLock> AcquireAsync(
        StorageClient client,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        string ownerId = $"{Environment.MachineName}:{Environment.ProcessId}:{Guid.NewGuid():N}";
        DateTimeOffset now = DateTimeOffset.UtcNow;
        LeaseDocument lease = CreateLease(ownerId, now);

        try
        {
            long generation = await UploadAsync(client, lease, expectedGeneration: 0, cancellationToken);
            return Start(client, ownerId, generation);
        }
        catch (GoogleApiException ex) when (
            ex.HttpStatusCode == HttpStatusCode.PreconditionFailed ||
            ex.HttpStatusCode == HttpStatusCode.Conflict)
        {
            (LeaseDocument existing, long generation) =
                await DownloadAsync(client, cancellationToken);

            now = DateTimeOffset.UtcNow;
            if (existing.ExpiresAtUtc > now)
            {
                throw new InvalidOperationException(
                    "Another computer holds the Swipeclock migration lease " +
                    $"until {existing.ExpiresAtUtc:O} (owner {existing.OwnerId}).");
            }

            long replacementGeneration = await UploadAsync(
                client,
                CreateLease(ownerId, now),
                generation,
                cancellationToken);

            return Start(client, ownerId, replacementGeneration);
        }
    }

    public void EnsureHeld()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(MigrationDistributedLock));
        if (_leaseFailure != null)
            throw new InvalidOperationException(
                "The distributed migration lease could not be renewed.",
                _leaseFailure);
    }

    private static MigrationDistributedLock Start(
        StorageClient client,
        string ownerId,
        long generation)
    {
        var result = new MigrationDistributedLock(client, ownerId, generation);
        result._renewalTask = result.RenewLoopAsync(result._renewalCancellation.Token);
        Console.WriteLine("Exclusive GCS migration lease acquired.");
        return result;
    }

    private async Task RenewLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(RenewalInterval);
            while (await timer.WaitForNextTickAsync(cancellationToken))
                await RenewAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _leaseFailure = ex;
        }
    }

    private async Task RenewAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            EnsureHeld();
            _generation = await UploadAsync(
                _client,
                CreateLease(_ownerId, DateTimeOffset.UtcNow),
                _generation,
                cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;
        _disposed = true;
        _renewalCancellation.Cancel();

        if (_renewalTask != null)
        {
            try { await _renewalTask; }
            catch (OperationCanceledException) { }
        }

        await _gate.WaitAsync();
        try
        {
            try
            {
                await _client.DeleteObjectAsync(
                    BigQueryCloudRecoveryStore.BucketName,
                    ObjectName,
                    new DeleteObjectOptions { IfGenerationMatch = _generation });
                Console.WriteLine("GCS migration lease released.");
            }
            catch (GoogleApiException ex) when (
                ex.HttpStatusCode == HttpStatusCode.NotFound ||
                ex.HttpStatusCode == HttpStatusCode.PreconditionFailed)
            {
                Console.Error.WriteLine(
                    "GCS migration lease was already replaced or removed; no foreign lease was deleted.");
            }
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
            _renewalCancellation.Dispose();
        }
    }

    private static LeaseDocument CreateLease(string ownerId, DateTimeOffset now) => new(
        ownerId,
        Environment.MachineName,
        Environment.ProcessId,
        now,
        now + LeaseDuration);

    private static async Task<long> UploadAsync(
        StorageClient client,
        LeaseDocument document,
        long expectedGeneration,
        CancellationToken cancellationToken)
    {
        byte[] bytes = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(document));
        await using var stream = new MemoryStream(bytes, writable: false);
        var uploaded = await client.UploadObjectAsync(
            BigQueryCloudRecoveryStore.BucketName,
            ObjectName,
            "application/json",
            stream,
            new UploadObjectOptions { IfGenerationMatch = expectedGeneration },
            cancellationToken: cancellationToken);
        return uploaded.Generation ?? throw new InvalidOperationException(
            "GCS did not return the lease generation.");
    }

    private static async Task<(LeaseDocument Document, long Generation)> DownloadAsync(
        StorageClient client,
        CancellationToken cancellationToken)
    {
        var metadata = await client.GetObjectAsync(
            BigQueryCloudRecoveryStore.BucketName,
            ObjectName,
            cancellationToken: cancellationToken);
        long generation = metadata.Generation ?? throw new InvalidOperationException(
            "The existing migration lease has no generation.");

        await using var stream = new MemoryStream();
        await client.DownloadObjectAsync(
            BigQueryCloudRecoveryStore.BucketName,
            ObjectName,
            stream,
            new DownloadObjectOptions { Generation = generation },
            cancellationToken: cancellationToken);

        LeaseDocument document = JsonSerializer.Deserialize<LeaseDocument>(stream.ToArray()) ??
            throw new InvalidOperationException("The existing migration lease is invalid.");
        return (document, generation);
    }
}
