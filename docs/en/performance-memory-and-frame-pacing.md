# Performance and memory safeguards

## Scope and branch decision

The repository has four branches in this comparison: `main`, `main2`, `main3`, and `whip`.

| Branch | Useful changes relative to `main` | Decision |
|---|---|---|
| `main` | Stable baseline, existing XMem and DirectStorage safety accounting | Preserved as the base |
| `main2` | Adaptive texture-read scratch, bounded 2Q recycling for shader-fault pages, NVMe-aware XMem backing selection, consistent 2 s staging idle setting | Integrated |
| `main3` | Contains `main2` changes and adds a time-bounded, resumable idle-texture reclaim pass | Integrated; strongest base for rendering performance |
| `whip` | Repeats memory changes and adds an optional conservative `host16` launch profile/preset; also adds shader prewarm script | Integrated only the optional `host16` profile/preset; prewarm is not a launch prerequisite |

The branches were compared by Git history and changed-file lists. `main3` is the strongest base because it contains the memory safeguards from `main2` plus the CPU-side texture-reclaim fix. The `host16` preset from `whip` remains optional: it deliberately forces the 12 GB VRAM policy even on a 16 GB adapter, trading some texture residency for additional headroom.

## Runtime changes

### Bounded fault-page recycling (2Q)

`crates/victory-gpu/src/memory.rs` adds probation and protected queues for pages admitted after shader faults. The active fault-page budget is configurable through `VICTORY_FAULT_BUDGET`; the launcher uses `2048` pages, or 128 MiB of logical 64 KiB pages. A page that faults again after eviction is promoted to the protected queue. Pages still owned by packed structures are not eligible for eviction. Recycled arena slots cool down for six frames before reuse.

The budget limits pages tracked in the active 2Q queues. It does **not** cap the process working set, all arena allocations, total private bytes, or GPU memory. Arenas are allocated in 64 MiB units, and free/cooling slots remain part of the allocation.

### Adaptive per-thread texture-read scratch

`crates/victory-gpu/src/texture.rs` defaults each thread's retained read scratch to 16 MiB on hosts classified as limited-RAM and 32 MiB otherwise. `VICTORY_READ_KEEP_MB` remains an explicit override. A one-off read may still grow to the required size, but an oversized buffer is released after the read instead of remaining reserved for the rest of the session.

### Time-bounded idle-texture reclaim

`crates/victory-gpu/src/resource.rs` bounds synchronous pressure reclaim performed before submission:

- At most 2,048 texture entries are inspected in the rolling pressure window per call.
- Candidate collection consumes at most half of the pass budget.
- The total default budget is 4,000 microseconds and is configurable through `VICTORY_TEXTURE_SWEEP_BUDGET_US` (clamped to 1,000–10,000 microseconds).
- At most 256 texture locks are attempted per call.
- Reclaim uses `try_lock`; a texture being created or updated is skipped rather than blocking the submission thread.
- The scan cursor resumes after the last inspected entry, including when a time slice ends early.

This bounds CPU-side reclamation work; it does not increase or reduce the GPU memory budget. Under severe shared-memory pressure, reclamation may proceed more slowly. Queue growth, missing textures, and stutter still need to be checked.

## Launch profiles

The standard launcher configuration uses `VICTORY_FILE_PHYSICAL=auto`, so file-backed XMem is selected only when the runtime's hardware/storage checks allow it; otherwise it falls back to the existing Windows pagefile-backed path. The default profile also sets `VICTORY_FAULT_BUDGET=2048`, `VICTORY_STAGING_IDLE_MS=2000`, and `VICTORY_TEXTURE_SWEEP_BUDGET_US=4000`.

The optional `--host16` argument and `presets/5_Host16GB_RAM16GB.bat` select a conservative profile with `VICTORY_VRAM_MODE=12`, lower texture-residency watermarks, bounded staging/window/scratch pools, and smaller snapshot/list pools. It is intended as a diagnostic fallback for a 16 GB RAM / 16 GB VRAM host that is running out of shared or local memory. It is not the default and may increase texture reloads or pop-in.

## Changes deliberately not imported

The `prepare-and-play.ps1` script from `whip` makes shader translation and `warm --all-known` hard prerequisites and stops if any shader fails translation. That can prevent the runtime from starting even when the untranslatable shader is not needed for the current scene. It was therefore not made part of the normal launch path. Known-pipeline warmup remains an explicit operation.

Experimental BVH/DXR, persistent fault-page, late-copy, and geometry switches from other snapshots were not enabled as part of this merge. They change GPU workload, resource residency, or copy timing and need separate correctness and memory tests.

## Verification status and A/B plan

These changes are source-level only. No Windows/MSVC build, D3D12 runtime test, or gameplay benchmark was run as part of this merge. In particular, the six-frame recycle delay must be validated against real submission/fence behavior on the target machine.

For a useful A/B comparison:

1. Build the same source revision with the pinned MSVC Rust toolchain.
2. Run the same scene, resolution, driver, and warm-cache state with Frame Generation disabled first. Compare native FPS separately from generated/displayed FPS.
3. Test both the standard profile and `--host16` for at least 10 minutes, then repeat for longer 30/60-minute sessions.
4. Record frame-time p50/p95/p99, native FPS, `SWEPT_US`, local/shared DXGI memory usage, available physical RAM/commit, texture-queue backlog, and `TEX_HEALTH` refusal counts.
5. Reject the profile if missing assets, black/flickering textures, repeated faults, OOM, device removal, or materially worse frame-time tails appear.

Do not interpret the 4 ms reclaim budget or the 2Q page cap as measured FPS or RAM improvements. They are bounded policies intended to prevent unbounded synchronous work and lifetime growth; their actual benefit must be measured on the game workload.
