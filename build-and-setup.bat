@echo off
setlocal EnableExtensions
chcp 65001 >nul
title RAZDA4A XEN - Build and Setup

REM Build the Rust D3D12 runtime and .NET 8 WPF launcher, then assemble
REM a portable bundle in dist\ (or in the output path passed as argument 1).
REM Run this script from any working directory; all paths are resolved from here.

set "ROOT=%~dp0"
for %%I in ("%ROOT%.") do set "ROOT=%%~fI\"
pushd "%ROOT%"
if errorlevel 1 (
  echo [ERROR] Could not enter repository directory: "%ROOT%"
  pause
  exit /b 1
)

if /I not "%OS%"=="Windows_NT" (
  set "FAIL_REASON=This build script requires Windows 10/11 x64."
  goto :fail
)
if /I not "%PROCESSOR_ARCHITECTURE%"=="AMD64" (
  set "FAIL_REASON=Build on a 64-bit AMD64 Windows installation. ARM64 and 32-bit hosts are not supported by this x86-64-v3 build."
  goto :fail
)
if not exist "%ROOT%Cargo.toml" (
  set "FAIL_REASON=The script must be stored in the repository root next to Cargo.toml."
  goto :fail
)
if not exist "%ROOT%Cargo.lock" (
  set "FAIL_REASON=Cargo.lock is missing; a reproducible --locked build is not possible."
  goto :fail
)
if not exist "%ROOT%rust-toolchain.toml" (
  set "FAIL_REASON=rust-toolchain.toml is missing."
  goto :fail
)
if not exist "%ROOT%tools\setup-build-prerequisites.ps1" (
  set "FAIL_REASON=tools\setup-build-prerequisites.ps1 is missing. Extract the complete repository and keep the tools folder beside Cargo.toml."
  goto :fail
)
if not exist "%ROOT%tools\install-amd-fidelityfx.ps1" (
  set "FAIL_REASON=tools\install-amd-fidelityfx.ps1 is missing. Extract the complete repository, including the tools folder."
  goto :fail
)

where powershell.exe >nul 2>nul
if errorlevel 1 (
  set "FAIL_REASON=Windows PowerShell 5.1 is required to download and install missing build prerequisites."
  goto :fail
)

echo [SETUP] Checking and installing missing prerequisites (only required components)...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ROOT%tools\setup-build-prerequisites.ps1"
if errorlevel 1 (
  set "FAIL_REASON=Automatic prerequisite setup failed. Read the SETUP ERROR above and resolve it before building."
  goto :fail
)

REM Make newly installed per-user/system tools available to this CMD session.
if defined CARGO_HOME (
  set "CARGO_BIN=%CARGO_HOME%\bin"
) else (
  set "CARGO_BIN=%USERPROFILE%\.cargo\bin"
)
if exist "%CARGO_BIN%" set "PATH=%CARGO_BIN%;%PATH%"
if exist "%ProgramFiles%\dotnet\dotnet.exe" set "PATH=%ProgramFiles%\dotnet;%PATH%"
if exist "%LOCALAPPDATA%\Microsoft\WinGet\Links\." set "PATH=%LOCALAPPDATA%\Microsoft\WinGet\Links;%PATH%"

REM Keep the repository-pinned Rust version, but skip optional rustfmt/clippy
REM components during this build-only run.
for /f "tokens=3" %%T in ('findstr /R /C:"^[ ]*channel[ ]*=" "%ROOT%rust-toolchain.toml"') do set "RUST_TOOLCHAIN=%%~T"
if not defined RUST_TOOLCHAIN (
  set "FAIL_REASON=Could not read the pinned Rust channel from rust-toolchain.toml."
  goto :fail
)
set "RUSTUP_TOOLCHAIN=%RUST_TOOLCHAIN%"

where cargo >nul 2>nul
if errorlevel 1 (
  set "FAIL_REASON=Automatic setup returned, but cargo.exe is still unavailable in PATH."
  goto :fail
)
where rustup >nul 2>nul
if errorlevel 1 (
  set "FAIL_REASON=Automatic setup returned, but rustup.exe is still unavailable in PATH."
  goto :fail
)
where dotnet >nul 2>nul
if errorlevel 1 (
  set "FAIL_REASON=Automatic setup returned, but dotnet.exe is still unavailable in PATH."
  goto :fail
)
where curl >nul 2>nul
if errorlevel 1 (
  set "FAIL_REASON=Automatic setup returned, but curl.exe is still unavailable in PATH."
  goto :fail
)

REM Resolve Visual Studio first, then load vcvars in a separate block. This avoids
REM CMD expanding VSINSTALL before the FOR loop has assigned it.
if not exist "%VCToolsInstallDir%\bin\Hostx64\x64\cl.exe" (
  if exist "%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" (
    for /f "usebackq tokens=*" %%V in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSINSTALL=%%V"
  )
)
if not exist "%VCToolsInstallDir%\bin\Hostx64\x64\cl.exe" if defined VSINSTALL (
  if exist "%VSINSTALL%\VC\Auxiliary\Build\vcvars64.bat" (
    echo [SETUP] Loading Visual Studio x64 MSVC environment...
    call "%VSINSTALL%\VC\Auxiliary\Build\vcvars64.bat" >nul
    if errorlevel 1 (
      set "FAIL_REASON=Visual Studio vcvars64.bat failed after automatic prerequisite setup."
      goto :fail
    )
  )
)
if not defined VCToolsInstallDir (
  set "FAIL_REASON=The MSVC x64 build environment could not be activated."
  goto :fail
)
set "PATH=%VCToolsInstallDir%\bin\Hostx64\x64;%PATH%"
for %%F in (cl.exe link.exe lib.exe) do (
  if not exist "%VCToolsInstallDir%\bin\Hostx64\x64\%%F" (
    set "FAIL_REASON=Required MSVC tool %%F is missing from VCToolsInstallDir."
    goto :fail
  )
  where %%F >nul 2>nul
  if errorlevel 1 (
    set "FAIL_REASON=Required MSVC tool %%F is not available on PATH."
    goto :fail
  )
)

dotnet --list-sdks | findstr /R /C:"^8\." >nul
if errorlevel 1 (
  set "FAIL_REASON=.NET 8 SDK was not found. Install the .NET 8 SDK (not only the runtime) and rerun this script."
  goto :fail
)

REM Honor a custom Cargo target directory, but make it absolute so xtask and
REM the copy steps use the exact same location.
if defined CARGO_TARGET_DIR (
  for %%I in ("%CARGO_TARGET_DIR%") do set "TARGET_DIR=%%~fI"
) else (
  set "TARGET_DIR=%ROOT%target"
)
set "CARGO_TARGET_DIR=%TARGET_DIR%"
set "TARGET_RELEASE=%TARGET_DIR%\release"
set "LAUNCHER_STAGE=%TARGET_DIR%\launcher-publish"

REM Default output is the ignored dist folder. An optional path can be passed:
REM build-and-setup.bat "D:\Games\RAZDA4A-XEN"
if "%~1"=="" (
  set "OUT_DIR=%ROOT%dist"
) else (
  for %%I in ("%~1") do set "OUT_DIR=%%~fI"
)

echo.
echo ================================================================
echo  RAZDA4A XEN - FULL BUILD AND PORTABLE BUNDLE SETUP
echo ================================================================
echo Repository : %ROOT%
echo Cargo target: %TARGET_DIR%
echo Bundle      : %OUT_DIR%
echo.

REM Install the MSVC target for the toolchain pinned in rust-toolchain.toml.
echo [1/5] Preparing the pinned Rust MSVC toolchain...
rustup target add x86_64-pc-windows-msvc --toolchain "%RUST_TOOLCHAIN%"
if errorlevel 1 (
  set "FAIL_REASON=Could not install x86_64-pc-windows-msvc for the pinned Rust toolchain."
  goto :fail
)
rustc -vV | findstr /I /C:"host: x86_64-pc-windows-msvc" >nul
if errorlevel 1 (
  set "FAIL_REASON=The active Rust host is not x86_64-pc-windows-msvc. This project must be built with the MSVC toolchain, not GNU."
  goto :fail
)

REM Fetch/extract the pinned Microsoft D3D12 Agility SDK into target\release\D3D12.
REM xtask verifies the package SHA-512 and reuses its local cached download.
echo.
echo [2/5] Setting up the D3D12 Agility SDK...
cargo run --quiet --locked --package xtask -- agility
if errorlevel 1 (
  set "FAIL_REASON=cargo xtask agility failed. Check the NuGet/curl connection and the xtask error above."
  goto :fail
)

REM The requested portable CPU baseline. setlocal restores the user's value on exit.
set "RUSTFLAGS=-C target-cpu=x86-64-v3"
echo.
echo [3/5] Building victory.exe in Release mode (x86-64-v3)...
cargo build --release --locked --bin victory
if errorlevel 1 (
  set "FAIL_REASON=Rust release build failed. Review the Cargo diagnostics above."
  goto :fail
)
if not exist "%TARGET_RELEASE%\victory.exe" (
  set "FAIL_REASON=The Rust build reported success but target\release\victory.exe was not found."
  goto :fail
)

if not exist "%TARGET_RELEASE%\D3D12\D3D12Core.dll" (
  set "FAIL_REASON=D3D12Core.dll is missing from target\release\D3D12 after the Agility SDK setup."
  goto :fail
)

if not exist "%OUT_DIR%" mkdir "%OUT_DIR%"
if errorlevel 1 (
  set "FAIL_REASON=Could not create the bundle output directory."
  goto :fail
)

echo.
echo [4/5] Compiling the WPF graphical launcher...
REM Publish to an isolated staging folder first. The final bundle is populated
REM only after the GUI build has succeeded and its expected EXE is present.
if exist "%LAUNCHER_STAGE%" rmdir /S /Q "%LAUNCHER_STAGE%"
mkdir "%LAUNCHER_STAGE%"
if errorlevel 1 (
  set "FAIL_REASON=Could not create the temporary WPF launcher staging directory."
  goto :fail
)
REM The project AssemblyName produces exactly: RAZDA4A XEN Launcher.exe.
dotnet publish "tools\launcher\Razda4aLauncher.csproj" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o "%LAUNCHER_STAGE%"
if errorlevel 1 (
  set "FAIL_REASON=The .NET WPF launcher build failed. Review the dotnet diagnostics above."
  goto :fail
)
if not exist "%LAUNCHER_STAGE%\RAZDA4A XEN Launcher.exe" (
  set "FAIL_REASON=The WPF build completed without producing RAZDA4A XEN Launcher.exe."
  goto :fail
)

echo.
echo [5/5] Moving the GUI launcher and assembling the portable release folder...
REM Copy all published launcher support files, then MOVE/rename the GUI EXE
REM from staging into the final portable folder under its user-facing name.
robocopy "%LAUNCHER_STAGE%" "%OUT_DIR%" /E /COPY:DAT /DCOPY:DAT /R:2 /W:1 /NFL /NDL /NJH /NJS /NP /XF "RAZDA4A XEN Launcher.exe" >nul
if errorlevel 8 (
  set "FAIL_REASON=Could not copy the WPF launcher support files into the bundle."
  goto :fail
)
move /Y "%LAUNCHER_STAGE%\RAZDA4A XEN Launcher.exe" "%OUT_DIR%\RAZDA4A XEN Launcher.exe" >nul
if errorlevel 1 (
  set "FAIL_REASON=Could not move the compiled GUI launcher into the final bundle."
  goto :fail
)

copy /Y "%TARGET_RELEASE%\victory.exe" "%OUT_DIR%\RAZDA4A_XEN.exe" >nul
if errorlevel 1 (
  set "FAIL_REASON=Could not copy victory.exe to RAZDA4A_XEN.exe."
  goto :fail
)

robocopy "%TARGET_RELEASE%\D3D12" "%OUT_DIR%\D3D12" /E /COPY:DAT /DCOPY:DAT /R:2 /W:1 /NFL /NDL /NJH /NJS /NP >nul
if errorlevel 8 (
  set "FAIL_REASON=Could not copy the D3D12 Agility SDK files into the bundle."
  goto :fail
)

if exist "%ROOT%presets\." (
  robocopy "%ROOT%presets" "%OUT_DIR%\presets" /E /COPY:DAT /DCOPY:DAT /R:2 /W:1 /NFL /NDL /NJH /NJS /NP >nul
  if errorlevel 8 (
    set "FAIL_REASON=Could not copy the repository presets into the bundle."
    goto :fail
  )
) else (
  if not exist "%OUT_DIR%\presets" mkdir "%OUT_DIR%\presets"
  echo [WARN] Repository presets folder was not found; an empty presets folder was created.
)

REM Preserve local FidelityFX extras; the required official DX12 binaries are
REM installed into the final bundle by tools\install-amd-fidelityfx.ps1 below.
if exist "%ROOT%fidelityfx\." (
  robocopy "%ROOT%fidelityfx" "%OUT_DIR%\fidelityfx" /E /COPY:DAT /DCOPY:DAT /R:2 /W:1 /NFL /NDL /NJH /NJS /NP >nul
  if errorlevel 8 (
    set "FAIL_REASON=Could not copy the FidelityFX folder."
    goto :fail
  )
) else (
  if not exist "%OUT_DIR%\fidelityfx" mkdir "%OUT_DIR%\fidelityfx"
)

REM Install the official AMD SDK binaries required by the launcher's FSR and
REM frame-generation paths. Only the three signed DirectX 12 DLLs are downloaded.
echo.
echo [FSR] Installing/verifying official AMD FidelityFX SDK 2.4.0 files...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%ROOT%tools\install-amd-fidelityfx.ps1" -Destination "%OUT_DIR%\fidelityfx"
if errorlevel 1 (
  set "FAIL_REASON=AMD FidelityFX SDK download/signature verification failed. See the [FSR] error above; the bundle is incomplete."
  goto :fail
)

REM Copy launch helpers and release metadata when present.
if exist "%ROOT%RAZDA4A XEN.bat" (
  copy /Y "%ROOT%RAZDA4A XEN.bat" "%OUT_DIR%\RAZDA4A XEN.bat" >nul
  if errorlevel 1 (set "FAIL_REASON=Could not copy RAZDA4A XEN.bat." & goto :fail)
)
if exist "%ROOT%launcher_ui.ps1" (
  copy /Y "%ROOT%launcher_ui.ps1" "%OUT_DIR%\launcher_ui.ps1" >nul
  if errorlevel 1 (set "FAIL_REASON=Could not copy launcher_ui.ps1." & goto :fail)
)
if exist "%ROOT%WAVE.json" (
  copy /Y "%ROOT%WAVE.json" "%OUT_DIR%\WAVE.json" >nul
  if errorlevel 1 (set "FAIL_REASON=Could not copy WAVE.json." & goto :fail)
)
if exist "%ROOT%warm_shaders.bat" (
  copy /Y "%ROOT%warm_shaders.bat" "%OUT_DIR%\warm_shaders.bat" >nul
  if errorlevel 1 (set "FAIL_REASON=Could not copy warm_shaders.bat." & goto :fail)
)

REM Writable per-install directories. Existing config.bat and launcher_prefs.bat
REM are deliberately left untouched so a repeat build preserves local settings.
for %%D in (cache data logs) do if not exist "%OUT_DIR%\%%D" mkdir "%OUT_DIR%\%%D"

if not exist "%OUT_DIR%\RAZDA4A_XEN.exe" (
  set "FAIL_REASON=Final bundle check failed: RAZDA4A_XEN.exe is missing."
  goto :fail
)
if not exist "%OUT_DIR%\RAZDA4A XEN Launcher.exe" (
  set "FAIL_REASON=Final bundle check failed: RAZDA4A XEN Launcher.exe is missing."
  goto :fail
)
if not exist "%OUT_DIR%\D3D12\D3D12Core.dll" (
  set "FAIL_REASON=Final bundle check failed: D3D12\D3D12Core.dll is missing."
  goto :fail
)
for %%F in (amd_fidelityfx_loader_dx12.dll amd_fidelityfx_upscaler_dx12.dll amd_fidelityfx_framegeneration_dx12.dll) do (
  if not exist "%OUT_DIR%\fidelityfx\%%F" (
    set "FAIL_REASON=Final bundle check failed: fidelityfx\%%F is missing."
    goto :fail
  )
)
for %%F in (AMD-FidelityFX-SDK-LICENSE.md AMD-FidelityFX-3RDPARTY-NOTICE.md AMD-FidelityFX-SDK-VERSION.txt) do (
  if not exist "%OUT_DIR%\fidelityfx\%%F" (
    set "FAIL_REASON=Final bundle check failed: fidelityfx\%%F is missing."
    goto :fail
  )
)

REM Remove only the temporary launcher publish directory after all files have
REM been copied/moved and the final bundle has passed its required checks.
if exist "%LAUNCHER_STAGE%" rmdir /S /Q "%LAUNCHER_STAGE%"

echo.
echo [SUCCESS] Both runtime and WPF GUI builds were assembled successfully.
echo.
echo Output folder:
echo   %OUT_DIR%
echo.
echo Start the application with:
echo   "%OUT_DIR%\RAZDA4A XEN Launcher.exe"
echo.
echo On the first run, use the launcher's setup wizard to select your unpacked game EXE.
echo The framework-dependent WPF launcher requires the .NET 8 Desktop Runtime x64 on the PC where it runs.
echo AMD FidelityFX SDK 2.4.0 loader, FSR upscaler and Frame Generation DLLs are installed and signature-checked.
echo.
echo Existing user config, preferences and extra FidelityFX files were not deleted.
popd
pause
exit /b 0

:fail
echo.
echo [BUILD FAILED] %FAIL_REASON%
echo Fix the prerequisite/error above, then run this script again.
popd
pause
exit /b 1