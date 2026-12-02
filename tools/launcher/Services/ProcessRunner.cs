using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace Razda4aLauncher.Services;

public static class ProcessRunner
{
    public const string RepoUrl = "https://github.com/crossducking/RAZDA4A-XEN";

    public static bool IsRuntimeRunning() =>
        Process.GetProcessesByName("RAZDA4A_XEN").Length > 0 ||
        Process.GetProcessesByName("victory").Length > 0;

    public static Process StartRuntime(
        string rootDir,
        string gameExe,
        string consoleModel,
        Dictionary<string, string> envBlock,
        bool showConsole)
    {
        var externalRoot = EnsureExternalStorageDirectories(rootDir);
        var cacheDir = Path.Combine(externalRoot, "cache");
        var dataDir = Path.Combine(externalRoot, "data");
        var logsDir = Path.Combine(rootDir, "logs");
        Directory.CreateDirectory(logsDir);

        if (consoleModel is not ("series-x" or "series-s"))
            throw new ArgumentOutOfRangeException(nameof(consoleModel), "Console model must be series-x or series-s.");

        var runtimeLogPath = Path.Combine(logsDir, "last_run.log");
        var consoleLogPath = Path.Combine(logsDir, "last_run_console.log");
        foreach (var oldLog in new[] { runtimeLogPath, consoleLogPath })
        {
            try { if (File.Exists(oldLog)) File.Delete(oldLog); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(rootDir, "RAZDA4A_XEN.exe"),
            WorkingDirectory = rootDir,
            UseShellExecute = false,
            CreateNoWindow = !showConsole
        };

        // ArgumentList preserves spaces/Unicode in game paths and avoids
        // accidentally passing an option as part of the title EXE argument.
        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add("--console");
        psi.ArgumentList.Add(consoleModel);
        psi.ArgumentList.Add("--execute");
        psi.ArgumentList.Add(Path.GetFullPath(gameExe));

        // Clear inherited VICTORY_* values before applying the launcher's catalog.
        var toRemove = psi.Environment.Keys
            .Where(k => k.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var k in toRemove) psi.Environment.Remove(k);
        foreach (var kv in envBlock) psi.Environment[kv.Key] = kv.Value;

        // Always write a fresh tracing log next to the captured console output.
        psi.Environment["VICTORY_LOG_FILE"] = runtimeLogPath;

        // Hidden-console runs must capture stderr: clap/anyhow startup failures
        // are printed there and are not guaranteed to appear in tracing logs.
        if (!showConsole)
        {
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            File.WriteAllText(
                consoleLogPath,
                $"RAZDA4A XEN runtime console output — {DateTimeOffset.Now:O}{Environment.NewLine}",
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        var process = new Process { StartInfo = psi };
        if (!showConsole)
        {
            var captureLock = new object();
            void CaptureLine(string stream, string? line)
            {
                if (line is null) return;
                try
                {
                    lock (captureLock)
                    {
                        File.AppendAllText(
                            consoleLogPath,
                            $"[{DateTimeOffset.Now:O}] [{stream}] {line}{Environment.NewLine}",
                            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }

            process.OutputDataReceived += (_, e) => CaptureLine("stdout", e.Data);
            process.ErrorDataReceived += (_, e) => CaptureLine("stderr", e.Data);
        }

        if (!process.Start())
        {
            process.Dispose();
            throw new InvalidOperationException("Windows did not start RAZDA4A_XEN.exe.");
        }

        if (!showConsole)
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        return process;
    }

    public static async Task<int> RunWarmShadersAsync(
        string rootDir,
        string gameDir,
        Action<string> onLine,
        CancellationToken ct)
    {
        if (IsRuntimeRunning())
            throw new InvalidOperationException("Close the game first. Warm shaders cannot run at the same time.");

        var externalRoot = EnsureExternalStorageDirectories(rootDir);
        var cacheDir = Path.Combine(externalRoot, "cache");
        var dataDir = Path.Combine(externalRoot, "data");

        var psi = new ProcessStartInfo
        {
            FileName = Path.Combine(rootDir, "RAZDA4A_XEN.exe"),
            Arguments = "warm --all-known --jobs 6",
            WorkingDirectory = rootDir,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        var toRemove = psi.Environment.Keys
            .Where(k => k.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase))
            .ToList();
        foreach (var k in toRemove) psi.Environment.Remove(k);

        psi.Environment["VICTORY_GAME_DIR"] = gameDir;
        psi.Environment["VICTORY_CACHE_DIR"] = cacheDir;
        psi.Environment["VICTORY_DATA_DIR"] = dataDir;
        psi.Environment["VICTORY_SCALAR_SPLITS"] = "0";
        psi.Environment["VICTORY_SKIP_PIPELINES"] = "240cb516c1af0bc3";
        psi.Environment["VICTORY_LIBRARY"] = "1";

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start warm shaders.");
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data != null) onLine(e.Data); };
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var reg = ct.Register(() =>
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { }
        });

        await proc.WaitForExitAsync(ct);
        return proc.ExitCode;
    }

    public static string BackupSaves(string rootDir)
    {
        var src = Path.Combine(EnsureExternalStorageDirectories(rootDir), "data");
        if (!Directory.Exists(src))
            throw new DirectoryNotFoundException("Play at least once first (data folder does not exist yet).");

        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var latest = Path.Combine(rootDir, "saves-backup", "latest");
        var snapshot = Path.Combine(rootDir, "saves-backup", $"snapshot-{stamp}");

        CopyDirectory(src, latest, overwriteMirror: true);
        CopyDirectory(src, snapshot, overwriteMirror: false);
        return snapshot;
    }

    public static void RestoreSaves(string rootDir)
    {
        var externalRoot = EnsureExternalStorageDirectories(rootDir);
        var latest = Path.Combine(rootDir, "saves-backup", "latest");
        if (!Directory.Exists(latest))
            throw new DirectoryNotFoundException("No backup found in saves-backup\\latest.");
        CopyDirectory(latest, Path.Combine(externalRoot, "data"), overwriteMirror: true);
    }

    private static string EnsureExternalStorageDirectories(string rootDir)
    {
        var externalRoot = EnvCatalog.GetExternalStorageRoot(rootDir);
        var cacheDir = Path.Combine(externalRoot, "cache");
        var dataDir = Path.Combine(externalRoot, "data");

        Directory.CreateDirectory(cacheDir);
        Directory.CreateDirectory(dataDir);

        // One-time, non-destructive migration from older launcher versions.
        // Existing files in the external data directory always take precedence.
        var legacyDataDir = Path.Combine(rootDir, "data");
        if (Directory.Exists(legacyDataDir) &&
            !Path.GetFullPath(legacyDataDir).Equals(Path.GetFullPath(dataDir), StringComparison.OrdinalIgnoreCase))
        {
            foreach (var file in Directory.GetFiles(legacyDataDir, "*", SearchOption.AllDirectories))
            {
                var relativePath = Path.GetRelativePath(legacyDataDir, file);
                var target = Path.Combine(dataDir, relativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (!File.Exists(target))
                    File.Copy(file, target, overwrite: false);
            }
        }

        return externalRoot;
    }

    private static void CopyDirectory(string src, string dst, bool overwriteMirror)
    {
        if (overwriteMirror && Directory.Exists(dst))
            Directory.Delete(dst, recursive: true);
        Directory.CreateDirectory(dst);

        foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(src, file);
            var target = Path.Combine(dst, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
    }

    public static void RunPagefileHelperElevated(string rootDir)
    {
        var script = Path.Combine(rootDir, "pagefile_16gb_ram.ps1");
        if (!File.Exists(script))
            throw new FileNotFoundException("pagefile_16gb_ram.ps1 was not found in the runtime folder.");

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"",
            WorkingDirectory = rootDir,
            UseShellExecute = true,
            Verb = "runas"
        };
        Process.Start(psi);
    }

    public static void OpenInExplorer(string path, bool selectFile = false)
    {
        if (selectFile)
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        else
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    public static void OpenUrl(string url) =>
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    public static async Task<string> CheckForNewWaveAsync(WaveInfo localWave)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("RAZDA4A-XEN-Launcher/1.0");
            using var resp = await http.GetAsync("https://api.github.com/repos/crossducking/RAZDA4A-XEN/commits/main");
            if (!resp.IsSuccessStatusCode)
                return $"Could not check GitHub (HTTP {(int)resp.StatusCode}). Open {RepoUrl} in a browser.";
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var remoteSha = doc.RootElement.GetProperty("sha").GetString() ?? "";
            var shortRemote = remoteSha.Length >= 7 ? remoteSha[..7] : remoteSha;
            var msg = doc.RootElement.GetProperty("commit").GetProperty("message").GetString()?.Split('\n')[0] ?? "";
            var localLabel = localWave.WaveNumber.HasValue ? $"Wave {localWave.WaveNumber} ({localWave.Commit})" : localWave.Commit;
            return $"Local: {localLabel} | Remote main: {shortRemote} ({msg}). No auto-download — open GitHub to update.";
        }
        catch
        {
            return $"Could not check. Open {RepoUrl} in a browser.";
        }
    }

    private static string ReadTail(string path, int maxChars = 8000)
    {
        if (!File.Exists(path)) return "";
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var value = sr.ReadToEnd();
            return value.Length > maxChars ? value[^maxChars..] : value;
        }
        catch
        {
            return "";
        }
    }

    public static string TranslateExitError(int exitCode, string rootDir)
    {
        var logsDir = Path.Combine(rootDir, "logs");
        var runtimeLogPath = Path.Combine(logsDir, "last_run.log");
        var consoleLogPath = Path.Combine(logsDir, "last_run_console.log");
        var tail = ReadTail(runtimeLogPath);
        var consoleTail = ReadTail(consoleLogPath);
        var combined = tail + Environment.NewLine + consoleTail;

        if (combined.Contains("xmem.dll", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("d3d12_xs.dll", StringComparison.OrdinalIgnoreCase))
            return "The game executable must be started through RAZDA4A XEN Launcher — never directly. xmem.dll and d3d12_xs.dll are provided by RAZDA4A_XEN.exe, not missing game files.";
        if (combined.Contains("amd_fidelityfx_upscaler_dx12.dll", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("amd_fidelityfx_loader_dx12.dll", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("amd_fidelityfx_framegeneration_dx12.dll", StringComparison.OrdinalIgnoreCase))
            return "The AMD FidelityFX runtime files are missing or could not be loaded. Check the fidelityfx folder and the AMD signature/download status.";
        if (combined.Contains("0x8007000E", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("out of memory", StringComparison.OrdinalIgnoreCase))
            return "Out of memory / commit (0x8007000E). Close browsers, try Low-Commit NVMe, run the 16 GB Pagefile helper in Tools, or use Safe Mode on 8 GB VRAM.";
        if (combined.Contains("AVX2", StringComparison.OrdinalIgnoreCase))
            return "This CPU does not support AVX2, which Xbox Series binaries require.";
        if (combined.Contains("D3D12Core", StringComparison.OrdinalIgnoreCase))
            return "D3D12 Agility SDK (D3D12\\D3D12Core.dll) is missing or failed to load. Re-run the setup script.";

        if (string.IsNullOrWhiteSpace(tail) && !string.IsNullOrWhiteSpace(consoleTail))
            return $"Runtime exited with code {exitCode}. The tracing log is empty, but captured stdout/stderr contains the startup diagnostic:{Environment.NewLine}{Environment.NewLine}{consoleTail.Trim()}";

        if (string.IsNullOrWhiteSpace(tail) && string.IsNullOrWhiteSpace(consoleTail))
            return $"Runtime exited with code {exitCode} without diagnostics. Check Windows Security → Protection history / Smart App Control, then inspect:{Environment.NewLine}{runtimeLogPath}{Environment.NewLine}{consoleLogPath}";

        var details = string.IsNullOrWhiteSpace(consoleTail)
            ? tail.Trim()
            : $"{tail.Trim()}{Environment.NewLine}{Environment.NewLine}Captured stdout/stderr:{Environment.NewLine}{consoleTail.Trim()}";
        return $"Runtime exited with code {exitCode}. Last diagnostics:{Environment.NewLine}{Environment.NewLine}{details}";
    }
}
