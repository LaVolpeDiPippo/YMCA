using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Razda4aLauncher.Services;

namespace Razda4aLauncher;

public partial class MainWindow : Window
{
    private readonly string _rootDir;
    private readonly HardwareReport _hw;
    private readonly WaveInfo _wave;
    private readonly CustomOverrides _custom = new();
    private CancellationTokenSource? _warmCts;
    private bool _loadingUi = true;

    public MainWindow()
    {
        InitializeComponent();
        _rootDir = ConfigStore.FindRootDir();
        _hw = HardwareDetector.Detect();
        _wave = ConfigStore.ReadWaveInfo(_rootDir);

        PopulateStaticUi();
        LoadSavedState();
        _loadingUi = false;

        Loaded += MainWindow_Loaded;
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // Trigger First-Run Wizard automatically if config.bat is missing or invalid.
        var exeCheck = ConfigStore.ValidateGameExe(TxtHomeGameExe.Text, _rootDir);
        if (!exeCheck.Ok)
            OpenWizard();
    }

    private void PopulateStaticUi()
    {
        // Wave badge
        TxtWaveBadge.Text = _wave.WaveNumber.HasValue ? $"Wave {_wave.WaveNumber}" : "Wave unknown";
        string shaShort = _wave.RuntimeSha256.Length >= 8 ? _wave.RuntimeSha256[..8] : "missing";
        string matchTxt = _wave.ShaMatchesSums switch
        {
            true => "SHA verified",
            false => "SHA mismatch",
            null => $"SHA {shaShort}"
        };
        TxtWaveSub.Text = $"{_wave.Channel} | {matchTxt}";

        // Hardware banner
        TxtHwBannerHead.Text = _hw.BannerHeadline;
        TxtHwBannerDetail.Text = _hw.BannerDetail;
        TxtHwBannerHead.Foreground = (Brush)FindResource(_hw.BannerSeverity switch
        {
            "error" => "StatusError",
            "warn" => "StatusWarn",
            _ => "StatusOk"
        });
        if (!string.IsNullOrEmpty(_hw.ExternalLinkUrl))
        {
            BtnHwExternal.Content = _hw.ExternalLinkLabel ?? "Open link";
            BtnHwExternal.Visibility = Visibility.Visible;
        }

        // Profiles combo
        CmbProfile.Items.Clear();
        foreach (var p in EnvCatalog.Profiles)
            CmbProfile.Items.Add(p.Title);

        // About panel
        TxtAboutWave.Text =
            $"Root folder : {_rootDir}\r\n" +
            $"Wave        : {(_wave.WaveNumber?.ToString() ?? "unknown")} ({_wave.Channel}, commit {_wave.Commit}, {_wave.Date})\r\n" +
            $"WAVE.json   : {(_wave.WaveJsonPresent ? "present" : "missing")}\r\n" +
            $"Runtime SHA : {(string.IsNullOrEmpty(_wave.RuntimeSha256) ? "RAZDA4A_XEN.exe not found" : _wave.RuntimeSha256)}\r\n" +
            $"SHA256SUMS  : {(_wave.ShaMatchesSums.HasValue ? (_wave.ShaMatchesSums.Value ? "MATCH" : "MISMATCH") : "not checked / file missing")}";

        TxtAboutHw.Text =
            $"OS      : {_hw.OsCaption}\r\n" +
            $"CPU     : {_hw.CpuName} ({_hw.LogicalCores} threads, AVX2={_hw.HasAvx2})\r\n" +
            $"GPU     : {_hw.PrimaryGpu} ({_hw.VramGb:0.#} GB VRAM, driver {_hw.GpuDriver})\r\n" +
            $"RAM     : {_hw.RamGb:0.#} GB physical | {_hw.FreeVirtualGb:0.#} GB free virtual | Pagefile {_hw.PagefileAllocatedMb} MB\r\n" +
            $"SAC     : {_hw.SmartAppControlState}";

        SelectNav("Home");
    }

    private void LoadSavedState()
    {
        var (_, gameExe) = ConfigStore.ReadConfigBat(_rootDir);
        TxtHomeGameExe.Text = gameExe;

        var prefs = ConfigStore.ReadPrefs(_rootDir, _hw);
        int idx = Array.FindIndex(EnvCatalog.Profiles, p => p.Key.Equals(prefs.Profile, StringComparison.OrdinalIgnoreCase));
        CmbProfile.SelectedIndex = idx >= 0 ? idx : 0;
        CmbConsoleModel.SelectedItem = CmbConsoleModel.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), prefs.ConsoleModel, StringComparison.OrdinalIgnoreCase))
            ?? CmbConsoleModel.Items.OfType<ComboBoxItem>().First();
        CmbOutputResolution.SelectedItem = CmbOutputResolution.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), prefs.OutputResolution, StringComparison.OrdinalIgnoreCase))
            ?? CmbOutputResolution.Items.OfType<ComboBoxItem>().First();
        ChkFrameGen.IsChecked = prefs.FrameGen;
        ChkSkipIntro.IsChecked = prefs.SkipIntro;
        ChkFsrPc.IsChecked = prefs.FsrPc;
        CmbFsr4k.SelectedItem = CmbFsr4k.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => string.Equals(item.Tag?.ToString(), prefs.Fsr4kMode, StringComparison.OrdinalIgnoreCase))
            ?? CmbFsr4k.Items.OfType<ComboBoxItem>().First();
        UpdateFsrControls();
        UpdateProfileBlurb();
        ValidateHomeState();
    }

    private LauncherPrefs CurrentPrefs()
    {
        int idx = Math.Clamp(CmbProfile.SelectedIndex, 0, EnvCatalog.Profiles.Length - 1);
        return new LauncherPrefs(
            Profile: EnvCatalog.Profiles[idx].Key,
            FrameGen: ChkFrameGen.IsChecked == true,
            SkipIntro: ChkSkipIntro.IsChecked == true,
            FsrPc: ChkFsrPc.IsChecked == true,
            Fsr4kMode: (CmbFsr4k.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "off",
            ConsoleModel: (CmbConsoleModel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "series-x",
            OutputResolution: (CmbOutputResolution.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto"
        );
    }

    private CustomOverrides CurrentCustom()
    {
        _custom.Customized = ChkCustomEnable.IsChecked == true;
        _custom.VSync = ChkCustVsync.IsChecked == true;
        _custom.AllowTearing = ChkCustTearing.IsChecked == true;
        _custom.HudlessFg = ChkCustHudless.IsChecked == true;
        _custom.OverlayEnabled = ChkCustOverlay.IsChecked == true;
        _custom.OverlayCorner = (CmbCustCorner.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "top-right";
        _custom.FilePhysical = (CmbCustFilePhys.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "1";
        _custom.PipelineWorkers = int.TryParse((CmbCustPipeWorkers.SelectedItem as ComboBoxItem)?.Content?.ToString(), out var pw) ? pw : 2;
        _custom.ThinThreads = int.TryParse((CmbCustThinThreads.SelectedItem as ComboBoxItem)?.Content?.ToString(), out var tt) ? tt : 5;
        _custom.JoinParts = int.TryParse((CmbCustJoinParts.SelectedItem as ComboBoxItem)?.Content?.ToString(), out var jp) ? jp : 12;
        _custom.SubmitFrames = int.TryParse((CmbCustSubmit.SelectedItem as ComboBoxItem)?.Content?.ToString(), out var sf) ? sf : 2;
        _custom.HelperPriority = ChkCustHelperPrio.IsChecked == true;
        _custom.PortDescriptors = ChkCustPortDesc.IsChecked == true;
        _custom.HeapRecheck = ChkCustHeapRecheck.IsChecked == true;
        _custom.LaneCore = ChkCustLaneCore.IsChecked == true;
        return _custom;
    }

    private void SavePrefsQuietly()
    {
        if (_loadingUi) return;
        try { ConfigStore.WritePrefs(_rootDir, CurrentPrefs()); } catch { }
    }

    private void ValidateHomeState()
    {
        var prefs = CurrentPrefs();
        var rt = ConfigStore.ValidateRuntimeFolder(_rootDir, prefs.FsrPc, prefs.FrameGen);
        var exe = ConfigStore.ValidateGameExe(TxtHomeGameExe.Text, _rootDir);

        if (!rt.Ok)
        {
            TxtHomeExeStatus.Text = $"{rt.Title}: {rt.Detail}";
            TxtHomeExeStatus.Foreground = (Brush)FindResource("StatusError");
            BtnLaunch.IsEnabled = false;
        }
        else if (!exe.Ok)
        {
            TxtHomeExeStatus.Text = $"{exe.Title} — {exe.Detail}";
            TxtHomeExeStatus.Foreground = (Brush)FindResource("StatusError");
            BtnLaunch.IsEnabled = false;
        }
        else if (_hw.LaunchBlocked)
        {
            TxtHomeExeStatus.Text = $"Blocked: {_hw.BannerHeadline}";
            TxtHomeExeStatus.Foreground = (Brush)FindResource("StatusError");
            BtnLaunch.IsEnabled = false;
        }
        else
        {
            TxtHomeExeStatus.Text = "Executable and runtime folder verified.";
            TxtHomeExeStatus.Foreground = (Brush)FindResource("StatusOk");
            BtnLaunch.IsEnabled = true;
        }
    }

    private void SelectNav(string tag)
    {
        ViewHome.Visibility = tag == "Home" ? Visibility.Visible : Visibility.Collapsed;
        ViewSettings.Visibility = tag == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        ViewTools.Visibility = tag == "Tools" ? Visibility.Visible : Visibility.Collapsed;
        ViewAbout.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;

        foreach (var btn in new[] { NavHome, NavSettings, NavTools, NavAbout })
        {
            bool active = (btn.Tag?.ToString() == tag);
            btn.Background = (Brush)FindResource(active ? "BgControl" : "BgSurface");
            btn.Foreground = (Brush)FindResource(active ? "TextPrimary" : "TextMuted");
            btn.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
    }

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tag) SelectNav(tag);
    }

    private void OpenWizard()
    {
        var wiz = new WizardWindow(_rootDir, _hw, TxtHomeGameExe.Text) { Owner = this };
        if (wiz.ShowDialog() == true)
        {
            TxtHomeGameExe.Text = wiz.SelectedGameExe;
            ConfigStore.WritePrefs(_rootDir, CurrentPrefs());
            ValidateHomeState();
        }
    }

    private void BtnOpenWizard_Click(object sender, RoutedEventArgs e) => OpenWizard();

    private void BtnHomeBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Select unpacked console title executable",
            Filter = "Executable files (*.exe)|*.exe|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            TxtHomeGameExe.Text = dlg.FileName;
            var res = ConfigStore.ValidateGameExe(dlg.FileName, _rootDir);
            if (res.Ok) ConfigStore.WriteConfigBat(_rootDir, dlg.FileName);
            ValidateHomeState();
        }
    }

    private void TxtHomeGameExe_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loadingUi) ValidateHomeState();
    }

    private void CmbProfile_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateProfileBlurb();
        SavePrefsQuietly();
    }

    private void UpdateProfileBlurb()
    {
        int idx = Math.Clamp(CmbProfile.SelectedIndex, 0, EnvCatalog.Profiles.Length - 1);
        TxtProfileBlurb.Text = EnvCatalog.Profiles[idx].Blurb;
    }

    private void PrefsControl_Changed(object sender, RoutedEventArgs e)
    {
        if (_loadingUi) return;
        UpdateFsrControls();
        SavePrefsQuietly();
        ValidateHomeState();
    }

    private void UpdateFsrControls()
    {
        if (CmbFsr4k == null || ChkFsrPc == null) return;
        bool enabled = ChkFsrPc.IsChecked == true;
        bool seriesX = (CmbConsoleModel.SelectedItem as ComboBoxItem)?.Tag?.ToString() != "series-s";
        CmbFsr4k.IsEnabled = enabled && seriesX;
        TxtFsr4kNote.Text = seriesX
            ? "The FSR profile is build-checked by the runtime. Output resolution is selected above and remains independent."
            : "The FSR 4K profile is only available for Series X; output resolution remains selectable above.";
        ChkFrameGen.IsEnabled = enabled;
        if (!enabled) ChkFrameGen.IsChecked = false;
        TxtFsrStatus.Text = enabled
            ? "Provider status appears here after launch."
            : "Host PC FidelityFX is off; the title's original upscaler path is selected.";
    }

    private async Task MonitorFidelityFxStatusAsync(Process process, bool requested)
    {
        if (!requested) return;
        var path = Path.Combine(_rootDir, "logs", "last_run.log");
        string status = "Host PC FidelityFX requested; waiting for provider initialization.";
        do
        {
            try
            {
                if (File.Exists(path))
                {
                    var lines = ReadLogTail(path).Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
                    var upscale = lines.LastOrDefault(line => line.Contains("FidelityFX: selected PC upscaler", StringComparison.OrdinalIgnoreCase));
                    var framegen = lines.LastOrDefault(line => line.Contains("generator for the upscaled frames", StringComparison.OrdinalIgnoreCase));
                    var fallback = lines.LastOrDefault(line => line.Contains("using SDK FSR 3 fallback", StringComparison.OrdinalIgnoreCase));
                    var generated = lines.LastOrDefault(line => line.Contains("frame generation: generated frames", StringComparison.OrdinalIgnoreCase)
                        || line.Contains("frame generation: periodic stats", StringComparison.OrdinalIgnoreCase));
                    var currentStatus = "Host PC FidelityFX requested; waiting for provider initialization.";
                    if (upscale != null)
                    {
                        var version = LogField(upscale, "version") ?? "version recorded in runtime log";
                        currentStatus = $"Initialized upscaler: FSR {version}.";
                    }
                    if (fallback != null) currentStatus += " Frame Generation fell back to the SDK FSR 3 provider.";
                    if (framegen != null)
                    {
                        var version = LogField(framegen, "provider") ?? "provider recorded in runtime log";
                        currentStatus += $" Initialized frame generation provider: FSR {version}.";
                    }
                    if (generated != null && LogField(generated, "generated") is { } count)
                        currentStatus += $" Generated frames reported: {count}.";
                    status = currentStatus;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            await Dispatcher.InvokeAsync(() => TxtFsrStatus.Text = status);
            if (process.HasExited) break;
            await Task.Delay(1000);
        } while (true);

        if (status.Contains("waiting for provider initialization", StringComparison.OrdinalIgnoreCase))
        {
            status = "Provider was not confirmed in the runtime log; check logs\\last_run.log.";
            await Dispatcher.InvokeAsync(() => TxtFsrStatus.Text = status);
        }
    }

    private static string ReadLogTail(string path)
    {
        const int maxBytes = 256 * 1024;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var start = Math.Max(0, stream.Length - maxBytes);
        stream.Seek(start, SeekOrigin.Begin);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string? LogField(string line, string field)
    {
        var marker = field + "=";
        var start = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        var value = line[(start + marker.Length)..].TrimStart();
        if (value.Length == 0) return null;
        if (value[0] is '"' or '\'')
        {
            var end = value.IndexOf(value[0], 1);
            if (end > 1) return value[1..end];
        }
        var stop = value.IndexOfAny([' ', '\t', ',']);
        return stop > 0 ? value[..stop] : value;
    }

    private void Custom_Changed(object sender, RoutedEventArgs e) { }

    private void BtnHwExternal_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_hw.ExternalLinkUrl))
            ProcessRunner.OpenUrl(_hw.ExternalLinkUrl);
    }

    private async void BtnLaunch_Click(object sender, RoutedEventArgs e)
    {
        var prefs = CurrentPrefs();
        var rt = ConfigStore.ValidateRuntimeFolder(_rootDir, prefs.FsrPc, prefs.FrameGen);
        var exe = ConfigStore.ValidateGameExe(TxtHomeGameExe.Text, _rootDir);
        if (!rt.Ok || !exe.Ok || _hw.LaunchBlocked)
        {
            ValidateHomeState();
            return;
        }

        var gameExe = Path.GetFullPath(TxtHomeGameExe.Text.Trim().Trim('"'));
        var gameDir = Path.GetDirectoryName(gameExe) ?? "";
        ConfigStore.WriteConfigBat(_rootDir, gameExe);
        ConfigStore.WritePrefs(_rootDir, prefs);
        var env = EnvCatalog.BuildLaunchEnv(_rootDir, gameDir, prefs, CurrentCustom());

        BtnLaunch.IsEnabled = false;
        TxtLaunchStatus.Text = "Launching RAZDA4A_XEN.exe...";
        TxtLaunchStatus.Foreground = (Brush)FindResource("Accent");

        try
        {
            var proc = ProcessRunner.StartRuntime(_rootDir, gameExe, prefs.ConsoleModel, env, ChkShowConsole.IsChecked == true);
            TxtLaunchStatus.Text = $"Running (PID {proc.Id}) — close the game window when finished.";
            TxtLaunchStatus.Foreground = (Brush)FindResource("StatusOk");
            TxtFsrStatus.Text = prefs.FsrPc
                ? "Waiting for the runtime to report its active provider..."
                : "Host PC FidelityFX is off; the title's original upscaler path is selected.";

            var started = DateTime.UtcNow;
            var providerMonitor = MonitorFidelityFxStatusAsync(proc, prefs.FsrPc);
            await proc.WaitForExitAsync();
            await providerMonitor;
            proc.WaitForExit(); // Drain redirected stdout/stderr handlers before reading their diagnostic file.
            var elapsed = DateTime.UtcNow - started;
            int code = proc.ExitCode;

            if (code == 0)
            {
                TxtLaunchStatus.Text = $"Exited cleanly (code 0) after {elapsed.TotalMinutes:0.0} min.";
                TxtLaunchStatus.Foreground = (Brush)FindResource("TextMuted");
            }
            else
            {
                var human = ProcessRunner.TranslateExitError(code, _rootDir);
                TxtLaunchStatus.Text = human;
                TxtLaunchStatus.Foreground = (Brush)FindResource("StatusError");
            }
        }
        catch (Exception ex)
        {
            TxtLaunchStatus.Text = $"Launch failed: {ex.Message}";
            TxtLaunchStatus.Foreground = (Brush)FindResource("StatusError");
        }
        finally
        {
            ValidateHomeState();
        }
    }

    private void BtnQuickWarm_Click(object sender, RoutedEventArgs e)
    {
        SelectNav("Tools");
        BtnWarmStart_Click(sender, e);
    }

    private async void BtnWarmStart_Click(object sender, RoutedEventArgs e)
    {
        var rt = ConfigStore.ValidateRuntimeFolder(_rootDir, requireFsrPc: false);
        var exe = ConfigStore.ValidateGameExe(TxtHomeGameExe.Text, _rootDir);
        if (!rt.Ok || !exe.Ok)
        {
            MessageBox.Show(this, "Configure a valid runtime and game executable first.", "RAZDA4A XEN",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (ProcessRunner.IsRuntimeRunning())
        {
            MessageBox.Show(this, "Close the game first. Warm shaders cannot run at the same time.", "RAZDA4A XEN",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _warmCts = new CancellationTokenSource();
        BtnWarmStart.IsEnabled = false;
        BtnWarmCancel.IsEnabled = true;
        TxtWarmOutput.Text = "Starting RAZDA4A_XEN.exe warm --all-known --jobs 6...\r\n";

        try
        {
            var gameDir = Path.GetDirectoryName(Path.GetFullPath(TxtHomeGameExe.Text.Trim())) ?? "";
            int code = await ProcessRunner.RunWarmShadersAsync(_rootDir, gameDir, line =>
            {
                Dispatcher.Invoke(() =>
                {
                    TxtWarmOutput.AppendText(line + "\r\n");
                    TxtWarmOutput.ScrollToEnd();
                });
            }, _warmCts.Token);

            TxtWarmOutput.AppendText(code == 0
                ? "\r\n[OK] Shader warming finished cleanly."
                : $"\r\n[WARN] Warm shaders exited with code {code}. Use Report a Bug if unexpected.");
        }
        catch (OperationCanceledException)
        {
            TxtWarmOutput.AppendText("\r\n[Cancelled by user]");
        }
        catch (Exception ex)
        {
            TxtWarmOutput.AppendText($"\r\n[ERROR] {ex.Message}");
        }
        finally
        {
            BtnWarmStart.IsEnabled = true;
            BtnWarmCancel.IsEnabled = false;
            _warmCts?.Dispose();
            _warmCts = null;
        }
    }

    private void BtnWarmCancel_Click(object sender, RoutedEventArgs e) => _warmCts?.Cancel();

    private void Setting_Hover(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string key)
        {
            var meta = EnvCatalog.Metadata.FirstOrDefault(m => m.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (meta != null)
            {
                TxtDescTitle.Text = meta.Label;
                TxtDescKey.Text = $"{meta.Key}  [{meta.Category}]";
                TxtDescSummary.Text = meta.Summary;
                TxtDescImpact.Text = meta.Impact;
                TxtDescDefault.Text = $"Default: {(string.IsNullOrEmpty(meta.DefaultValue) ? "(unset)" : meta.DefaultValue)} | Allowed: {string.Join(", ", meta.AllowedValues.Select(v => string.IsNullOrEmpty(v) ? "(unset)" : v))}";
            }
        }
    }

    private void BtnSaveJson_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "JSON preset (*.json)|*.json", FileName = "custom-preset.json", InitialDirectory = _rootDir };
        if (dlg.ShowDialog(this) == true)
        {
            EnvCatalog.SaveCustomJson(dlg.FileName, CurrentCustom());
            MessageBox.Show(this, $"Saved preset to {dlg.FileName}", "RAZDA4A XEN", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void BtnLoadJson_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "JSON preset (*.json)|*.json", InitialDirectory = _rootDir };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            var loaded = EnvCatalog.LoadCustomJson(dlg.FileName);
            if (loaded == null) return;
            ChkCustomEnable.IsChecked = true;
            ChkCustVsync.IsChecked = loaded.VSync;
            ChkCustTearing.IsChecked = loaded.AllowTearing;
            ChkCustHudless.IsChecked = loaded.HudlessFg;
            ChkCustOverlay.IsChecked = loaded.OverlayEnabled;
            SelectComboValue(CmbCustCorner, loaded.OverlayCorner);
            SelectComboValue(CmbCustFilePhys, loaded.FilePhysical);
            SelectComboValue(CmbCustPipeWorkers, loaded.PipelineWorkers.ToString());
            SelectComboValue(CmbCustThinThreads, loaded.ThinThreads.ToString());
            SelectComboValue(CmbCustJoinParts, loaded.JoinParts.ToString());
            SelectComboValue(CmbCustSubmit, loaded.SubmitFrames.ToString());
            ChkCustHelperPrio.IsChecked = loaded.HelperPriority;
            ChkCustPortDesc.IsChecked = loaded.PortDescriptors;
            ChkCustHeapRecheck.IsChecked = loaded.HeapRecheck;
            ChkCustLaneCore.IsChecked = loaded.LaneCore;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Failed to load preset: {ex.Message}", "RAZDA4A XEN", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static void SelectComboValue(ComboBox box, string value)
    {
        for (int i = 0; i < box.Items.Count; i++)
        {
            if (box.Items[i] is ComboBoxItem item &&
                string.Equals(item.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return;
            }
        }
    }

    private void BtnExportBat_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "Batch file (*.bat)|*.bat", FileName = "Custom_Preset.bat", InitialDirectory = _rootDir };
        if (dlg.ShowDialog(this) != true) return;
        var gameDir = File.Exists(TxtHomeGameExe.Text) ? (Path.GetDirectoryName(TxtHomeGameExe.Text) ?? "") : "";
        var env = EnvCatalog.BuildLaunchEnv(_rootDir, gameDir, CurrentPrefs(), CurrentCustom());
        File.WriteAllText(dlg.FileName, EnvCatalog.ExportAsBat(env), new System.Text.UTF8Encoding(false));
        MessageBox.Show(this, $"Exported UTF-8 (no BOM) batch file:\n{dlg.FileName}", "RAZDA4A XEN", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnResetCustom_Click(object sender, RoutedEventArgs e)
    {
        ChkCustomEnable.IsChecked = false;
        ChkCustVsync.IsChecked = false;
        ChkCustTearing.IsChecked = true;
        ChkCustHudless.IsChecked = true;
        ChkCustOverlay.IsChecked = true;
        CmbCustCorner.SelectedIndex = 0;
        CmbCustFilePhys.SelectedIndex = 0;
        CmbCustPipeWorkers.SelectedIndex = 0;
        CmbCustThinThreads.SelectedIndex = 1;
        CmbCustJoinParts.SelectedIndex = 1;
        CmbCustSubmit.SelectedIndex = 1;
        ChkCustHelperPrio.IsChecked = true;
        ChkCustPortDesc.IsChecked = true;
        ChkCustHeapRecheck.IsChecked = false;
        ChkCustLaneCore.IsChecked = true;
    }

    private void BtnBackupSaves_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var snap = ProcessRunner.BackupSaves(_rootDir);
            TxtSavesStatus.Text = $"Backup created: {snap}";
            TxtSavesStatus.Foreground = (Brush)FindResource("StatusOk");
        }
        catch (Exception ex)
        {
            TxtSavesStatus.Text = ex.Message;
            TxtSavesStatus.Foreground = (Brush)FindResource("StatusError");
        }
    }

    private void BtnRestoreSaves_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            this,
            "Restoring from saves-backup\\latest will overwrite your current data folder.\n\nContinue?",
            "RAZDA4A XEN — Restore Saves",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning
        );
        if (confirm != MessageBoxResult.Yes) return;
        try
        {
            ProcessRunner.RestoreSaves(_rootDir);
            TxtSavesStatus.Text = "Saves restored from saves-backup\\latest.";
            TxtSavesStatus.Foreground = (Brush)FindResource("StatusOk");
        }
        catch (Exception ex)
        {
            TxtSavesStatus.Text = ex.Message;
            TxtSavesStatus.Foreground = (Brush)FindResource("StatusError");
        }
    }

    private void BtnPagefile_Click(object sender, RoutedEventArgs e)
    {
        var confirm = MessageBox.Show(
            this,
            "This changes Windows virtual memory settings (C:\\pagefile.sys to 16-32 GB), requires Administrator approval (UAC), and requires a Windows reboot to take effect.\n\nRecommended for 16 GB RAM PCs. Continue?",
            "RAZDA4A XEN — Pagefile Helper",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question
        );
        if (confirm != MessageBoxResult.Yes) return;
        try
        {
            ProcessRunner.RunPagefileHelperElevated(_rootDir);
            MessageBox.Show(this, "Pagefile helper started. After it finishes, reboot Windows for the change to take effect.",
                "RAZDA4A XEN", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not start pagefile helper: {ex.Message}", "RAZDA4A XEN", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnOpenLogs_Click(object sender, RoutedEventArgs e)
    {
        var logs = Path.Combine(_rootDir, "logs");
        Directory.CreateDirectory(logs);
        ProcessRunner.OpenInExplorer(logs);
    }

    private async void BtnCheckWave_Click(object sender, RoutedEventArgs e)
    {
        BtnCheckWave.IsEnabled = false;
        TxtWaveCheckStatus.Text = "Checking GitHub...";
        TxtWaveCheckStatus.Text = await ProcessRunner.CheckForNewWaveAsync(_wave);
        BtnCheckWave.IsEnabled = true;
    }

    private void BtnOpenRepo_Click(object sender, RoutedEventArgs e) => ProcessRunner.OpenUrl(ProcessRunner.RepoUrl);

    private void BtnReportBug_Click(object sender, RoutedEventArgs e)
    {
        var gameDir = File.Exists(TxtHomeGameExe.Text) ? (Path.GetDirectoryName(TxtHomeGameExe.Text) ?? "") : "";
        var prefs = CurrentPrefs();
        var env = EnvCatalog.BuildLaunchEnv(_rootDir, gameDir, prefs, CurrentCustom());
        var win = new BugReportWindow(_rootDir, _hw, _wave, prefs, env) { Owner = this };
        win.ShowDialog();
    }
}
