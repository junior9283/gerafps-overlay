using System.Globalization;
using System.Windows.Input;
using GeraFps.Core;

namespace GeraFps.Tests;

public class FrameStatsTests
{
    private static double[] Frames(int count, double intervalMs, double start = 0) =>
        Enumerable.Range(0, count).Select(i => start + i * intervalMs).ToArray();

    [Fact]
    public void Steady_60fps()
    {
        var s = FrameStats.Compute(Frames(600, 1000.0 / 60));
        Assert.Equal(60, s.Fps, 1);
        Assert.Equal(16.67, s.FrameTimeMs, 2);
        Assert.Equal(60, s.Low1Fps, 1);
    }

    [Fact]
    public void Fps_uses_only_last_window_but_low1_uses_whole_buffer()
    {
        // 5 s a 30 fps seguidos de 1 s a 120 fps: FPS atual reflete 120, 1% low reflete os frames lentos.
        var slow = Frames(150, 1000.0 / 30);
        double[] ts = [.. slow, .. Frames(120, 1000.0 / 120, slow[^1] + 1000.0 / 120)];
        var s = FrameStats.Compute(ts);
        Assert.InRange(s.Fps, 115, 125);
        Assert.Equal(30, s.Low1Fps, 1);
    }

    [Fact]
    public void Low1_respects_its_window()
    {
        // Um travamento de 500 ms 20 s atrás não deve contar numa janela de 10 s.
        var ts = Frames(3000, 10);
        for (int i = 1; i < ts.Length; i++) if (i >= 10) ts[i] += 490;
        var s = FrameStats.Compute(ts, lowWindowMs: 10_000);
        Assert.Equal(100, s.Low1Fps, 1);
    }

    [Fact]
    public void Single_stutter_drags_low1()
    {
        var ts = Frames(300, 10); // 100 fps
        for (int i = 150; i < ts.Length; i++) ts[i] += 90; // um frame de 100 ms
        var s = FrameStats.Compute(ts);
        Assert.Equal(1000.0 / ((100 + 10) / 2.0), s.Low1Fps, 1); // pior 1% de 299 intervalos = 2 → (100+10)/2
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Too_few_frames_is_empty(int count) =>
        Assert.False(FrameStats.Compute(Frames(count, 10)).HasData);

    [Fact]
    public void Duplicate_timestamps_do_not_divide_by_zero() =>
        Assert.False(FrameStats.Compute([5.0, 5.0]).HasData);

    [Fact]
    public void Frames_marked_as_generated_split_real_and_generated()
    {
        // FSR FG 2x: 120 presents/s, um em cada dois marcado como gerado.
        var presents = Frames(600, 1000.0 / 120);
        var generated = presents.Where((_, i) => i % 2 == 1).ToArray();
        var s = FrameStats.Compute(presents, generatedMs: generated);
        Assert.True(s.HasFrameGen);
        Assert.False(s.GeneratedEstimated);
        Assert.Equal(120, s.Fps, 1);
        Assert.Equal(60, s.GeneratedFps, 0);
        Assert.Equal(60, s.RealFps, 0);
    }

    [Fact]
    public void Generated_frames_are_estimated_from_game_frame_markers()
    {
        // DLSS FG 4x: 240 presents/s e só 60 frames do jogo (marcadores PCL antes do Present real).
        var presents = Frames(2400, 1000.0 / 240);
        var appFrames = presents.Where((_, i) => i % 4 == 0).Select(t => t - 0.5).ToArray();
        var s = FrameStats.Compute(presents, appFramesMs: appFrames);
        Assert.True(s.GeneratedEstimated);
        Assert.Equal(180, s.GeneratedFps, 0);
        Assert.Equal(60, s.RealFps, 0);
    }

    [Fact]
    public void Reflex_markers_without_frame_generation_are_not_frame_gen()
    {
        var presents = Frames(600, 1000.0 / 60);
        var s = FrameStats.Compute(presents, appFramesMs: presents.Select(t => t - 0.5).ToArray());
        Assert.False(s.HasFrameGen);
        Assert.Equal(s.Fps, s.RealFps);
    }

    [Fact]
    public void Old_generated_marks_outside_the_window_are_ignored()
    {
        // Geração desligada há 5 s: as marcas antigas não contam no FPS atual.
        var presents = Frames(600, 1000.0 / 60);
        var s = FrameStats.Compute(presents, generatedMs: presents[..100]);
        Assert.False(s.HasFrameGen);
    }
}

public class OverlayFormatterTests
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private static readonly HardwareSnapshot Hw = new()
    {
        CpuLoad = 45.4f, CpuTemp = 80, CpuClockMhz = 3200, CpuPower = 35,
        GpuLoad = 97, GpuTemp = 92, GpuHotSpot = 70, GpuClockMhz = 1590, GpuPower = 50,
        VramUsedMb = 2048, VramTotalMb = 4096, RamUsedGb = 12.34f, RamTotalGb = 15.8f,
    };

    [Fact]
    public void Default_metrics_rows_and_severity()
    {
        var rows = OverlayFormatter.Build(new AppSettings(), Hw, new FrameStats(144.4, 6.93, 98.2), "game", DateTime.Now, PtBr);

        Assert.Equal(["FPS", "CPU", "GPU", "VRAM", "RAM"], rows.Select(r => r.Label));
        Assert.Equal(["144", "1% 98", "6,9 ms"], rows[0].Values.Select(v => v.Text));
        Assert.Equal(new OverlayValue("80°C", Severity.Warn), rows[1].Values[1]);
        Assert.Equal(new OverlayValue("92°C", Severity.Crit), rows[2].Values[1]);
        Assert.Equal("2,0/4,0 GB", rows[3].Values[0].Text);
        Assert.Equal("12,3/15,8 GB", rows[4].Values[0].Text);
    }

    [Fact]
    public void Real_and_generated_fps_appear_only_with_frame_generation()
    {
        var exact = OverlayFormatter.Build(new AppSettings(), Hw, new FrameStats(120, 8.3, 50, GeneratedFps: 60), null, DateTime.Now, PtBr);
        string gen = L.T("Ger ", "Gen ");
        Assert.Equal(["120", "Real 60", gen + "60", "1% 50", "8,3 ms"], exact[0].Values.Select(v => v.Text));

        var estimated = OverlayFormatter.Build(new AppSettings(), Hw, new FrameStats(240, 4.2, 50, 180, GeneratedEstimated: true), null, DateTime.Now, PtBr);
        Assert.Equal(["240", "Real ~60", gen + "~180"], estimated[0].Values.Take(3).Select(v => v.Text));
    }

    [Fact]
    public void Missing_data_shows_dashes_and_hidden_metrics_are_skipped()
    {
        var s = new AppSettings { Metrics = [Metric.Fps, Metric.CpuTemp, Metric.Ram] };
        var rows = OverlayFormatter.Build(s, HardwareSnapshot.Empty, FrameStats.Empty, null, DateTime.Now, PtBr);

        Assert.Equal(["FPS", "CPU", "RAM"], rows.Select(r => r.Label));
        Assert.All(rows, r => Assert.Equal("--", r.Values.Single().Text));
    }

    [Fact]
    public void NaN_sensor_shows_dashes() =>
        Assert.Equal("--", OverlayFormatter.Build(new AppSettings { Metrics = [Metric.GpuLoad] },
            new HardwareSnapshot { GpuLoad = float.NaN }, FrameStats.Empty, null, DateTime.Now, PtBr)[0].Values[0].Text);

    [Fact]
    public void Optional_metrics_format()
    {
        var s = new AppSettings { Metrics = [Metric.CpuClock, Metric.GpuHotSpot, Metric.ProcessName, Metric.Clock] };
        var rows = OverlayFormatter.Build(s, Hw, FrameStats.Empty, "cs2", new DateTime(2026, 1, 1, 9, 5, 0), PtBr);

        Assert.Equal(["cs2", "3,2 GHz", "HS 70°C", "09:05"], rows.Select(r => r.Values[0].Text));
    }

    [Fact]
    public void Hardware_names_go_above_their_values()
    {
        var s = new AppSettings { Metrics = [Metric.CpuName, Metric.CpuLoad, Metric.GpuName, Metric.GpuLoad] };
        var hw = Hw with { CpuName = "Intel Core i5-10500H", GpuName = "NVIDIA GeForce GTX 1650 Max-Q" };
        var rows = OverlayFormatter.Build(s, hw, FrameStats.Empty, null, DateTime.Now, PtBr);

        Assert.Equal(["", "CPU", "", "GPU"], rows.Select(r => r.Label));
        Assert.Equal([true, false, true, false], rows.Select(r => r.IsName)); // nomes recebem as cores de destaque
        Assert.Equal("Intel Core i5-10500H", rows[0].Values[0].Text);
        Assert.Equal("NVIDIA GeForce GTX 1650 Max-Q", rows[2].Values[0].Text);
        // Só o nome não exige ler sensores.
        Assert.False(new AppSettings { Metrics = [Metric.CpuName] }.NeedsCpu);
        Assert.False(new AppSettings { Metrics = [Metric.GpuName] }.NeedsGpu);
    }

    [Fact]
    public void Only_game_name_and_clock_fall_into_extras() =>
        Assert.Equal([Metric.ProcessName, Metric.Clock],
            Enum.GetValues<Metric>().Where(m => AppSettings.GroupOf(m) == MetricGroup.Extras));

    [Fact]
    public void Graph_metrics_leave_the_text_rows_and_become_samples()
    {
        var s = new AppSettings { Metrics = [Metric.CpuLoad, Metric.CpuTemp, Metric.Ram], GraphMetrics = [Metric.CpuTemp, Metric.Ram] };
        var rows = OverlayFormatter.Build(s, Hw, FrameStats.Empty, null, DateTime.Now, PtBr);
        var graphs = OverlayFormatter.Graphs(s, Hw, FrameStats.Empty, PtBr);

        Assert.Equal(["CPU"], rows.Select(r => r.Label));   // só o uso continua como número
        Assert.Single(rows[0].Values);
        Assert.Equal([Metric.CpuTemp, Metric.Ram], graphs.Select(g => g.Metric));
        Assert.Equal((double?)Hw.CpuTemp, graphs[0].Value);
        Assert.Null(graphs[0].Ceiling);                       // temperatura: escala automática
        Assert.Equal((double?)Hw.RamTotalGb, graphs[1].Ceiling); // memória: escala até o total
    }

    [Fact]
    public void Graph_mode_is_ignored_for_disabled_or_non_numeric_metrics()
    {
        var s = new AppSettings { Metrics = [Metric.Clock], GraphMetrics = [Metric.Fps, Metric.Clock] };
        Assert.Empty(OverlayFormatter.Graphs(s, Hw, FrameStats.Empty, PtBr));
        Assert.False(AppSettings.IsGraphable(Metric.Clock));
        Assert.False(AppSettings.IsGraphable(Metric.GpuName));
        Assert.True(AppSettings.IsGraphable(Metric.Vram));
    }

    [Fact]
    public void Unknown_hardware_name_shows_placeholder() =>
        Assert.Equal("--", OverlayFormatter.Build(new AppSettings { Metrics = [Metric.GpuName] },
            HardwareSnapshot.Empty, FrameStats.Empty, null, DateTime.Now, PtBr)[0].Values[0].Text);

    [Theory]
    [InlineData("12th Gen Intel(R) Core(TM) i7-12700H", "Intel Core i7-12700H")]
    [InlineData("Intel(R) Core(TM) i5-10500H CPU @ 2.50GHz", "Intel Core i5-10500H")]
    [InlineData("AMD Ryzen 7 5800H with Radeon Graphics", "AMD Ryzen 7 5800H")]
    [InlineData("AMD Ryzen 9 7950X 16-Core Processor", "AMD Ryzen 9 7950X")]
    [InlineData("NVIDIA GeForce GTX 1650 with Max-Q Design", "NVIDIA GeForce GTX 1650 Max-Q")]
    [InlineData("Intel(R) UHD Graphics", "Intel UHD Graphics")]
    [InlineData("AMD Radeon RX 7800 XT", "AMD Radeon RX 7800 XT")]
    [InlineData("Intel(R) Core(TM) Ultra 7 155H", "Intel Core Ultra 7 155H")]
    [InlineData("CPU", "CPU")]
    [InlineData("Intel(R) Core(TM) i7-10700K CPU @ 3.80GHz", "Intel Core i7-10700K")]
    [InlineData("NVIDIA GeForce RTX 4060 Ti", "NVIDIA GeForce RTX 4060 Ti")]
    [InlineData("NVIDIA GeForce RTX 5090", "NVIDIA GeForce RTX 5090")]
    [InlineData("AMD Radeon RX 9070 XT", "AMD Radeon RX 9070 XT")]
    [InlineData("Intel(R) Arc(TM) B580 Graphics", "Intel Arc B580 Graphics")]
    [InlineData("Intel(R) Core(TM) Ultra 7 265K", "Intel Core Ultra 7 265K")]
    [InlineData("AMD Ryzen 9 9950X3D 16-Core Processor", "AMD Ryzen 9 9950X3D")]
    public void Shortens_hardware_names(string raw, string expected) => Assert.Equal(expected, HardwareNames.Shorten(raw));
}

public sealed class TempFile : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"gerafps_test_{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(Path);
}

public class SettingsTests
{
    [Fact]
    public void Roundtrip_preserves_values()
    {
        using var f = new TempFile();
        SettingsStore.Save(new AppSettings { Position = OverlayPosition.BottomRight, FontSize = 20, Metrics = [Metric.Fps, Metric.Vram] }, f.Path);
        var loaded = SettingsStore.Load(f.Path);
        Assert.Equal(OverlayPosition.BottomRight, loaded.Position);
        Assert.Equal(20, loaded.FontSize);
        Assert.Equal([Metric.Fps, Metric.Vram], loaded.Metrics.Order());
        Assert.Contains("\"BottomRight\"", File.ReadAllText(f.Path));
        Assert.DoesNotContain("NeedsFps", File.ReadAllText(f.Path));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    public void Corrupt_file_falls_back_to_defaults(string content)
    {
        using var f = new TempFile();
        File.WriteAllText(f.Path, content);
        Assert.Equal(new AppSettings().Metrics, SettingsStore.Load(f.Path).Metrics);
    }

    [Fact]
    public void Missing_file_falls_back_to_defaults() =>
        Assert.Equal(AppSettings.DefaultIntervalMs, SettingsStore.Load(new TempFile().Path).UpdateIntervalMs);

    [Fact]
    public void Normalize_clamps_out_of_range_values()
    {
        var s = SettingsStore.Deserialize("""{"FontSize":500,"BackgroundOpacity":-3,"UpdateIntervalMs":1,"TempWarn":90,"TempCrit":10,"Metrics":null,"Hotkey":""}""");
        Assert.Equal(AppSettings.MaxFontSize, s.FontSize);
        Assert.Equal(0, s.BackgroundOpacity);
        Assert.Equal(AppSettings.MinIntervalMs, s.UpdateIntervalMs);
        Assert.Equal(90, s.TempCrit);
        Assert.NotNull(s.Metrics);
        Assert.Equal(AppSettings.DefaultHotkey, s.Hotkey);
    }

    [Theory]
    [InlineData("#12AB9f", "#12AB9f")]
    [InlineData(" #80FFFFFF ", "#80FFFFFF")]
    [InlineData("red", "#7FD4FF")]
    [InlineData("#GGGGGG", "#7FD4FF")]
    [InlineData("", "#7FD4FF")]
    [InlineData("<script>", "#7FD4FF")]
    public void Normalize_validates_colors(string input, string expected) =>
        Assert.Equal(expected, new AppSettings { LabelColor = input }.Normalize().LabelColor);

    [Fact]
    public void Settings_before_frame_generation_gain_real_and_generated_fps_once()
    {
        var old = SettingsStore.Deserialize("""{"Metrics": ["Fps", "CpuTemp"]}""");
        Assert.Contains(Metric.RealFps, old.Metrics);
        Assert.Contains(Metric.GenFps, old.Metrics);

        // Já migrado: desmarcar é respeitado.
        var migrated = SettingsStore.Deserialize("""{"SettingsVersion": 1, "Metrics": ["Fps"]}""");
        Assert.Equal([Metric.Fps], migrated.Metrics);
        // Sem FPS, nada a acrescentar.
        Assert.DoesNotContain(Metric.GenFps, SettingsStore.Deserialize("""{"Metrics": ["CpuTemp"]}""").Metrics);
    }

    [Fact]
    public void Legacy_fps_graph_migrates_to_graph_metrics()
    {
        var s = SettingsStore.Deserialize("""{"ShowFpsGraph": true, "Metrics": ["Fps"]}""");
        Assert.Contains(Metric.Fps, s.GraphMetrics);
        Assert.False(s.ShowFpsGraph);
        Assert.DoesNotContain("ShowFpsGraph", SettingsStore.Serialize(s));
    }

    [Fact]
    public void Update_interval_allows_100_ms() =>
        Assert.Equal(100, new AppSettings { UpdateIntervalMs = 10 }.Normalize().UpdateIntervalMs);

    [Fact]
    public void Normalize_also_validates_name_colors()
    {
        var s = new AppSettings { NameColor = "x", NameBackgroundColor = "x" }.Normalize();
        Assert.Equal((new AppSettings().NameColor, new AppSettings().NameBackgroundColor), (s.NameColor, s.NameBackgroundColor));
    }

    [Fact]
    public void Needs_flags_follow_metrics()
    {
        var s = new AppSettings { Metrics = [Metric.Vram] };
        Assert.True(s.NeedsGpu);
        Assert.False(s.NeedsCpu);
        Assert.False(s.NeedsFps);
    }
}

public class GpuActivityTests
{
    [Theory]
    [InlineData("pid_3764_luid_0x00000000_0x0000E604_phys_0_eng_0_engtype_3D", 0xE604L)]
    [InlineData("pid_1_luid_0x00000001_0x40BC2FAA_phys_0_eng_5_engtype_Copy", 0x1_40BC2FAAL)]
    public void Parses_luid(string instance, long expected) => Assert.Equal(expected, GpuActivity.ParseLuid(instance));

    [Theory]
    [InlineData("")]
    [InlineData("pid_1_engtype_3D")]
    [InlineData("luid_0xZZ_0x12")]
    public void Invalid_instance_has_no_luid(string instance) => Assert.Null(GpuActivity.ParseLuid(instance));

    [Fact]
    public void Picks_adapter_with_highest_total_usage()
    {
        // Jogo no notebook: pouco uso na Intel (janela) e muito na NVIDIA (renderização), somando motores.
        var samples = new[]
        {
            ("pid_9_luid_0x00000000_0x0000E604_phys_0_eng_0_engtype_3D", 4.0),
            ("pid_9_luid_0x00000000_0x40BC2FAA_phys_0_eng_0_engtype_3D", 61.0),
            ("pid_9_luid_0x00000000_0x40BC2FAA_phys_0_eng_5_engtype_Copy", 3.0),
            ("pid_9_luid_0x00000000_0x0000E604_phys_0_eng_1_engtype_VideoDecode", 9.0),
        };
        Assert.Equal(0x40BC2FAAL, GpuActivity.PickAdapter(samples));
    }

    [Fact]
    public void Idle_process_still_maps_to_its_adapter() =>
        Assert.Equal(0xE604L, GpuActivity.PickAdapter([("pid_9_luid_0x00000000_0x0000E604_phys_0_eng_0_engtype_3D", 0.0)]));

    [Fact]
    public void No_samples_means_unknown() => Assert.Null(GpuActivity.PickAdapter([]));

    [Fact]
    public void Pci_id_matches_device_path_format() =>
        Assert.Contains(GpuActivity.PciId(0x10DE, 0x1F9D), @"PCI\VEN_10DE&DEV_1F9D&SUBSYS_12F41462&REV_A1\4&12B1CE72&0&0009");

    [Fact]
    public void Adapters_registry_read_gives_pci_ids_and_names()
    {
        var adapters = GpuActivity.ReadAdapters().Values;
        Assert.All(adapters, a => Assert.Matches("^VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}$", a.PciId));
        // O nome vem do driver: vale para qualquer placa, sem lista de modelos no app.
        if (adapters.Count > 0) Assert.Contains(adapters, a => !string.IsNullOrWhiteSpace(a.Name));
    }
}

public class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Shift+F12", ModifierKeys.Control | ModifierKeys.Shift, Key.F12)]
    [InlineData("alt + o", ModifierKeys.Alt, Key.O)]
    [InlineData("Win+Alt+P", ModifierKeys.Windows | ModifierKeys.Alt, Key.P)]
    [InlineData("F10", ModifierKeys.None, Key.F10)]
    public void Parses_valid(string text, ModifierKeys mods, Key key)
    {
        Assert.True(Hotkey.TryParse(text, out var m, out var k));
        Assert.Equal(mods, m);
        Assert.Equal(key, k);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+Shift")]
    [InlineData("Ctrl+F1+F2")]
    [InlineData("Ctrl+NaoExiste")]
    [InlineData("Ctrl+5")]
    public void Rejects_invalid(string text) => Assert.False(Hotkey.TryParse(text, out _, out _));

    [Fact]
    public void Format_roundtrips_with_parse()
    {
        var text = Hotkey.Format(ModifierKeys.Control | ModifierKeys.Alt, Key.F9);
        Assert.True(Hotkey.TryParse(text, out var mods, out var key));
        Assert.Equal(ModifierKeys.Control | ModifierKeys.Alt, mods);
        Assert.Equal(Key.F9, key);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    /// <summary>Regressão: a janela do atalho era de topo e roubava o foco do jogo ao iniciar o app.</summary>
    [Fact]
    public void Hotkey_window_is_message_only_and_invisible()
    {
        bool visible = true;
        IntPtr parent = IntPtr.Zero;
        nint exStyle = 0;
        var t = new Thread(() =>
        {
            using var hk = new Hotkey();
            visible = IsWindowVisible(hk.Handle);
            parent = GetAncestor(hk.Handle, 1); // GA_PARENT
            exStyle = Native.GetWindowLongPtr(hk.Handle, Native.GWL_EXSTYLE);
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.False(visible);
        Assert.NotEqual(GetDesktopWindow(), parent); // janela de topo teria a área de trabalho como pai
        Assert.NotEqual(0, exStyle & Native.WS_EX_NOACTIVATE);
    }

    [Fact]
    public void Modifier_values_match_RegisterHotKey_flags()
    {
        // MOD_ALT=1, MOD_CONTROL=2, MOD_SHIFT=4, MOD_WIN=8
        Assert.Equal(1, (int)ModifierKeys.Alt);
        Assert.Equal(2, (int)ModifierKeys.Control);
        Assert.Equal(4, (int)ModifierKeys.Shift);
        Assert.Equal(8, (int)ModifierKeys.Windows);
    }
}

public class SettingsThemeTests
{
    /// <summary>Regressão: chave duplicada no tema derrubava o app ao abrir as configurações.</summary>
    [Fact]
    public void Settings_theme_loads_without_duplicate_keys()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "GeraFps.slnx"))) dir = dir.Parent;
        var path = Path.Combine(dir!.FullName, "src", "GeraFps", "UI", "SettingsTheme.xaml");
        Exception? error = null;
        int count = 0;
        var thread = new Thread(() =>
        {
            try
            {
                using var stream = File.OpenRead(path);
                var dict = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
                count = dict.Count;
                foreach (var key in dict.Keys) _ = dict[key]; // força a criação dos recursos adiados
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
        Assert.True(count > 10);
    }
}
