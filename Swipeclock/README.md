# Swipeclock Migration: Command-Line Arguments

## Current execution modes

Run from Rider using **Run > Edit Configurations > Program arguments**, or pass arguments to the executable.

| Argument | Purpose | Safety notes |
|---|---|---|
| `--mode=None` | Exit without running a migration. | Recommended default. |
| `--mode=Migration` | Run migration workflow. | May write BigQuery data. An incomplete cloud run is intended to resume; a completed active run currently blocks a new run. |
| `--mode=TableRegistryTest` | Validate data/tracking table registry. | Does not initiate migration. |
| `--mode=RecoveryReadinessTest` | Test recovery against a historical fixture. | Historical fixture uses 18 tables and may be blocked by the current 20-table registry. |
| `--mode=MigrationStateReaderTest` | Inspect historical migration state. | Diagnostic. |
| `--mode=SiteMigrationStateReaderTest` | Inspect historical site state. | Diagnostic. |
| `--mode=TableMigrationStateReaderTest` | Inspect historical table state. | Diagnostic. |
| `--mode=MigrationRecoveryPlannerTest` | Test recovery classification. | Diagnostic; historical fixture may be incompatible. |
| `--mode=JobReconciliationTest` | Inspect/reconcile a historical job. | May interact with tracking state; review before use. |
| `--mode=JobReconciliationWriterTest` | Test reconciliation tracking writes. | May write test tracking records. |
| `--mode=IdempotencyTest` | Test duplicate-job protection. | May use BigQuery resources. |
| `--mode=CleanupPreviewTest` | Preview cleanup scope. | Preview only; verify implementation before relying on it. |
| `--mode=ExecutionLockTest` | Test local execution lock. | Diagnostic. |

## Proposed new-run authorization (NOT YET ACTIVE)

`--mode=Migration --new-run`

The `--new-run` flag is a **planned interface**, not a working command yet. Adding `authorizeNewRun = false` to `MigrationCloudRunStore.GetOrCreateAsync()` does not implement argument parsing or authorization. Do not pass `--new-run` expecting it to create a new run until the code is finished and tested.

**Intended semantics:**
- `--mode=Migration`: Resume an incomplete run, otherwise refuse to silently start another run after completion.
- `--mode=Migration --new-run`: Explicitly authorize a fresh run **only after** validating the previous run's completion, preserving its history, and passing production safety gates.
- A new run must never overwrite the previous RunId or automatically delete data.

## Production safety gates

Before any production migration:
- Keep `productionMigrationEnabled = false` until the release checklist is complete.
- Keep `clearExistingData = false`; use separately reviewed, scoped cleanup.
- Verify all historical periods and summary pagination completeness.
- Verify GCS-backed recovery, distributed locking, and interruption/restart behavior, including across computers.
- Rotate any hardcoded Swipeclock signing secret and keep secrets out of source control.
- Confirm `testMode` and `testSiteId` explicitly before any test migration.

## Examples

Safe exit:

```text
--mode=None
```

Read-only registry validation:

```text
--mode=TableRegistryTest
```

Single-site migration test (writes data; use only after reviewing configuration):

```text
--mode=Migration
```

**Note:** This README documents the known enum modes and the proposed argument contract. It does not modify executable behavior.
