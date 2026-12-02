# YMCA

**An experimental, title-targeted Xbox-to-PC compatibility layer using Direct3D 12.**

YMCA provides host-side implementations for selected console operating-system and graphics interfaces so supported x86-64 title executables can run on a Windows PC. Its graphics backend maps the title's D3D12-based Xbox interfaces and GPU work onto the PC's native Direct3D 12 device. Console shader programs are translated to host-compatible shaders when pipelines are created, and console texture/data layouts are handled by the runtime. Some hooks are tied to specific title builds, so compatibility is limited to the builds this source knows how to handle.

This is a research project, not a complete Xbox emulator or a universal compatibility guarantee. API coverage and rendering correctness vary by title, build, Windows version, and GPU driver. It does not contain a game executable, game assets, shader dumps, or other title-specific payloads; users must provide their own lawful files. The source does include a small BCPack format constant table required by its decoder; see [`docs/asset-policy.md`](docs/asset-policy.md) for the repository's stated exception and licensing note.

## What is in this repository

- `apps/victory/` — command-line runtime and title launcher.
- `crates/victory-hle/` — host implementations for selected console APIs.
- `crates/victory-gpu/` — Xbox D3D12-facing objects and command handling backed by host D3D12.
- `crates/victory-shader/` — console shader analysis and translation.
- `crates/victory-formats/` and `crates/victory-game/` — console data formats and title-specific support.
- `crates/victory-loader/` — PE image loading and import resolution.
- `xtask/` — repository policy checks and build helpers.
- `tools/launcher/` — optional .NET desktop launcher source.

## Build the runtime on Windows

### Requirements

- Windows 10 or 11, 64-bit x86-64.
- Git.
- Rust 1.98.1 using the **MSVC** target. The repository pins this toolchain in `rust-toolchain.toml`; Rustup can install it automatically when Cargo is run.
- Visual Studio Build Tools with the MSVC C++ x64 toolchain and a Windows SDK.
- An internet connection for the first Agility SDK setup and dependency download.

Open a Developer PowerShell or a terminal where the MSVC x64 build tools are available, then run:

```powershell
cd path\to\YMCA
cargo xtask agility
cargo build --release --locked --bin victory
```

The runtime executable is created at `target\release\victory.exe`. `cargo xtask agility` fetches and stages the Direct3D 12 Agility SDK files needed by the build. Build outputs are intentionally ignored by Git and are not included in this repository.

For a complete local runtime bundle, including the optional GUI launcher and its supported vendor dependencies, run:

```powershell
.\build-and-setup.bat
```

This builds the program on your machine and writes the generated package to `dist\`. The setup can download the official AMD FidelityFX runtime files used by optional upscaling/frame-generation paths; those binaries are not committed here. Building the Rust runtime alone does not require the GUI launcher.

### Optional GUI launcher

The WPF launcher targets .NET 8 and requires the .NET 8 SDK. To publish it separately:

```powershell
dotnet publish tools\launcher\Razda4aLauncher.csproj `
  -c Release -r win-x64 --self-contained false `
  -p:PublishSingleFile=true
```

## Configure a title

To configure the command-line batch launcher, copy `config.example.bat` to `config.bat` beside the generated runtime bundle (for the default build, `dist\config.bat`), then set `GAME_DIR` to the folder containing your own unpacked title files and `GAME_EXE` to its executable. Alternatively, open the GUI launcher and use its setup wizard to select the title executable. Keep title files and generated shader/cache data outside the source repository. Launch through the compatibility-layer runtime; launching the title executable directly bypasses the layer.

The runtime translates shaders it encounters as the title creates graphics pipelines. The shader command and pipeline warm-up can prepare recognized or already-observed work, but cannot generate shader variants the runtime has never encountered. Arbitrary models, textures, audio, and other asset formats are not all converted into one universal PC format ahead of launch.

## Checks

```powershell
cargo test --offline --locked -p xtask
cargo xtask policy
cargo test --offline --locked --workspace
```

The workspace includes Windows-specific code and requires the MSVC toolchain. A successful build or unit-test run does not prove that a particular title is fully compatible; runtime testing with user-provided files is still required.

## License and project scope

The source is licensed under **GPL-3.0-or-later**; see [`LICENSE`](LICENSE) and preserve applicable upstream notices. Third-party components retain their own licenses. This repository is intended for compatibility research and does not grant rights to any game, firmware, SDK, or other proprietary content.
