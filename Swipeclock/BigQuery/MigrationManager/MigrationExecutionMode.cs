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
    ExecutionLockTest
}