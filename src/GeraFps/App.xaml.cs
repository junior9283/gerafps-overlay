using System.Diagnostics;
using System.Windows;
using GeraFps.Core;
using GeraFps.UI;
using WinForms = System.Windows.Forms;

namespace GeraFps;

public partial class App : Application
{
    public const string RepoUrl = "https://github.com/junior9283/gerafps-overlay";

    private readonly HardwareMonitor _hardware = new();
    private readonly PresentMonitor _presents = new();
    private readonly GpuActivity _gpuActivity = new();
    private Mutex? _mutex;
    private AppSettings _settings = new();
    private OverlayWindow? _overlay;
    private WinForms.NotifyIcon? _tray;
    private WinForms.ToolStripMenuItem? _toggleItem;
    private Hotkey? _hotkey;
    private SettingsWindow? _settingsWindow;
    private CancellationTokenSource? _loop;
    private (int Pid, string? Name) _target;
    private string? _loopError;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _mutex = new Mutex(true, @"Global\GeraFPS.Overlay.SingleInstance", out bool first);
        if (!first)
        {
            MessageBox.Show(L.T("O GeraFPS já está em execução (veja o ícone na bandeja).", "GeraFPS is already running (see the tray icon)."),
                "GeraFPS", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        bool firstRun = !File.Exists(SettingsStore.DefaultPath);
        _settings = SettingsStore.Load();

        UpdateFpsCapture();
        _overlay = new OverlayWindow();
        _overlay.ApplySettings(_settings);
        if (_settings.OverlayVisible) _overlay.Show();

        CreateTray();
        _hotkey = new Hotkey();
        _hotkey.Pressed += ToggleOverlay;
        RegisterHotkey();

        if (_presents.Error is { } etwError)
            Notify(L.T("Contador de FPS indisponível: ", "FPS counter unavailable: ") + etwError, WinForms.ToolTipIcon.Warning);

        _ = Task.Run(_hardware.Open).ContinueWith(_ => Dispatcher.BeginInvoke(AfterHardwareOpened));
        RestartLoop();

        if (firstRun && !e.Args.Contains("--tray")) ShowSettings();
    }

    private void AfterHardwareOpened()
    {
        if (_settings.Has(Metric.CpuTemp) && _hardware.CpuTempMissing && !PawnIoInstaller.IsInstalled())
            Notify(L.T("Para ver a temperatura da CPU, instale o driver PawnIO em Configurações > Sensores.",
                "To see the CPU temperature, install the PawnIO driver in Settings > Sensors."), WinForms.ToolTipIcon.Info);
    }

    private void CreateTray()
    {
        var menu = new WinForms.ContextMenuStrip();
        _toggleItem = new WinForms.ToolStripMenuItem("", null, (_, _) => ToggleOverlay());
        menu.Items.Add(_toggleItem);
        menu.Items.Add(L.T("Configurações…", "Settings…"), null, (_, _) => ShowSettings());
        menu.Items.Add(L.T("Página do projeto", "Project page"), null, (_, _) => OpenUrl(RepoUrl));
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(L.T("Sair", "Exit"), null, (_, _) => Shutdown());

        _tray = new WinForms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "GeraFPS Overlay",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ShowSettings();
        UpdateToggleText();
    }

    private void UpdateToggleText()
    {
        if (_toggleItem is null) return;
        _toggleItem.Text = (_settings.OverlayVisible ? L.T("Ocultar overlay", "Hide overlay") : L.T("Mostrar overlay", "Show overlay"))
                           + $"  ({_settings.Hotkey})";
    }

    private void ToggleOverlay()
    {
        _settings.OverlayVisible = !_settings.OverlayVisible;
        if (_settings.OverlayVisible) _overlay?.Show(); else _overlay?.Hide();
        UpdateFpsCapture();
        UpdateToggleText();
        SaveSettings();
    }

    private void RegisterHotkey()
    {
        if (_hotkey is not null && !_hotkey.Register(_settings.Hotkey))
            Notify(L.T($"Não foi possível registrar o atalho {_settings.Hotkey} (inválido ou em uso).",
                $"Could not register hotkey {_settings.Hotkey} (invalid or in use)."), WinForms.ToolTipIcon.Warning);
    }

    private void ShowSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings, SensorStatus, InstallPawnIoAsync);
        _settingsWindow.Applied += ApplySettings;
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private void ApplySettings(AppSettings s)
    {
        bool startupChanged = s.StartWithWindows != _settings.StartWithWindows;
        bool hotkeyChanged = s.Hotkey != _settings.Hotkey;
        bool intervalChanged = s.UpdateIntervalMs != _settings.UpdateIntervalMs;
        s.OverlayVisible = _settings.OverlayVisible;
        _settings = s;
        _overlay?.ApplySettings(s);
        if (hotkeyChanged) RegisterHotkey();
        if (intervalChanged) RestartLoop();
        UpdateFpsCapture();
        if (startupChanged && !StartupTask.Set(s.StartWithWindows, Environment.ProcessPath!))
            Notify(L.T("Não foi possível alterar a inicialização com o Windows.", "Could not change the start-with-Windows setting."),
                WinForms.ToolTipIcon.Warning);
        UpdateToggleText();
        SaveSettings();
    }

    private void SaveSettings()
    {
        try { SettingsStore.Save(_settings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notify(L.T("Erro ao salvar configurações: ", "Error saving settings: ") + ex.Message, WinForms.ToolTipIcon.Error);
        }
    }

    private string SensorStatus()
    {
        var lines = new List<string>
        {
            "CPU: " + (_hardware.CpuName ?? L.T("não detectada (ou ainda carregando)", "not detected (or still loading)")),
            "GPU: " + (_hardware.GpuName ?? L.T("não detectada (ou ainda carregando)", "not detected (or still loading)")),
            L.T("Contador de FPS (ETW): ", "FPS counter (ETW): ") + (_presents.Error ?? "OK"),
            L.T("Driver de temperatura da CPU (PawnIO): ", "CPU temperature driver (PawnIO): ")
                + (PawnIoInstaller.IsInstalled() ? L.T("instalado", "installed") : L.T("não instalado", "not installed")),
        };
        if (_hardware.Error is { } err) lines.Add(L.T("Erro nos sensores: ", "Sensor error: ") + err);
        if (_loopError is { } loopErr) lines.Add(L.T("Erro na última atualização: ", "Last update error: ") + loopErr);
        return string.Join(Environment.NewLine, lines);
    }

    private async Task<string?> InstallPawnIoAsync()
    {
        var error = await PawnIoInstaller.InstallAsync();
        if (error is null) await Task.Run(_hardware.Open); // reabre para o LHM carregar o driver recém-instalado
        return error;
    }

    /// <summary>A captura ETW só fica ligada com o overlay visível e alguma métrica de FPS ativa.</summary>
    private void UpdateFpsCapture() => _presents.SetEnabled(_settings.OverlayVisible && _settings.NeedsFps);

    private void RestartLoop()
    {
        _loop?.Cancel();
        _loop = new CancellationTokenSource();
        _ = RunLoopAsync(_settings.UpdateIntervalMs, _loop.Token);
    }

    private async Task RunLoopAsync(int intervalMs, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
        try
        {
            do
            {
                if (!_settings.OverlayVisible || _overlay is not { } overlay) continue;
                try
                {
                    await TickAsync(overlay, _settings, ct);
                    _loopError = null;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _loopError = ex.Message; // pula este tick; o overlay continua vivo e o erro aparece em Configurações
                }
            } while (await timer.WaitForNextTickAsync(ct));
        }
        catch (OperationCanceledException) { }
    }

    private async Task TickAsync(OverlayWindow overlay, AppSettings s, CancellationToken ct)
    {
        // Com o foco no próprio GeraFPS (ex.: configurações abertas), continua medindo o último jogo.
        var foreground = Native.ForegroundProcess();
        if (foreground.Pid != Environment.ProcessId) _target = foreground;
        var (pid, name) = _target;
        // Lê só a GPU que o jogo usa: em notebooks com duas GPUs, a dedicada não é acordada à toa.
        var hw = await Task.Run(() => _hardware.Read(s.NeedsCpu, s.NeedsGpu, s.Has(Metric.Ram),
            s.NeedsGpu || s.Has(Metric.GpuName) ? _gpuActivity.AdapterFor(pid) : null), ct);
        var fps = s.NeedsFps ? _presents.GetStats(pid) : FrameStats.Empty;
        overlay.Render(OverlayFormatter.Build(s, hw, fps, name, DateTime.Now), OverlayFormatter.Graphs(s, hw, fps));
    }

    private void Notify(string text, WinForms.ToolTipIcon icon) => _tray?.ShowBalloonTip(5000, "GeraFPS", text, icon);

    // Via explorer.exe o navegador abre sem herdar o privilégio de administrador do GeraFPS.
    private static void OpenUrl(string url) => Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), url);

    protected override void OnExit(ExitEventArgs e)
    {
        _loop?.Cancel();
        _hotkey?.Dispose();
        if (_tray is not null) _tray.Visible = false;
        _tray?.Dispose();
        _presents.Dispose();
        _gpuActivity.Dispose();
        _hardware.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
