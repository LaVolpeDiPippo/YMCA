# Checkpoint 02 — Stage D+1 / D+2 Benchmarks, A/B Verdicts & Wave 13 Release

- **Date:** 2026-11-28
- **Branch:** `integration/upstream-port-2` -> `dev` -> `main` (Wave 13 release)
- **Bench:** Windows 10, AMD Ryzen 5 5600 (6C/12T), AMD Radeon RX 9060 XT 16 GB (RDNA4), 16 GB RAM, NVMe SSD
- **Testing mode:** Pure native (`VICTORY_FIDELITYFX_FRAMEGEN=0`) for all A/B runs; FG numbers reported separately.

## 1. Stage D+1 & D+2 Results and A/B Verdicts

| Run | Native FPS (med / max) | Draws/f (med / max) | GPU Busy / Idle | `heap_buffers` max | `guard_wait` med | Verdict |
|---|---:|---:|---:|---:|---:|---|
| Stage D Preset 5 (`31a3ea9`) | `15.8 / 18.1` | `4,149 / 11,307` | `60% / 24.5 ms` | `136.8 ms` | `6.4 ms` | Baseline PASS |
| Stage D+1 `THIN4` (`4929087`) | `14.8 / 17.6` (`min 7.5`) | `4,139 / 11,576` | `58% / 27.4 ms` | `30.4 ms` | `7.3 ms` | **KEEP** (`4.5x` lower heap spike, `being_made=0`, skip-intro 450 frames ok) |
| Stage D+1 `THIN6` (`4929087`) | `14.7 / 15.5` (`min 6.6`) | `8,437 / 14,109` | **`75% / 16.9 ms`** | `31.3 ms` | `14.9 ms` | **KEEP** (2x draws held at 15 FPS, GPU +15% busy) |
| **Stage D+2 Launcher (`8c6ac07`)** | **`12.9 / 15.9`** (10k-draw city) | **`10,070 / 12,701`** | `67% / 22.9 ms` | `48.0 ms` | `21.6 ms` | **RELEASED TO `main` (Wave 13)** — open-world playable, instant launch, fixed dark WPF GUI |
| A/B #1: `VICTORY_THIN=0` | `8.8 / 14.3` | `8,124 / 12,639` | `42% / 50.2 ms` | `203.5 ms` | `3.0 ms` | **REJECT** (severe stutters, -40% FPS, `prep=75.2 ms`) |
| A/B #2: `VICTORY_PORT_CONSTANTS=1` | `12.8 / 14.5` | `9,850 / 11,758` | `55% / 26.6 ms` | `28.6 ms` | `2.8 ms` | **REJECT** (same FPS but worse stutters: `p99=177.9 ms` vs `119.3 ms`) |
| A/B #3: All-Ports (`PORT_CONSTANTS` + `PORT_CBV` + `JOIN_PARTS=8` + `LEVELS_ON_DEMAND=1`) | `0.2` | `1,492` | `2%` | `713.6 ms` | `0.0 ms` | **REJECT** (2,129 pipelines stalled + process suspended/exited at character select) |

## 2. Commits Included in Wave 13 Release (`8c6ac07`)

- `e2f44ee` + `7a0aff8` + `e0e0d4c` + `34f8c38`: `.NET 8 WPF` **`RAZDA4A XEN Launcher.exe`** (unslop dark graphite UI, custom dark ComboBox template, First-Run Wizard, hardware & Smart App Control detection, Wave badge + SHA-256 check, Customizer with live descriptions, Warm Shaders runner, Save Backup/Restore, UAC Pagefile helper, offline sanitized bug-report zip with preview).
- `77d7fd4`: `watch.rs` lock-free `PROTECTED.any` fast-path in `title_memory_written` and shared fast-path in `title_memory_allocated`.
- `bbfd793`: Promote `VICTORY_THIN_THREADS=6` and `VICTORY_WC_KEEP_STORES=1` into `wave13_fps`.
- `b622a74`: Map console texture formats `189`, `190`, `191`.
- `5e19c4a`, `491bbc7`, `56c3080`, `25476f3`: `canonical_placed`, `DirectSrvCache` + `SrvReadableCache` + `HostList::write_epoch`, AVX2 `Shadow::take`, `tiles`/`queue` fixes.
- `f9d2b8f`, `1f80276`, `ed459ae`, `0c17867`: Opt-in `VICTORY_SKIP_INTRO=1` startup Bink fast-forward + GUI checkbox.
- `b1f01dd`, `4107262`, `0751dbe`: Automatic live shader-compilation banner, RAZDA4A XEN branding + watermark + dual `NN NATIVE / MM FG` HUD, fork-name comment cleanup.

## 3. Release Binaries (`main`)

- `RAZDA4A_XEN.exe` (`-C target-cpu=x86-64-v3`, `12,842,496` bytes): `58f41b77b07edef429894b7c9afece069c269435681582b139a2e66b38ccdd21`
- `RAZDA4A XEN Launcher.exe` (`.NET 8 WPF` single-file, `319,138` bytes): `dee54cc1b8b7b132e4e97dc2580559535ceb09544075fca5d048968bedd993c8`
- All `.bat` scripts on `main` verified UTF-8 without BOM (fixes B01).
