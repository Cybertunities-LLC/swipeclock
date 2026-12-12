using Google.Cloud.Storage.V1;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Google;

public sealed class BigQueryCloudRecoveryStore
{
    private readonly StorageClient _client;

    public const string BucketName =
        GoogleCloudStorageHelper.BucketName;

    public BigQueryCloudRecoveryStore(StorageClient client)
    {
        _client = client ??
                  throw new ArgumentNullException(nameof(client));
    }

    public static string GetPayloadObjectName(
        Guid runId,
        Guid batchId)
    {
        return $"runs/{runId:N}/payloads/{batchId:N}.ndjson";
    }

    public static string GetManifestObjectName(
        Guid runId,
        Guid batchId)
    {
        return $"runs/{runId:N}/manifests/{batchId:N}.manifest.json";
    }

    public async Task<long> UploadImmutableAsync(
        string localPath,
        string objectName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        await using var stream = new FileStream(
            localPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            options: FileOptions.Asynchronous);

        var uploaded = await _client.UploadObjectAsync(
            BucketName,
            objectName,
            contentType,
            stream,
            new UploadObjectOptions
            {
                IfGenerationMatch = 0
            },
            cancellationToken: cancellationToken);

        return uploaded.Generation
               ?? throw new InvalidOperationException(
                   "GCS did not return an object generation.");
    }

    public async Task DownloadAndVerifyAsync(
        string objectName,
        string localPath,
        string expectedSha256,
        long expectedGeneration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(objectName);
        ArgumentException.ThrowIfNullOrWhiteSpace(localPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedSha256);

        string fullPath = Path.GetFullPath(localPath);

        string directory = Path.GetDirectoryName(fullPath)
                           ?? throw new InvalidOperationException(
                               "Invalid destination directory.");

        Directory.CreateDirectory(directory);

        string temporaryPath =
            fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             81920,
                             FileOptions.Asynchronous))
            {
                await _client.DownloadObjectAsync(
                    BucketName,
                    objectName,
                    stream,
                    new DownloadObjectOptions
                    {
                        Generation = expectedGeneration
                    },
                    cancellationToken: cancellationToken);;
            }

            await using (var stream = File.OpenRead(temporaryPath))
            {
                byte[] hash = await SHA256.HashDataAsync(
                    stream,
                    cancellationToken);

                string actualSha256 =
                    Convert.ToHexString(hash).ToLowerInvariant();

                if (!string.Equals(
                        actualSha256,
                        expectedSha256,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "Downloaded GCS payload SHA-256 mismatch.");
                }
            }

            File.Move(
                temporaryPath,
                fullPath,
                overwrite: false);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    public async Task<long> UpdateManifestAsync(
        string localManifestPath,
        string objectName,
        long expectedGeneration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            localManifestPath);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            objectName);

        if (expectedGeneration <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expectedGeneration));
        }

        await using var stream = new FileStream(
            localManifestPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 81920,
            options: FileOptions.Asynchronous);

        var updated = await _client.UploadObjectAsync(
            BucketName,
            objectName,
            "application/json",
            stream,
            new UploadObjectOptions
            {
                IfGenerationMatch = expectedGeneration
            },
            cancellationToken: cancellationToken);

        return updated.Generation
               ?? throw new InvalidOperationException(
                   "GCS did not return the updated generation.");
    }
}