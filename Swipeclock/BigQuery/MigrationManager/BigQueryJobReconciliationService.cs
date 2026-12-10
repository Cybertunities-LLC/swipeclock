
using Google.Cloud.BigQuery.V2;

public static class BigQueryJobReconciliationService
{
    // =========================================================
    // RECONCILE OUTSTANDING JOBS FOR A SITE
    // =========================================================

    public static async Task<
        IReadOnlyList<BigQueryJobReconciliationResult>>
        ReconcileSiteAsync(
            BigQueryClient client,
            BigQuerySiteRecoveryPlan plan)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(plan);

        if (plan.IsBlocked)
        {
            throw new InvalidOperationException(
                $"Recovery is blocked for site {plan.SiteId}. " +
                plan.Reason);
        }

        var results =
            new List<BigQueryJobReconciliationResult>();

        // Include unresolved jobs and previously recorded failures
        // from all site and upload attempts.
        var outstandingStates = plan.TableStates
            .Where(s =>
                s.RequiresReconciliation ||
                s.IsFailed)
            .ToList();

        Console.WriteLine();
        Console.WriteLine(
            $"Reconciling BigQuery jobs for site {plan.SiteId}");

        Console.WriteLine(
            $"Outstanding upload attempts: " +
            $"{outstandingStates.Count:N0}");

        foreach (var tableState in outstandingStates)
        {
            var result = await ReconcileAsync(
                client,
                tableState);

            results.Add(result);

            DisplayResult(result);
        }

        DisplaySummary(results);

        return results.AsReadOnly();
    }


    // =========================================================
    // RECONCILE INDIVIDUAL UPLOAD ATTEMPT
    // =========================================================

    public static async Task<BigQueryJobReconciliationResult>
        ReconcileAsync(
            BigQueryClient client,
            BigQueryTableMigrationState tableState)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(tableState);


        // =====================================================
        // HANDLE EMPTY UPLOADS
        // =====================================================

        if (tableState.ExpectedRecordCount == 0)
        {
            if (tableState.BigQueryJobId != null ||
                tableState.BigQueryJobProjectId != null ||
                tableState.BigQueryJobLocation != null ||
                tableState.UploadedRecordCount is > 0)
            {
                return CreateResult(
                    tableState,
                    BigQueryJobReconciliationStatus.ValidationFailed,
                    errorMessage:
                        "Empty upload contains unexpected " +
                        "job information or uploaded records.");
            }

            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.NoJobRequired,
                actualRecordCount: 0);
        }


        // =====================================================
        // VALIDATE PERSISTED JOB REFERENCE
        // =====================================================

        if (!tableState.HasJobReference)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.ValidationFailed,
                errorMessage:
                    "A complete BigQuery job reference is required.");
        }

        if (tableState.ExpectedRecordCount is null or < 1)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.ValidationFailed,
                errorMessage:
                    "Expected record count is missing or invalid.");
        }

        string expectedJobId =
            BigQueryJobIdHelper.CreateUploadJobId(
                tableState.RunId,
                tableState.SiteId,
                tableState.TableId,
                tableState.SiteAttemptNumber,
                tableState.UploadAttemptNumber);

        if (!string.Equals(
                tableState.BigQueryJobId,
                expectedJobId,
                StringComparison.Ordinal))
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.ValidationFailed,
                errorMessage:
                    "Persisted job ID does not match the " +
                    "expected deterministic job ID.");
        }

        if (!string.Equals(
                tableState.BigQueryJobProjectId,
                BigQueryHelper.ProjectId,
                StringComparison.Ordinal))
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.ValidationFailed,
                errorMessage:
                    "Persisted job project does not match " +
                    "the migration project.");
        }


        // =====================================================
        // RETRIEVE BIGQUERY JOB
        // =====================================================

        BigQueryJob? job;

        try
        {
            job = await BigQueryHelper.GetExistingJobAsync(
                client,
                tableState.BigQueryJobId!,
                tableState.BigQueryJobLocation!,
                tableState.BigQueryJobProjectId);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.Unknown,
                errorMessage: ex.Message);
        }

        if (job == null)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.NotFound,
                errorMessage:
                    "BigQuery job could not be located. " +
                    "Its outcome remains unresolved.");
        }


        // =====================================================
        // VALIDATE RETRIEVED JOB
        // =====================================================

        string? validationError = ValidateJob(
            job,
            tableState);

        string? jobState = job.Resource.Status?.State;

        if (validationError != null)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.ValidationFailed,
                jobState: jobState,
                errorMessage: validationError);
        }


        // =====================================================
        // HANDLE JOBS THAT HAVE NOT COMPLETED
        // =====================================================

        if (jobState == "PENDING")
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.Pending,
                jobState: jobState,
                jobReferenceValidated: true);
        }

        if (jobState == "RUNNING")
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.Running,
                jobState: jobState,
                jobReferenceValidated: true);
        }

        if (jobState != "DONE")
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.Unknown,
                jobState: jobState,
                jobReferenceValidated: true,
                errorMessage:
                    $"Unexpected BigQuery job state: {jobState}");
        }


        // =====================================================
        // HANDLE CONFIRMED TERMINAL JOB FAILURES
        // =====================================================

        var jobError = job.Resource.Status?.ErrorResult;

        if (jobError != null)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.Failed,
                jobState: jobState,
                jobReferenceValidated: true,
                errorReason: jobError.Reason,
                errorMessage: jobError.Message);
        }


        // =====================================================
        // RETRIEVE ACTUAL UPLOAD STATISTICS
        // =====================================================

        long? actualRecordCount =
            job.Resource.Statistics?.Load?.OutputRows;

        if (!actualRecordCount.HasValue)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.ValidationFailed,
                jobState: jobState,
                jobReferenceValidated: true,
                errorMessage:
                    "Completed BigQuery job is missing " +
                    "its uploaded record count.");
        }

        if (actualRecordCount.Value !=
            tableState.ExpectedRecordCount.Value)
        {
            return CreateResult(
                tableState,
                BigQueryJobReconciliationStatus.ValidationFailed,
                jobState: jobState,
                actualRecordCount: actualRecordCount,
                jobReferenceValidated: true,
                errorMessage:
                    $"Record count mismatch. " +
                    $"Expected {tableState.ExpectedRecordCount}, " +
                    $"actual {actualRecordCount}.");
        }


        // =====================================================
        // RETURN CONFIRMED SUCCESS
        // =====================================================

        return CreateResult(
            tableState,
            BigQueryJobReconciliationStatus.Succeeded,
            jobState: jobState,
            actualRecordCount: actualRecordCount,
            jobReferenceValidated: true);
    }


    // =========================================================
    // VALIDATE RETRIEVED BIGQUERY JOB
    // =========================================================

    private static string? ValidateJob(
        BigQueryJob job,
        BigQueryTableMigrationState tableState)
    {
        var reference = job.Resource.JobReference;

        if (reference == null)
        {
            return "Retrieved job is missing its job reference.";
        }

        if (!string.Equals(
                reference.JobId,
                tableState.BigQueryJobId,
                StringComparison.Ordinal))
        {
            return "Retrieved job ID does not match.";
        }

        if (!string.Equals(
                reference.ProjectId,
                tableState.BigQueryJobProjectId,
                StringComparison.Ordinal))
        {
            return "Retrieved job project does not match.";
        }

        if (!string.Equals(
                reference.Location,
                tableState.BigQueryJobLocation,
                StringComparison.OrdinalIgnoreCase))
        {
            return "Retrieved job location does not match.";
        }


        // =====================================================
        // VALIDATE LOAD JOB CONFIGURATION
        // =====================================================

        var load = job.Resource.Configuration?.Load;

        if (load == null)
        {
            return "Retrieved job is not a BigQuery load job.";
        }

        var destination = load.DestinationTable;

        if (destination == null)
        {
            return "Load job is missing its destination table.";
        }

        if (!string.Equals(
                destination.ProjectId,
                BigQueryHelper.ProjectId,
                StringComparison.Ordinal))
        {
            return "Load job destination project does not match.";
        }

        if (!string.Equals(
                destination.DatasetId,
                BigQueryHelper.DatasetId,
                StringComparison.Ordinal))
        {
            return "Load job destination dataset does not match.";
        }

        if (!string.Equals(
                destination.TableId,
                tableState.TableId,
                StringComparison.Ordinal))
        {
            return "Load job destination table does not match.";
        }

        if (!string.Equals(
                load.WriteDisposition,
                "WRITE_APPEND",
                StringComparison.Ordinal))
        {
            return "Load job does not use WRITE_APPEND.";
        }

        return null;
    }


    // =========================================================
    // CREATE RECONCILIATION RESULT
    // =========================================================

    private static BigQueryJobReconciliationResult CreateResult(
        BigQueryTableMigrationState tableState,
        BigQueryJobReconciliationStatus status,
        string? jobState = null,
        long? actualRecordCount = null,
        bool jobReferenceValidated = false,
        string? errorReason = null,
        string? errorMessage = null)
    {
        return new BigQueryJobReconciliationResult
        {
            TableState = tableState,

            Status = status,

            BigQueryJobState = jobState,

            ExpectedRecordCount =
                tableState.ExpectedRecordCount,

            ActualRecordCount = actualRecordCount,

            CheckedAtUtc = DateTimeOffset.UtcNow,

            JobReferenceValidated = jobReferenceValidated,

            ErrorReason = errorReason,

            ErrorMessage = errorMessage
        };
    }


    // =========================================================
    // DISPLAY INDIVIDUAL RECONCILIATION RESULT
    // =========================================================

    private static void DisplayResult(
        BigQueryJobReconciliationResult result)
    {
        Console.WriteLine();
        Console.WriteLine("----------------------------------------");

        Console.WriteLine(
            $"Site: {result.TableState.SiteId}");

        Console.WriteLine(
            $"Table: {result.TableState.TableId}");

        Console.WriteLine(
            $"Site attempt: " +
            $"{result.TableState.SiteAttemptNumber}");

        Console.WriteLine(
            $"Upload attempt: " +
            $"{result.TableState.UploadAttemptNumber}");

        Console.WriteLine(
            $"Recorded status: {result.TableState.Status}");

        Console.WriteLine(
            $"Job ID: " +
            $"{result.TableState.BigQueryJobId ?? "None"}");

        Console.WriteLine(
            $"BigQuery job state: " +
            $"{result.BigQueryJobState ?? "Unknown"}");

        Console.WriteLine(
            $"Reconciliation status: {result.Status}");

        Console.WriteLine(
            $"Expected records: " +
            $"{result.ExpectedRecordCount?.ToString() ?? "Unknown"}");

        Console.WriteLine(
            $"Actual records: " +
            $"{result.ActualRecordCount?.ToString() ?? "Unknown"}");

        Console.WriteLine(
            $"Job reference validated: " +
            $"{result.JobReferenceValidated}");

        Console.WriteLine(
            $"Record counts match: " +
            $"{result.RecordCountsMatch?.ToString() ?? "Unknown"}");

        Console.WriteLine(
            $"Is resolved: {result.IsResolved}");

        Console.WriteLine(
            $"Blocks recovery: {result.BlocksRecovery}");

        if (result.ErrorReason != null)
        {
            Console.WriteLine(
                $"Error reason: {result.ErrorReason}");
        }

        if (result.ErrorMessage != null)
        {
            Console.WriteLine(
                $"Error message: {result.ErrorMessage}");
        }
    }


    // =========================================================
    // DISPLAY RECONCILIATION SUMMARY
    // =========================================================

    private static void DisplaySummary(
        IReadOnlyList<BigQueryJobReconciliationResult> results)
    {
        Console.WriteLine();
        Console.WriteLine("========================================");
        Console.WriteLine("BIGQUERY JOB RECONCILIATION SUMMARY");
        Console.WriteLine("========================================");

        Console.WriteLine(
            $"Upload attempts examined: {results.Count:N0}");

        foreach (var status in
                 Enum.GetValues<BigQueryJobReconciliationStatus>())
        {
            int count = results.Count(
                r => r.Status == status);

            Console.WriteLine($"{status}: {count:N0}");
        }

        Console.WriteLine(
            $"Resolved uploads: " +
            $"{results.Count(r => r.IsResolved):N0}");

        Console.WriteLine(
            $"Uploads blocking recovery: " +
            $"{results.Count(r => r.BlocksRecovery):N0}");

        Console.WriteLine(
            $"Confirmed successful records: " +
            $"{results.Where(r => r.IsSuccessful).Sum(
                r => r.ActualRecordCount ?? 0):N0}");

        Console.WriteLine("========================================");
    }
}
