# Common.Profiling

Common.Profiling is a developer console project for measuring shared backend inventory construction in managed Release and Windows Native AOT. It seeds a temporary encrypted SQLite vault with synthetic data, runs the same inventory builders used by [Common.Backend](../Backend/README.md), and reports elapsed time and repository read counts.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Program.cs](Program.cs) and [ProfilingOptions.cs](ProfilingOptions.cs) | Console entry point, argument parsing, cancellation, and report output. |
| [InventoryProfilingRun.cs](InventoryProfilingRun.cs) | Runs and validates the snapshot and control-operation workloads, performs warmups, records timing samples, and captures SQLite read statistics. |
| [InventoryDataset.cs](InventoryDataset.cs) and [InventoryFixture.cs](InventoryFixture.cs) | Define the `Typical` and `HistoryHeavy` datasets and seed generated accounts, retained snapshots, and control history. |
| [FixtureDeviceIdentity.cs](FixtureDeviceIdentity.cs) and [ProfilingEnvironment.cs](ProfilingEnvironment.cs) | Supply fixture device identities and isolated backend services for the run. |
| [ProfilingReport.cs](ProfilingReport.cs), [InventoryResult.cs](InventoryResult.cs), and [ProfilingJsonContext.cs](ProfilingJsonContext.cs) | Store run settings and workload results and write the source-generated JSON report. |

## Run a workload

Run the profiling launcher from the repository root.

```powershell
.\Tools\Profiling\Run-Profiling.ps1
```

The [profiling guide](../../Docs/Testing/PROFILING.md) covers scenario selection, managed and Native AOT comparisons, optional Windows CPU traces, and interpreting `results.json`.

## Adding code

- Use synthetic datasets and validate the expected inventory before comparing measurements. Keep fixture preparation, warmup, and read counting outside the timed samples.
- Give each handwritten class, interface, record, struct, enum, or named delegate its own matching filename.
- Use two empty lines between adjacent methods and four between an adjacent ordinary constructor and method. The [shared source architecture tests](../Tests/Architecture/CommonSourceArchitectureTests.cs) enforce both source rules.
