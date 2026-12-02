using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Razda4aLauncher.Services;

public sealed record WaveInfo(
    int? WaveNumber,
    string Channel,
    string Commit,
    string Date,
    string RuntimeSha256,
    bool? ShaMatchesSums,
    bool WaveJsonPresent
);

public sealed record ValidationResult(bool Ok, string Title, string Detail);

public sealed record LauncherPrefs(
    string Profile,
    bool FrameGen,
    bool SkipIntro,
    bool FsrPc,
    string Fsr4kMode,
    string ConsoleModel,
    string OutputResolution
);

public static class ConfigStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static string FindRootDir()
    {
        var dir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (File.Exists(Path.Combine(dir, "RAZDA4A_XEN.exe")))
            return dir;
        // Also support running from tools/launcher/bin during development.
        var cur = new DirectoryInfo(dir);
        for (int i = 0; i < 6 && cur != null; i++, cur = cur.Parent)
        {
            if (File.Exists(Path.Combine(cur.FullName, "RAZDA4A_XEN.exe")) ||
                File.Exists(Path.Combine(cur.FullName, "RAZDA4A XEN.bat")))
                return cur.FullName;
        }
        return dir;
    }

    public static ValidationResult ValidateRuntimeFolder(string rootDir, bool requireFsrPc = true, bool requireFrameGen = false)
    {
        var missing = new List<string>();
        if (!File.Exists(Path.Combine(rootDir, "RAZDA4A_XEN.exe")))
            missing.Add("RAZDA4A_XEN.exe");
        if (!File.Exists(Path.Combine(rootDir, "D3D12", "D3D12Core.dll")))
            missing.Add(@"D3D12\D3D12Core.dll (Windows 10 Agility SDK)");
        if (requireFsrPc && !File.Exists(Path.Combine(rootDir, "fidelityfx", "amd_fidelityfx_upscaler_dx12.dll")))
            missing.Add(@"fidelityfx\amd_fidelityfx_upscaler_dx12.dll");
        if ((requireFsrPc || requireFrameGen) && !File.Exists(Path.Combine(rootDir, "fidelityfx", "amd_fidelityfx_loader_dx12.dll")))
            missing.Add(@"fidelityfx\amd_fidelityfx_loader_dx12.dll");
        if (requireFrameGen && !File.Exists(Path.Combine(rootDir, "fidelityfx", "amd_fidelityfx_framegeneration_dx12.dll")))
            missing.Add(@"fidelityfx\amd_fidelityfx_framegeneration_dx12.dll");

        if (missing.Count > 0)
        {
            return new ValidationResult(
                false,
                "Incomplete RAZDA4A XEN runtime folder",
                "Missing required runtime files:\n- " + string.Join("\n- ", missing) +
                "\n\nRe-extract the complete RAZDA4A XEN release zip into one folder."
            );
        }
        return new ValidationResult(true, "Runtime folder valid", rootDir);
    }

    public static ValidationResult ValidateGameExe(string gameExePath, string rootDir)
    {
        if (string.IsNullOrWhiteSpace(gameExePath))
            return new ValidationResult(false, "No executable selected", "Click Browse and pick the unpacked console title executable inside its full game folder.");

        var full = Path.GetFullPath(gameExePath.Trim().Trim('"'));
        var fileName = Path.GetFileName(full);

        if (fileName.Equals("RAZDA4A_XEN.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("RAZDA4A XEN Launcher.exe", StringComparison.OrdinalIgnoreCase) ||
            fileName.Equals("victory.exe", StringComparison.OrdinalIgnoreCase))
        {
            return new ValidationResult(
                false,
                "That is the RAZDA4A XEN runtime, not your title executable",
                "Select the unpacked console title .exe inside your game folder. Do not point the launcher at RAZDA4A_XEN.exe or the launcher itself."
            );
        }

        if (!File.Exists(full))
        {
            return new ValidationResult(
                false,
                "Executable not found",
                $"The file does not exist:\n{full}\n\nClick Browse to pick the correct path."
            );
        }

        var dir = Path.GetDirectoryName(full) ?? "";
        if (dir.Equals(Path.GetFullPath(rootDir), StringComparison.OrdinalIgnoreCase))
        {
            return new ValidationResult(
                false,
                "Wrong folder selected (runtime folder)",
                "Your title executable must live in its own complete unpacked folder, not inside the RAZDA4A XEN launcher folder."
            );
        }

        if (!File.Exists(Path.Combine(dir, "MicrosoftGame.config")))
        {
            return new ValidationResult(
                false,
                "Incomplete game folder (MicrosoftGame.config missing)",
                "Copy the entire unpacked game folder, not just the .exe. A complete unpacked folder contains MicrosoftGame.config and the title's DLLs next to the executable."
            );
        }

        return new ValidationResult(true, "Title folder valid", full);
    }

    public static (string GameDir, string GameExe) ReadConfigBat(string rootDir)
    {
        var path = Path.Combine(rootDir, "config.bat");
        if (!File.Exists(path)) return ("", "");

        string gameDir = "";
        string gameExe = "";
        foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
        {
            var mDir = Regex.Match(line, @"^\s*set\s+""GAME_DIR=([^""]*)""", RegexOptions.IgnoreCase);
            if (mDir.Success) gameDir = mDir.Groups[1].Value;
            var mExe = Regex.Match(line, @"^\s*set\s+""GAME_EXE=([^""]*)""", RegexOptions.IgnoreCase);
            if (mExe.Success) gameExe = mExe.Groups[1].Value;
        }
        if (!string.IsNullOrEmpty(gameDir) && !string.IsNullOrEmpty(gameExe))
            gameExe = gameExe.Replace("%GAME_DIR%", gameDir, StringComparison.OrdinalIgnoreCase);

        return (gameDir, gameExe);
    }

    public static void WriteConfigBat(string rootDir, string gameExeFullPath)
    {
        var full = Path.GetFullPath(gameExeFullPath.Trim().Trim('"'));
        var dir = Path.GetDirectoryName(full) ?? "";
        var exeName = Path.GetFileName(full);
        var content =
            "@echo off\r\n" +
            "REM Saved automatically by RAZDA4A XEN Launcher (UTF-8 no BOM)\r\n" +
            $"set \"GAME_DIR={dir}\"\r\n" +
            $"set \"GAME_EXE=%GAME_DIR%\\{exeName}\"\r\n";
        File.WriteAllText(Path.Combine(rootDir, "config.bat"), content, Utf8NoBom);
    }

    public static LauncherPrefs ReadPrefs(string rootDir, HardwareReport hw)
    {
        var path = Path.Combine(rootDir, "launcher_prefs.bat");
        string profile = hw.SuggestedProfile;
        bool fg = hw.SuggestedFrameGen;
        bool skipIntro = false;
        bool fsrPc = true;
        string fsr4kMode = "off";
        string consoleModel = "series-x";
        string outputResolution = "auto";

        if (File.Exists(path))
        {
            foreach (var line in File.ReadAllLines(path, Encoding.UTF8))
            {
                var mFg = Regex.Match(line, @"set\s+""XEN_FRAMEGEN=([014])""", RegexOptions.IgnoreCase);
                if (mFg.Success) fg = mFg.Groups[1].Value is "1" or "4";
                var mSi = Regex.Match(line, @"set\s+""XEN_SKIP_INTRO=([01])""", RegexOptions.IgnoreCase);
                if (mSi.Success) skipIntro = mSi.Groups[1].Value == "1";
                var mFsr = Regex.Match(line, @"set\s+""XEN_FSR_PC=([01])""", RegexOptions.IgnoreCase);
                if (mFsr.Success) fsrPc = mFsr.Groups[1].Value == "1";
                var mFsr4k = Regex.Match(line, @"set\s+""XEN_FSR_4K=(off|quality|balanced|performance)""", RegexOptions.IgnoreCase);
                if (mFsr4k.Success) fsr4kMode = mFsr4k.Groups[1].Value.ToLowerInvariant();
                var mConsole = Regex.Match(line, @"set\s+""XEN_CONSOLE=(series-x|series-s)""", RegexOptions.IgnoreCase);
                if (mConsole.Success) consoleModel = mConsole.Groups[1].Value.ToLowerInvariant();
                var mOutput = Regex.Match(line, @"set\s+""XEN_OUTPUT_RESOLUTION=(auto|1280x720|1664x936|1920x1080|2560x1440|3840x2160)""", RegexOptions.IgnoreCase);
                if (mOutput.Success) outputResolution = mOutput.Groups[1].Value.ToLowerInvariant();
                var mPr = Regex.Match(line, @"set\s+""XEN_PROFILE=([^""]+)""", RegexOptions.IgnoreCase);
                if (mPr.Success) profile = mPr.Groups[1].Value.Trim().ToLowerInvariant();
            }
        }
        return new LauncherPrefs(profile, fg && fsrPc, skipIntro, fsrPc, fsr4kMode, consoleModel, outputResolution);
    }

    public static void WritePrefs(string rootDir, LauncherPrefs prefs)
    {
        var content =
            "@echo off\r\n" +
            $"set \"XEN_FRAMEGEN={(prefs.FrameGen ? "4" : "0")}\"\r\n" +
            $"set \"XEN_SKIP_INTRO={(prefs.SkipIntro ? "1" : "0")}\"\r\n" +
            $"set \"XEN_FSR_PC={(prefs.FsrPc ? "1" : "0")}\"\r\n" +
            $"set \"XEN_FSR_4K={prefs.Fsr4kMode}\"\r\n" +
            $"set \"XEN_CONSOLE={prefs.ConsoleModel}\"\r\n" +
            $"set \"XEN_OUTPUT_RESOLUTION={prefs.OutputResolution}\"\r\n" +
            $"set \"XEN_PROFILE={prefs.Profile}\"\r\n";
        File.WriteAllText(Path.Combine(rootDir, "launcher_prefs.bat"), content, Utf8NoBom);
    }

    public static WaveInfo ReadWaveInfo(string rootDir)
    {
        int? waveNum = null;
        string channel = "unknown";
        string commit = "unknown";
        string date = "";
        bool waveJsonPresent = false;

        var waveJsonPath = Path.Combine(rootDir, "WAVE.json");
        if (File.Exists(waveJsonPath))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(waveJsonPath, Encoding.UTF8));
                var root = doc.RootElement;
                if (root.TryGetProperty("wave", out var w) && w.TryGetInt32(out int wn)) waveNum = wn;
                if (root.TryGetProperty("channel", out var ch)) channel = ch.GetString() ?? "unknown";
                if (root.TryGetProperty("commit", out var cm)) commit = cm.GetString() ?? "unknown";
                if (root.TryGetProperty("date", out var dt)) date = dt.GetString() ?? "";
                waveJsonPresent = true;
            }
            catch { }
        }

        string sha = ComputeSha256(Path.Combine(rootDir, "RAZDA4A_XEN.exe"));
        bool? matches = null;
        var sumsPath = Path.Combine(rootDir, "SHA256SUMS.txt");
        if (!string.IsNullOrEmpty(sha) && File.Exists(sumsPath))
        {
            foreach (var line in File.ReadAllLines(sumsPath, Encoding.UTF8))
            {
                if (line.Contains("RAZDA4A_XEN.exe", StringComparison.OrdinalIgnoreCase))
                {
                    var token = line.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (!string.IsNullOrEmpty(token))
                        matches = token.Equals(sha, StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        return new WaveInfo(waveNum, channel, commit, date, sha, matches, waveJsonPresent);
    }

    public static string ComputeSha256(string filePath)
    {
        if (!File.Exists(filePath)) return "";
        try
        {
            using var fs = File.OpenRead(filePath);
            var hash = SHA256.HashData(fs);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch
        {
            return "";
        }
    }
}
