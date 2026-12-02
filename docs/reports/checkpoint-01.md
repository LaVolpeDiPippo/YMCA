# Checkpoint 01 — Stage D Verification + UX + Atomic Wave 12–13 CPU Wins

- **Date:** 2026-11-28
- **Branch:** `integration/upstream-port-2`
- **Bench:** Windows 10, AMD Ryzen 5 5600 (6C/12T), AMD Radeon RX 9060 XT 16 GB (RDNA4), 16 GB RAM, NVMe SSD
- **Baseline:** Own bench Wave 11 (native FPS and FG FPS reported separately; no FG numbers counted as native)

## 1. Stage D Verification (`31a3ea9`, unmodified PR #6 tip)

1. **Shader pre-warm (`warm --used --jobs 6`):**
   - `88838 pipelines known, 2883 made before, 1 bad; 1883 to make, 6 processes`
   - `1883 made in 205 s (0 have no host pipeline, 0 ended their process); median 84.0 ms, p90 1205.1 ms, p99 6692.8 ms, max 8815 ms`
   - Zero RDNA4 driver crashes.
2. **Stage D Balanced (`FG=0`, first world launch after warm):**
   - Still compiled newly discovered static-sampler pipelines (`new_static_samplers=171`, `being_made` peaked at `2692`), causing `3.5 native FPS` median and temporarily missing lighting passes on frame 1 until the pipeline library saved.
   - Confirmed the need for an objective on-screen shader-compilation indicator so users know to wait while `making() > 0`.
3. **Stage D Preset 5 (`wave13_fps`: `VICTORY_HEAP_RECHECK=0`, `VICTORY_PIPELINE_WAIT_MS=16`, `VICTORY_LANE_CORE=1`, `FG=0`):**
   - **Result:** PASS — lighting fully intact, smooth gameplay after initial load.
   - **Native FPS:** median `15.8 native FPS` (`p50 = 58.1 ms` / `17.2 native FPS`, `max 18.1 native FPS`; equivalent to `~31.6–36.2 FG FPS` if Frame Gen is enabled).
   - **VRAM / Memory:** `11.8 GB` median / `12.1 GB` max local, `2.5 GB` shared, zero OOM.
   - **Primary remaining CPU bottlenecks identified in telemetry:**
     - GPU busy only `55–60%` (`24.5–28.6 ms/frame` GPU idle waiting on CPU).
     - `VICTORY_THIN` list translation: `246–361 ms` across 4 worker threads.
     - `preparing`: `28.3–29.8 ms/frame` (`copies = 11.8–12.1 ms / 47–52 MB`).
     - `1.88M` descriptor overwrites (`p99 = 2,756 ms`, `heap_buffers max = 136.8 ms`).

## 2. Atomic Commits Landed Since `31a3ea9`

Each logical change is an isolated commit (1 commit = 1 revertable unit) with **zero shader-lowering edits** so the warmed Stage D pipeline cache stays valid:

| Commit | Scope | Summary | Status |
|---|---|---|---|
| `0751dbe` | `crates/` | Remove third-party fork names from source comments (docs/README untouched) | Verified (`xtask policy` ok) |
| `4107262` | `host.rs`, `panel.rs` | RAZDA4A XEN window title, bottom HUD watermark (`github.com/crossducking/RAZDA4A-XEN`), and dual `NN NATIVE / MM FG` F3 FPS header | Verified (unit tests pass) |
| `b1f01dd` | `panel.rs` | Automatic top-center on-screen shader compilation banner (`COMPILING SHADERS: N LEFT`) shown whenever `pipeline::making() > 0` even with F3 off; auto-hides at `0` | Verified (unit tests pass) |
| `f9d2b8f` + `1f80276` | `run.rs`, `host.rs` | Opt-in `VICTORY_SKIP_INTRO=1` startup Bink fast-forward hook (`BinkWait` / `BinkNextFrame`, auto-disables once 3D world renders `>= 200` draws/frame) | Verified (compiles clean) |
| `0c17867` | `launcher_ui.ps1`, `RAZDA4A XEN.bat`, `GUI-LAUNCHER-SPEC.md` | Add `Skip startup intro videos` checkbox (`XEN_SKIP_INTRO=1` -> `VICTORY_SKIP_INTRO=1`), BOM-free UTF-8 verified | Verified |
| `5e19c4a` | `descriptor.rs` | Complete `canonical_placed` (zeroes unused SRV/UAV alignment padding, union tail words, and LOD hints) to prevent `Views::shapes` overflow | Verified (unit tests pass) |
| `491bbc7` | `descriptor/host.rs`, `draw.rs`, `host.rs` | Zero-alloc `DirectSrvCache`, `SrvReadableCache`, lock-free `is_quick_made`, and `HostList::write_epoch()` to slash `VICTORY_THIN` CPU burn | Verified (unit tests pass) |
| `56c3080` | `shadow.rs`, `host/send.rs` | Fused AVX2 `Shadow::take`, single batched `card_changed_runs`, lower parallel thresholds to cut `copies` latency | Verified |
| `25476f3` | `tiles.rs`, `queue.rs` | Preserve `ResourceMinLODClamp` on moved tiled views and return dynamic table slots on `submit_split` | Verified (unit tests pass) |

## 3. Next Test & Action Plan

1. Playtest **Stage D+1 (`25476f3`)** on the exact same Preset 5 baseline (`FG=0`, `VICTORY_SKIP_INTRO=1`, `VICTORY_WC_KEEP_STORES=1`), plus A/B test `VICTORY_THIN_THREADS=6` vs `4` and a `FG=1` run to verify the dual `native / FG` HUD.
2. Measure native FPS gain vs Stage D Preset 5 (`15.8–17.2 native FPS`) and GPU busy % (`55–60%` -> target `80%+`).
3. Continue Master Plan P1 remaining A/B switches (`VICTORY_PIPELINE_WAIT_MS` tuning, `VICTORY_JOIN_PARTS`, `VICTORY_LEVELS_ON_DEMAND=1`) and then start P3 GUI Launcher v1 (.NET 8 WPF, SDK `8.0.428` ready locally).
