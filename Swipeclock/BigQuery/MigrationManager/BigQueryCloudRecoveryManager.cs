using System.Text.Json;

public sealed class BigQueryCloudRecoveryManager
{
    private readonly BigQueryCloudRecoveryStore _cloudStore;
    private readonly BigQueryBatchManifestStore _manifestStore;
    private readonly string _payloadDirectory;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false
    };

    public BigQueryCloudRecoveryManager(
        BigQueryCloudRecoveryStore cloudStore,
        BigQueryBatchManifestStore manifestStore,
        string payloadDirectory)
    {
        _cloudStore = cloudStore ?? throw new ArgumentNullException(nameof(cloudStore));
        _manifestStore = manifestStore ?? throw new ArgumentNullException(nameof(manifestStore));
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadDirectory);
        _payloadDirectory = Path.GetFullPath(payloadDirectory);
    }

    public async Task<IReadOnlyList<BigQueryBatchManifest>> RestoreRunAsync(
        Guid runId,
        IReadOnlyCollection<Guid> authoritativeBatchIds,
        CancellationToken cancellationToken = default)
    {
        if (runId == Guid.Empty)
            throw new ArgumentException("RunId cannot be empty.", nameof(runId));
        ArgumentNullException.ThrowIfNull(authoritativeBatchIds);
        if (authoritativeBatchIds.Any(id => id == Guid.Empty) ||
            authoritativeBatchIds.Distinct().Count() != authoritativeBatchIds.Count)
            throw new InvalidOperationException("The sealed run contains invalid batch identities.");

        Directory.CreateDirectory(_payloadDirectory);
        var restored = new List<BigQueryBatchManifest>(authoritativeBatchIds.Count);

        foreach (Guid batchId in authoritativeBatchIds.OrderBy(value => value))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string manifestObject = BigQueryCloudRecoveryStore.GetManifestObjectName(runId, batchId);
            (string json, long manifestGeneration) =
                await _cloudStore.DownloadJsonAsync(manifestObject, cancellationToken);

            BigQueryBatchManifest cloudManifest =
                JsonSerializer.Deserialize<BigQueryBatchManifest>(json, JsonOptions) ??
                throw new InvalidOperationException(
                    $"Cloud manifest {manifestObject} deserialized to null.");

            ValidateCloudManifest(cloudManifest, runId, batchId, manifestObject);

            string payloadPath = Path.Combine(
                _payloadDirectory,
                $"{runId:N}_{batchId:N}_{cloudManifest.TableId}.ndjson");

            await _cloudStore.DownloadAndVerifyAsync(
                cloudManifest.CloudPayloadObject!,
                payloadPath,
                cloudManifest.PayloadHash,
                cloudManifest.CloudPayloadGeneration!.Value,
                cancellationToken);

            BigQueryBatchManifest localManifest = cloudManifest with
            {
                PayloadLocation = payloadPath,
                CloudManifestGeneration = manifestGeneration
            };

            await _manifestStore.ReplaceAsync(localManifest, cancellationToken);
            restored.Add(localManifest);
        }

        return restored.AsReadOnly();
    }

    private static void ValidateCloudManifest(
        BigQueryBatchManifest manifest,
        Guid runId,
        Guid batchId,
        string manifestObject)
    {
        if (manifest.RunId != runId || manifest.BatchId != batchId)
            throw new InvalidOperationException("Cloud manifest identity mismatch.");
        if (!BigQueryBatchSchemaHelper.IsMigrationDataTable(manifest.TableId))
            throw new InvalidOperationException(
                $"Cloud manifest references unsupported table '{manifest.TableId}'.");
        if (!string.Equals(
                manifest.CloudPayloadBucket,
                BigQueryCloudRecoveryStore.BucketName,
                StringComparison.Ordinal))
            throw new InvalidOperationException("Cloud payload bucket mismatch.");
        if (!string.Equals(
                manifest.CloudPayloadObject,
                BigQueryCloudRecoveryStore.GetPayloadObjectName(runId, batchId),
                StringComparison.Ordinal) ||
            manifest.CloudPayloadGeneration is null or <= 0)
            throw new InvalidOperationException("Cloud payload identity is incomplete.");
        if (!string.Equals(
                manifest.CloudManifestObject,
                manifestObject,
                StringComparison.Ordinal))
            throw new InvalidOperationException("Cloud manifest object mismatch.");
    }
}
