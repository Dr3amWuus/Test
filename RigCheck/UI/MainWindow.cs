using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using RigCheck.Core;
using RigCheck.Core.Hardware;
using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;

namespace RigCheck.UI;

internal static class Palette
{
    public static readonly IBrush Bg = B("#0f1115"), Side = B("#14171d"), Card = B("#1a1e26"), Line = B("#272c36"),
        Text = B("#e6e8eb"), Muted = B("#8b93a1"), Accent = B("#3b82f6"), Green = B("#22c55e"), GreenDark = B("#16a34a"),
        Red = B("#ef4444"), RedDark = B("#dc2626"), Orange = B("#f59e0b"), NavSel = B("#242a36"), Input = B("#12151b");
    public static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
}

public enum Page { System, Cpu, Ram, Gpu, Combined, Disk, Benchmark, Sensors, Log }

public sealed class MainWindow : Window
{
    private readonly SensorHub _hub;
    private TestSession? _session;
    private Page _page;
    private Page _testPage = Page.Cpu;
    private readonly DispatcherTimer _timer;
    private int _tick;

    private readonly Dictionary<Page, Button> _nav = new();
    private readonly Dictionary<Page, Control> _settings = new();
    private readonly ContentControl _content = new();
    private readonly ContentControl _settingsHost = new();
    private Control _shell = null!;
    private Control _sensorsPage = null!;
    private Control _logPage = null!;
    private readonly List<LineChart> _charts = new();
    private readonly SensorTable _sensorTable = new();
    private readonly TextBox _logSmall = LogBox();
    private readonly TextBox _logFull = LogBox();

    // control panel
    private Button _startBtn = null!;
    private ComboBox _duration = null!;
    private CheckBox _stopOnError = null!, _autoReport = null!;
    private NumericUpDown _cpuLimit = null!, _gpuLimit = null!;
    private TextBlock _testName = null!, _state = null!, _time = null!, _errors = null!, _live = null!, _reportInfo = null!;
    private ProgressBar _progress = null!;
    private TextBox _customer = null!, _notes = null!;
    private readonly Dictionary<string, TextBlock> _summary = new();
    private Control _controlInputs = null!;

    // test settings controls
    private ComboBox _cpuKernel = null!, _cpuDataset = null!, _cpuPattern = null!;
    private NumericUpDown _cpuThreads = null!, _cpuSecPerCore = null!;
    private CheckBox _cpuSmt = null!, _cpuPin = null!;
    private NumericUpDown _ramPercent = null!, _ramThreads = null!;
    private ComboBox _gpuAdapter = null!, _gpuMode = null!;
    private NumericUpDown _gpuLoad = null!, _gpuVram = null!;
    private ComboBox _combCpuKernel = null!, _combGpu = null!;
    private NumericUpDown _combGpuLoad = null!;
    private ComboBox _diskDrive = null!;
    private NumericUpDown _diskSize = null!;
    private TextBlock _benchResult = null!;

    private static readonly CpuKernel[] Kernels = new[] { CpuKernel.Auto, CpuKernel.Avx512, CpuKernel.Avx2Fma, CpuKernel.Sse, CpuKernel.Integer }.Where(CpuKernels.IsSupported).ToArray();
    private static readonly (string label, TimeSpan? dur)[] Durations =
    {
        ("5 Minuten", TimeSpan.FromMinutes(5)), ("15 Minuten", TimeSpan.FromMinutes(15)), ("30 Minuten", TimeSpan.FromMinutes(30)),
        ("1 Stunde", TimeSpan.FromHours(1)), ("2 Stunden", TimeSpan.FromHours(2)), ("4 Stunden", TimeSpan.FromHours(4)),
        ("8 Stunden", TimeSpan.FromHours(8)), ("Unbegrenzt", null),
    };
    private string[] _drives = Array.Empty<string>();

    public MainWindow() : this(new SensorHub(SensorHub.CreateDefaultProvider())) { }

    public MainWindow(SensorHub hub, bool startTimer = true)
    {
        _hub = hub;
        Title = "RigCheck – PC-Stabilitätstest";
        Width = 1440; Height = 900; MinWidth = 1150; MinHeight = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Palette.Bg;
        try
        {
            using var icon = typeof(MainWindow).Assembly.GetManifestResourceStream("rigcheck.png");
            if (icon != null) Icon = new WindowIcon(icon);
        }
        catch { }

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions("230,*,330") };
        var side = BuildSidebar();
        root.Children.Add(side);

        _shell = BuildShell();
        _sensorsPage = BuildSensorsPage();
        _logPage = BuildLogPage();
        BuildSettingsPages();
        var main = new Border { Padding = new Thickness(18, 18, 9, 18), Child = _content };
        Grid.SetColumn(main, 1);
        root.Children.Add(main);

        var panel = BuildControlPanel();
        Grid.SetColumn(panel, 2);
        root.Children.Add(panel);

        Content = root;
        SelectPage(Page.Cpu);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Tick();
        if (startTimer) _timer.Start();
        Tick(force: true);

        Closing += (_, e) =>
        {
            if (_session?.IsRunning == true) _session.Stop("Programm wird beendet.");
            _timer.Stop();
        };
        Closed += (_, _) => _hub.Dispose();
    }

    // =====================================================================  layout helpers

    private static TextBox LogBox() => new()
    {
        IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
        FontFamily = new FontFamily("Cascadia Mono,Consolas,DejaVu Sans Mono,monospace"), FontSize = 11.5,
        Background = Palette.Input, BorderBrush = Palette.Line, Foreground = Palette.Text,
        [ScrollViewer.VerticalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
        [ScrollViewer.HorizontalScrollBarVisibilityProperty] = ScrollBarVisibility.Auto,
    };

    private static Border Card(Control child, Thickness? padding = null) => new()
    {
        Background = Palette.Card, BorderBrush = Palette.Line, BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(10), Padding = padding ?? new Thickness(16), Child = child,
    };

    private static TextBlock Label(string text, double size = 12, IBrush? brush = null, FontWeight weight = FontWeight.Normal) => new()
    {
        Text = text, FontSize = size, Foreground = brush ?? Palette.Muted, FontWeight = weight, TextWrapping = TextWrapping.Wrap,
    };

    private static Control Field(string label, Control input, string? tip = null, double width = 250)
    {
        input.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (tip != null) ToolTip.SetTip(input, tip);
        return new StackPanel
        {
            Width = width, Margin = new Thickness(0, 0, 16, 12), Spacing = 4,
            Children = { Label(label), input },
        };
    }

    private static ComboBox Combo(IEnumerable<string> items, int selected = 0) => new()
    {
        ItemsSource = items.ToList(), SelectedIndex = selected, HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    private static NumericUpDown Number(double min, double max, double value, double step = 1) => new()
    {
        Minimum = (decimal)min, Maximum = (decimal)max, Value = (decimal)value, Increment = (decimal)step, FormatString = "0",
        HorizontalAlignment = HorizontalAlignment.Stretch,
    };

    private static int Int(NumericUpDown n) => (int)(n.Value ?? n.Minimum);

    private static Control SettingsCard(string title, string description, params Control[] fields)
    {
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var f in fields) wrap.Children.Add(f);
        return new StackPanel
        {
            Children =
            {
                Label(title, 20, Palette.Text, FontWeight.SemiBold),
                new TextBlock { Text = description, FontSize = 12.5, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left },
                wrap,
            },
        };
    }

    // =====================================================================  sidebar

    private Control BuildSidebar()
    {
        var stack = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
        stack.Children.Add(new StackPanel
        {
            Margin = new Thickness(22, 0, 0, 18),
            Children =
            {
                new TextBlock { Inlines = new Avalonia.Controls.Documents.InlineCollection { new Avalonia.Controls.Documents.Run("Rig") { Foreground = Palette.Text }, new Avalonia.Controls.Documents.Run("Check") { Foreground = Palette.Accent } }, FontSize = 26, FontWeight = FontWeight.Bold },
                Label("Stabilität · Stresstest · Benchmark", 11.5),
            },
        });

        void Group(string t) => stack.Children.Add(new TextBlock { Text = t, FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = Palette.Muted, Margin = new Thickness(22, 12, 0, 4) });
        void Nav(Page p, string title, string sub)
        {
            var b = new Button
            {
                Content = new StackPanel { Spacing = 1, Children = { new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text }, new TextBlock { Text = sub, FontSize = 11, Foreground = Palette.Muted } } },
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent, Padding = new Thickness(14, 7), CornerRadius = new CornerRadius(8), Margin = new Thickness(10, 1),
                BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brushes.Transparent,
            };
            b.Click += (_, _) => SelectPage(p);
            _nav[p] = b;
            stack.Children.Add(b);
        }

        Group("ÜBERSICHT");
        Nav(Page.System, "System", "Hardware & Live-Werte");
        Group("STRESSTESTS");
        Nav(Page.Cpu, "CPU", "Rechenfehler, Hitze, Kerne");
        Nav(Page.Ram, "Arbeitsspeicher", "RAM / XMP / EXPO");
        Nav(Page.Gpu, "Grafikkarte", "GPU-Kern & VRAM");
        Nav(Page.Combined, "Kombi / Netzteil", "CPU + GPU gleichzeitig");
        Nav(Page.Disk, "Datenträger", "SSD / HDD prüfen");
        Nav(Page.Benchmark, "Benchmark", "CPU-Leistung messen");
        Group("AUSWERTUNG");
        Nav(Page.Sensors, "Sensoren", "Alle Werte, Min / Max");
        Nav(Page.Log, "Protokoll", "Vollständiges Log");

        var footer = new StackPanel { Margin = new Thickness(22, 0, 16, 16), Spacing = 4, VerticalAlignment = VerticalAlignment.Bottom };
        footer.Children.Add(Label($"Sensoren: {_hub.ProviderName}", 10.5));
        footer.Children.Add(Label(SystemInfo.IsAdministrator ? "Administratorrechte: ja" : "Administratorrechte: nein", 10.5, SystemInfo.IsAdministrator ? Palette.Muted : Palette.Orange));
        footer.Children.Add(Label($"Version {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)} · kostenlos & werbefrei", 10.5));

        var grid = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        grid.Children.Add(new ScrollViewer { Content = stack });
        Grid.SetRow(footer, 1);
        grid.Children.Add(footer);
        return new Border { Background = Palette.Side, BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 0, 1, 0), Child = grid };
    }

    // =====================================================================  shell with charts + log

    private Control BuildShell()
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*,170"), RowSpacing = 14 };
        grid.Children.Add(Card(_settingsHost, new Thickness(20, 16)));

        var charts = new UniformGrid { Columns = 3, Rows = 2, MinHeight = 300 };
        LineChart Chart(string title, string unit, string fmt, double minRange, params ChartSeries[] s)
        {
            var c = new LineChart { Title = title, Unit = unit, Format = fmt, MinRange = minRange, Margin = new Thickness(0, 0, 10, 10) };
            c.Series.AddRange(s);
            _charts.Add(c);
            charts.Children.Add(c);
            return c;
        }
        Chart("CPU-Temperatur", "°C", "0", 10, new ChartSeries("CPU", Color.Parse("#f97316"), s => s.CpuTemp));
        Chart("CPU-Leistung", "W", "0", 10, new ChartSeries("Package", Color.Parse("#eab308"), s => s.CpuPower));
        Chart("CPU-Takt", "MHz", "0", 200, new ChartSeries("Ø", Color.Parse("#38bdf8"), s => s.CpuClock), new ChartSeries("max", Color.Parse("#64748b"), s => s.CpuClockMax));
        Chart("GPU-Temperatur", "°C", "0", 10, new ChartSeries("Kern", Color.Parse("#a78bfa"), s => s.GpuTemp), new ChartSeries("Hotspot", Color.Parse("#f472b6"), s => s.GpuHotspot));
        Chart("GPU-Leistung", "W", "0", 10, new ChartSeries("GPU", Color.Parse("#4ade80"), s => s.GpuPower));
        var load = Chart("Auslastung", "%", "0", 10, new ChartSeries("CPU", Color.Parse("#60a5fa"), s => s.CpuLoad), new ChartSeries("GPU", Color.Parse("#4ade80"), s => s.GpuLoad), new ChartSeries("RAM", Color.Parse("#c084fc"), s => s.RamLoad));
        load.FixedMin = 0; load.FixedMax = 100;
        Grid.SetRow(charts, 1);
        grid.Children.Add(charts);

        var logCard = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 6 };
        logCard.Children.Add(Label("Protokoll", 12, Palette.Muted, FontWeight.SemiBold));
        Grid.SetRow(_logSmall, 1);
        logCard.Children.Add(_logSmall);
        Grid.SetRow(logCard, 2);
        grid.Children.Add(logCard);
        return grid;
    }

    private Control BuildSensorsPage()
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 12 };
        var head = new StackPanel
        {
            Children =
            {
                Label("Sensoren", 20, Palette.Text, FontWeight.SemiBold),
                Label("Alle von der Hardware gemeldeten Werte. Min / Max werden beim Start eines Tests zurückgesetzt.", 12.5),
            },
        };
        grid.Children.Add(head);
        var sv = new ScrollViewer { Content = _sensorTable, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var card = Card(sv, new Thickness(12));
        Grid.SetRow(card, 1);
        grid.Children.Add(card);
        return grid;
    }

    private Control BuildLogPage()
    {
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 12 };
        grid.Children.Add(new StackPanel
        {
            Children =
            {
                Label("Protokoll", 20, Palette.Text, FontWeight.SemiBold),
                Label("Vollständiges Protokoll der aktuellen Sitzung (alle Tests seit Programmstart).", 12.5),
            },
        });
        Grid.SetRow(_logFull, 1);
        grid.Children.Add(_logFull);
        return grid;
    }

    // =====================================================================  test settings pages

    private void BuildSettingsPages()
    {
        int lp = Topology.LogicalCount;

        // ---- System ----
        var (ram, _) = SystemInfo.Memory();
        var sys = new Grid { ColumnDefinitions = new ColumnDefinitions("150,*"), Margin = new Thickness(0, 12, 0, 0), RowSpacing = 4 };
        int row = 0;
        void Info(string k, string v)
        {
            sys.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var a = Label(k, 12.5); var b = Label(v, 12.5, Palette.Text);
            Grid.SetRow(a, row); Grid.SetRow(b, row); Grid.SetColumn(b, 1);
            sys.Children.Add(a); sys.Children.Add(b);
            row++;
        }
        Info("Prozessor", $"{SystemInfo.CpuName}  ({Topology.PhysicalCount} Kerne / {lp} Threads)");
        Info("Befehlssätze", SystemInfo.InstructionSets);
        var modules = SystemInfo.MemoryModules();
        Info("Arbeitsspeicher", SystemInfo.FormatBytes(ram) + (modules.Count > 0 ? "\n" + string.Join("\n", modules) : ""));
        foreach (var g in SystemInfo.Gpus) Info("Grafikkarte", $"{g.Name}  ({SystemInfo.FormatBytes(g.DedicatedVideoMemory)})");
        Info("Mainboard", SystemInfo.Mainboard);
        Info("Betriebssystem", SystemInfo.OsName);
        var sysPanel = new StackPanel { Children = { Label("System", 20, Palette.Text, FontWeight.SemiBold), sys } };
        if (_hub.Hint != null)
            sysPanel.Children.Add(new Border { Background = Palette.B("#3a2a10"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), Margin = new Thickness(0, 10, 0, 0), Child = Label(_hub.Hint, 12, Palette.Orange) });
        _settings[Page.System] = sysPanel;

        // ---- CPU ----
        _cpuKernel = Combo(Kernels.Select(CpuKernels.DisplayName));
        _cpuDataset = Combo(new[] { "Klein – maximale Hitze (Register)", "Mittel – Cache-Last (L2/L3)", "Groß – mit Speichercontroller (RAM)" });
        _cpuPattern = Combo(new[] { "Konstant – Dauerlast", "Variabel – Lastwechsel (prüft Spannungsregler)", "Kern-Zyklus – Kerne einzeln testen" });
        _cpuThreads = Number(1, lp * 2, lp);
        _cpuSecPerCore = Number(2, 600, 20);
        _cpuSmt = new CheckBox { Content = "SMT-Partner-Thread mitbelasten", IsChecked = false };
        _cpuPin = new CheckBox { Content = "Threads fest an Kerne binden", IsChecked = true };
        _settings[Page.Cpu] = SettingsCard("CPU-Stresstest",
            "Alle Threads rechnen deterministische Aufgaben und vergleichen jedes Ergebnis mit einer Referenz. Ein einziger Rechenfehler zeigt eine instabile CPU (Übertaktung, Undervolting, Curve Optimizer, zu wenig Spannung, Hitze). " +
            "Der Kern-Zyklus testet jeden Kern einzeln mit maximalem Boost-Takt – ideal, um instabile Kerne zu finden.",
            Field("Befehlssatz / Last", _cpuKernel, "AVX-512/AVX2 erzeugen die meiste Hitze und Stromaufnahme.", 330),
            Field("Datensatz", _cpuDataset, null, 330),
            Field("Lastprofil", _cpuPattern, null, 360),
            Field("Threads", _cpuThreads, $"Standard: alle {lp} logischen Prozessoren", 120),
            Field("Sekunden pro Kern", _cpuSecPerCore, "Nur für den Kern-Zyklus", 140),
            Field("Optionen", new StackPanel { Children = { _cpuPin, _cpuSmt } }, null, 280));

        // ---- RAM ----
        _ramPercent = Number(10, 95, 80, 5);
        _ramThreads = Number(1, lp * 2, lp);
        _settings[Page.Ram] = SettingsCard("Arbeitsspeicher-Test",
            "Belegt einen Großteil des freien RAMs und prüft ihn mit wechselnden Mustern (Zufall, inverse Muster, Adresstest, Walking Ones/Zeros, Schachbrett). " +
            "Findet defekte Module und instabile XMP-/EXPO-Profile oder RAM-Übertaktung. Für eine gründliche Prüfung mindestens 30–60 Minuten laufen lassen.",
            Field("Speichermenge (% des freien RAMs)", _ramPercent, "80 % ist ein guter Wert. Mehr kann Windows ausbremsen.", 230),
            Field("Threads", _ramThreads, null, 120));

        // ---- GPU ----
        var gpuNames = SystemInfo.Gpus.Select(g => $"{g.Name} ({SystemInfo.FormatBytes(g.DedicatedVideoMemory)})").ToList();
        if (gpuNames.Count == 0) gpuNames.Add("Keine Direct3D-11-Grafikkarte gefunden");
        _gpuAdapter = Combo(gpuNames);
        _gpuMode = Combo(new[] { "Rechenlast – GPU-Kern (Hitze, Takt, Spannung)", "VRAM – Grafikspeicher prüfen" });
        _gpuLoad = Number(10, 100, 100, 5);
        _gpuVram = Number(10, 95, 80, 5);
        _settings[Page.Gpu] = SettingsCard("Grafikkarten-Test",
            "Rechenlast: rund eine Million GPU-Threads rechnen parallel, jedes Ergebnis wird auf Fehler geprüft – findet instabile GPU-Übertaktung/Undervolting und Kühlprobleme. " +
            "VRAM: füllt den Grafikspeicher mit Mustern und prüft ihn (Speicher-OC, defekter VRAM). Ein Treiberabsturz wird ebenfalls als Fehler gewertet.",
            Field("Grafikkarte", _gpuAdapter, null, 330),
            Field("Testart", _gpuMode, null, 300),
            Field("GPU-Last (%)", _gpuLoad, "Weniger als 100 % für eine schonende Prüfung", 120),
            Field("VRAM-Menge (%)", _gpuVram, "Nur für den VRAM-Test", 120));

        // ---- Combined ----
        _combCpuKernel = Combo(Kernels.Select(CpuKernels.DisplayName));
        _combGpu = Combo(gpuNames);
        _combGpuLoad = Number(10, 100, 100, 5);
        _settings[Page.Combined] = SettingsCard("Kombi-Test (Netzteil)",
            "Belastet CPU und Grafikkarte gleichzeitig mit voller Last – die maximale Leistungsaufnahme des Systems. Prüft Netzteil, Kühlung und Gehäusebelüftung. " +
            "Schaltet sich der PC hier ab oder startet neu, ist meist das Netzteil zu schwach oder defekt.",
            Field("CPU-Last", _combCpuKernel, null, 330),
            Field("Grafikkarte", _combGpu, null, 330),
            Field("GPU-Last (%)", _combGpuLoad, null, 120));

        // ---- Disk ----
        _drives = DriveInfo.GetDrives().Where(d => d.IsReady && d.DriveType is DriveType.Fixed or DriveType.Removable).Select(d => d.Name).ToArray();
        if (!OperatingSystem.IsWindows()) _drives = new[] { Path.GetTempPath() };
        _diskDrive = Combo(_drives.Select(d =>
        {
            try { var di = new DriveInfo(d); return $"{d}  {di.VolumeLabel}  ({SystemInfo.FormatBytes(di.AvailableFreeSpace)} frei von {SystemInfo.FormatBytes(di.TotalSize)})"; }
            catch { return d; }
        }));
        _diskSize = Number(1, 256, 4);
        _settings[Page.Disk] = SettingsCard("Datenträger-Test",
            "Schreibt eine Testdatei mit prüfbaren Daten am Windows-Cache vorbei, liest sie zurück und vergleicht jeden Block. Misst dabei die sequenzielle Schreib-/Lesegeschwindigkeit. " +
            "Die Testdatei wird anschließend automatisch gelöscht. Hinweis: Viele Durchläufe bedeuten viele Schreibzugriffe auf die SSD.",
            Field("Laufwerk", _diskDrive, null, 420),
            Field("Größe der Testdatei (GB)", _diskSize, "Größer als der SSD-Cache = realistischere Werte", 180));

        // ---- Benchmark ----
        _benchResult = Label("Noch kein Ergebnis – oben rechts auf Start klicken (Dauer ca. 40 Sekunden).", 13, Palette.Text);
        _settings[Page.Benchmark] = SettingsCard("CPU-Benchmark",
            "Misst die Rechenleistung mit einem und mit allen Threads (Gleitkomma mit AVX/FMA und Integer) und berechnet daraus eine Punktzahl. " +
            "Gut, um gleiche Systeme zu vergleichen oder um zu prüfen, ob eine CPU ihre volle Leistung bringt (z. B. Drosselung durch Hitze oder falsche BIOS-Limits).",
            new Border { Child = _benchResult, Margin = new Thickness(0, 0, 0, 4), MinWidth = 600 });
    }

    // =====================================================================  control panel (right)

    private Control BuildControlPanel()
    {
        var s = new StackPanel { Spacing = 12, Margin = new Thickness(9, 18, 18, 18) };

        // ---- start / stop ----
        _testName = Label("CPU-Stresstest", 16, Palette.Text, FontWeight.SemiBold);
        _startBtn = new Button
        {
            Content = "START", FontSize = 20, FontWeight = FontWeight.Bold, Height = 58, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Background = Palette.GreenDark, Foreground = Brushes.White, CornerRadius = new CornerRadius(10),
        };
        _startBtn.Click += (_, _) => StartOrStop();
        _duration = Combo(Durations.Select(d => d.label), 2);
        _stopOnError = new CheckBox { Content = "Bei Fehler sofort stoppen", IsChecked = true };
        _cpuLimit = Number(60, 110, 95);
        _gpuLimit = Number(60, 110, 90);
        var limits = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        var cl = Field("CPU-Limit °C", _cpuLimit, "Test stoppt bei dieser CPU-Temperatur", double.NaN);
        var gl = Field("GPU-Limit °C", _gpuLimit, "Test stoppt bei dieser GPU-Temperatur", double.NaN);
        ((StackPanel)cl).Margin = new Thickness(0); ((StackPanel)gl).Margin = new Thickness(0);
        Grid.SetColumn(gl, 2);
        limits.Children.Add(cl); limits.Children.Add(gl);
        var dur = Field("Dauer", _duration, null, double.NaN);
        ((StackPanel)dur).Margin = new Thickness(0);
        _controlInputs = new StackPanel { Spacing = 10, Children = { dur, limits, _stopOnError } };

        s.Children.Add(Card(new StackPanel { Spacing = 12, Children = { _testName, _startBtn, _controlInputs } }));

        // ---- status ----
        _state = Label("Bereit", 15, Palette.Text, FontWeight.SemiBold);
        _time = Label("–", 12.5);
        _progress = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Height = 6, Foreground = Palette.Accent, Background = Palette.Input };
        _errors = new TextBlock { Text = "0", FontSize = 34, FontWeight = FontWeight.Bold, Foreground = Palette.Green };
        _live = Label("", 12, Palette.Text);
        s.Children.Add(Card(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                Label("STATUS", 10.5, Palette.Muted, FontWeight.SemiBold), _state, _time, _progress,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 0), Children = { _errors, new TextBlock { Text = "Fehler", VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Muted, FontSize = 13 } } },
                _live,
            },
        }));

        // ---- live sensor summary ----
        var sum = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), RowSpacing = 3 };
        int r = 0;
        void Row(string key, string label)
        {
            sum.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var a = Label(label, 12.5); var b = new TextBlock { Text = "–", FontSize = 12.5, Foreground = Palette.Text, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetRow(a, r); Grid.SetRow(b, r); Grid.SetColumn(b, 1);
            sum.Children.Add(a); sum.Children.Add(b);
            _summary[key] = b; r++;
        }
        Row("cpuT", "CPU-Temperatur"); Row("cpuP", "CPU-Leistung"); Row("cpuC", "CPU-Takt Ø / max"); Row("cpuV", "CPU-Spannung");
        Row("gpuT", "GPU-Temperatur / Hotspot"); Row("gpuP", "GPU-Leistung"); Row("gpuL", "GPU-Last / Takt"); Row("ram", "RAM belegt");
        var sensorCard = new StackPanel { Spacing = 8, Children = { Label("LIVE-WERTE", 10.5, Palette.Muted, FontWeight.SemiBold), sum } };
        if (_hub.Hint != null) sensorCard.Children.Add(Label(_hub.Hint, 11.5, Palette.Orange));
        s.Children.Add(Card(sensorCard));

        // ---- report ----
        _customer = new TextBox { Watermark = "Kunde / Auftragsnummer", Background = Palette.Input };
        _notes = new TextBox { Watermark = "Notizen (optional)", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 64, Background = Palette.Input };
        _autoReport = new CheckBox { Content = "Bericht nach Testende speichern", IsChecked = true };
        var reportBtn = new Button { Content = "Bericht erstellen & öffnen", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        reportBtn.Click += (_, _) => CreateReport(open: true);
        var folderBtn = new Button { Content = "Berichtsordner öffnen", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        folderBtn.Click += (_, _) => { Directory.CreateDirectory(Report.DefaultFolder); Open(Report.DefaultFolder); };
        _reportInfo = Label("", 11.5);
        s.Children.Add(Card(new StackPanel { Spacing = 8, Children = { Label("KUNDENBERICHT", 10.5, Palette.Muted, FontWeight.SemiBold), _customer, _notes, _autoReport, reportBtn, folderBtn, _reportInfo } }));

        return new Border { Background = Palette.Bg, Child = new ScrollViewer { Content = s } };
    }

    // =====================================================================  navigation

    public void SelectPage(Page p)
    {
        _page = p;
        foreach (var (k, b) in _nav)
        {
            bool sel = k == p;
            b.Background = sel ? Palette.NavSel : Brushes.Transparent;
            b.BorderBrush = sel ? Palette.Accent : Brushes.Transparent;
        }
        if (p is Page.Sensors) _content.Content = _sensorsPage;
        else if (p is Page.Log) _content.Content = _logPage;
        else
        {
            _settingsHost.Content = _settings[p];
            _content.Content = _shell;
            if (p != Page.System && _session?.IsRunning != true) _testPage = p;
        }
        UpdateControls();
    }

    private static string TestTitle(Page p) => p switch
    {
        Page.Cpu => "CPU-Stresstest",
        Page.Ram => "Arbeitsspeicher-Test",
        Page.Gpu => "Grafikkarten-Test",
        Page.Combined => "Kombi-Test (CPU + GPU)",
        Page.Disk => "Datenträger-Test",
        Page.Benchmark => "CPU-Benchmark",
        _ => "Test",
    };

    // =====================================================================  run

    private CpuStressTest CpuFromUi(ComboBox kernel) => new()
    {
        Kernel = Kernels[Math.Max(0, kernel.SelectedIndex)],
        Dataset = (CpuDataset)Math.Max(0, _cpuDataset.SelectedIndex),
        Pattern = (CpuLoadPattern)Math.Max(0, _cpuPattern.SelectedIndex),
        Threads = Int(_cpuThreads),
        SecondsPerCore = Int(_cpuSecPerCore),
        CycleUseSmt = _cpuSmt.IsChecked == true,
        PinThreads = _cpuPin.IsChecked == true,
    };

    private GpuStressTest? GpuFromUi(ComboBox adapter, GpuTestMode mode, int load, int vram)
    {
        if (SystemInfo.Gpus.Count == 0) return null;
        var g = SystemInfo.Gpus[Math.Clamp(adapter.SelectedIndex, 0, SystemInfo.Gpus.Count - 1)];
        return new GpuStressTest { AdapterIndex = g.Index, AdapterName = g.Name, Mode = mode, LoadPercent = load, VramPercent = vram };
    }

    private StressTest[]? BuildTests(Page p)
    {
        switch (p)
        {
            case Page.Cpu: return new StressTest[] { CpuFromUi(_cpuKernel) };
            case Page.Ram: return new StressTest[] { new RamStressTest { PercentOfFree = Int(_ramPercent), Threads = Int(_ramThreads) } };
            case Page.Gpu:
                {
                    var g = GpuFromUi(_gpuAdapter, _gpuMode.SelectedIndex == 1 ? GpuTestMode.Vram : GpuTestMode.Compute, Int(_gpuLoad), Int(_gpuVram));
                    return g == null ? null : new StressTest[] { g };
                }
            case Page.Combined:
                {
                    var cpu = new CpuStressTest { Kernel = Kernels[Math.Max(0, _combCpuKernel.SelectedIndex)] };
                    var g = GpuFromUi(_combGpu, GpuTestMode.Compute, Int(_combGpuLoad), 80);
                    return g == null ? new StressTest[] { cpu } : new StressTest[] { cpu, g };
                }
            case Page.Disk:
                if (_drives.Length == 0) return null;
                return new StressTest[] { new DiskStressTest { Drive = _drives[Math.Max(0, _diskDrive.SelectedIndex)], SizeGb = Int(_diskSize) } };
            case Page.Benchmark: return new StressTest[] { new CpuBenchmark() };
            default: return null;
        }
    }

    public void StartOrStop()
    {
        if (_session?.IsRunning == true)
        {
            _session.Stop("Test manuell gestoppt.");
            _state.Text = "Wird gestoppt …";
            return;
        }
        var tests = BuildTests(_testPage);
        if (tests == null)
        {
            _state.Text = "Dieser Test ist auf diesem System nicht verfügbar.";
            return;
        }
        bool bench = _testPage == Page.Benchmark;
        var session = new TestSession(TestTitle(_testPage), tests)
        {
            Duration = bench ? null : Durations[Math.Max(0, _duration.SelectedIndex)].dur,
            StopOnError = _stopOnError.IsChecked == true,
            CpuTempLimit = Int(_cpuLimit),
            GpuTempLimit = Int(_gpuLimit),
        };
        _session = session;
        _logSmall.Text = "";
        _reportInfo.Text = "";
        _ = RunSessionAsync(session);
        UpdateControls();
        Tick(force: true);
    }

    private async Task RunSessionAsync(TestSession s)
    {
        try { await Task.Run(() => s.RunAsync(_hub)); }
        catch (Exception ex) { s.Log("Unerwarteter Fehler: " + ex.Message); }
        Dispatcher.UIThread.Post(() => Finished(s));
    }

    private void Finished(TestSession s)
    {
        Tick(force: true);
        if (s.Tests.OfType<CpuBenchmark>().FirstOrDefault() is { } b && b.Results.Count > 0)
            _benchResult.Text = string.Join("\n", b.ReportLines());
        if (_autoReport.IsChecked == true && s.Result != SessionResult.Crashed) CreateReport(open: false);
        UpdateControls();
    }

    private void CreateReport(bool open)
    {
        if (_session == null) { _reportInfo.Text = "Bitte zuerst einen Test durchführen."; return; }
        try
        {
            string path = Report.Save(_session, _hub, _customer.Text ?? "", _notes.Text ?? "");
            _reportInfo.Text = "Gespeichert: " + path;
            if (open) Open(path);
        }
        catch (Exception ex) { _reportInfo.Text = "Bericht konnte nicht gespeichert werden: " + ex.Message; }
    }

    private static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    private void UpdateControls()
    {
        bool running = _session?.IsRunning == true;
        _testName.Text = running ? _session!.Title : TestTitle(_testPage);
        _startBtn.Content = running ? "STOPP" : "START";
        _startBtn.Background = running ? Palette.RedDark : Palette.GreenDark;
        _controlInputs.IsEnabled = !running;
        foreach (var (p, c) in _settings) c.IsEnabled = !running || p == Page.System;
        _duration.IsEnabled = !running && _testPage != Page.Benchmark;
    }

    // =====================================================================  periodic UI refresh

    public void Tick(bool force = false)
    {
        _tick++;
        var s = _session;

        if (s != null)
        {
            var lines = s.DrainLog();
            if (lines.Count > 0)
            {
                AppendLog(_logSmall, lines, 400);
                AppendLog(_logFull, lines, 20000);
            }

            long errors = s.ErrorCount;
            _errors.Text = errors.ToString();
            _errors.Foreground = errors > 0 ? Palette.Red : Palette.Green;
            _live.Text = string.Join("\n", s.Tests.Select(t => $"{t.Name}: {t.LiveStatus}"));
            if (s.IsRunning)
            {
                _state.Text = "Test läuft";
                _state.Foreground = Palette.Accent;
                if (s.Duration is TimeSpan d)
                {
                    _time.Text = $"{TestSession.Format(s.Elapsed)} von {TestSession.Format(d)} · noch {TestSession.Format(d - s.Elapsed > TimeSpan.Zero ? d - s.Elapsed : TimeSpan.Zero)}";
                    _progress.Value = Math.Clamp(s.Elapsed / d, 0, 1);
                }
                else
                {
                    _time.Text = $"{TestSession.Format(s.Elapsed)} · unbegrenzt";
                    _progress.Value = 0;
                }
            }
            else
            {
                _state.Text = s.ResultText;
                _state.Foreground = s.Result switch
                {
                    SessionResult.Passed or SessionResult.PassedManualStop => Palette.Green,
                    SessionResult.Failed or SessionResult.Crashed => Palette.Red,
                    _ => Palette.Orange,
                };
                _time.Text = $"{s.StartTime:HH:mm} – {s.EndTime:HH:mm} Uhr · Dauer {TestSession.Format(s.Elapsed)}";
                _progress.Value = s.Result == SessionResult.Passed ? 1 : _progress.Value;
                if (s.Result != SessionResult.Running) UpdateControls();
            }
        }

        if (force || _tick % 2 == 0)
        {
            var latest = _hub.Latest;
            if (latest != null) UpdateSummary(latest);
            TimeSpan window = TimeSpan.FromMinutes(5);
            if (s != null && s.IsRunning) window = TimeSpan.FromSeconds(Math.Clamp(s.Elapsed.TotalSeconds + 30, 120, 3600));
            if (_content.Content == _shell)
            {
                var data = _hub.History(window);
                foreach (var c in _charts) c.SetData(data, window);
            }
            if (_content.Content == _sensorsPage) _sensorTable.Update(_hub.Stats());
        }
    }

    private static void AppendLog(TextBox box, List<string> lines, int maxLines)
    {
        var text = (box.Text ?? "") + string.Join("\n", lines) + "\n";
        int count = 0;
        for (int i = text.Length - 1; i >= 0; i--)
        {
            if (text[i] == '\n' && ++count > maxLines) { text = text[(i + 1)..]; break; }
        }
        box.Text = text;
        box.CaretIndex = text.Length;
    }

    private void UpdateSummary(SensorSnapshot s)
    {
        static string F(double? v, string unit, string fmt = "0") => v is double d ? $"{d.ToString(fmt, System.Globalization.CultureInfo.InvariantCulture)} {unit}" : "–";
        _summary["cpuT"].Text = F(s.CpuTemp, "°C");
        _summary["cpuT"].Foreground = s.CpuTemp >= Int(_cpuLimit) - 5 ? Palette.Red : s.CpuTemp >= 85 ? Palette.Orange : Palette.Text;
        _summary["cpuP"].Text = F(s.CpuPower, "W");
        _summary["cpuC"].Text = s.CpuClock is double c ? $"{c:0} / {s.CpuClockMax:0} MHz" : "–";
        _summary["cpuV"].Text = F(s.CpuVcore, "V", "0.000");
        _summary["gpuT"].Text = s.GpuTemp is double gt ? $"{gt:0}{(s.GpuHotspot is double hs ? $" / {hs:0}" : "")} °C" : "–";
        _summary["gpuT"].Foreground = s.GpuTemp >= Int(_gpuLimit) - 5 ? Palette.Red : s.GpuTemp >= 83 ? Palette.Orange : Palette.Text;
        _summary["gpuP"].Text = F(s.GpuPower, "W");
        _summary["gpuL"].Text = s.GpuLoad is double gl ? $"{gl:0} %{(s.GpuClock is double gc ? $" / {gc:0} MHz" : "")}" : "–";
        _summary["ram"].Text = s.RamLoad is double rl ? $"{rl:0} %{(s.RamUsedGb is double ru ? $" ({ru:0.0} GB)" : "")}" : "–";
    }
}

/// <summary>Sensor list grouped by hardware with current / min / avg / max.</summary>
public sealed class SensorTable : StackPanel
{
    private readonly Dictionary<string, (TextBlock cur, TextBlock min, TextBlock avg, TextBlock max)> _rows = new();
    private int _count = -1;

    private static readonly string[] TypeOrder = { "Temperature", "Power", "Clock", "Voltage", "Load", "Fan", "Current", "Control", "Data", "SmallData", "Throughput", "Level", "Factor", "Energy", "Frequency" };
    private static readonly Dictionary<string, string> TypeNames = new()
    {
        ["Temperature"] = "Temperatur", ["Power"] = "Leistung", ["Clock"] = "Takt", ["Voltage"] = "Spannung", ["Load"] = "Auslastung",
        ["Fan"] = "Lüfter", ["Current"] = "Strom", ["Control"] = "Lüftersteuerung", ["Data"] = "Daten", ["SmallData"] = "Daten",
        ["Throughput"] = "Durchsatz", ["Level"] = "Füllstand", ["Factor"] = "Faktor", ["Energy"] = "Energie", ["Frequency"] = "Frequenz",
    };

    public SensorTable() { Spacing = 2; }

    private static string Fmt(double v, string unit) => (unit switch
    {
        "V" => v.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture),
        "MHz" or "U/min" or "B/s" => v.ToString("0", System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture),
    }) + " " + unit;

    public void Update(List<SensorStats> stats)
    {
        if (stats.Count != _count) Rebuild(stats);
        foreach (var s in stats)
        {
            if (!_rows.TryGetValue(s.Last.Key, out var r)) continue;
            r.cur.Text = Fmt(s.Last.Value, s.Last.Unit);
            r.min.Text = Fmt(s.Min, s.Last.Unit);
            r.avg.Text = Fmt(s.Avg, s.Last.Unit);
            r.max.Text = Fmt(s.Max, s.Last.Unit);
        }
    }

    private void Rebuild(List<SensorStats> stats)
    {
        _count = stats.Count;
        Children.Clear();
        _rows.Clear();
        if (stats.Count == 0)
        {
            Children.Add(new TextBlock { Text = "Noch keine Sensordaten.", Foreground = Palette.Muted, Margin = new Thickness(8) });
            return;
        }
        Grid NewRow(bool header = false) => new() { ColumnDefinitions = new ColumnDefinitions("*,110,110,110,110"), Margin = new Thickness(8, header ? 2 : 0) };
        var head = NewRow(true);
        string[] titles = { "Sensor", "Aktuell", "Min", "Ø", "Max" };
        for (int i = 0; i < titles.Length; i++)
        {
            var t = new TextBlock { Text = titles[i], Foreground = Palette.Muted, FontSize = 11.5, FontWeight = FontWeight.SemiBold, HorizontalAlignment = i == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right };
            Grid.SetColumn(t, i); head.Children.Add(t);
        }
        Children.Add(head);

        foreach (var hw in stats.GroupBy(s => (s.Last.Kind, s.Last.Hardware)).OrderBy(g => g.Key.Kind).ThenBy(g => g.Key.Hardware))
        {
            Children.Add(new TextBlock { Text = hw.Key.Hardware, FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text, Margin = new Thickness(8, 14, 0, 4) });
            foreach (var type in hw.GroupBy(s => s.Last.Type).OrderBy(g => Array.IndexOf(TypeOrder, g.Key) is var i && i < 0 ? 99 : i))
            {
                Children.Add(new TextBlock { Text = TypeNames.GetValueOrDefault(type.Key, type.Key), FontSize = 11, Foreground = Palette.Accent, Margin = new Thickness(8, 6, 0, 2) });
                foreach (var s in type.OrderBy(x => x.Last.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var row = NewRow();
                    var name = new TextBlock { Text = s.Last.Name, Foreground = Palette.Text, FontSize = 12.5, Margin = new Thickness(10, 0, 0, 0) };
                    TextBlock V(int col, bool bold = false)
                    {
                        var t = new TextBlock { FontSize = 12.5, Foreground = bold ? Palette.Text : Palette.Muted, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, HorizontalAlignment = HorizontalAlignment.Right };
                        Grid.SetColumn(t, col); row.Children.Add(t); return t;
                    }
                    row.Children.Add(name);
                    _rows[s.Last.Key] = (V(1, true), V(2), V(3), V(4));
                    Children.Add(row);
                }
            }
        }
    }
}
