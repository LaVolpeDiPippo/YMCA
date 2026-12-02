# Graphics, FSR, and Pipeline Warmup Audit

## Scope and evidence

This audit follows the source on `feat/raza-memory` through the Rust runtime, D3D12 host renderer, HLE FidelityFX adapter, WPF launcher, command line, and launcher scripts. It combines static source review, builds, unit tests, and a Series X runtime smoke test. No claim is made that intermittent black frames, missing assets, or low frame rate are fixed without a reproducible capture of the affected scene.

The installed AMD FSR SDK 2.4.0 was inspected locally. Its DX12 loader exports `ffxConfigure`, `ffxCreateContext`, `ffxDestroyContext`, `ffxDispatch`, and `ffxQuery`. Authenticode reports valid AMD signatures for the loader, upscaler, and frame-generation DLLs. The official SDK documents FSR Upscaling 4.1.2, Frame Generation 4.0.2, and the FSR 3.1.6 fallback ([SDK overview](https://gpuopen.com/amd-fsr-sdk/), [API loader guide](https://gpuopen.com/manuals/fsr_sdk/getting-started/ffx-api/)).

## Data path

```text
title API calls
  -> victory-hle (Xbox HLE and FidelityFX ABI adapter)
  -> victory-gpu (D3D12 resources, descriptors, command lists, queues, fences)
  -> host D3D12 device / DXGI presentation
  -> AMD FSR loader -> selected signed effect provider
```

The host renderer already has resource retirement tied to completed submissions, emergency reclamation, texture and descriptor tracking, upload staging, DXGI presentation, D3D12 debug-layer controls, and DRED reporting. These mechanisms are evidence of existing safeguards; their presence alone does not prove that a specific visual defect has been resolved.

## Implemented in this change

- Upscaling and frame generation now load the signed `amd_fidelityfx_loader_dx12.dll` API entry points. The loader resolves the separate effect DLLs from its supported locations. The runtime checks that the selected effect DLL is present before enabling its adapter.
- Both the WPF launcher and fallback WinForms dialog persist a Series X or Series S selection and pass that model to the runtime. The Series X-only 4K profile is unavailable for Series S. It also persists a host PC FidelityFX toggle and the existing build-checked Series X 4K profile selector. The 4K patch still validates the exact executable identity and expected bytes before changing the in-memory image. Turning the host provider off restores the title's original upscaler path; it does **not** mean that the title performs no internal upscaling.
- Frame Generation requests FSR 4.0.2 when the adapter exposes both required ML and swap-chain providers, and otherwise selects the SDK's FSR 3 provider. The launcher disables Frame Generation when the host FidelityFX provider is off or required files are missing. Provider creation errors remain fail-safe: frame generation is disabled and ordinary presentation continues.
- `warm --all-known` explicitly warms all pipelines currently known and reconstructible by `known_pipelines`; `--used` remains available and conflicts with `--all-known`. The GUI uses the all-known mode and reports incremental count and percentage progress.

## Limits and unresolved work

- There is no general shader discovery mechanism capable of inventing pipeline variants never observed by the runtime. “All known” means the runtime's current reconstructible database, not every possible pipeline in the title.
- The existing warm database and pipeline library do not retain a universal executable recipe for arbitrary unseen DXIL. The new command does not pretend otherwise.
- No independent sharpening control was added: this adapter currently forwards the title's FSR dispatch settings. A separate slider would require validating the provider's exact setting semantics and a safe way to override them.
- Frame Generation falls back when 4.x providers are unavailable during adapter enumeration. If a selected provider fails later during proxy/context creation or dispatch, the existing fail-safe disables Frame Generation; it does not retry a second provider mid-session.
- The intermittent black output and incomplete texture/mesh reports need a reproducible run with `VICTORY_D3D12_DEBUG` and DRED enabled, the corresponding runtime log, and a capture of the failing scene. Static code review cannot identify which resource or fence caused an individual occurrence.
- No measured RAM/VRAM, FPS, GPU-core utilization, upload latency, or scene-loading improvement is claimed. Those require matched runtime captures on the target machine.
- No binary SDK files are checked into source. A release bundle must place AMD's signed SDK DLLs under its `fidelityfx` directory; the SDK itself is distributed separately under its own terms.

## Verification to run

Source validation: `cargo fmt --all -- --check`, `cargo test --offline --locked -p victory-gpu --lib -- framegen::`, `cargo test --offline --locked -p victory-hle --lib -- fidelityfx`, `cargo test --offline --locked -p xtask`, and `cargo xtask policy`. Build validation: `cargo build --release --offline --locked -p victory` and `dotnet publish tools\launcher\Razda4aLauncher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true`.

Runtime validation remains separate: confirm the actual provider in logs, native FPS separately from displayed FPS, successful asset uploads, no D3D12 validation errors, and no device-removal event during the same scene and settings before/after. Do not call a warmup complete for unseen pipelines or call graphics defects fixed until that runtime check passes.

## Runtime smoke test

The packaged Series X run selected the AMD Radeon RX 9060 XT D3D12 adapter and remained alive during observation. Its log reported 819 texture uploads (199 MB) and 16 draws per frame in the observed interval. It also reported repeated unimplemented device methods at slots `0x218` and `0x1c8`, plus a dispatch dropped because no host pipeline existed. These renderer issues remain unresolved. The run did not enable D3D12 debug validation or verify a playable scene. The full log remains in the local runtime bundle's `logs` directory and is intentionally excluded from Git because it derives from the local title payload.
## Verification results

- Release build (`cargo build --release --offline --locked -p victory`): passed.
- Diagnostics build (`cargo build --profile diag --offline --locked -p victory --features diagnostics`): passed.
- Launcher publish (`dotnet publish tools\launcher\Razda4aLauncher.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist`): passed, including the Series X/S selector.
- Focused tests: `victory-gpu` framegen 6 passed; `victory-hle` FidelityFX 5 passed; `xtask` 11 passed. `cargo xtask policy` passed (324 files).
- The earlier full workspace run had 465 passed, 36 ignored, and 3 failures in unchanged tests: `descriptor::host::tests::views_off_their_elements_get_a_copy_of_their_bytes`, `host::refresh_tests::only_what_differs_goes_up`, and `residency::tests::dxgi_auto_vram_tier_classification_and_policies`. These failures are not covered up by the focused passes.
- `cargo fmt --all -- --check` still reports pre-existing formatting differences across untouched files; no repository-wide reformat was applied.
