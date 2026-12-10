
using Google.Cloud.BigQuery.V2;

public static class BigQueryJobReconciliationWriter
{
    // =========================================================
    // PERSIST RECONCILED UPLOAD OUTCOME
    // =========================================================

    public static async Task<bool> PersistAsync(
        BigQueryClient client,
        BigQueryJobReconciliationResult result)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(result);

        var state = result.TableState;


        // =====================================================
        // VALIDATE RECONCILIATION RESULT
        // =====================================================

        if (!result.IsResolved || result.BlocksRecovery)
        {
            throw new InvalidOperationException(
                $"Cannot persist an unresolved upload outcome " +
                $"for {state.SiteId}/{state.TableId}.");
        }

        if (result.ExpectedRecordCount !=
            state.ExpectedRecordCount)
        {
            throw new InvalidOperationException(
                "Reconciliation expected record count mismatch.");
        }

        string status;
        long? uploadedRecordCount;

        switch (result.Status)
        {
            case BigQueryJobReconciliationStatus.Succeeded:

                if (!result.JobReferenceValidated ||
                    !state.HasJobReference ||
                    result.BigQueryJobState != "DONE" ||
                    result.RecordCountsMatch != true ||
                    result.ActualRecordCount is null or <= 0)
                {
                    throw new InvalidOperationException(
                        "Successful reconciliation result " +
                        "failed validation.");
                }

                status = "COMPLETED";
                uploadedRecordCount = result.ActualRecordCount;

                break;

            case BigQueryJobReconciliationStatus.NoJobRequired:

                if (state.ExpectedRecordCount != 0 ||
                    result.ActualRecordCount != 0 ||
                    state.BigQueryJobId != null ||
                    state.BigQueryJobProjectId != null ||
                    state.BigQueryJobLocation != null)
                {
                    throw new InvalidOperationException(
                        "Empty reconciliation result " +
                        "failed validation.");
                }

                status = "EMPTY";
                uploadedRecordCount = 0;

                break;

            case BigQueryJobReconciliationStatus.Failed:

                if (!result.JobReferenceValidated ||
                    !state.HasJobReference ||
                    result.BigQueryJobState != "DONE")
                {
                    throw new InvalidOperationException(
                        "Failed reconciliation result " +
                        "has not been independently confirmed.");
                }

                status = "FAILED";
                uploadedRecordCount = result.ActualRecordCount;

                break;

            default:

                throw new InvalidOperationException(
                    $"Unsupported reconciliation status: " +
                    $"{result.Status}.");
        }


        // =====================================================
        // RETRIEVE CURRENT PERSISTED STATE
        // =====================================================

        var currentStates =
            await BigQueryTableMigrationStateReader.GetAsync(
                client,
                state.RunId,
                state.SiteId);

        var currentState = currentStates.SingleOrDefault(
            s =>
                s.TableId == state.TableId &&
                s.SiteAttemptNumber ==
                    state.SiteAttemptNumber &&
                s.UploadAttemptNumber ==
                    state.UploadAttemptNumber)
            ?? throw new InvalidOperationException(
                "Original table upload attempt was not found.");


        // =====================================================
        // VALIDATE PERSISTED UPLOAD IDENTITY
        // =====================================================

        if (currentState.BigQueryJobId != state.BigQueryJobId ||
            currentState.BigQueryJobProjectId !=
                state.BigQueryJobProjectId ||
            !string.Equals(
                currentState.BigQueryJobLocation,
                state.BigQueryJobLocation,
                StringComparison.OrdinalIgnoreCase) ||
            currentState.ExpectedRecordCount !=
                state.ExpectedRecordCount ||
            currentState.SnapshotAtUtc != state.SnapshotAtUtc ||
            currentState.CapturedAtUtc != state.CapturedAtUtc)
        {
            throw new InvalidOperationException(
                "Persisted upload identity has changed. " +
                "Reconciliation must be performed again.");
        }


        // =====================================================
        // AVOID DUPLICATE RECONCILIATION RECORDS
        // =====================================================

        if (currentState.Status == status &&
            currentState.UploadedRecordCount ==
                uploadedRecordCount)
        {
            Console.WriteLine(
                $"Reconciled status already recorded for " +
                $"{state.SiteId}/{state.TableId}.");

            return false;
        }


        // =====================================================
        // PREVENT STALE RECONCILIATION WRITES
        // =====================================================

        if (currentState.UpdatedAtUtc != state.UpdatedAtUtc ||
            currentState.Status != state.Status)
        {
            throw new InvalidOperationException(
                "Upload tracking state has changed since " +
                "reconciliation. Retrieve and reconcile it again.");
        }

        if (!currentState.RequiresReconciliation &&
            !currentState.IsFailed)
        {
            throw new InvalidOperationException(
                $"Cannot modify terminal upload status " +
                $"'{currentState.Status}'.");
        }


        // =====================================================
        // PREPARE ERROR INFORMATION
        // =====================================================

        string? errorMessage = null;

        if (status == "FAILED")
        {
            errorMessage =
                $"Reconciled BigQuery job failure. " +
                $"Reason: {result.ErrorReason ?? "Unknown"}. " +
                $"Message: {result.ErrorMessage ?? "Unknown"}";
        }


        // =====================================================
        // APPEND RECONCILED TRACKING RECORD
        // =====================================================

        Console.WriteLine(
            $"Persisting reconciled upload outcome:");

        Console.WriteLine(
            $"  Site: {state.SiteId}");

        Console.WriteLine(
            $"  Table: {state.TableId}");

        Console.WriteLine(
            $"  Previous status: {state.Status}");

        Console.WriteLine(
            $"  Reconciled status: {status}");

        Console.WriteLine(
            $"  Confirmed records: " +
            $"{uploadedRecordCount?.ToString() ?? "Unknown"}");

        await BigQueryTableIngestionTracker.RecordStatusAsync(
            client,
            state.RunId,
            state.SiteId,
            state.SnapshotAtUtc,
            state.CapturedAtUtc,
            state.TableId,
            state.StartedAtUtc,
            status,
            siteAttemptNumber: state.SiteAttemptNumber,
            uploadAttemptNumber: state.UploadAttemptNumber,
            expectedRecordCount: state.ExpectedRecordCount,
            uploadedRecordCount: uploadedRecordCount,
            bigQueryJobId: state.BigQueryJobId,
            bigQueryJobProjectId: state.BigQueryJobProjectId,
            bigQueryJobLocation: state.BigQueryJobLocation,
            completedAt: result.CheckedAtUtc,
            errorMessage: errorMessage);

        Console.WriteLine(
            "Reconciled upload outcome persisted successfully.");

        return true;
    }
}
