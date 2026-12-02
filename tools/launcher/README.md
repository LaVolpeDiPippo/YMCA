# RAZDA4A XEN Launcher v1 (.NET 8 WPF)

Portable Windows 10/11 GUI launcher implementing `docs/GUI-LAUNCHER-SPEC.md`:

- **Console and output selectors**: choose Xbox Series X or Series S, plus Game default, 720p, 936p, 1080p, 1440p, or 4K output in either the WPF launcher or fallback WinForms dialog. Output selection is saved independently of the console model and performance profile; the build-checked FSR path uses the chosen output size too.
- **First-Run Setup Wizard**: validates the runtime folder (`RAZDA4A_XEN.exe`, `D3D12\D3D12Core.dll`, `fidelityfx`), validates the unpacked console title folder (`MicrosoftGame.config`, refuses selecting the runtime as the title), detects GPU/VRAM/RAM/pagefile/Smart App Control, and writes `config.bat` + `launcher_prefs.bat` in **UTF-8 without BOM**.
- **Home & Wave Badge**: displays the current Wave from `WAVE.json` + SHA-256 verification against `SHA256SUMS.txt`, official profiles (`Balanced`, `Low-Commit NVMe`, `Max FPS CBV`, `Safe Mode`, `Wave 13 FPS`), Frame Generation and host PC FidelityFX toggles, a build-checked Series X 4K preset selector, and opt-in `VICTORY_SKIP_INTRO=1`. Frame Generation requests FSR 4.0.2 where the adapter exposes it and falls back to FSR 3.1 otherwise; it is unavailable when the host PC upscaler is disabled.
- **Settings & Customizer**: exposes only verified runtime switches with a live description panel, JSON preset save/load, `.bat` export, and locked safety invariants (`VICTORY_COMPUTE_WAIT_MS=5000`, `VICTORY_SCALAR_SPLITS=0`, `VICTORY_SKIP_PIPELINES`).
- **Tools**: live `warm --all-known --jobs 6` runner for known/reconstructible pipelines, save backup/restore, confirmed UAC 16 GB pagefile helper, logs folder shortcut, and on-click GitHub Wave check (no auto-download).
- **Offline Sanitized Bug Report**: collects Wave/SHA/hardware/logs, strips personal paths/username/PC name/IP/MAC/emails/tokens, shows a full preview before saving a local `.zip`, with zero background telemetry.

## Build from source

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows and run:

```powershell
dotnet publish tools/launcher/Razda4aLauncher.csproj -c Release -r win-x64 -o dist/launcher
```

This outputs a single portable executable: `dist/launcher/RAZDA4A XEN Launcher.exe`. Place it next to `RAZDA4A_XEN.exe` in your release folder. Existing `.bat` scripts and `RAZDA4A XEN.bat --no-gui` stay fully compatible.
