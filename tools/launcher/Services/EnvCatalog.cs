using System.IO;
using System.Text;
using System.Text.Json;

namespace Razda4aLauncher.Services;

public sealed record SettingMeta(
    string Key,
    string Label,
    string Category,
    string Summary,
    string Impact,
    string DefaultValue,
    string[] AllowedValues
);

public sealed class CustomOverrides
{
    public bool VSync { get; set; }
    public bool AllowTearing { get; set; } = true;
    public bool HudlessFg { get; set; } = true;
    public bool OverlayEnabled { get; set; } = true;
    public string OverlayCorner { get; set; } = "top-right";
    public string FilePhysical { get; set; } = "1";
    public int PipelineWorkers { get; set; } = 2;
    public int SubmitFrames { get; set; } = 2;
    public int JoinParts { get; set; } = 12;
    public bool HelperPriority { get; set; } = true;
    public bool PortDescriptors { get; set; } = true;
    public int ThinThreads { get; set; } = 5;
    public bool HeapRecheck { get; set; } = false;
    public bool LaneCore { get; set; } = true;
    public bool Customized { get; set; }
}

public static class EnvCatalog
{
    // Keep runtime cache and mutable game data outside the repository/source tree.
    // The drive containing the launcher is used so installations on other drives work too.
    public static string GetExternalStorageRoot(string rootDir)
    {
        var driveRoot = Path.GetPathRoot(Path.GetFullPath(rootDir));
        if (string.IsNullOrWhiteSpace(driveRoot))
            throw new InvalidOperationException($"Could not determine the drive for launcher root: {rootDir}");
        return Path.Combine(driveRoot, "VictoryCache", "RAZDA4A-XEN");
    }

    public static readonly (string Key, string Title, string Blurb)[] Profiles =
    {
        ("balanced", "Main — 12-16+ GB VRAM (Recommended)", "Verified Stage 3.8 configuration: 16 GB SAM/ReBAR, sparse NVMe physical memory, virtualized CPU affinity, full vehicle/world coherency, 5 thin threads, zero-hitch PSO caps."),
        ("safe", "Safe Mode — 8 GB VRAM Compatibility", "Strict 8 GB VRAM live-budget fit (65% texture room, 2048 MB targets, 768 MB buffers) for 8 GB GPUs.")
    };

    public static readonly SettingMeta[] Metadata =
    {
        new("VICTORY_FIDELITYFX_FRAMEGEN", "AMD FidelityFX Frame Generation", "Display",
            "Prefers FSR Frame Generation 4.0.2 on adapters that expose its providers; otherwise falls back to the bundled FSR 3.1 provider. Uses EMA-smoothed host frame timing.",
            "Smoother motion; automatically switches VICTORY_SUBMIT_FRAMES=1 and VICTORY_FRAMEGEN_AHEAD=0 to eliminate paired-frame jitter. Leave OFF for pure native rendering.",
            "0", new[] { "0", "1", "4" }),
        new("VICTORY_SKIP_INTRO", "Skip startup intro videos", "Startup",
            "Fast-forwards pre-roll Bink boot clips right to their last frame before 3D world rendering begins.",
            "Faster startup without touching game files. Automatically disables itself once the 3D world loads, leaving in-game cutscenes untouched.",
            "0", new[] { "0", "1" }),
        new("VICTORY_VSYNC", "VSync", "Display",
            "Synchronizes presentation to monitor refresh rate.",
            "Reduces screen tearing at the cost of extra input latency; Safe Mode defaults VSync ON.",
            "0", new[] { "0", "1" }),
        new("VICTORY_ALLOW_TEARING", "Allow Tearing", "Display",
            "Permits DXGI_PRESENT_ALLOW_TEARING when VSync is off (lowest latency, VRR/FreeSync friendly).",
            "Minimal latency and zero frame-interval quantization.",
            "1", new[] { "0", "1" }),
        new("VICTORY_FRAMEGEN_HUDLESS", "HUD-less Frame Generation", "Display",
            "Passes the HUD-less backbuffer to FidelityFX Frame Generation to prevent UI ghosting.",
            "Sharper minimap and HUD text when Frame Generation is ON.",
            "1", new[] { "0", "1" }),
        new("VICTORY_PANEL", "F3 Performance Overlay", "Overlay",
            "Shows the built-in RAZDA4A XEN telemetry HUD (native/FG FPS, frame-time graph, GPU/VRAM/RAM/CPU). Toggle anytime with F3.",
            "Negligible overhead. The automatic shader-compilation banner appears whenever shaders compile even if F3 is hidden.",
            "1", new[] { "0", "1" }),
        new("VICTORY_PANEL_POS", "Overlay Corner", "Overlay",
            "Selects which screen corner holds the F3 overlay.",
            "Defaults to top-right so top-left quest text stays clear.",
            "top-right", new[] { "top-right", "top-left", "bottom-right", "bottom-left" }),
        new("VICTORY_FILE_PHYSICAL", "Sparse File-Backed Physical Memory", "Memory",
            "Backs console physical memory onto a sparse NVMe file (FSCTL_SET_SPARSE) instead of RAM commit (1=on, auto, 0=off).",
            "Saves ~3.5 GB of Windows commit charge on 16 GB RAM PCs with zero startup zero-write penalty.",
            "1", new[] { "1", "auto", "0" }),
        new("VICTORY_PIPELINE_WORKERS", "Shader Pipeline Workers", "CPU",
            "Number of low-priority background worker threads compiling host D3D12 pipelines.",
            "2 keeps 6-core CPUs responsive while streaming the city; run Warm Shaders to pre-compile across 6 processes offline.",
            "2", new[] { "2", "4", "6" }),
        new("VICTORY_THIN_THREADS", "Command-List Translation Threads", "CPU",
            "Worker threads translating console draw lists in parallel.",
            "5 is the verified sweet spot on 6C/12T Ryzen 5 5600; 6-8 can be used on 8-core+ CPUs.",
            "5", new[] { "4", "5", "6", "8" }),
        new("VICTORY_JOIN_PARTS", "Joined List Parts", "CPU",
            "Controls how command list translation splits work across threads while preserving barrier/copy order.",
            "12 preserves full vehicle door and sub-mesh coherency on 6-core CPUs.",
            "12", new[] { "8", "12" }),
        new("VICTORY_SUBMIT_FRAMES", "Max In-Flight Submit Frames", "CPU",
            "How many frames may be submitted ahead of the GPU.",
            "2 gives highest native throughput; 1 gives tightest pacing and is enforced automatically when Frame Generation is ON.",
            "2", new[] { "1", "2" }),
        new("VICTORY_HELPER_PRIORITY", "Below-Normal Helper Priority", "CPU",
            "Runs background workers at below-normal OS priority so main render threads stay responsive.",
            "Recommended ON on 6-core CPUs.",
            "1", new[] { "0", "1" }),
        new("VICTORY_PORT_DESCRIPTORS", "Descriptor Write Hooks (Port #2)", "CPU",
            "Intercepts console descriptor stores directly to avoid scanning full heaps.",
            "Major CPU win in dense city scenes.",
            "1", new[] { "0", "1" }),
        new("VICTORY_HEAP_RECHECK", "Heap Recheck", "CPU",
            "Skips redundant descriptor heap re-scans when 0.",
            "0 saves 10-15 ms of CPU work per frame in open-world streaming.",
            "0", new[] { "0", "1" }),
        new("VICTORY_LANE_CORE", "Dedicated Submit Lane Core", "CPU",
            "Reserves a clean CPU lane for the submitting thread while virtualizing console thread affinity.",
            "Reduces submit-thread stalls on 6C/12T CPUs.",
            "1", new[] { "1", "0" })
    };

    public static Dictionary<string, string> BuildLaunchEnv(
        string rootDir,
        string gameDir,
        LauncherPrefs prefs,
        CustomOverrides? custom)
    {
        bool fg = prefs.FrameGen;
        var externalRoot = GetExternalStorageRoot(rootDir);
        var env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["VICTORY_GAME_DIR"] = gameDir,
            ["VICTORY_CACHE_DIR"] = Path.Combine(externalRoot, "cache"),
            ["VICTORY_DATA_DIR"] = Path.Combine(externalRoot, "data"),
            ["VICTORY_FIDELITYFX_DIR"] = Path.Combine(rootDir, "fidelityfx"),
            ["VICTORY_LOG"] = "warn,victory_gpu::host=info,victory_gpu::pipeline=info",
            ["VICTORY_LOG_FILE"] = Path.Combine(rootDir, "logs", "last_run.log"),

            // Graphics quality & visual integrity invariants
            ["VICTORY_FSR_PC"] = prefs.FsrPc ? "1" : "0",
            ["VICTORY_AMBIENT"] = "0.75",
            ["VICTORY_AMBIENT_AIR"] = "1.5",
            ["VICTORY_AMBIENT_REFLECT"] = "1.0",
            ["VICTORY_SCALAR_SPLITS"] = "0",
            ["VICTORY_SHOW_AFTER"] = "1",
            ["VICTORY_KEEP_SHOWN"] = "2",
            ["VICTORY_TEXTURE_AWAY_MS"] = "10000",
            ["VICTORY_TEXTURE_NO_WAIT"] = "1",
            ["VICTORY_TEXTURE_LOOK_MS"] = "350",
            ["VICTORY_SKIP_PIPELINES"] = "240cb516c1af0bc3",

            // Display & Frame Generation pacing
            ["VICTORY_FIDELITYFX_FRAMEGEN"] = fg ? "4" : "0",
            ["VICTORY_FRAMEGEN_AHEAD"] = fg ? "0" : "1",
            ["VICTORY_FRAMEGEN_EMA"] = "1",
            ["VICTORY_FRAMEGEN_HUDLESS"] = "1",
            ["VICTORY_ALLOW_TEARING"] = "1",
            ["VICTORY_VSYNC"] = "0",
            ["VICTORY_FRAME_INTERVAL_MS"] = "0",
            ["VICTORY_TITLE_FPS"] = "60",

            // Verified Stage 3.8 Main Engine: 16 GB SAM + Sparse NVMe + Vehicle Coherency + 6-Core Tuning
            ["VICTORY_FILE_PHYSICAL"] = "1",
            ["VICTORY_FILE_PHYSICAL_DIR"] = Path.Combine(
                Path.GetPathRoot(Path.GetFullPath(rootDir)) ?? rootDir,
                "VictoryCache", "RAZDA4A-XEN", "physical"),
            ["VICTORY_STAGING_BAR"] = "1",
            ["VICTORY_STAGE3_UNPIN_AFFINITY"] = "1",
            ["VICTORY_LANE_CORE"] = "1",
            ["VICTORY_HEAP_RECHECK"] = "0",
            ["VICTORY_WC_NO_BACK"] = "1",
            ["VICTORY_WC_KEEP_STORES"] = "1",
            ["VICTORY_WC_NO_BACK_MIN_KB"] = "256",
            ["VICTORY_JOIN_PARTS"] = "12",
            ["VICTORY_SUBMIT_FRAMES"] = fg ? "1" : "2",
            ["VICTORY_THIN"] = "1",
            ["VICTORY_THIN_THREADS"] = "5",
            ["VICTORY_LAND_THREADS"] = "2",
            ["VICTORY_LAND_SKIP"] = "1",
            ["VICTORY_WIDE_BACK"] = "1",
            ["VICTORY_WIDE_SPIN"] = "0",
            ["VICTORY_HELPER_PRIORITY"] = "1",

            // Zero-hitch PSO caps & pipeline cache
            ["VICTORY_COMPUTE_WAIT_MS"] = "5000",
            ["VICTORY_COMPUTE_LATE_WAIT_MS"] = "400",
            ["VICTORY_SCREEN_WAIT_MS"] = "500",
            ["VICTORY_PIPELINE_WAIT_MS"] = "200",
            ["VICTORY_PIPELINE_FIRST_WAIT_MS"] = "12",
            ["VICTORY_PIPELINE_FIRST_CS_MS"] = "20",
            ["VICTORY_PIPELINE_WORKERS"] = "2",
            ["VICTORY_SCREEN_WORKERS"] = "1",
            ["VICTORY_LIBRARY"] = "1",
            ["VICTORY_LIBRARY_STORE_LATER"] = "1",
            ["VICTORY_LIBRARY_SAVE_S"] = "60",
            ["VICTORY_PIPELINE_BOOK"] = "1",

            // Submit, relay, and descriptor acceleration
            ["VICTORY_CARD_STEPS"] = "2",
            ["VICTORY_PLACED_ORDER"] = "1",
            ["VICTORY_FETCH_CHECK"] = "1",
            ["VICTORY_RELAY"] = "2",
            ["VICTORY_RELAY_COPY"] = "1",
            ["VICTORY_CARD_REHASH_RUNS"] = "1",
            ["VICTORY_JOIN_COPIES"] = "1",
            ["VICTORY_JOIN_BARRIERS"] = "1",
            ["VICTORY_UP_QUEUE"] = "1",
            ["VICTORY_INDIRECT_WINDOW"] = "0",
            ["VICTORY_INDIRECT_BATCH"] = "1",
            ["VICTORY_MAP_THREADS"] = "1",
            ["VICTORY_CARD_AWAKE"] = "1",
            ["VICTORY_UPLOAD_AHEAD"] = "1",
            ["VICTORY_HOLES_ONCE"] = "30",
            ["VICTORY_FILE_CACHE"] = "1",
            ["VICTORY_CLOSED_PLAN"] = "1",
            ["VICTORY_PORT_JOURNAL"] = "1",
            ["VICTORY_PORT_GUARD"] = "1",
            ["VICTORY_PORT_DESCRIPTORS"] = "1",
            ["VICTORY_SWEEP_ASYNC"] = "1",

            // 16 GB RAM & Auto-VRAM residency pools
            ["VICTORY_RESIDENCY"] = "1",
            ["VICTORY_SEGMENT_TIGHT"] = "92",
            ["VICTORY_WAIT_RESIDENT"] = "textures",
            ["VICTORY_SCRATCH_SPARE_MB"] = "128",
            ["VICTORY_READ_KEEP_MB"] = "32",
            ["VICTORY_STAGING_IDLE_MS"] = "1500",
            ["VICTORY_WINDOW_IDLE_MS"] = "2500",
            ["VICTORY_KEEP_FREED"] = "0",
            ["VICTORY_LIST_IDLE_MOST"] = "512",
            ["VICTORY_LIST_IDLE_TRIM_S"] = "60",
            ["VICTORY_LATE_WAIT_LISTS"] = "256",
            ["VICTORY_BURY_LAG"] = "4",
            ["VICTORY_SNAPSHOT_POOL"] = "32",

            // Controls & HUD
            ["VICTORY_KBM_PC"] = "1",
            ["VICTORY_PANEL"] = "1",
            ["VICTORY_PANEL_POS"] = "top-right"
        };

        if (prefs.Profile.Equals("safe", StringComparison.OrdinalIgnoreCase))
        {
            env["VICTORY_ALLOW_TEARING"] = "0";
            env["VICTORY_VSYNC"] = "1";
            env["VICTORY_HELPER_PRIORITY"] = "1";
            env["VICTORY_SUBMIT_FRAMES"] = "1";
            env["VICTORY_JOIN_PARTS"] = "12";
            env["VICTORY_THIN_THREADS"] = "4";
            env["VICTORY_PIPELINE_WORKERS"] = "2";
            env["VICTORY_STAGING_BAR"] = "0";
            env["VICTORY_SEGMENT_TIGHT"] = "85";
            env["VICTORY_TEXTURE_KEEP_PERCENT"] = "54";
            env["VICTORY_TEXTURE_ROOM_PERCENT"] = "74";
            env["VICTORY_TEXTURE_STAGE_MB"] = "64";
            env["VICTORY_STAGING_MAX_MB"] = "96";
            env["VICTORY_STAGING_IDLE_MS"] = "1000";
            env["VICTORY_WINDOW_BUDGET_MB"] = "96";
            env["VICTORY_WINDOW_IDLE_MS"] = "2000";
            env["VICTORY_SEND_SPARE_MB"] = "24";
            env["VICTORY_SCRATCH_SPARE_MB"] = "32";
            env["VICTORY_READ_KEEP_MB"] = "16";
            env["VICTORY_CARD_BUFFERS_MIN_KB"] = "128";
            env["VICTORY_CARD_BUFFERS_MB"] = "768";
            env["VICTORY_CARD_ROOM_FOR_TARGETS_MB"] = "1536";
            env["VICTORY_LIST_IDLE_MOST"] = "128";
            env["VICTORY_LIST_IDLE_TRIM_S"] = "30";
            env["VICTORY_LATE_WAIT_LISTS"] = "128";
            env["VICTORY_SNAPSHOT_POOL"] = "24";
            env["VICTORY_FILE_PHYSICAL"] = "1";
        }

        if (prefs.SkipIntro)
            env["VICTORY_SKIP_INTRO"] = "1";

        if (prefs.ConsoleModel == "series-x" && prefs.FsrPc && (prefs.Fsr4kMode is "quality" or "balanced" or "performance"))
            env["VICTORY_FSR_4K"] = prefs.Fsr4kMode;
        else
            env.Remove("VICTORY_FSR_4K");

        if (prefs.OutputResolution is "1280x720" or "1664x936" or "1920x1080" or "2560x1440" or "3840x2160")
            env["VICTORY_OUTPUT"] = prefs.OutputResolution;
        else
            env.Remove("VICTORY_OUTPUT");

        if (custom != null && custom.Customized)
        {
            env["VICTORY_VSYNC"] = custom.VSync ? "1" : "0";
            env["VICTORY_ALLOW_TEARING"] = custom.AllowTearing ? "1" : "0";
            env["VICTORY_FRAMEGEN_HUDLESS"] = custom.HudlessFg ? "1" : "0";
            env["VICTORY_PANEL"] = custom.OverlayEnabled ? "1" : "0";
            env["VICTORY_PANEL_POS"] = custom.OverlayCorner;
            env["VICTORY_FILE_PHYSICAL"] = custom.FilePhysical;
            env["VICTORY_PIPELINE_WORKERS"] = custom.PipelineWorkers.ToString();
            env["VICTORY_SUBMIT_FRAMES"] = fg ? "1" : custom.SubmitFrames.ToString();
            env["VICTORY_JOIN_PARTS"] = custom.JoinParts.ToString();
            env["VICTORY_HELPER_PRIORITY"] = custom.HelperPriority ? "1" : "0";
            env["VICTORY_PORT_DESCRIPTORS"] = custom.PortDescriptors ? "1" : "0";
            env["VICTORY_THIN_THREADS"] = custom.ThinThreads.ToString();
            env["VICTORY_HEAP_RECHECK"] = custom.HeapRecheck ? "1" : "0";
            env["VICTORY_LANE_CORE"] = custom.LaneCore ? "1" : "0";
        }

        // Hard safety invariants regardless of customizer state.
        env["VICTORY_SCALAR_SPLITS"] = "0";
        env["VICTORY_SKIP_PIPELINES"] = "240cb516c1af0bc3";
        env["VICTORY_COMPUTE_WAIT_MS"] = "5000";
        env["VICTORY_WC_KEEP_STORES"] = "1";

        return env;
    }

    public static string ExportAsBat(Dictionary<string, string> env)
    {
        var sb = new StringBuilder();
        sb.AppendLine("@echo off");
        sb.AppendLine("chcp 65001 >nul");
        sb.AppendLine("setlocal");
        sb.AppendLine("REM Exported by RAZDA4A XEN Launcher (UTF-8 no BOM)");
        sb.AppendLine("set \"ROOT=%~dp0\"");
        sb.AppendLine("if \"%ROOT:~-1%\"==\"\\\" set \"ROOT=%ROOT:~0,-1%\"");
        sb.AppendLine("call \"%ROOT%\\config.bat\"");
        sb.AppendLine("for /f \"delims==\" %%V in ('set VICTORY_ 2^>nul') do set \"%%V=\"");
        foreach (var kv in env.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (kv.Key.Equals("VICTORY_GAME_DIR", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("set \"VICTORY_GAME_DIR=%GAME_DIR%\"");
            else if (kv.Key.Equals("VICTORY_CACHE_DIR", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("set \"VICTORY_CACHE_DIR=%~d0\\VictoryCache\\RAZDA4A-XEN\\cache\"");
            else if (kv.Key.Equals("VICTORY_FILE_PHYSICAL_DIR", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("set \"VICTORY_FILE_PHYSICAL_DIR=%~d0\\VictoryCache\\RAZDA4A-XEN\\physical\"");
            else if (kv.Key.Equals("VICTORY_DATA_DIR", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("set \"VICTORY_DATA_DIR=%~d0\\VictoryCache\\RAZDA4A-XEN\\data\"");
            else if (kv.Key.Equals("VICTORY_FIDELITYFX_DIR", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("set \"VICTORY_FIDELITYFX_DIR=%ROOT%\\fidelityfx\"");
            else if (kv.Key.Equals("VICTORY_LOG_FILE", StringComparison.OrdinalIgnoreCase))
                sb.AppendLine("set \"VICTORY_LOG_FILE=%ROOT%\\logs\\last_run.log\"");
            else
                sb.AppendLine($"set \"{kv.Key}={kv.Value}\"");
        }
        sb.AppendLine("pushd \"%ROOT%\"");
        sb.AppendLine("start \"\" /WAIT /B /ABOVENORMAL \"%ROOT%\\RAZDA4A_XEN.exe\" run --console series-s \"%GAME_EXE%\" --execute");
        sb.AppendLine("popd");
        sb.AppendLine("pause");
        return sb.ToString();
    }

    public static void SaveCustomJson(string path, CustomOverrides custom)
    {
        var json = JsonSerializer.Serialize(custom, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }

    public static CustomOverrides? LoadCustomJson(string path)
    {
        var json = File.ReadAllText(path, Encoding.UTF8);
        var loaded = JsonSerializer.Deserialize<CustomOverrides>(json);
        if (loaded != null) loaded.Customized = true;
        return loaded;
    }
}
