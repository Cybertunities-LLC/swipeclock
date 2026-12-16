public enum MigrationExecutionMode
{
    None = 0,
    Migration,
    IdempotencyTest,
    MigrationStateReaderTest,
    SiteMigrationStateReaderTest,
    TableMigrationStateReaderTest,
    MigrationRecoveryPlannerTest,
    JobReconciliationTest,
    JobReconciliationWriterTest,
    RecoveryReadinessTest,
    TableRegistryTest,
    CleanupPreviewTest,
    ExecutionLockTest,

    // Read-only historical activity diagnostic.
    HistoricalActivityProbe,

    // Preview all eligible test-run records before cleanup.
// This mode never deletes BigQuery data.
    TestDataCleanupPreview,

    // Explicitly authorized cleanup of completed test migrations.
    TestDataCleanupExecute,

    // Read-only diagnostic for persisted preparation batches.
    PreparedBatchRecoveryTest
}