using Google.Cloud.Storage.V1;

public static class GoogleCloudStorageHelper
{
    public const string BucketName =
        "team-swipeclock-migration-recovery";

    public static async Task<StorageClient> CreateClientAsync()
    {
        var credential =
            await GoogleCloudCredentialHelper.GetCredentialAsync();

        return await StorageClient.CreateAsync(credential);
    }

    public static async Task TestConnectionAsync()
    {
        var client = await CreateClientAsync();

        var objects = client.ListObjectsAsync(
            BucketName,
            prefix: "recovery-test/");

        await foreach (var item in objects)
        {
            Console.WriteLine(
                "GCS object listing successful.");

            return;
        }

        Console.WriteLine(
            "GCS connection successful. " +
            "Object listing completed; bucket is empty.");
    }

    public static async Task TestObjectWriteReadAsync()
    {
        var client = await CreateClientAsync();

        string objectName =
            $"recovery-test/{Guid.NewGuid():N}.txt";

        byte[] expected =
            System.Text.Encoding.UTF8.GetBytes(
                "Swipeclock GCS recovery connectivity test");

        using var uploadStream =
            new MemoryStream(expected);

        var uploaded = await client.UploadObjectAsync(
            BucketName,
            objectName,
            "text/plain",
            uploadStream,
            new UploadObjectOptions
            {
                IfGenerationMatch = 0
            });

        using var downloadStream = new MemoryStream();

        await client.DownloadObjectAsync(
            BucketName,
            objectName,
            downloadStream);

        byte[] actual = downloadStream.ToArray();

        if (!expected.SequenceEqual(actual))
        {
            throw new InvalidOperationException(
                "GCS upload/download verification failed.");
        }

        Console.WriteLine(
            $"GCS write/read verification successful: {objectName}");
    }

    public static async Task TestRecoveryDownloadAsync()
    {
        var client = await CreateClientAsync();
        var store = new BigQueryCloudRecoveryStore(client);

        const string objectName =
            "recovery-test/4ac9423213814c56b3315db878d9240f.txt";

        byte[] expected = System.Text.Encoding.UTF8.GetBytes(
            "Swipeclock GCS recovery connectivity test");

        string expectedHash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(expected));

        string localPath = Path.Combine(
            Path.GetTempPath(),
            $"swipeclock-recovery-{Guid.NewGuid():N}.txt");

        var objectMetadata = await client.GetObjectAsync(
            BigQueryCloudRecoveryStore.BucketName,
            objectName);

        await store.DownloadAndVerifyAsync(
            objectName,
            localPath,
            expectedHash,
            objectMetadata.Generation
            ?? throw new InvalidOperationException(
                "GCS object generation is missing."));;

        Console.WriteLine(
            "GCS recovery download and SHA-256 verification successful.");
    }
}