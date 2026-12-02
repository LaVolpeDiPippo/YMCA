@echo off
chcp 65001 >nul
setlocal

REM ============================================================================
REM  RAZDA4A XEN — Main Edition (Stage 3.8 Native & Smooth FG)
REM  Portable x86-64-v3 release build | Win10 Agility SDK 1.620 | 16 GB SAM/RAM
REM  Flags: --no-gui | --fg | --nofg | --host16 (conservative memory profile)
REM ============================================================================

set "ROOT=%~dp0"
if "%ROOT:~-1%"=="\" set "ROOT=%ROOT:~0,-1%"

set "XEN_FRAMEGEN=0"
set "XEN_CONSOLE=series-x"
set "XEN_SKIP_INTRO=0"
set "XEN_PROFILE=balanced"
set "XEN_FSR_PC=1"
set "XEN_FSR_4K=off"
set "XEN_OUTPUT_RESOLUTION=auto"
if exist "%ROOT%\launcher_prefs.bat" call "%ROOT%\launcher_prefs.bat"

set "SKIP_GUI=0"
:parse_cli
if "%~1"=="" goto cli_done
if /I "%~1"=="--no-gui" set "SKIP_GUI=1"
if /I "%~1"=="--fg" set "XEN_FRAMEGEN=4"
if /I "%~1"=="--nofg" set "XEN_FRAMEGEN=0"
if /I "%~1"=="--main" set "XEN_PROFILE=balanced"
if /I "%~1"=="--safe" set "XEN_PROFILE=safe"
if /I "%~1"=="--host16" set "XEN_PROFILE=host16"
shift
goto parse_cli
:cli_done

if /I not "%XEN_CONSOLE%"=="series-s" set "XEN_CONSOLE=series-x"
if "%XEN_FSR_PC%"=="0" set "XEN_FRAMEGEN=0"
if /I "%XEN_CONSOLE%"=="series-s" set "XEN_FSR_4K=off"
if /I not "%XEN_OUTPUT_RESOLUTION%"=="1280x720" if /I not "%XEN_OUTPUT_RESOLUTION%"=="1664x936" if /I not "%XEN_OUTPUT_RESOLUTION%"=="1920x1080" if /I not "%XEN_OUTPUT_RESOLUTION%"=="2560x1440" if /I not "%XEN_OUTPUT_RESOLUTION%"=="3840x2160" set "XEN_OUTPUT_RESOLUTION=auto"

if "%SKIP_GUI%"=="0" (
    if exist "%ROOT%\launcher_ui.ps1" (
        powershell -NoProfile -ExecutionPolicy Bypass -STA -File "%ROOT%\launcher_ui.ps1" -PrefsFile "%ROOT%\launcher_prefs.bat" -ConfigFile "%ROOT%\config.bat" -RootDir "%ROOT%"
        if errorlevel 2 exit /b 0
        if exist "%ROOT%\launcher_prefs.bat" call "%ROOT%\launcher_prefs.bat"
    )
)

if not exist "%ROOT%\config.bat" (
    echo [ERROR] config.bat not found next to RAZDA4A XEN.bat!
    pause
    exit /b 1
)
call "%ROOT%\config.bat"

if not exist "%GAME_EXE%" (
    echo ============================================================================
    echo  [!] Executable not found: "%GAME_EXE%"
    echo  Run RAZDA4A XEN.bat without --no-gui to select your .exe via Browse...,
    echo  or edit config.bat and set GAME_DIR and GAME_EXE to your unpacked folder.
    echo ============================================================================
    pause
    exit /b 1
)

REM Keep runtime cache/data outside the repository marker (.victory-root).
set "VICTORY_EXTERNAL_ROOT=%~d0\VictoryCache\RAZDA4A-XEN"
if not exist "%VICTORY_EXTERNAL_ROOT%\cache" mkdir "%VICTORY_EXTERNAL_ROOT%\cache"
if not exist "%VICTORY_EXTERNAL_ROOT%\data" mkdir "%VICTORY_EXTERNAL_ROOT%\data"
if not exist "%ROOT%\logs" mkdir "%ROOT%\logs"

REM Clear any inherited VICTORY_* variables
for /f "delims==" %%V in ('set VICTORY_ 2^>nul') do set "%%V="

set "VICTORY_GAME_DIR=%GAME_DIR%"
set "VICTORY_CACHE_DIR=%VICTORY_EXTERNAL_ROOT%\cache"
set "VICTORY_DATA_DIR=%VICTORY_EXTERNAL_ROOT%\data"
set "VICTORY_FIDELITYFX_DIR=%ROOT%\fidelityfx"
set "VICTORY_LOG=warn,victory_gpu::host=info,victory_gpu::pipeline=info"
set "VICTORY_LOG_FILE=%ROOT%\logs\last_run.log"

REM === GRAPHICS QUALITY & TEXTURE INTEGRITY ===
set "VICTORY_FSR_PC=%XEN_FSR_PC%"
if /I not "%XEN_OUTPUT_RESOLUTION%"=="auto" set "VICTORY_OUTPUT=%XEN_OUTPUT_RESOLUTION%"
if "%XEN_FSR_PC%"=="1" if /I not "%XEN_FSR_4K%"=="off" set "VICTORY_FSR_4K=%XEN_FSR_4K%"
set "VICTORY_AMBIENT=0.75"
set "VICTORY_AMBIENT_AIR=1.5"
set "VICTORY_AMBIENT_REFLECT=1.0"
set "VICTORY_SCALAR_SPLITS=0"
set "VICTORY_SHOW_AFTER=1"
set "VICTORY_KEEP_SHOWN=2"
set "VICTORY_TEXTURE_AWAY_MS=10000"
set "VICTORY_TEXTURE_NO_WAIT=1"
set "VICTORY_TEXTURE_LOOK_MS=350"
set "VICTORY_SKIP_PIPELINES=240cb516c1af0bc3"

REM === DISPLAY & PACING (Native SUBMIT_FRAMES=2 | Smooth FG SUBMIT_FRAMES=1) ===
if "%XEN_FRAMEGEN%"=="1" set "XEN_FRAMEGEN=4"
set "VICTORY_FIDELITYFX_FRAMEGEN=%XEN_FRAMEGEN%"
set "VICTORY_FRAMEGEN_AHEAD=1"
set "VICTORY_SUBMIT_FRAMES=2"
if "%XEN_FRAMEGEN%"=="4" (
    set "VICTORY_FRAMEGEN_AHEAD=0"
    set "VICTORY_SUBMIT_FRAMES=1"
)
set "VICTORY_FRAMEGEN_EMA=1"
set "VICTORY_FRAMEGEN_HUDLESS=1"
set "VICTORY_ALLOW_TEARING=1"
set "VICTORY_VSYNC=0"
set "VICTORY_FRAME_INTERVAL_MS=0"
set "VICTORY_TITLE_FPS=60"

REM === MAIN ENGINE: 16 GB SAM + NVME-BACKED XMEM (AUTO-DETECTED) ===
REM File backing is enabled only on a detected NVMe volume and <=20 GiB RAM.
REM On SATA/HDD or larger-memory hosts, keep the Windows pagefile path.
set "VICTORY_FILE_PHYSICAL=auto"
set "VICTORY_FILE_PHYSICAL_DIR=%~d0\VictoryCache\RAZDA4A-XEN\physical"
set "VICTORY_STAGING_BAR=1"
set "VICTORY_STAGE3_UNPIN_AFFINITY=1"
set "VICTORY_LANE_CORE=1"
set "VICTORY_HEAP_RECHECK=0"
set "VICTORY_WC_NO_BACK=1"
set "VICTORY_WC_KEEP_STORES=1"
set "VICTORY_WC_NO_BACK_MIN_KB=256"
set "VICTORY_JOIN_PARTS=12"
set "VICTORY_THIN=1"
set "VICTORY_THIN_THREADS=5"
set "VICTORY_LAND_THREADS=2"
set "VICTORY_LAND_SKIP=1"
set "VICTORY_WIDE_BACK=1"
set "VICTORY_WIDE_SPIN=0"
set "VICTORY_HELPER_PRIORITY=1"

REM === ZERO-HITCH PSO CAPS & PIPELINE CACHE ===
set "VICTORY_COMPUTE_WAIT_MS=5000"
set "VICTORY_COMPUTE_LATE_WAIT_MS=400"
set "VICTORY_SCREEN_WAIT_MS=500"
set "VICTORY_PIPELINE_WAIT_MS=200"
set "VICTORY_PIPELINE_FIRST_WAIT_MS=12"
set "VICTORY_PIPELINE_FIRST_CS_MS=20"
set "VICTORY_PIPELINE_WORKERS=2"
set "VICTORY_SCREEN_WORKERS=1"
set "VICTORY_LIBRARY=1"
set "VICTORY_LIBRARY_STORE_LATER=1"
set "VICTORY_LIBRARY_SAVE_S=60"
set "VICTORY_PIPELINE_BOOK=1"

REM === SUBMIT, RELAY & DESCRIPTOR HOOKS ===
set "VICTORY_CARD_STEPS=2"
set "VICTORY_PLACED_ORDER=1"
set "VICTORY_FETCH_CHECK=1"
set "VICTORY_RELAY=2"
set "VICTORY_RELAY_COPY=1"
set "VICTORY_CARD_REHASH_RUNS=1"
set "VICTORY_JOIN_COPIES=1"
set "VICTORY_JOIN_BARRIERS=1"
set "VICTORY_UP_QUEUE=1"
set "VICTORY_INDIRECT_WINDOW=0"
set "VICTORY_INDIRECT_BATCH=1"
set "VICTORY_MAP_THREADS=1"
set "VICTORY_CARD_AWAKE=1"
set "VICTORY_UPLOAD_AHEAD=1"
set "VICTORY_HOLES_ONCE=30"
set "VICTORY_FILE_CACHE=1"
set "VICTORY_CLOSED_PLAN=1"
set "VICTORY_PORT_JOURNAL=1"
set "VICTORY_PORT_GUARD=1"
set "VICTORY_PORT_DESCRIPTORS=1"
set "VICTORY_SWEEP_ASYNC=1"

REM === 16 GB RAM & AUTO-VRAM RESIDENCY ===
set "VICTORY_RESIDENCY=1"
REM Recycle shader-fault pages with 2Q; active set capped at the original 2,048-page allowance.
set "VICTORY_FAULT_BUDGET=2048"
set "VICTORY_SEGMENT_TIGHT=92"
set "VICTORY_WAIT_RESIDENT=textures"
set "VICTORY_SCRATCH_SPARE_MB=128"
REM READ scratch defaults automatically to 16 MiB on limited-RAM hosts, 32 MiB otherwise.
set "VICTORY_STAGING_IDLE_MS=2000"
REM Bound synchronous idle-texture reclaim to 4 ms per submission; scan resumes on later frames.
set "VICTORY_TEXTURE_SWEEP_BUDGET_US=4000"
set "VICTORY_WINDOW_IDLE_MS=2500"
set "VICTORY_KEEP_FREED=0"
set "VICTORY_LIST_IDLE_MOST=512"
set "VICTORY_LIST_IDLE_TRIM_S=60"
set "VICTORY_LATE_WAIT_LISTS=256"
set "VICTORY_BURY_LAG=4"
set "VICTORY_SNAPSHOT_POOL=32"

REM === OPTIONAL 8 GB VRAM SAFE PROFILE ===
if /I "%XEN_PROFILE%"=="safe" (
    set "VICTORY_ALLOW_TEARING=0"
    set "VICTORY_VSYNC=1"
    set "VICTORY_SUBMIT_FRAMES=1"
    set "VICTORY_THIN_THREADS=4"
    set "VICTORY_STAGING_BAR=0"
    set "VICTORY_SEGMENT_TIGHT=85"
    set "VICTORY_TEXTURE_KEEP_PERCENT=54"
    set "VICTORY_TEXTURE_ROOM_PERCENT=74"
    set "VICTORY_TEXTURE_STAGE_MB=64"
    set "VICTORY_STAGING_MAX_MB=96"
    set "VICTORY_STAGING_IDLE_MS=1000"
    set "VICTORY_WINDOW_BUDGET_MB=96"
    set "VICTORY_WINDOW_IDLE_MS=2000"
    set "VICTORY_SEND_SPARE_MB=24"
    set "VICTORY_SCRATCH_SPARE_MB=32"
    set "VICTORY_READ_KEEP_MB=16"
    set "VICTORY_CARD_BUFFERS_MIN_KB=128"
    set "VICTORY_CARD_BUFFERS_MB=768"
    set "VICTORY_CARD_ROOM_FOR_TARGETS_MB=1536"
    set "VICTORY_LIST_IDLE_MOST=128"
    set "VICTORY_LIST_IDLE_TRIM_S=30"
    set "VICTORY_LATE_WAIT_LISTS=128"
    set "VICTORY_SNAPSHOT_POOL=24"
)

REM === OPTIONAL 16 GB RAM / 16 GB VRAM PROFILE (main3, from last_run.log) ===
REM Evidence (RX 9060 XT 16 GB, 16 GB RAM, one 8 minute run): free physical RAM
REM fell to 50-116 MiB, the card's live budget dropped from 15.4 to 12.5 GB and
REM was almost completely used, the shared budget reached 85 to 97 percent and fps fell to 2-18.
REM Keeps the balanced profile (VSync, tearing, FG as chosen) and only trims
REM memory. Untested: compare two runs on the same scene before trusting it.
if /I "%XEN_PROFILE%"=="host16" (
    set "VICTORY_VRAM_MODE=12"
    set "VICTORY_TEXTURE_ROOM_PERCENT=88"
    set "VICTORY_TEXTURE_KEEP_PERCENT=72"
    set "VICTORY_STAGING_MAX_MB=128"
    set "VICTORY_WINDOW_BUDGET_MB=96"
    set "VICTORY_SCRATCH_SPARE_MB=64"
    set "VICTORY_READ_KEEP_MB=16"
    set "VICTORY_SNAPSHOT_POOL=24"
    set "VICTORY_LIST_IDLE_MOST=256"
    set "VICTORY_LIST_IDLE_TRIM_S=30"
    set "VICTORY_LOG=warn,victory_gpu::host=info,victory_gpu::pipeline=info,victory_gpu::residency=info"
)
REM === TEMP DIAGNOSTIC LOGGING ===
set "VICTORY_LOG=warn,victory_gpu::host=info,victory_gpu::pipeline=info,victory_gpu::residency=info,phase2_prof=info"
set "VICTORY_PHASE2_PROFILE=1"
set "VICTORY_FRAME_CSV=%ROOT%\logs\frames.csv"
if "%XEN_SKIP_INTRO%"=="1" set "VICTORY_SKIP_INTRO=1"

REM === PC CONTROLS & PERF OVERLAY ===
set "VICTORY_KBM_PC=1"
set "VICTORY_PANEL=1"
set "VICTORY_PANEL_POS=top-right"

set "FG_LABEL=OFF (Pure Native)"
if "%XEN_FRAMEGEN%"=="4" set "FG_LABEL=ON (FSR 4.0.2 auto, FSR 3 fallback)"

echo ============================================================================
echo  RAZDA4A XEN — Main Edition (Stage 3.8)
echo  Profile: %XEN_PROFILE% ^| Frame Generation: %FG_LABEL%
echo  Controls: F2 or ~ = toggle mouse-look ^| F3 = toggle FPS HUD
echo ============================================================================
pushd "%ROOT%"
start "" /WAIT /B /ABOVENORMAL "%ROOT%\RAZDA4A_XEN.exe" run --console %XEN_CONSOLE% "%GAME_EXE%" --execute
popd
pause
