using Google;
using Google.Cloud.Storage.V1;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

public enum MigrationCloudRunPhase
{
    Preparing,
    Uploading,
    Completed
}

public sealed record MigrationCloudRunState
{
    public Guid RunId { get; init; }
    public DateTimeOffset SnapshotAtUtc { get; init; }
    public bool TestMode { get; init; }
    public string? TestSiteId { get; init; }
    public IReadOnlyList<string> SelectedSiteIds { get; init; } = Array.Empty<string>();
    public MigrationCloudRunPhase Phase { get; init; }
    public IReadOnlyList<Guid> ManifestBatchIds { get; init; } = Array.Empty<Guid>();
    public int ResumeCount { get; init; }
    public DateTimeOffset UpdatedAtUtc { get; init; }

    [JsonIgnore] public long ObjectGeneration { get; init; }
}

public sealed class MigrationCloudRunStore
{
    private const string ActiveRunObject = "coordination/active-run.json";
    private readonly StorageClient _client;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = false,
        Converters = { new JsonStringEnumConverter() }
    };

    public MigrationCloudRunStore(StorageClient client)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
    }

    public async Task<MigrationCloudRunState> GetOrCreateAsync(
        bool testMode,
        string? testSiteId,
        IReadOnlyCollection<string> selectedSiteIds,
        bool authorizeNewRun = false,
        CancellationToken cancellationToken = default)
    {
        ValidateSites(selectedSiteIds);
        MigrationCloudRunState? existing =
            await TryReadAsync(cancellationToken);

        if (existing != null)
        {
            // A completed run may be followed by a different
            // site selection only with explicit authorization.
// Explicitly allow replacement of the known interrupted
// production run. All other incomplete runs must resume.
            bool retireInterruptedProductionRun =
                authorizeNewRun &&
                !testMode &&
                existing.RunId == Guid.Parse(
                    "cea27f10-7cf7-4f21-be9b-ed8fc24e4cab") &&
                existing.Phase == MigrationCloudRunPhase.Preparing;

            if (existing.Phase != MigrationCloudRunPhase.Completed &&
                !retireInterruptedProductionRun)
            {
                ValidateConfiguration(
                    existing,
                    testMode,
                    testSiteId,
                    selectedSiteIds);
            }

            if (existing.Phase == MigrationCloudRunPhase.Completed)
            {
                if (!authorizeNewRun)
                {
                    throw new InvalidOperationException(
                        $"Migration {existing.RunId:D} is already completed. " +
                        "Use --new-run to explicitly authorize a new migration.");
                }

                // Preserve the completed run's historical records.
                // The new run will be created below.
            }
            else if (!retireInterruptedProductionRun)
            {
                MigrationCloudRunState resumed = existing with
                {
                    ResumeCount = checked(existing.ResumeCount + 1),
                    UpdatedAtUtc = DateTimeOffset.UtcNow
                };
                return await WriteAsync(
                    resumed,
                    existing.ObjectGeneration,
                    cancellationToken);
            }
        } // Closes if (existing != null)

        DateTimeOffset now = DateTimeOffset.UtcNow;
        var created = new MigrationCloudRunState
        {
            RunId = Guid.NewGuid(),
            SnapshotAtUtc = now,
            TestMode = testMode,
            TestSiteId = testSiteId,
            SelectedSiteIds = selectedSiteIds
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray(),
            Phase = MigrationCloudRunPhase.Preparing,
            ManifestBatchIds = Array.Empty<Guid>(),
            ResumeCount = 0,
            UpdatedAtUtc = now
        };

        return await WriteAsync(
            created,
            existing?.ObjectGeneration ?? 0,
            cancellationToken);
    }

    public async Task<MigrationCloudRunState> SealForUploadAsync(
        MigrationCloudRunState state,
        IReadOnlyCollection<Guid> manifestBatchIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(manifestBatchIds);
        if (state.Phase != MigrationCloudRunPhase.Preparing)
            throw new InvalidOperationException("Only a preparing run can be sealed for upload.");
        if (manifestBatchIds.Any(value => value == Guid.Empty) ||
            manifestBatchIds.Distinct().Count() != manifestBatchIds.Count)
            throw new InvalidOperationException("The authoritative batch set is invalid.");

        return await WriteAsync(
            state with
            {
                Phase = MigrationCloudRunPhase.Uploading,
                ManifestBatchIds = manifestBatchIds.OrderBy(value => value).ToArray(),
                UpdatedAtUtc = DateTimeOffset.UtcNow
            },
            state.ObjectGeneration,
            cancellationToken);
    }

    public Task<MigrationCloudRunState> MarkCompletedAsync(
        MigrationCloudRunState state,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Phase != MigrationCloudRunPhase.Uploading)
            throw new InvalidOperationException("Only a sealed upload run can be completed.");

        return WriteAsync(
            state with
            {
                Phase = MigrationCloudRunPhase.Completed,
                UpdatedAtUtc = DateTimeOffset.UtcNow
            },
            state.ObjectGeneration,
            cancellationToken);
    }

    private async Task<MigrationCloudRunState?> TryReadAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            var metadata = await _client.GetObjectAsync(
                BigQueryCloudRecoveryStore.BucketName,
                ActiveRunObject,
                cancellationToken: cancellationToken);
            long generation = metadata.Generation ?? throw new InvalidOperationException(
                "Active-run object has no generation.");

            await using var stream = new MemoryStream();
            await _client.DownloadObjectAsync(
                BigQueryCloudRecoveryStore.BucketName,
                ActiveRunObject,
                stream,
                new DownloadObjectOptions { Generation = generation },
                cancellationToken: cancellationToken);

            MigrationCloudRunState state =
                JsonSerializer.Deserialize<MigrationCloudRunState>(stream.ToArray(), JsonOptions) ??
                throw new InvalidOperationException("Active-run object is invalid.");
            ValidateState(state);
            return state with { ObjectGeneration = generation };
        }
        catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private async Task<MigrationCloudRunState> WriteAsync(
        MigrationCloudRunState state,
        long expectedGeneration,
        CancellationToken cancellationToken)
    {
        ValidateState(state);
        byte[] bytes = new UTF8Encoding(false).GetBytes(
            JsonSerializer.Serialize(state with { ObjectGeneration = 0 }, JsonOptions));
        await using var stream = new MemoryStream(bytes, writable: false);
        var uploaded = await _client.UploadObjectAsync(
            BigQueryCloudRecoveryStore.BucketName,
            ActiveRunObject,
            "application/json",
            stream,
            new UploadObjectOptions { IfGenerationMatch = expectedGeneration },
            cancellationToken: cancellationToken);
        long generation = uploaded.Generation ?? throw new InvalidOperationException(
            "GCS did not return the active-run generation.");
        return state with { ObjectGeneration = generation };
    }

    private static void ValidateConfiguration(
        MigrationCloudRunState state,
        bool testMode,
        string? testSiteId,
        IReadOnlyCollection<string> selectedSiteIds)
    {
        string[] requested = selectedSiteIds.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        if (state.TestMode != testMode ||
            !string.Equals(state.TestSiteId, testSiteId, StringComparison.Ordinal) ||
            !state.SelectedSiteIds.SequenceEqual(requested, StringComparer.Ordinal))
            throw new InvalidOperationException(
                $"Active migration {state.RunId:D} uses different mode or site selection. " +
                "Finish or explicitly retire that run before starting another.");
    }

    private static void ValidateSites(IReadOnlyCollection<string> siteIds)
    {
        ArgumentNullException.ThrowIfNull(siteIds);
        if (siteIds.Count == 0 || siteIds.Any(string.IsNullOrWhiteSpace) ||
            siteIds.Distinct(StringComparer.Ordinal).Count() != siteIds.Count)
            throw new InvalidOperationException("Selected site IDs are invalid.");
    }

    private static void ValidateState(MigrationCloudRunState state)
    {
        if (state.RunId == Guid.Empty || state.SnapshotAtUtc == default ||
            state.UpdatedAtUtc == default || state.ResumeCount < 0)
            throw new InvalidOperationException("Active migration state is incomplete.");
        ValidateSites(state.SelectedSiteIds);
        if (state.Phase == MigrationCloudRunPhase.Preparing && state.ManifestBatchIds.Count != 0)
            throw new InvalidOperationException("An unsealed run cannot contain authoritative batches.");
        if (state.Phase != MigrationCloudRunPhase.Preparing &&
            (state.ManifestBatchIds.Any(value => value == Guid.Empty) ||
             state.ManifestBatchIds.Distinct().Count() != state.ManifestBatchIds.Count))
            throw new InvalidOperationException("Sealed migration batch identities are invalid.");
    }
}