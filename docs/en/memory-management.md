# Memory Management: NVMe Backing and DirectStorage Staging

## Scope

This note describes the memory-management changes on the `feat/raza-memory` branch. The work strengthens two existing runtime paths: file-backed XMem sections and DirectStorage's bounded staging scheduler. It does not claim a measured reduction in gameplay RAM use; a controlled runtime A/B run is still required.

## Existing architecture

The runtime already implements console virtual allocation and physical-page mappings in `crates/victory-hle/src/modules/xmem.rs`. Physical sections can use `VICTORY_FILE_PHYSICAL=1` to map a temporary file instead of an anonymous pagefile-backed section. On Windows, the file is sparse where supported and is opened for delete-on-close. The title and GPU retain stable virtual addresses into these sections.

Windows owns page residency for mapped files. Pageable views can be trimmed from a process working set under pressure; hard faults restore file-backed pages, and dirty pages are written to their backing file. This is the safe paging layer used here, not an application-managed page-by-page LRU. See Microsoft's [File Mapping](https://learn.microsoft.com/en-us/windows/win32/memory/file-mapping) and [Working Set](https://learn.microsoft.com/en-us/windows/win32/memory/working-set) documentation.

The GPU runtime already has host-pressure bands, DXGI local/non-local memory sampling, and reclaim paths for idle GPU pools and staging allocations. Those systems were left intact. XMem pages can be referenced directly by the title and by in-flight GPU work; custom eviction would require complete reference tracking and fence-safe remapping before it could be safe.

## Changes

### Bound file-backed XMem allocations

`crates/victory-hle/src/modules/xmem.rs` now:

- Creates the configured backing directory before querying its volume. This matters when the directory has not been created yet: a failed free-space query must not silently prevent the NVMe path from being used.
- Refuses file backing when free space is unknown or when the request would leave less than 8 GiB free.
- Tracks the logical sizes of active file-backed sections atomically, so concurrent allocations cannot each consume the same reported headroom.
- Releases that accounting through an RAII lease when the section is destroyed.
- Logs the active logical backing size and directory with physical allocation diagnostics.
- Falls back to the existing Windows pagefile-backed section path if directory creation, capacity checks, or file mapping fail.

The 8 GiB floor is a conservative fixed guard. Sparse files initially reserve logical addressable size; actual disk clusters are used as mapped pages become dirty. The accounting bounds the worst-case active logical size against the observed free space, but cannot prevent unrelated processes from consuming disk space after the check.

### Configure the backing directory

The runtime already supports `VICTORY_FILE_PHYSICAL_DIR`; no new environment variable was introduced. The Windows batch and .NET launchers select `VictoryCache\\RAZDA4A-XEN\\physical` on the launcher's drive. If the variable is unset, the runtime falls back to `%LOCALAPPDATA%\\victory\\physical`.

To disable file-backed XMem immediately for a launch, set:

```bat
set "VICTORY_FILE_PHYSICAL=0"
```

The runtime then uses its existing pagefile-backed section path. This does not alter Windows pagefile configuration.

### Charge all DirectStorage staging buffers

`crates/victory-hle/src/modules/dstorage.rs` previously charged buffered requests mainly for their file source. A worker can also allocate a zlib intermediate before BCPack decoding and a bounce buffer when a page-list destination cannot be written as one contiguous view.

The staging calculation now includes:

1. The file-source buffer when compression/unpacking reads from a file.
2. The zlib intermediate when both zlib and BCPack are enabled.
3. The output bounce buffer for page-list destinations, using the actual source or destination length for the raw or decoded path.

Memory sources are not charged as a copied file-source buffer. Raw reads to ordinary destinations remain uncharged because they write directly to the destination. The scheduler reserves the calculated bytes while a request is in flight and releases them on completion or error.

This work was informed by the staging-accounting issue in [PR #33](https://github.com/crossducking/RAZDA4A-XEN/pull/33); the tests here use the allocation lengths traced in this branch's `into_pages` and decode paths.

## Tests and build

Run from the repository root with the pinned lockfile and offline dependencies:

```powershell
cargo test --offline --locked -p victory-hle --lib
cargo test --offline --locked -p xtask
cargo xtask policy
$env:RUSTFLAGS = "-C target-cpu=x86-64-v3"
cargo build --release --offline --locked -p victory
dotnet publish tools\launcher\Razda4aLauncher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

The new tests cover disk-headroom admission, unknown capacity, DirectStorage source/intermediate/bounce-buffer accounting, and scheduler backpressure when concurrent requests would exceed the staging budget.

### Results for this change

- `cargo test --offline --locked -p victory-hle --lib`: 170 passed, 2 ignored.
- `cargo test --offline --locked -p xtask`: 11 passed.
- `cargo xtask policy`: 320 files passed policy.
- Release runtime build: passed with the repository's x86-64-v3 configuration.
- .NET launcher publish: passed.
- `git diff --check`: passed.

The full workspace test run had 462 passing tests, 36 ignored, and 5 failures in `victory-gpu`. Three failures reproduced when run individually and are outside the files changed here:

- `descriptor::host::tests::views_off_their_elements_get_a_copy_of_their_bytes`
- `host::refresh_tests::only_what_differs_goes_up`
- `residency::tests::dxgi_auto_vram_tier_classification_and_policies`

Two additional watch tests that failed during the parallel workspace run passed when rerun individually. The workspace also reports existing `dead_code` warnings for `HostHeap::kept_in` and `HostList::scratch_held`.

## What has not been verified

- No game session or 10/30/60-minute memory benchmark was run for this change.
- Working-set reduction, hard-fault rate, disk traffic, frame-time P95/P99, and gameplay stability have not been measured A/B with file backing enabled and disabled.
- No custom asynchronous page loader, application LRU eviction, dirty-page journal, or per-page GPU fence ownership was added. Those need a separate design that can prove pointer and GPU lifetime safety.
- Sparse-file behavior depends on the target filesystem and available disk space. If free space cannot be queried or the safe floor would be crossed, the runtime deliberately falls back rather than claiming the NVMe path is active.

## Runtime verification plan

1. Use the same title, scene, resolution, graphics settings, and warm-cache state for both runs.
2. Run once with `VICTORY_FILE_PHYSICAL=0` and once with `VICTORY_FILE_PHYSICAL=1`; keep the directory on a fast local NVMe volume.
3. Capture at least 10, 30, and 60 minutes per condition. Record working set, private bytes/commit, available physical memory, available commit, backing-directory free space, DXGI local and non-local usage, hard faults, DirectStorage staging waits, and frame-time percentiles.
4. Check logs for file-backed allocations, capacity fallback, OOM, device removal, and DirectStorage errors. Verify no backing files remain after the owning process exits.
5. Report measured results and scene-specific limitations. Do not infer lower RAM use from lower commit alone.
