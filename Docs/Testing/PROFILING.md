# Profiling the shared backend

`Common/Profiling` is a developer console project for reproducible measurements of `Common.Backend`. The same workloads run in managed Release and Windows x64 Native AOT. The project is outside the product's publishing graph. `Tools/Profiling` contains the launcher.

## Run a workload

Run from the repository root with the repository .NET SDK and PowerShell. Managed runs can also use PowerShell 7 on Linux. Windows Native AOT needs the Visual Studio C++ build tools and Windows SDK listed in [Windows build prerequisites](../../Windows/Packaging/README.md#build-prerequisites).

```powershell
.\Tools\Profiling\Run-Profiling.ps1
.\Tools\Profiling\Run-Profiling.ps1 -Dataset HistoryHeavy -Mode NativeAot
.\Tools\Profiling\Run-Profiling.ps1 -Scenario SnapshotInventory -Dataset HistoryHeavy -Mode NativeAot -Trace -Iterations 200
```

The launcher publishes only the profiling project and its dependencies. Use `-Scenario Inventory` to measure both inventory builders, `SnapshotInventory` to measure retained snapshot inventory construction, or `ControlInventory` to measure control-operation inventory construction. `-Warmup` and `-Iterations` default to 10 and 30 per workload.

| Dataset | Peer-linked accounts | Unrelated accounts | Retained snapshots per account | Key replacements per account | Synthetic password payload per account |
| --- | ---: | ---: | ---: | ---: | ---: |
| `Typical` | 1 | 1 | 3 | 2 | 4 KiB |
| `HistoryHeavy` | 4 | 8 | 16 | 24 | 32 KiB |

Each run creates an encrypted SQLite vault in a new temporary directory and seeds production repositories with generated account records and signed envelopes. The fixtures use opaque synthetic payloads and in-memory device keys. The runner calls the real inventory builders and checks that they advertise the expected accounts and entry counts. The workload covers pending snapshot inventory and applied key-replacement history. It runs without a product profile, hosted workers, a TLS session, or another device. Snapshot equivalence verification and end-to-end synchronization require their own workloads.

## Compare results

Each run writes `results.json` and the matching binaries and symbols to a new directory under `artifacts/profiling/runs`. Start with untraced runs on the same machine and compare the same dataset, runtime mode, and iteration settings. The JSON records the run settings, inventory counts, elapsed samples in execution order, and minimum, median, 95th percentile, and maximum. Elapsed time includes opening and disposing the per-call backend scope and awaiting the inventory builder. Fixture setup, warmup, result validation, and SQL counting are outside the timed interval.

One extra invocation counts successful repository read commands, rows returned to their callers, and bytes materialized from retained envelope BLOBs. An `EXISTS` command returns one scalar row. These counters describe repository materialization. SQLite internal scans, connection setup commands, disk I/O, and total allocations require other measurements.

## Record a Windows CPU trace

The `-Trace` switch uses Windows Performance Recorder (WPR) from an elevated PowerShell. Open `cpu.etl` from the run directory in Windows Performance Analyzer (WPA). In **CPU Usage (Sampled)**, filter by the process ID in `results.json`. For Native AOT, add the run's `bin` directory to the symbol path before loading symbols. The capture includes fixture setup and warmup. Selecting one workload and increasing the iteration count makes its call stacks easier to identify. Use untraced runs for timing comparisons and examine trace contents before sharing because WPR records system-wide CPU activity.

- [WPR command-line options](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/wpr-command-line-options)
- [Native AOT debug information](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/#native-debug-information)

Keep workload setup in the shared project while it exercises shared services. A future workload that needs Windows IPC or Android lifecycle APIs can use a separate host under that platform's folder.
