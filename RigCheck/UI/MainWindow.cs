using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using RigCheck.Core;
using RigCheck.Core.Hardware;
using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;
using RigCheck.Remote;
using RigCheck.Core.Checks;

namespace RigCheck.UI;

internal static class Palette
{
    public static readonly IBrush Bg = B("#0f1115"), Side = B("#14171d"), Card = B("#1a1e26"), Line = B("#272c36"),
        Text = B("#e6e8eb"), Muted = B("#8b93a1"), Accent = B("#3b82f6"), Green = B("#22c55e"), GreenDark = B("#16a34a"),
        Red = B("#ef4444"), RedDark = B("#dc2626"), Orange = B("#f59e0b"), NavSel = B("#242a36"), Input = B("#12151b");
    public static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));
}

public enum Page { Complete, System, Drivers, Cpu, Ram, Gpu, Combined, Disk, Benchmark, Sensors, Log }

public sealed class MainWindow : Window
{
    private readonly SensorHub _hub;
    private TestRun? _run;
    private readonly AppSettings _cfg = AppSettings.Load();
    private Page _page;
    private Page _testPage = Page.Complete;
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
    private TextBlock _testName = null!, _state = null!, _step = null!, _time = null!, _errors = null!, _live = null!, _reportInfo = null!, _folderText = null!;
    private TextBox _technician = null!;
    private CheckBox _keepHtml = null!;
    private Control _durationField = null!;
    private ProgressBar _progress = null!;
    private TextBox _customer = null!, _notes = null!;
    private readonly Dictionary<string, TextBlock> _summary = new();
    private TextBlock _perfCpu = null!, _perfGpu = null!, _perfBottleneck = null!;
    private Control _controlInputs = null!;

    // remote monitoring (RigCheck Hub)
    private HubClient? _hubClient;
    private volatile string _customerText = "";
    private CheckBox _hubEnabled = null!;
    private TextBox _hubUrl = null!, _hubToken = null!, _pcName = null!;
    private TextBlock _hubState = null!;
    private volatile HubCaps? _caps;

    // system check / assessment
    private Control _systemPage = null!;
    private Control? _driversPage;
    private StackPanel _checkList = null!;
    private TextBlock _checkInfo = null!;
    private Button _checkButton = null!;
    private StackPanel _findingsPanel = null!;
    private string? _findingsShownFor;
    private readonly List<Control> _singleNav = new();
    private uint _execState;

    // test settings controls
    private ComboBox _cpuKernel = null!, _cpuDataset = null!, _cpuPattern = null!;
    private NumericUpDown _cpuThreads = null!, _cpuSecPerCore = null!;
    private CheckBox _cpuSmt = null!, _cpuPin = null!;
    private NumericUpDown _ramPercent = null!, _ramThreads = null!;
    private ComboBox _gpuAdapter = null!, _gpuMode = null!;
    private NumericUpDown _gpuLoad = null!, _gpuVram = null!;
    private ComboBox _combCpuKernel = null!, _combGpu = null!, _combMode = null!, _benchMode = null!;
    private ComboBox _checkPreset = null!, _checkGpu = null!;
    private CheckBox _checkContinue = null!;
    private TextBlock _checkTotal = null!;
    private bool _checkPresetUpdating;
    private readonly List<(CheckStepInfo info, CheckBox on, NumericUpDown? min, TextBlock status)> _checkRows = new();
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
        CompleteCheck.CinebenchPath = _cfg.CinebenchPath;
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

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions($"230,*,8,{Math.Clamp(_cfg.RightWidth, 280, 600).ToString(System.Globalization.CultureInfo.InvariantCulture)}") };
        var side = BuildSidebar();
        root.Children.Add(side);

        _shell = BuildShell();
        _sensorsPage = BuildSensorsPage();
        _logPage = BuildLogPage();
        BuildSettingsPages();
        var main = new Border { Padding = new Thickness(18, 18, 1, 18), Child = _content };
        Grid.SetColumn(main, 1);
        root.Children.Add(main);

        // drag the line between the main area and the right column to change its width
        var vSplit = new GridSplitter { ResizeDirection = GridResizeDirection.Columns, Background = Brushes.Transparent, Width = 8 };
        vSplit.DragCompleted += (_, _) => { _cfg.RightWidth = root.ColumnDefinitions[3].ActualWidth; _cfg.Save(); };
        Grid.SetColumn(vSplit, 2);
        root.Children.Add(vSplit);
        root.ColumnDefinitions[3].MinWidth = 280;
        root.ColumnDefinitions[3].MaxWidth = 600;

        var panel = BuildControlPanel();
        Grid.SetColumn(panel, 3);
        root.Children.Add(panel);

        Content = root;
        SelectPage(Page.Complete);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _timer.Tick += (_, _) => Tick();
        if (startTimer) _timer.Start();
        // smooth scrolling of the live charts (only redraws, no new data)
        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _animTimer.Tick += (_, _) =>
        {
            if (_cfg.ChartRange == "run" || _content.Content != _shell || WindowState == WindowState.Minimized) return;
            foreach (var c in _charts) if (c.IsVisible) c.InvalidateVisual();
        };
        if (startTimer) _animTimer.Start();
        Tick(force: true);

        Closing += (_, e) =>
        {
            if (_run?.IsRunning == true) _run.Stop();
            _cfg.Technician = _technician.Text ?? "";
            _cfg.Save();
            _timer.Stop();
            _animTimer.Stop();
        };
        Closed += (_, _) => { _hubClient?.Dispose(); _hub.Dispose(); };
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
        bool single = false;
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
            if (single) { _singleNav.Add(b); b.IsVisible = _cfg.ShowSingleTests; }
            stack.Children.Add(b);
        }

        Group("ALLES IN EINEM");
        Nav(Page.Complete, "Komplettcheck", "Alle Tests + PDF-Bericht");
        Nav(Page.System, "System & Prüfung", "Hardware, Konfiguration, SSD");
        Nav(Page.Drivers, "Treiber & Abstürze", "Treiber, Bluescreens erklärt");
        var toggle = new Button
        {
            Content = (_cfg.ShowSingleTests ? "▾" : "▸") + "  EINZELTESTS", FontSize = 10.5, FontWeight = FontWeight.SemiBold, Foreground = Palette.Muted,
            Background = Brushes.Transparent, Padding = new Thickness(0), Margin = new Thickness(22, 12, 0, 4), BorderThickness = new Thickness(0),
        };
        ToolTip.SetTip(toggle, "Einzelne Tests ein-/ausblenden");
        toggle.Click += (_, _) =>
        {
            _cfg.ShowSingleTests = !_cfg.ShowSingleTests;
            _cfg.Save();
            toggle.Content = (_cfg.ShowSingleTests ? "▾" : "▸") + "  EINZELTESTS";
            foreach (var c in _singleNav) c.IsVisible = _cfg.ShowSingleTests;
        };
        stack.Children.Add(toggle);
        single = true;
        Nav(Page.Cpu, "CPU", "Rechenfehler, Hitze, Kerne");
        Nav(Page.Ram, "Arbeitsspeicher", "RAM / XMP / EXPO");
        Nav(Page.Gpu, "Grafikkarte", "GPU-Kern & VRAM");
        Nav(Page.Combined, "Kombi-Tests", "CPU+GPU · CPU+RAM · alles");
        Nav(Page.Disk, "Datenträger", "SSD / HDD prüfen");
        Nav(Page.Benchmark, "Benchmark", "CPU- / GPU-Leistung messen");
        single = false;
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

    private DispatcherTimer _animTimer = null!;
    private UniformGrid _chartGrid = null!;
    private LineChart? _bigChart;
    private readonly List<(string key, ToggleButton btn)> _rangeButtons = new();
    private TextBlock _rangeCaption = null!;

    private Control BuildShell()
    {
        double logH = Math.Clamp(_cfg.LogHeight, 60, 900);
        var grid = new Grid { RowDefinitions = new RowDefinitions($"Auto,Auto,*,10,{logH.ToString(System.Globalization.CultureInfo.InvariantCulture)}") };
        grid.Children.Add(new Border { Margin = new Thickness(0, 0, 0, 10), Child = Card(_settingsHost, new Thickness(20, 16)) });

        // time range of the charts
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 0, 8) };
        bar.Children.Add(new TextBlock { Text = "Diagramme:", Foreground = Palette.Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
        foreach (var (key, label, tip) in new[]
        {
            ("live", "Live (30 s)", "Die letzten 30 Sekunden, laufen flüssig durch"),
            ("5min", "5 Minuten", "Die letzten 5 Minuten"),
            ("run", "Gesamter Test", "Der ganze laufende bzw. letzte Test – gut für den Langzeit-Verlauf"),
        })
        {
            var b = new ToggleButton { Content = label, FontSize = 12, Padding = new Thickness(12, 4), MinHeight = 0 };
            ToolTip.SetTip(b, tip);
            b.Click += (_, _) => SetChartRange(key);
            _rangeButtons.Add((key, b));
            bar.Children.Add(b);
        }
        _rangeCaption = new TextBlock { Foreground = Palette.Text, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        bar.Children.Add(_rangeCaption);
        bar.Children.Add(new TextBlock { Text = "· Maus drauf = Werte · Klick = groß", Foreground = Palette.Muted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) });
        Grid.SetRow(bar, 1);
        grid.Children.Add(bar);

        _chartGrid = new UniformGrid { Columns = 3, Rows = 2, MinHeight = 200 };
        LineChart Chart(string title, string unit, string fmt, double minRange, params ChartSeries[] s)
        {
            var c = new LineChart { Title = title, Unit = unit, Format = fmt, MinRange = minRange, Margin = new Thickness(0, 0, 10, 10) };
            ToolTip.SetTip(c, "Anklicken: groß anzeigen / zurück");
            c.Series.AddRange(s);
            c.Clicked += ToggleBigChart;
            _charts.Add(c);
            _chartGrid.Children.Add(c);
            return c;
        }
        Chart("CPU-Temperatur", "°C", "0", 10, new ChartSeries("CPU", Color.Parse("#f97316"), s => s.CpuTemp));
        Chart("CPU-Leistung", "W", "0", 10, new ChartSeries("Package", Color.Parse("#eab308"), s => s.CpuPower));
        Chart("CPU-Takt", "MHz", "0", 200, new ChartSeries("Ø", Color.Parse("#38bdf8"), s => s.CpuClock), new ChartSeries("max", Color.Parse("#64748b"), s => s.CpuClockMax));
        Chart("GPU-Temperatur", "°C", "0", 10, new ChartSeries("Kern", Color.Parse("#a78bfa"), s => s.GpuTemp), new ChartSeries("Hotspot", Color.Parse("#f472b6"), s => s.GpuHotspot));
        Chart("GPU-Leistung", "W", "0", 10, new ChartSeries("GPU", Color.Parse("#4ade80"), s => s.GpuPower));
        var load = Chart("Auslastung", "%", "0", 10, new ChartSeries("CPU", Color.Parse("#60a5fa"), s => s.CpuLoad), new ChartSeries("GPU", Color.Parse("#4ade80"), s => s.GpuLoad), new ChartSeries("RAM", Color.Parse("#c084fc"), s => s.RamLoad));
        load.FixedMin = 0; load.FixedMax = 100;
        Grid.SetRow(_chartGrid, 2);
        grid.Children.Add(_chartGrid);

        // drag the line between charts and log to change the log height
        var hSplit = new GridSplitter { ResizeDirection = GridResizeDirection.Rows, Background = Brushes.Transparent, Height = 10 };
        ToolTip.SetTip(hSplit, "Ziehen, um das Protokoll größer oder kleiner zu machen");
        hSplit.DragCompleted += (_, _) => { _cfg.LogHeight = grid.RowDefinitions[4].ActualHeight; _cfg.Save(); };
        Grid.SetRow(hSplit, 3);
        grid.Children.Add(hSplit);
        grid.RowDefinitions[4].MinHeight = 60;
        grid.RowDefinitions[2].MinHeight = 160;

        var logCard = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 6 };
        logCard.Children.Add(Label("Protokoll", 12, Palette.Muted, FontWeight.SemiBold));
        Grid.SetRow(_logSmall, 1);
        logCard.Children.Add(_logSmall);
        Grid.SetRow(logCard, 4);
        grid.Children.Add(logCard);
        UpdateRangeButtons();
        return grid;
    }

    public void SetChartRange(string key)
    {
        _cfg.ChartRange = key;
        _cfg.Save();
        UpdateRangeButtons();
        Tick(force: true);
    }

    private void UpdateRangeButtons()
    {
        foreach (var (key, btn) in _rangeButtons) btn.IsChecked = key == _cfg.ChartRange;
    }

    public void EnlargeChart(int index) => ToggleBigChart(_charts[index]);

    /// <summary>Shows the crosshair of chart <paramref name="index"/> at a relative position (screenshots).</summary>
    public void HoverChart(int index, double fx, double fy)
    {
        var c = _charts[index];
        c.ShowCursorAt(new Point(fx * c.Bounds.Width, fy * c.Bounds.Height));
    }

    /// <summary>Click on a chart: show it alone in the whole chart area; click again: back to all six.</summary>
    private void ToggleBigChart(LineChart c)
    {
        _bigChart = _bigChart == c ? null : c;
        foreach (var x in _charts) x.IsVisible = _bigChart == null || x == _bigChart;
        _chartGrid.Columns = _bigChart == null ? 3 : 1;
        _chartGrid.Rows = _bigChart == null ? 2 : 1;
    }

    private void UpdateCharts(TestRun? run)
    {
        static string Clock(DateTime t) => t.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        switch (_cfg.ChartRange)
        {
            case "run":
                if (run != null)
                {
                    // the running test, otherwise the last one; 30 s before the start as reference (idle values, shaded)
                    var start = run.StartTime.AddSeconds(-30);
                    var end = run.EndTime ?? DateTime.Now;
                    var data = _hub.HistorySince(start).Where(d => d.Time <= end.AddSeconds(1)).ToArray();
                    var steps = run.IsCompleteCheck
                        ? run.Steps.Select((st, i) => (st, i)).Where(x => x.st.Session != null).Select(x => (x.st.Session!.StartTime, (x.i + 1).ToString(), x.st.Name)).ToList()
                        : new List<(DateTime, string, string)>();
                    var ctx = new ChartContext(run.StartTime, steps);
                    foreach (var c in _charts) c.SetRange(data, start, end, ctx);
                    _rangeCaption.Text = $"{run.Title}: {Clock(run.StartTime)} – {(run.IsRunning ? "jetzt" : Clock(end))} ({TestSession.Format(run.Elapsed)}{(run.IsRunning ? ", läuft" : "")})";
                }
                else
                {
                    var data = _hub.History(SensorHub.MaxHistory);
                    var start = data.Length > 0 ? data[0].Time : DateTime.Now;
                    foreach (var c in _charts) c.SetRange(data, start, data.Length > 0 ? data[^1].Time : DateTime.Now);
                    _rangeCaption.Text = $"Noch kein Test – alles seit Programmstart ({Clock(start)} – jetzt)";
                }
                break;
            case "5min":
            {
                var data = _hub.History(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(5));
                foreach (var c in _charts) c.SetLive(data, TimeSpan.FromMinutes(5));
                _rangeCaption.Text = $"Letzte 5 Minuten ({Clock(DateTime.Now.AddMinutes(-5))} – jetzt)";
                break;
            }
            default:
            {
                var data = _hub.History(TimeSpan.FromSeconds(35));
                foreach (var c in _charts) c.SetLive(data, TimeSpan.FromSeconds(30));
                _rangeCaption.Text = "Letzte 30 Sekunden";
                break;
            }
        }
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
        var bios = SystemInfo.Bios;
        Info("Mainboard", bios.Board);
        Info("BIOS", bios.Version == null ? "unbekannt"
            : $"Version {bios.Version}{(bios.Date is DateTime bd ? $" vom {bd:dd.MM.yyyy}" : "")}{(bios.AgeText.Length > 0 ? $"  ({bios.AgeText})" : "")}{(bios.BiosVendor != null ? " · " + bios.BiosVendor : "")}");
        var biosSearch = new Button { Content = "Nach neuerem BIOS suchen (Herstellerseite)", Padding = new Thickness(10, 3), FontSize = 12, Margin = new Thickness(0, 2, 0, 4) };
        ToolTip.SetTip(biosSearch, "Öffnet die Suche nach BIOS-Downloads für dieses Mainboard auf der Seite des Herstellers – dort die neueste Version mit der installierten vergleichen.");
        biosSearch.Click += (_, _) => Open(bios.SearchUrl);
        if (bios.BoardVendor != null)
        {
            sys.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Grid.SetRow(biosSearch, row); Grid.SetColumn(biosSearch, 1); sys.Children.Add(biosSearch); row++;
        }
        Info("Betriebssystem", SystemInfo.OsName);
        var sysPanel = new StackPanel { Children = { Label("System", 20, Palette.Text, FontWeight.SemiBold), sys } };
        if (_hub.Hint != null)
            sysPanel.Children.Add(new Border { Background = Palette.B("#3a2a10"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6), Margin = new Thickness(0, 10, 0, 0), Child = Label(_hub.Hint, 12, Palette.Orange) });
        _settings[Page.System] = new Panel();
        _systemPage = BuildSystemPage(sysPanel);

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
        _gpuMode = Combo(new[] { "Rechenlast – GPU-Kern (Hitze, Takt, Spannung)", "VRAM – Grafikspeicher prüfen", "3D-Rendering – wie ein Spiel, mit Bildfehler-Prüfung" });
        _gpuLoad = Number(10, 100, 100, 5);
        _gpuVram = Number(10, 95, 80, 5);
        _settings[Page.Gpu] = SettingsCard("Grafikkarten-Test",
            "Rechenlast: rund eine Million GPU-Threads rechnen parallel, jedes Ergebnis wird auf Fehler geprüft – findet instabile GPU-Übertaktung/Undervolting und Kühlprobleme. " +
            "VRAM: füllt den Grafikspeicher mit Mustern und prüft ihn (Speicher-OC, defekter VRAM). 3D-Rendering: echte Spielelast über die ganze Grafik-Pipeline, Referenzbilder werden auf Bildfehler geprüft. Ein Treiberabsturz wird ebenfalls als Fehler gewertet.",
            Field("Grafikkarte", _gpuAdapter, null, 330),
            Field("Testart", _gpuMode, null, 300),
            Field("GPU-Last (%)", _gpuLoad, "Weniger als 100 % für eine schonende Prüfung", 120),
            Field("VRAM-Menge (%)", _gpuVram, "Nur für den VRAM-Test", 120));

        // ---- Combined ----
        _combCpuKernel = Combo(Kernels.Select(CpuKernels.DisplayName));
        _combGpu = Combo(gpuNames);
        _combGpuLoad = Number(10, 100, 100, 5);
        _combMode = Combo(new[] { "CPU + GPU – Netzteil & Kühlung", "CPU + Arbeitsspeicher – Speichercontroller", "CPU + GPU + RAM – alles gleichzeitig" });
        _combMode.SelectionChanged += (_, _) => UpdateControls();
        _settings[Page.Combined] = SettingsCard("Kombi-Tests",
            "CPU + GPU: maximale Leistungsaufnahme des Systems – prüft Netzteil, Kühlung und Gehäusebelüftung. Schaltet sich der PC hier ab oder startet neu, ist meist das Netzteil zu schwach oder defekt. " +
            "CPU + RAM: prüft den Speichercontroller der CPU unter Hitze (typisch für instabiles XMP/EXPO). Alles gleichzeitig: die härteste Variante.",
            Field("Kombination", _combMode, null, 330),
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
        _benchResult = Label("Noch kein Ergebnis – oben rechts auf Start klicken (CPU ca. 40 s, GPU ca. 45 s).", 13, Palette.Text);
        _benchMode = Combo(new[] { "CPU-Benchmark (Single- & Multi-Core)", "GPU-Benchmark (Rechenleistung)" });
        _benchMode.SelectionChanged += (_, _) => UpdateControls();
        _settings[Page.Benchmark] = SettingsCard("Benchmark",
            "CPU: misst die Rechenleistung mit einem und mit allen Threads (Gleitkomma mit AVX/FMA und Integer) und berechnet eine Punktzahl. GPU: misst die Rechenleistung der Grafikkarte (GFLOPS). " +
            "Gut, um gleiche Systeme zu vergleichen oder zu prüfen, ob die Hardware ihre volle Leistung bringt (z. B. Drosselung durch Hitze oder falsche BIOS-Limits). Bei mehreren Grafikkarten gilt die Auswahl auf der Seite „Grafikkarte“.",
            Field("Benchmark", _benchMode, null, 330),
            new Border { Child = _benchResult, Margin = new Thickness(0, 0, 0, 4), MinWidth = 600 });
        _settings[Page.Complete] = BuildCompletePage();
    }

    // =====================================================================  complete check page

    private Control BuildCompletePage()
    {
        var cfg = CompleteCheck.Normalize(_cfg.CompleteCheck);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,36,*"), Margin = new Thickness(0, 0, 0, 0) };
        int n = CompleteCheck.Steps.Length, half = (n + 1) / 2;
        for (int i = 0; i < half; i++) grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (int i = 0; i < n; i++)
        {
            var info = CompleteCheck.Steps[i];
            var c = cfg.First(x => x.Key == info.Key);
            var on = new CheckBox { IsChecked = c.Enabled, VerticalAlignment = VerticalAlignment.Center, MinWidth = 0, Padding = new Thickness(4, 0, 0, 0) };
            var text = new TextBlock
            {
                Text = $"{i + 1}. {info.Name}", FontSize = 13, Foreground = Palette.Text, FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis,
            };
            ToolTip.SetTip(text, info.Description);
            ToolTip.SetTip(on, info.Description);
            NumericUpDown? min = null;
            Control right;
            if (info.Timed)
            {
                min = Number(1, 600, Math.Max(1, c.Minutes), 5);
                min.ShowButtonSpinner = false;
                min.Width = 58;
                min.MinHeight = 28;
                min.Padding = new Thickness(6, 2);
                min.HorizontalContentAlignment = HorizontalAlignment.Right;
                min.ValueChanged += (_, _) => CheckConfigChanged(true);
                right = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center,
                    Children = { min, new TextBlock { Text = "min", Foreground = Palette.Muted, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Width = 26 } },
                };
            }
            else right = new TextBlock { Text = "automatisch", Foreground = Palette.Muted, FontSize = 11.5, Width = 89, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var status = new TextBlock { Width = 92, TextAlignment = TextAlignment.Right, FontSize = 11.5, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Muted };
            on.IsCheckedChanged += (_, _) => CheckConfigChanged(false);

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(0, 2), MinHeight = 32 };
            row.Children.Add(on);
            Grid.SetColumn(text, 1); row.Children.Add(text);
            Grid.SetColumn(right, 2); row.Children.Add(right);
            Grid.SetColumn(status, 3); row.Children.Add(status);
            Grid.SetRow(row, i % half);
            Grid.SetColumn(row, i < half ? 0 : 2);
            grid.Children.Add(row);
            _checkRows.Add((info, on, min, status));
        }

        _checkPreset = Combo(new[] { "Schnell", "Standard", "Gründlich", "Benutzerdefiniert" }, 3);
        _checkPreset.SelectionChanged += (_, _) =>
        {
            if (_checkPresetUpdating || _checkPreset.SelectedIndex is < 0 or > 2) return;
            var preset = (CompleteCheck.Preset)_checkPreset.SelectedIndex;
            _checkPresetUpdating = true;
            foreach (var (info, on, min, _) in _checkRows)
            {
                on.IsChecked = true;
                if (min != null) min.Value = preset switch { CompleteCheck.Preset.Quick => info.Quick, CompleteCheck.Preset.Thorough => info.Thorough, _ => info.Standard };
            }
            _checkPresetUpdating = false;
            CheckConfigChanged(false);
        };
        _checkTotal = Label("", 12.5, Palette.Text, FontWeight.SemiBold);
        _checkContinue = new CheckBox { Content = "Nach einem Fehler mit dem nächsten Test weitermachen (empfohlen – der Bericht zeigt dann alles)", IsChecked = true, FontSize = 12.5 };
        var gpuNames = SystemInfo.Gpus.Select(g => g.Name).ToList();
        if (gpuNames.Count == 0) gpuNames.Add("Keine Grafikkarte gefunden – GPU-Tests werden übersprungen");
        _checkGpu = Combo(gpuNames);

        var top = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        top.Children.Add(Field("Umfang", _checkPreset, "Schnell ≈ 1 Std. · Standard ≈ 3 Std. · Gründlich ≈ 6 Std.", 190));
        if (SystemInfo.Gpus.Count > 1) top.Children.Add(Field("Grafikkarte", _checkGpu, null, 330));
        var selectAll = new Button { Content = "Alle auswählen", Padding = new Thickness(10, 4), FontSize = 12 };
        var selectNone = new Button { Content = "Alle abwählen", Padding = new Thickness(10, 4), FontSize = 12 };
        selectAll.Click += (_, _) => SetAllChecks(true);
        selectNone.Click += (_, _) => SetAllChecks(false);
        top.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(0, 0, 18, 12), VerticalAlignment = VerticalAlignment.Bottom,
            Children = { selectAll, selectNone },
        });
        top.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 0, 12), VerticalAlignment = VerticalAlignment.Bottom, Children = { _checkTotal } });

        var panel = new StackPanel
        {
            Children =
            {
                Label("Komplettcheck", 20, Palette.Text, FontWeight.SemiBold),
                new TextBlock
                {
                    Text = "Alle Tests nacheinander mit einem Klick, danach automatisch ein Gesamtbericht als PDF (Temperaturen, Leistung, Benchmarks, Fehler). " +
                           "Maus über einen Test halten für Details." + (SystemInfo.Gpus.Count == 0 ? " Keine Grafikkarte gefunden – GPU-Tests werden übersprungen." : ""),
                    FontSize = 12.5, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), MaxWidth = 900, HorizontalAlignment = HorizontalAlignment.Left,
                },
                top, grid,
                new Border { Margin = new Thickness(0, 4, 0, 0), Child = _checkContinue },
                CinebenchRow(),
            },
        };
        // select the matching preset label
        _checkPresetUpdating = true;
        for (int p = 0; p < 3; p++)
        {
            var def = CompleteCheck.DefaultConfig((CompleteCheck.Preset)p);
            if (def.All(d => cfg.First(c => c.Key == d.Key) is var c && c.Enabled && c.Minutes == d.Minutes)) { _checkPreset.SelectedIndex = p; break; }
        }
        _checkPresetUpdating = false;
        UpdateCheckTotal();
        return panel;
    }

    /// <summary>"Alle auswählen" / "Alle abwählen" in the complete check.</summary>
    public void SetAllChecks(bool on)
    {
        _checkPresetUpdating = true;
        foreach (var row in _checkRows) row.on.IsChecked = on;
        _checkPresetUpdating = false;
        CheckConfigChanged(false);
    }

    private void CheckConfigChanged(bool fromMinutes)
    {
        if (_checkPresetUpdating) return;
        _checkPresetUpdating = true;
        var cfg = CurrentCheckConfig();
        _checkPreset.SelectedIndex = 3;
        for (int p = 0; p < 3; p++)
        {
            var def = CompleteCheck.DefaultConfig((CompleteCheck.Preset)p);
            if (def.All(d => cfg.First(c => c.Key == d.Key) is var c && c.Enabled && c.Minutes == d.Minutes)) { _checkPreset.SelectedIndex = p; break; }
        }
        _checkPresetUpdating = false;
        UpdateCheckTotal();
        _cfg.CompleteCheck = cfg;
        _cfg.Save();
    }

    private List<CheckStepConfig> CurrentCheckConfig() => _checkRows.Select(r => new CheckStepConfig
    {
        Key = r.info.Key,
        Enabled = r.on.IsChecked == true,
        Minutes = r.min != null ? Int(r.min) : 0,
    }).ToList();

    private void UpdateCheckTotal()
    {
        var cfg = CurrentCheckConfig();
        var total = TimeSpan.Zero;
        int count = 0;
        foreach (var c in cfg.Where(c => c.Enabled))
        {
            total += CompleteCheck.Estimate(CompleteCheck.Steps.First(s => s.Key == c.Key), c) + TimeSpan.FromSeconds(20);
            count++;
        }
        _checkTotal.Text = count == 0 ? "Kein Test ausgewählt" : $"{count} Tests · Gesamtdauer ca. {FormatDuration(total)}";
    }

    private static string FormatDuration(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} Std. {t.Minutes} Min." : $"{Math.Ceiling(t.TotalMinutes)} Min.";

    // =====================================================================  control panel (right)

    private Control BuildControlPanel()
    {
        var s = new StackPanel { Spacing = 12, Margin = new Thickness(9, 18, 18, 18) };

        // ---- start / stop ----
        _testName = Label("Komplettcheck", 16, Palette.Text, FontWeight.SemiBold);
        _startBtn = new Button
        {
            Content = "START", FontSize = 20, FontWeight = FontWeight.Bold, Height = 58, HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Background = Palette.GreenDark, Foreground = Brushes.White, CornerRadius = new CornerRadius(10),
        };
        _startBtn.Click += (_, _) => StartOrStop();
        _duration = Combo(Durations.Select(d => d.label), 2);
        _stopOnError = new CheckBox { Content = "Bei Fehler sofort stoppen", IsChecked = _cfg.StopOnError };
        _stopOnError.IsCheckedChanged += (_, _) => { _cfg.StopOnError = _stopOnError.IsChecked == true; _cfg.Save(); };
        _cpuLimit = Number(60, 110, _cfg.CpuTempLimit);
        _gpuLimit = Number(60, 110, _cfg.GpuTempLimit);
        _cpuLimit.ValueChanged += (_, _) => { _cfg.CpuTempLimit = Int(_cpuLimit); _cfg.Save(); };
        _gpuLimit.ValueChanged += (_, _) => { _cfg.GpuTempLimit = Int(_gpuLimit); _cfg.Save(); };
        var limits = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
        var cl = Field("CPU-Limit °C", _cpuLimit, "Test stoppt bei dieser CPU-Temperatur", double.NaN);
        var gl = Field("GPU-Limit °C", _gpuLimit, "Test stoppt bei dieser GPU-Temperatur", double.NaN);
        ((StackPanel)cl).Margin = new Thickness(0); ((StackPanel)gl).Margin = new Thickness(0);
        Grid.SetColumn(gl, 2);
        limits.Children.Add(cl); limits.Children.Add(gl);
        _durationField = Field("Dauer", _duration, null, double.NaN);
        ((StackPanel)_durationField).Margin = new Thickness(0);
        _controlInputs = new StackPanel { Spacing = 10, Children = { _durationField, limits, _stopOnError } };

        s.Children.Add(Card(new StackPanel { Spacing = 12, Children = { _testName, _startBtn, _controlInputs } }));

        // ---- status ----
        _state = Label("Bereit", 15, Palette.Text, FontWeight.SemiBold);
        _step = Label("", 12.5, Palette.Text);
        _time = Label("–", 12.5);
        _progress = new ProgressBar { Minimum = 0, Maximum = 1, Value = 0, Height = 6, Foreground = Palette.Accent, Background = Palette.Input };
        _errors = new TextBlock { Text = "0", FontSize = 34, FontWeight = FontWeight.Bold, Foreground = Palette.Green };
        _live = Label("", 12, Palette.Text);
        s.Children.Add(Card(new StackPanel
        {
            Spacing = 6,
            Children =
            {
                Label("STATUS", 10.5, Palette.Muted, FontWeight.SemiBold), _state, _step, _time, _progress,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(0, 6, 0, 0), Children = { _errors, new TextBlock { Text = "Fehler", VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Muted, FontSize = 13 } } },
                _live,
                (_findingsPanel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 4, 0, 0) }),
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

        // ---- throttling / bottleneck ----
        var perf = new StackPanel { Spacing = 7 };
        TextBlock PerfRow(string label)
        {
            var v = new TextBlock { Text = "–", FontSize = 12.5, Foreground = Palette.Text, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            perf.Children.Add(new StackPanel { Spacing = 1, Children = { Label(label, 11.5, Palette.Muted), v } });
            return v;
        }
        _perfCpu = PerfRow("CPU – Thermal Throttling");
        _perfGpu = PerfRow("GPU – Thermal Throttling");
        _perfBottleneck = PerfRow("Engpass (Bottleneck)");
        var perfCard = new StackPanel { Spacing = 8, Children = { Label("DROSSELUNG & ENGPASS", 10.5, Palette.Muted, FontWeight.SemiBold), perf } };
        ToolTip.SetTip(perfCard, "Thermal Throttling: die CPU/GPU senkt den Takt, weil sie ihre Temperaturgrenze erreicht.\n" +
            "Engpass: GPU voll ausgelastet = GPU-Limit (normal). GPU deutlich unter Volllast, während ein CPU-Kern am Anschlag ist = CPU-Limit.\n" +
            "Am aussagekräftigsten während eines Spiels oder eines GPU-Tests.");
        s.Children.Add(Card(perfCard));

        // ---- report ----
        _customer = new TextBox { Watermark = "Kunde / Auftragsnummer", Background = Palette.Input };
        _notes = new TextBox { Watermark = "Notizen (optional)", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 60, Background = Palette.Input };
        _technician = new TextBox { Watermark = "Geprüft von (Firma / Techniker)", Background = Palette.Input, Text = _cfg.Technician };
        _technician.LostFocus += (_, _) => { _cfg.Technician = _technician.Text ?? ""; _cfg.Save(); };
        _autoReport = new CheckBox { Content = "PDF-Bericht nach Testende speichern", IsChecked = _cfg.AutoReport };
        _autoReport.IsCheckedChanged += (_, _) => { _cfg.AutoReport = _autoReport.IsChecked == true; _cfg.Save(); };
        _keepHtml = new CheckBox { Content = "Zusätzlich als HTML speichern", IsChecked = _cfg.KeepHtml };
        _keepHtml.IsCheckedChanged += (_, _) => { _cfg.KeepHtml = _keepHtml.IsChecked == true; _cfg.Save(); };
        var reportBtn = new Button { Content = "PDF-Bericht erstellen …", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        ToolTip.SetTip(reportBtn, "Inhalt auswählen, Vorschau ansehen und PDF erstellen");
        reportBtn.Click += async (_, _) => await ReportDialogAsync();
        _folderText = Label(_cfg.ReportFolder, 11, Palette.Text);
        var changeFolder = new Button { Content = "Ändern …", Padding = new Thickness(10, 3) };
        changeFolder.Click += async (_, _) => await ChooseFolderAsync();
        var openFolder = new Button { Content = "Öffnen", Padding = new Thickness(10, 3) };
        openFolder.Click += (_, _) => { try { Directory.CreateDirectory(_cfg.ReportFolder); } catch { } Open(_cfg.ReportFolder); };
        _reportInfo = Label("", 11.5);
        s.Children.Add(Card(new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("KUNDENBERICHT (PDF)", 10.5, Palette.Muted, FontWeight.SemiBold), _customer, _notes, _technician,
                Label("Speicherort (z. B. Paperless-Eingangsordner):", 11),
                _folderText,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { changeFolder, openFolder } },
                _autoReport, _keepHtml, reportBtn, _reportInfo,
            },
        }));

        s.Children.Add(Card(BuildHubCard()));

        return new Border { Background = Palette.Bg, Child = new ScrollViewer { Content = s } };
    }

    // =====================================================================  remote monitoring

    private Control BuildHubCard()
    {
        _customer.TextChanged += (_, _) => _customerText = _customer.Text ?? "";
        _hubEnabled = new CheckBox { Content = "Status an Heimserver senden", IsChecked = _cfg.HubEnabled };
        _hubUrl = new TextBox { Watermark = "Server, z. B. 192.168.1.10:8088", Background = Palette.Input, Text = _cfg.HubUrl };
        _hubToken = new TextBox { Watermark = "Zugangs-Token", Background = Palette.Input, Text = _cfg.HubToken, PasswordChar = '•' };
        _pcName = new TextBox { Watermark = $"Name dieses PCs (Standard: {Environment.MachineName})", Background = Palette.Input, Text = _cfg.PcName };
        _hubState = Label("", 11.5);
        var test = new Button { Content = "Verbindung testen", Padding = new Thickness(10, 3) };
        test.Click += async (_, _) =>
        {
            SaveHubSettings();
            _hubState.Text = "Teste …"; _hubState.Foreground = Palette.Muted;
            var (ok, msg) = await HubClient.TestConnectionAsync(_cfg.HubUrl, _cfg.HubToken);
            _hubState.Text = msg; _hubState.Foreground = ok ? Palette.Green : Palette.Red;
        };
        void Changed() { SaveHubSettings(); RestartHubClient(); }
        _hubEnabled.IsCheckedChanged += (_, _) => Changed();
        _hubUrl.LostFocus += (_, _) => Changed();
        _hubToken.LostFocus += (_, _) => Changed();
        _pcName.LostFocus += (_, _) => Changed();
        RestartHubClient();
        return new StackPanel
        {
            Spacing = 8,
            Children =
            {
                Label("FERNÜBERWACHUNG (HANDY)", 10.5, Palette.Muted, FontWeight.SemiBold),
                Label("Zeigt Status, Temperaturen und Berichte in der RigCheck-Hub-Web-App auf dem Heimserver.", 11),
                _hubEnabled, _hubUrl, _hubToken, _pcName, test, _hubState, PortableControl(),
            },
        };
    }

    private Control PortableControl()
    {
        if (AppSettings.IsPortable)
            return Label("Portabel: Einstellungen liegen im Ordner „RigCheck-Daten“ neben RigCheck.exe – einfach den USB-Stick am nächsten PC einstecken.", 11, Palette.Green);
        var b = new Button { Content = "Einstellungen auf USB-Stick mitnehmen", Padding = new Thickness(10, 3) };
        ToolTip.SetTip(b, "Speichert Server, Token und Einstellungen im Ordner „RigCheck-Daten“ neben RigCheck.exe. Auf jedem PC, auf dem du RigCheck vom Stick startest, ist dann alles schon eingerichtet.");
        b.Click += (_, _) =>
        {
            SaveHubSettings();
            b.Content = _cfg.MakePortable() ? "✓ Gespeichert – ab jetzt portabel" : "Fehler: Ordner neben der exe ist schreibgeschützt";
            b.IsEnabled = false;
        };
        return b;
    }

    private void SaveHubSettings()
    {
        _cfg.HubEnabled = _hubEnabled.IsChecked == true;
        _cfg.HubUrl = (_hubUrl.Text ?? "").Trim();
        _cfg.HubToken = (_hubToken.Text ?? "").Trim();
        _cfg.PcName = (_pcName.Text ?? "").Trim();
        _cfg.Save();
    }

    private string? _hubKey;

    private void RestartHubClient()
    {
        string? key = _cfg.HubEnabled && _cfg.HubUrl.Length > 0 ? $"{_cfg.HubUrl}|{_cfg.HubToken}|{_cfg.PcName}" : null;
        if (key == _hubKey) return;
        _hubKey = key;
        _hubClient?.Dispose();
        _hubClient = null;
        if (key == null) { _hubState.Text = _cfg.HubEnabled ? "Bitte Server-Adresse eintragen." : ""; return; }
        try
        {
            var c = new HubClient(_cfg.HubUrl, _cfg.HubToken, _cfg.PcId, _cfg.PcName, _hub)
            {
                GetRun = () => _run,
                GetCustomer = () => _customerText,
                GetCaps = () => _caps,
                // older tests (also from other PCs tested with this stick) go into the hub's workshop history
                GetArchive = () => RunArchive.All().Select(r => r.ToHubRecord()),
            };
            c.CommandReceived += cmd => Dispatcher.UIThread.Post(() => OnHubCommand(cmd));
            _caps = BuildCaps();
            _hubClient = c;
            c.Start();
            _hubState.Text = "Verbinde …"; _hubState.Foreground = Palette.Muted;
        }
        catch (Exception ex) { _hubState.Text = "Ungültige Adresse: " + ex.Message; _hubState.Foreground = Palette.Red; }
    }

    private void OnHubCommand(HubCommand cmd)
    {
        bool running = _run?.IsRunning == true;
        if (cmd.Type == "stop" && running)
        {
            _run!.Log("Stopp per Fernsteuerung (Handy).");
            StartOrStop();
        }
        else if (cmd.Type == "start" && !running)
        {
            if (cmd.Customer != null) { _customer.Text = cmd.Customer; _customerText = cmd.Customer; }
            if (cmd.Notes != null) _notes.Text = cmd.Notes;
            var run = BuildRemoteRun(cmd);
            if (run == null) { _state.Text = "Fernstart: Test auf diesem PC nicht verfügbar."; return; }
            if (run.IsCompleteCheck) SelectPage(Page.Complete);
            run.Log($"Gestartet per Fernsteuerung (Handy): {run.Title}{(cmd.Preset != null && run.IsCompleteCheck ? $" ({cmd.Preset})" : "")}");
            StartRun(run);
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);

    /// <summary>Prevents standby while a test runs or the PC is reachable from the phone.</summary>
    private void KeepAwake(bool on)
    {
        if (!OperatingSystem.IsWindows()) return;
        uint want = on ? 0x80000001u : 0x80000000u; // ES_CONTINUOUS | ES_SYSTEM_REQUIRED
        if (want == _execState) return;
        _execState = want;
        try { SetThreadExecutionState(want); } catch { }
    }

    private void UpdateHubState()
    {
        var c = _hubClient;
        if (c == null) return;
        if (c.Connected)
        {
            _hubState.Text = $"Verbunden mit {c.HubName} · {c.LastContact:HH:mm:ss}";
            _hubState.Foreground = Palette.Green;
        }
        else if (c.LastError != null)
        {
            _hubState.Text = "Nicht verbunden: " + c.LastError;
            _hubState.Foreground = Palette.Orange;
        }
    }

    // =====================================================================  Cinebench

    private TextBlock _cbText = null!;

    private Control CinebenchRow()
    {
        _cbText = new TextBlock { FontSize = 12, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 640 };
        var choose = new Button { Content = "Cinebench.exe wählen …", FontSize = 12, Padding = new Thickness(10, 4), VerticalAlignment = VerticalAlignment.Center };
        choose.Click += async (_, _) => await ChooseCinebenchAsync();
        var search = new Button { Content = "Neu suchen", FontSize = 12, Padding = new Thickness(10, 4), VerticalAlignment = VerticalAlignment.Center };
        search.Click += (_, _) => { _cfg.CinebenchPath = ""; _cfg.Save(); CompleteCheck.CinebenchPath = null; UpdateCinebenchText(refresh: true); };
        UpdateCinebenchText(refresh: false);
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 8, 0, 0), Children = { _cbText, choose, search } };
    }

    private void UpdateCinebenchText(bool refresh)
    {
        var path = Cinebench.Find(CompleteCheck.CinebenchPath, refresh);
        if (path != null)
        {
            _cbText.Text = $"✓ Cinebench {Cinebench.VersionOf(path)} gefunden: {path}";
            _cbText.Foreground = Palette.Muted;
        }
        else
        {
            _cbText.Text = "Cinebench nicht gefunden – kostenlos bei maxon.net laden und entpacken (Downloads, Desktop oder neben RigCheck.exe). Ohne Cinebench wird der Schritt übersprungen.";
            _cbText.Foreground = Palette.Muted;
        }
    }

    private async Task ChooseCinebenchAsync()
    {
        try
        {
            var res = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Cinebench.exe auswählen", AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Cinebench") { Patterns = new[] { "Cinebench*.exe" } } },
            });
            if (res.Count > 0 && res[0].TryGetLocalPath() is string path)
            {
                _cfg.CinebenchPath = path;
                _cfg.Save();
                CompleteCheck.CinebenchPath = path;
                UpdateCinebenchText(refresh: false);
            }
        }
        catch (Exception ex) { _cbText.Text = "Datei konnte nicht gewählt werden: " + ex.Message; }
    }

    private async Task ChooseFolderAsync()
    {
        try
        {
            var res = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Speicherort für Berichte wählen", AllowMultiple = false });
            if (res.Count > 0 && res[0].TryGetLocalPath() is string path)
            {
                _cfg.ReportFolder = path;
                _cfg.Save();
                _folderText.Text = path;
            }
        }
        catch (Exception ex) { _reportInfo.Text = "Ordner konnte nicht gewählt werden: " + ex.Message; }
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
        else if (p is Page.System) _content.Content = _systemPage;
        else if (p is Page.Drivers) { _content.Content = _driversPage ??= BuildDriversPage(); }
        else if (p is Page.Log) _content.Content = _logPage;
        else
        {
            _settingsHost.Content = _settings[p];
            _content.Content = _shell;
            if (p != Page.System && _run?.IsRunning != true) _testPage = p;
        }
        UpdateControls();
    }

    private string TestTitle(Page p) => p switch
    {
        Page.Complete => "Komplettcheck",
        Page.Cpu => "CPU-Stresstest",
        Page.Ram => "Arbeitsspeicher-Test",
        Page.Gpu => "Grafikkarten-Test",
        Page.Combined => _combMode.SelectedIndex switch { 1 => "Kombi-Test (CPU + RAM)", 2 => "Kombi-Test (CPU + GPU + RAM)", _ => "Kombi-Test (CPU + GPU)" },
        Page.Disk => "Datenträger-Test",
        Page.Benchmark => _benchMode.SelectedIndex == 1 ? "GPU-Benchmark" : "CPU-Benchmark",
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

    private static GpuAdapterInfo? SelectedGpu(ComboBox adapter) =>
        SystemInfo.Gpus.Count == 0 ? null : SystemInfo.Gpus[Math.Clamp(adapter.SelectedIndex, 0, SystemInfo.Gpus.Count - 1)];

    private static GpuStressTest? GpuFromUi(ComboBox adapter, GpuTestMode mode, int load, int vram, int stopAfter = 0) =>
        SelectedGpu(adapter) is { } g
            ? new GpuStressTest { AdapterIndex = g.Index, AdapterName = g.Name, Mode = mode, LoadPercent = load, VramPercent = vram, StopAfterSeconds = stopAfter }
            : null;

    private StressTest[]? BuildTests(Page p)
    {
        switch (p)
        {
            case Page.Cpu: return new StressTest[] { CpuFromUi(_cpuKernel) };
            case Page.Ram: return new StressTest[] { new RamStressTest { PercentOfFree = Int(_ramPercent), Threads = Int(_ramThreads) } };
            case Page.Gpu:
                {
                    if (_gpuMode.SelectedIndex == 2)
                        return SelectedGpu(_gpuAdapter) is { } g3 ? new StressTest[] { new Gpu3dTest { AdapterIndex = g3.Index, AdapterName = g3.Name } } : null;
                    var g = GpuFromUi(_gpuAdapter, _gpuMode.SelectedIndex == 1 ? GpuTestMode.Vram : GpuTestMode.Compute, Int(_gpuLoad), Int(_gpuVram));
                    return g == null ? null : new StressTest[] { g };
                }
            case Page.Combined:
                {
                    var kernel = Kernels[Math.Max(0, _combCpuKernel.SelectedIndex)];
                    int mode = _combMode.SelectedIndex;
                    var list = new List<StressTest>();
                    if (mode == 1) list.Add(new CpuStressTest { Kernel = kernel, Dataset = CpuDataset.Large });
                    else list.Add(new CpuStressTest { Kernel = kernel });
                    if (mode is 0 or 2)
                    {
                        var g = GpuFromUi(_combGpu, GpuTestMode.Compute, Int(_combGpuLoad), 80);
                        if (g == null) return null;
                        list.Add(g);
                    }
                    if (mode is 1 or 2) list.Add(new RamStressTest { PercentOfFree = 60, Threads = Math.Max(1, Topology.LogicalCount / 2) });
                    return list.ToArray();
                }
            case Page.Disk:
                if (_drives.Length == 0) return null;
                return new StressTest[] { new DiskStressTest { Drive = _drives[Math.Max(0, _diskDrive.SelectedIndex)], SizeGb = Int(_diskSize) } };
            case Page.Benchmark:
                if (_benchMode.SelectedIndex == 1)
                    return GpuFromUi(_gpuAdapter, GpuTestMode.Compute, 100, 80, stopAfter: 30) is { } gb ? new StressTest[] { gb } : null;
                return new StressTest[] { new CpuBenchmark() };
            default: return null;
        }
    }

    public void StartOrStop()
    {
        if (_run?.IsRunning == true)
        {
            _run.Stop();
            _state.Text = "Wird gestoppt …";
            return;
        }

        TestRun run;
        if (_testPage == Page.Complete)
        {
            string drive = OperatingSystem.IsWindows() ? (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\") : Path.GetTempPath();
            var steps = CompleteCheck.Build(CurrentCheckConfig(), SelectedGpu(_checkGpu), drive);
            if (steps.Count == 0) { _state.Text = "Bitte mindestens einen Test auswählen."; return; }
            run = new TestRun("Komplettcheck", true, steps)
            {
                StopOnError = _stopOnError.IsChecked == true,
                ContinueAfterError = _checkContinue.IsChecked == true,
                CpuTempLimit = Int(_cpuLimit),
                GpuTempLimit = Int(_gpuLimit),
            };
        }
        else
        {
            var tests = BuildTests(_testPage);
            if (tests == null) { _state.Text = "Dieser Test ist auf diesem System nicht verfügbar."; return; }
            bool selfEnding = _testPage == Page.Benchmark;
            string title = TestTitle(_testPage);
            run = new TestRun(title, false, new[]
            {
                new RunStep { Name = title, Factory = () => tests, Duration = selfEnding ? null : Durations[Math.Max(0, _duration.SelectedIndex)].dur },
            })
            {
                StopOnError = _stopOnError.IsChecked == true,
                CpuTempLimit = Int(_cpuLimit),
                GpuTempLimit = Int(_gpuLimit),
            };
        }
        StartRun(run);
    }

    private void StartRun(TestRun run)
    {
        run.Customer = _customer.Text;
        var hc = _hubClient;
        run.CompareBenchmark = smp => hc?.CompareBenchmark(smp);
        _run = run;
        _logSmall.Text = "";
        _reportInfo.Text = "";
        _progress.Value = 0;
        _findingsPanel.Children.Clear();
        _findingsShownFor = null;
        _ = RunAsync(run);
        UpdateControls();
        Tick(force: true);
    }

    private static string TestDrive => OperatingSystem.IsWindows() ? (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\") : Path.GetTempPath();

    /// <summary>Creates the run for a start command from the phone (complete check with preset, or one single test).</summary>
    private TestRun? BuildRemoteRun(HubCommand cmd)
    {
        var gpu = SelectedGpu(_checkGpu);
        if (!string.IsNullOrEmpty(cmd.Test))
        {
            var info = CompleteCheck.Steps.FirstOrDefault(x => x.Key == cmd.Test);
            if (info == null) return null;
            var cfg = new CheckStepConfig { Key = info.Key, Enabled = true, Minutes = Math.Clamp(cmd.Minutes ?? info.Standard, 1, 24 * 60) };
            var steps = CompleteCheck.Build(new List<CheckStepConfig> { cfg }, gpu, TestDrive);
            return new TestRun(info.Name, false, steps) { StopOnError = _stopOnError.IsChecked == true, CpuTempLimit = Int(_cpuLimit), GpuTempLimit = Int(_gpuLimit) };
        }
        var config = cmd.Preset switch
        {
            "quick" => CompleteCheck.DefaultConfig(CompleteCheck.Preset.Quick),
            "standard" => CompleteCheck.DefaultConfig(CompleteCheck.Preset.Standard),
            "thorough" => CompleteCheck.DefaultConfig(CompleteCheck.Preset.Thorough),
            _ => CurrentCheckConfig(),
        };
        var list = CompleteCheck.Build(config, gpu, TestDrive);
        if (list.Count == 0) return null;
        return new TestRun("Komplettcheck", true, list)
        {
            StopOnError = _stopOnError.IsChecked == true,
            ContinueAfterError = _checkContinue.IsChecked == true,
            CpuTempLimit = Int(_cpuLimit),
            GpuTempLimit = Int(_gpuLimit),
        };
    }

    /// <summary>What the phone may start on this PC (computed on the UI thread, read by the hub client).</summary>
    private HubCaps BuildCaps()
    {
        bool hasGpu = SystemInfo.Gpus.Count > 0;
        string[] gpuKeys = { "gpubench", "gpu", "gpu3d", "vram", "cpugpu" };
        double Total(List<CheckStepConfig> cfg)
        {
            var on = cfg.Where(c => c.Enabled && (hasGpu || !gpuKeys.Contains(c.Key))).ToList();
            return on.Sum(c => CompleteCheck.Estimate(CompleteCheck.Steps.First(i => i.Key == c.Key), c).TotalSeconds) + 20 * Math.Max(0, on.Count - 1);
        }
        var caps = new HubCaps { Gpu = SelectedGpu(_checkGpu)?.Name };
        caps.Presets.Add(new HubOption { Key = "quick", Label = "Schnell", Seconds = Total(CompleteCheck.DefaultConfig(CompleteCheck.Preset.Quick)) });
        caps.Presets.Add(new HubOption { Key = "standard", Label = "Standard", Seconds = Total(CompleteCheck.DefaultConfig(CompleteCheck.Preset.Standard)) });
        caps.Presets.Add(new HubOption { Key = "thorough", Label = "Gründlich", Seconds = Total(CompleteCheck.DefaultConfig(CompleteCheck.Preset.Thorough)) });
        caps.Presets.Add(new HubOption { Key = "custom", Label = "Wie am PC eingestellt", Seconds = Total(CurrentCheckConfig()) });
        foreach (var i in CompleteCheck.Steps.Where(i => i.Key != "idle" && (hasGpu || !gpuKeys.Contains(i.Key))))
            caps.Tests.Add(new HubOption
            {
                Key = i.Key, Label = i.Name, Description = i.Description, Timed = i.Timed,
                Seconds = i.Timed ? i.Standard * 60 : CompleteCheck.Estimate(i, new CheckStepConfig { Key = i.Key }).TotalSeconds,
            });
        return caps;
    }

    // =====================================================================  system check page

    /// <summary>Parts list with serial numbers (also in the report), copy for the invoice / save as CSV.</summary>
    private Control BuildInventoryCard()
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("130,2*,1.3*,1.6*"), RowSpacing = 5, ColumnSpacing = 12, Margin = new Thickness(0, 10, 0, 0) };
        var info = Label("Wird gelesen …", 12);
        var copy = new Button { Content = "Kopieren (für Excel / Rechnung)", Padding = new Thickness(12, 4) };
        var save = new Button { Content = "Als CSV speichern", Padding = new Thickness(12, 4) };
        List<InventoryItem> items = new();
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } cb) { await cb.SetTextAsync(Inventory.AsText(items)); info.Text = "Teileliste in die Zwischenablage kopiert."; }
        };
        save.Click += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(_cfg.ReportFolder);
                string name = $"{DateTime.Now:yyyy-MM-dd HH-mm} Teileliste {Environment.MachineName}" + (string.IsNullOrWhiteSpace(_customer.Text) ? "" : " - " + _customer.Text.Trim());
                foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
                string path = Path.Combine(_cfg.ReportFolder, name + ".csv");
                File.WriteAllText(path, Inventory.AsText(items).Replace("\t", ";"), new System.Text.UTF8Encoding(true));
                info.Text = "Gespeichert: " + path;
            }
            catch (Exception ex) { info.Text = "Konnte nicht gespeichert werden: " + ex.Message; }
        };
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Children.Add(new StackPanel
        {
            Children =
            {
                Label("Teileliste mit Seriennummern", 20, Palette.Text, FontWeight.SemiBold),
                Label("Für Garantie, Rechnung und Dokumentation – steht auch im PDF-Bericht. Prozessor, Netzteil, Gehäuse und Kühler haben keine per Software lesbare Seriennummer.", 12.5),
                info,
            },
        });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Top, Children = { copy, save } };
        Grid.SetColumn(buttons, 1);
        head.Children.Add(buttons);

        Dispatcher.UIThread.Post(async () =>
        {
            await Task.Delay(1500);
            items = await Task.Run(() => Inventory.Collect());
            int r = 0;
            void Cell(string text, int col, IBrush brush, FontWeight w = FontWeight.Normal)
            {
                var t = new TextBlock { Text = text, FontSize = 12.5, Foreground = brush, FontWeight = w, TextWrapping = TextWrapping.Wrap };
                Grid.SetRow(t, r); Grid.SetColumn(t, col);
                table.Children.Add(t);
            }
            foreach (var h in new[] { "Komponente", "Hersteller / Modell", "Seriennummer", "Details" }) Cell(h, Array.IndexOf(new[] { "Komponente", "Hersteller / Modell", "Seriennummer", "Details" }, h), Palette.Muted, FontWeight.SemiBold);
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            foreach (var i in items)
            {
                r++;
                table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Cell(i.Kind, 0, Palette.Muted);
                Cell(i.Model, 1, Palette.Text, FontWeight.SemiBold);
                Cell(i.Serial ?? "–", 2, i.Serial != null ? Palette.Text : Palette.Muted);
                Cell(i.Details, 3, Palette.Muted);
            }
            info.Text = $"{items.Count} Teile erkannt.";
        });
        return new StackPanel { Children = { head, table } };
    }

    private Control BuildSystemPage(Control sysPanel)
    {
        _checkList = new StackPanel { Spacing = 4, Margin = new Thickness(0, 10, 0, 0) };
        _checkInfo = Label("", 12);
        _checkButton = new Button { Content = "Erneut prüfen", Padding = new Thickness(12, 4) };
        _checkButton.Click += async (_, _) => await RunSystemCheckAsync();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        head.Children.Add(new StackPanel
        {
            Children =
            {
                Label("Systemprüfung", 20, Palette.Text, FontWeight.SemiBold),
                Label("RAM-Takt & Dual-Channel, PCIe-Anbindung der Grafikkarte, Treiber, Windows, BIOS, SSD/HDD-Zustand und Abstürze der letzten 30 Tage. Läuft bei jedem Test automatisch mit und landet im Bericht.", 12.5),
                _checkInfo,
            },
        });
        Grid.SetColumn(_checkButton, 1);
        _checkButton.VerticalAlignment = VerticalAlignment.Top;
        head.Children.Add(_checkButton);
        var page = new StackPanel
        {
            Spacing = 14,
            Children = { Card(sysPanel, new Thickness(20, 16)), Card(new StackPanel { Children = { head, _checkList } }, new Thickness(20, 16)), Card(BuildInventoryCard(), new Thickness(20, 16)) },
        };
        Dispatcher.UIThread.Post(async () => { await Task.Delay(2500); await RunSystemCheckAsync(); });
        return new ScrollViewer { Content = page };
    }

    // ================= Treiber & Abstürze =================

    private Control BuildDriversPage()
    {
        // ---- drivers card ----
        var drvInfo = Label("Wird geprüft …", 12);
        var drvList = new StackPanel { Spacing = 3, Margin = new Thickness(0, 10, 0, 0) };
        var links = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        var wuList = new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0) };
        var recheck = new Button { Content = "Erneut prüfen", Padding = new Thickness(12, 4) };
        var devmgr = new Button { Content = "Geräte-Manager", Padding = new Thickness(12, 4) };
        var wu = new Button { Content = "Windows Update nach Treibern fragen", Padding = new Thickness(12, 4) };
        ToolTip.SetTip(wu, "Fragt online bei Windows Update nach, welche Treiber-Updates es für diesen PC gibt (dauert bis zu ein paar Minuten). Es wird nichts installiert.");
        devmgr.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("devmgmt.msc") { UseShellExecute = true }); } catch { } };
        wu.Click += async (_, _) =>
        {
            wu.IsEnabled = false;
            wuList.Children.Clear();
            wuList.Children.Add(Label("Frage Windows Update … (kann 1–3 Minuten dauern)", 12.5, Palette.Accent));
            try
            {
                var found = await Task.Run(Drivers.WindowsUpdateSearch);
                wuList.Children.Clear();
                if (found.Count == 0) wuList.Children.Add(FindingRow(new Finding(Severity.Ok, "", "Windows Update bietet keine weiteren Treiber an"), 13));
                else
                {
                    wuList.Children.Add(FindingRow(new Finding(Severity.Info, "", $"Windows Update bietet {found.Count} Treiber-Update(s) an",
                        "Installieren über Einstellungen → Windows Update → Erweiterte Optionen → Optionale Updates. Grafiktreiber besser direkt vom Hersteller."), 13));
                    foreach (var t in found) wuList.Children.Add(Label("•  " + t, 12.5, Palette.Text));
                }
            }
            catch (Exception ex)
            {
                wuList.Children.Clear();
                wuList.Children.Add(FindingRow(new Finding(Severity.Info, "", "Windows Update konnte nicht abgefragt werden", ex.Message), 13));
            }
            finally { wu.IsEnabled = true; }
        };
        var drvHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        drvHead.Children.Add(new StackPanel
        {
            Children =
            {
                Label("Treiber", 20, Palette.Text, FontWeight.SemiBold),
                Label("Hat jedes Gerät einen Treiber? Kommen Grafik-, Chipsatz-, Audio- und Netzwerktreiber vom Hersteller und wie alt sind sie? Treiber werden nie automatisch geladen oder installiert.", 12.5),
                drvInfo,
            },
        });
        var drvButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Top, Children = { devmgr, recheck } };
        Grid.SetColumn(drvButtons, 1);
        drvHead.Children.Add(drvButtons);

        // ---- crash card ----
        var crInfo = Label("Wird gelesen …", 12);
        var crBody = new StackPanel { Spacing = 6, Margin = new Thickness(0, 10, 0, 0) };
        var dumps = new Button { Content = "Minidump-Ordner öffnen", Padding = new Thickness(12, 4) };
        var reli = new Button { Content = "Zuverlässigkeitsverlauf", Padding = new Thickness(12, 4) };
        ToolTip.SetTip(reli, "Windows-Zuverlässigkeitsüberwachung: alle Abstürze, Updates und Installationen auf einer Zeitleiste");
        dumps.Click += (_, _) => Open(Directory.Exists(CrashAnalysis.MinidumpFolder) ? CrashAnalysis.MinidumpFolder : Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        reli.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("perfmon.exe", "/rel") { UseShellExecute = true }); } catch { } };
        var crHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        crHead.Children.Add(new StackPanel
        {
            Children =
            {
                Label("Abstürze & Bluescreens", 20, Palette.Text, FontWeight.SemiBold),
                Label("Bluescreens der letzten 90 Tage aus dem Windows-Ereignisprotokoll – mit Bedeutung des Stopcodes und wahrscheinlicher Ursache.", 12.5),
                crInfo,
            },
        });
        var crButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Top, Children = { reli, dumps } };
        Grid.SetColumn(crButtons, 1);
        crHead.Children.Add(crButtons);

        async Task LoadAsync()
        {
            recheck.IsEnabled = false;
            drvInfo.Text = "Wird geprüft …"; drvInfo.Foreground = Palette.Muted;
            crInfo.Text = "Wird gelesen …"; crInfo.Foreground = Palette.Muted;
            var (drv, cr) = await Task.Run(() => (Drivers.Check(SystemInfo.CpuName), CrashAnalysis.Analyze()));
            FillDrivers(drv, drvInfo, drvList, links);
            FillCrashes(cr, crInfo, crBody);
            recheck.IsEnabled = true;
        }
        recheck.Click += async (_, _) => await LoadAsync();
        Dispatcher.UIThread.Post(async () => { await Task.Delay(300); await LoadAsync(); });

        var page = new StackPanel
        {
            Spacing = 14,
            Children =
            {
                Card(new StackPanel { Children = { crHead, crBody } }, new Thickness(20, 16)),
                Card(new StackPanel { Children = { drvHead, links, drvList, new StackPanel { Margin = new Thickness(0, 12, 0, 0), Children = { wu, wuList } } } }, new Thickness(20, 16)),
            },
        };
        return new ScrollViewer { Content = page };
    }

    private static void FillDrivers(DriverReport r, TextBlock info, StackPanel list, WrapPanel links)
    {
        list.Children.Clear(); links.Children.Clear();
        if (!r.Supported) { info.Text = "Die Treiberprüfung ist nur unter Windows verfügbar."; return; }
        int crit = r.Important.Count(d => d.Severity == Severity.Critical), warn = r.Important.Count(d => d.Severity == Severity.Warning) + r.Hints.Count(h => h.Severity == Severity.Warning);
        info.Text = crit + warn == 0 ? $"Keine Probleme · {r.Important.Count} wichtige Treiber, {r.OtherCount} weitere Geräte mit Windows-Treibern"
            : $"{(crit > 0 ? $"{crit} Gerät(e) ohne Treiber" : "")}{(crit > 0 && warn > 0 ? ", " : "")}{(warn > 0 ? $"{warn} Hinweis(e)" : "")} · {r.OtherCount} weitere Geräte mit Windows-Treibern";
        info.Foreground = crit > 0 ? Palette.Red : warn > 0 ? Palette.Orange : Palette.Green;
        foreach (var (label, url) in r.Links)
        {
            var b = new Button { Content = label + " ↗", Padding = new Thickness(10, 3), Margin = new Thickness(0, 0, 6, 4), FontSize = 12 };
            ToolTip.SetTip(b, url);
            b.Click += (_, _) => Open(url);
            links.Children.Add(b);
        }
        foreach (var h in r.Hints) list.Children.Add(FindingRow(new Finding(h.Severity, "", h.Title, h.Detail), 13));
        foreach (var g in r.Important.GroupBy(d => d.ErrorCode != 0 ? "OHNE FUNKTIONIERENDEN TREIBER" : d.ClassText.ToUpperInvariant()).OrderBy(g => g.Key.StartsWith("OHNE") ? -1 : Drivers.ClassOrder(g.First().Class)))
        {
            list.Children.Add(Label(g.Key, 10.5, Palette.Muted, FontWeight.SemiBold));
            foreach (var d in g)
            {
                string meta = string.Join(" · ", new[] { d.Provider, d.Version, d.Date is DateTime dt ? $"{dt:dd.MM.yyyy} ({d.AgeText})" : null }.Where(x => !string.IsNullOrEmpty(x)));
                string detail = string.Join(" – ", new[] { meta, d.Note }.Where(x => !string.IsNullOrEmpty(x)));
                list.Children.Add(FindingRow(new Finding(d.Severity, "", d.Device, detail), 13));
            }
        }
    }

    /// <summary>Inter turns "0x116" into "0×116" – switch that ligature off for stop codes.</summary>
    private static TextBlock NoCalt(TextBlock t) { t.FontFeatures = new FontFeatureCollection { FontFeature.Parse("-calt") }; return t; }

    private static void FillCrashes(CrashReport r, TextBlock info, StackPanel body)
    {
        body.Children.Clear();
        if (!r.Supported) { info.Text = "Die Absturz-Analyse ist nur unter Windows verfügbar."; return; }
        if (!r.Any)
        {
            info.Text = $"Keine Bluescreens, unerwarteten Neustarts oder Grafiktreiber-Abstürze in den letzten {r.Days} Tagen.";
            info.Foreground = Palette.Green;
            return;
        }
        info.Text = $"{r.Bluescreens.Count} Bluescreen(s), {r.PowerLosses.Count}× ohne Bluescreen ausgegangen, {r.DriverResets.Count}× Grafiktreiber neu gestartet · letzte {r.Days} Tage{(r.MinidumpCount > 0 ? $" · {r.MinidumpCount} Minidump(s)" : "")}";
        info.Foreground = r.Bluescreens.Count > 0 ? Palette.Red : Palette.Orange;
        if (r.MainCause is CrashCause mc)
            body.Children.Add(new Border
            {
                Background = Palette.NavSel, CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 9),
                Child = new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        Label("WAHRSCHEINLICHE URSACHE", 10.5, Palette.Muted, FontWeight.SemiBold),
                        Label(CrashReport.CauseText(mc), 16, Palette.Text, FontWeight.SemiBold),
                        Label("Was tun: " + CrashReport.Advice(mc), 12.5, Palette.Text),
                    },
                },
            });
        if (r.Groups.Count > 0)
        {
            body.Children.Add(Label("BLUESCREENS NACH STOPCODE", 10.5, Palette.Muted, FontWeight.SemiBold));
            foreach (var g in r.Groups)
            {
                var row = new Grid { ColumnDefinitions = new ColumnDefinitions("56,*"), Margin = new Thickness(0, 2) };
                row.Children.Add(Label($"{g.Count}×", 20, Palette.Red, FontWeight.Bold));
                var t = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        NoCalt(Label($"{g.Code.Short}  {g.Code.Name}  ·  {CrashReport.CauseText(g.Code.Cause)}", 13.5, Palette.Text, FontWeight.SemiBold)),
                        Label(g.Code.Meaning, 12.5, Palette.Text),
                        Label("Am " + string.Join(", ", g.Times.OrderByDescending(x => x).Take(8).Select(x => $"{x:dd.MM. HH:mm}")) + (g.Count > 8 ? " …" : ""), 11.5),
                    },
                };
                Grid.SetColumn(t, 1);
                row.Children.Add(t);
                body.Children.Add(row);
            }
        }
        if (r.PowerLosses.Count > 0)
            body.Children.Add(FindingRow(new Finding(Severity.Warning, "", $"{r.PowerLosses.Count}× ohne Bluescreen ausgegangen oder neu gestartet",
                "Stromausfall, Reset-/Power-Taste, Netzteil oder komplettes Einfrieren – am " + string.Join(", ", r.PowerLosses.Take(8).Select(x => $"{x:dd.MM. HH:mm}"))), 13));
        if (r.DriverResets.Count > 0)
            body.Children.Add(FindingRow(new Finding(Severity.Warning, "", $"{r.DriverResets.Count}× Grafiktreiber abgestürzt und wiederhergestellt ({r.DriverResets[0].Driver})",
                "Bild kurz schwarz, Spiel abgestürzt – ohne Bluescreen. Am " + string.Join(", ", r.DriverResets.Take(8).Select(x => $"{x.Time:dd.MM. HH:mm}"))), 13));
        int hw = r.Whea.Count(w => w.Kind != WheaKind.Pcie);
        if (hw > 0)
            body.Children.Add(FindingRow(new Finding(Severity.Warning, "", $"{hw} Hardwarefehler laut WHEA",
                string.Join(", ", r.Whea.Where(w => w.Kind != WheaKind.Pcie).GroupBy(w => w.KindText).Select(g => $"{g.Key}: {g.Count()}"))), 13));
        if (r.Bluescreens.Count > 0 && r.MinidumpCount == 0)
            body.Children.Add(Label("Keine Minidumps vorhanden – unter Systemeigenschaften → Starten und Wiederherstellen „Kleines Speicherabbild“ aktivieren, damit beim nächsten Bluescreen der Verursacher (Treiberdatei) ermittelt werden kann.", 11.5));
    }

    private async Task RunSystemCheckAsync()
    {
        _checkButton.IsEnabled = false;
        _checkInfo.Text = "Prüfe System …";
        try
        {
            var r = await Task.Run(() => SystemCheck.Run(_hub.Latest));
            _checkList.Children.Clear();
            if (!r.Supported)
            {
                _checkInfo.Text = "Die Systemprüfung ist nur unter Windows verfügbar.";
                return;
            }
            var f = r.Findings();
            int warn = f.Count(x => x.Severity == Severity.Warning), crit = f.Count(x => x.Severity == Severity.Critical);
            _checkInfo.Text = crit + warn == 0 ? $"Keine Auffälligkeiten · geprüft {r.Time:HH:mm} Uhr" : $"{crit} kritisch, {warn} Hinweis(e) · geprüft {r.Time:HH:mm} Uhr";
            _checkInfo.Foreground = crit > 0 ? Palette.Red : warn > 0 ? Palette.Orange : Palette.Green;
            foreach (var g in f.GroupBy(x => x.Category))
            {
                _checkList.Children.Add(Label(g.Key.ToUpperInvariant(), 10.5, Palette.Muted, FontWeight.SemiBold));
                foreach (var x in g.OrderByDescending(x => x.Severity)) _checkList.Children.Add(FindingRow(x, 13));
            }
        }
        catch (Exception ex) { _checkInfo.Text = "Prüfung fehlgeschlagen: " + ex.Message; }
        finally { _checkButton.IsEnabled = true; }
    }

    private static Control FindingRow(Finding f, double size = 12)
    {
        var (icon, brush) = f.Severity switch
        {
            Severity.Ok => ("✓", Palette.Green),
            Severity.Info => ("i", Palette.Accent),
            Severity.Warning => ("!", Palette.Orange),
            _ => ("✖", Palette.Red),
        };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("22,*"), Margin = new Thickness(0, 1) };
        g.Children.Add(new Border
        {
            Width = 17, Height = 17, CornerRadius = new CornerRadius(9), Background = brush, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 0, 0),
            Child = new TextBlock { Text = icon, FontSize = 10.5, FontWeight = FontWeight.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        var text = new StackPanel { Children = { Label(f.Title, size, Palette.Text, f.Severity >= Severity.Warning ? FontWeight.SemiBold : FontWeight.Normal) } };
        if (!string.IsNullOrEmpty(f.Detail)) text.Children.Add(Label(f.Detail, size - 1.5));
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        return g;
    }

    private async Task RunAsync(TestRun run)
    {
        try { await Task.Run(() => run.RunAsync(_hub)); }
        catch (Exception ex) { run.Log("Unerwarteter Fehler: " + ex.Message); }
        Dispatcher.UIThread.Post(() => _ = FinishedAsync(run));
    }

    private async Task FinishedAsync(TestRun run)
    {
        Tick(force: true);
        var cpuBench = run.AllTests.OfType<CpuBenchmark>().FirstOrDefault(b => b.Results.Count > 0);
        var gpuBench = run.AllTests.OfType<GpuStressTest>().FirstOrDefault(g => g.StopAfterSeconds > 0 && g.AverageGflops > 0);
        var lines = new List<string>();
        if (cpuBench != null) lines.Add("CPU: " + string.Join(" · ", cpuBench.ReportLines()));
        if (gpuBench != null) lines.Add($"GPU ({gpuBench.AdapterName}): {string.Join(" · ", gpuBench.ReportLines())}");
        if (lines.Count > 0) _benchResult.Text = string.Join("\n", lines);
        UpdateControls();
        bool anyRan = run.Sessions.Any(s => s.Result != SessionResult.Crashed);
        // keep the key figures for a later before/after comparison
        if (anyRan)
        {
            run.Customer = string.IsNullOrWhiteSpace(run.Customer) ? _customer.Text : run.Customer;
            var summary = RunSummary.From(run, _hub);
            _ = Task.Run(async () =>
            {
                summary.WithMachineInfo(run);
                RunArchive.Save(summary);
                // workshop history on the home server
                if (_hubClient is { } hc) await hc.UploadRunAsync(summary.ToHubRecord());
            });
        }
        if (_autoReport.IsChecked == true && anyRan) await CreateReportAsync(open: false);
    }

    /// <summary>Opens "PDF-Bericht – Inhalt wählen" (sections, preview) and creates the PDF.</summary>
    public async Task ReportDialogAsync()
    {
        var run = _run;
        if (run == null) { _reportInfo.Text = "Bitte zuerst einen Test durchführen."; return; }
        if (run.IsRunning) { _reportInfo.Text = "Der Bericht wird nach Testende erstellt."; return; }
        var dlg = CreateReportDialog();
        var choice = await dlg.ShowDialog<ReportChoice?>(this);
        if (choice == null) return;
        _cfg.ReportExcluded = choice.Excluded.ToList();
        _cfg.Save();
        await CreateReportAsync(open: true, choice.Compare);
    }

    public ReportDialog CreateReportDialog(string? compareWith = null)
    {
        var run = _run;
        string customer = _customer.Text ?? "", notes = _notes.Text ?? "", tech = _technician.Text ?? "";
        Func<ReportChoice, string>? html = run == null ? null : c => Report.Build(run, _hub, customer, notes, tech, c.Excluded, c.Compare);
        return new ReportDialog(_cfg.ReportExcluded, html, RunArchive.ForThisPc(run?.Id), compareWith);
    }

    private async Task CreateReportAsync(bool open, RunSummary? compare = null)
    {
        var run = _run;
        if (run == null) { _reportInfo.Text = "Bitte zuerst einen Test durchführen."; return; }
        if (run.IsRunning) { _reportInfo.Text = "Der Bericht wird nach Testende erstellt."; return; }
        _reportInfo.Text = "Bericht wird erstellt …";
        string customer = _customer.Text ?? "", notes = _notes.Text ?? "", tech = _technician.Text ?? "";
        _cfg.Technician = tech; _cfg.Save();
        try
        {
            var excluded = _cfg.ReportExcluded.ToHashSet();
            var res = await Task.Run(() => Report.Save(run, _hub, customer, notes, tech, _cfg.ReportFolder, _cfg.KeepHtml, excluded, compare));
            _reportInfo.Text = res.PdfPath != null ? "PDF gespeichert: " + res.PdfPath : $"{res.Problem}\n{res.HtmlPath}";
            _reportInfo.Foreground = res.PdfPath != null ? Palette.Green : Palette.Orange;
            if (open) Open(res.PdfPath ?? res.HtmlPath!);
            if (res.PdfPath != null && _hubClient is { } hc && await hc.UploadReportAsync(res.PdfPath, run.Id))
                _reportInfo.Text += "\nAuch an den Heimserver gesendet.";
        }
        catch (Exception ex)
        {
            _reportInfo.Text = "Bericht konnte nicht gespeichert werden: " + ex.Message;
            _reportInfo.Foreground = Palette.Red;
        }
    }

    private static void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }

    private void UpdateControls()
    {
        bool running = _run?.IsRunning == true;
        _testName.Text = running ? _run!.Title : TestTitle(_testPage);
        _startBtn.Content = running ? "STOPP" : _testPage == Page.Complete ? "KOMPLETTCHECK STARTEN" : "START";
        _startBtn.FontSize = !running && _testPage == Page.Complete ? 16 : 20;
        _startBtn.Background = running ? Palette.RedDark : Palette.GreenDark;
        _controlInputs.IsEnabled = !running;
        foreach (var (p, c) in _settings) c.IsEnabled = !running || p == Page.System;
        _durationField.IsVisible = _testPage is not (Page.Benchmark or Page.Complete);
    }

    // =====================================================================  periodic UI refresh

    public void Tick(bool force = false)
    {
        _tick++;
        if (_tick % 2 == 0) UpdateHubState();
        if (_hubClient != null && _tick % 10 == 0) { try { _caps = BuildCaps(); } catch { } }
        KeepAwake(_run?.IsRunning == true || _hubClient != null);
        var run = _run;

        if (run != null)
        {
            var lines = run.DrainLog();
            if (lines.Count > 0)
            {
                AppendLog(_logSmall, lines, 400);
                AppendLog(_logFull, lines, 20000);
            }

            long errors = run.ErrorCount;
            _errors.Text = errors.ToString();
            _errors.Foreground = errors > 0 ? Palette.Red : Palette.Green;
            var cur = run.Current?.Session;
            _live.Text = run.IsRunning && cur != null && cur.IsRunning ? string.Join("\n", cur.Tests.Select(t => $"{t.Name}: {t.LiveStatus}")) : "";

            if (run.IsRunning)
            {
                _state.Text = run.InPause ? "Abkühlpause" : "Test läuft";
                _state.Foreground = Palette.Accent;
                var step = run.Current;
                if (run.IsCompleteCheck && step != null)
                {
                    string stepTime = step.Session != null
                        ? step.Duration is TimeSpan sd ? $" · noch {TestSession.Format(Max0(sd - step.Session.Elapsed))}" : " · automatisch"
                        : "";
                    _step.Text = $"Schritt {run.CurrentIndex + 1} von {run.Steps.Count}: {step.Name}{stepTime}";
                    _time.Text = $"Gesamt: {TestSession.Format(run.Elapsed)} · noch ca. {FormatDuration(run.Remaining)} · fertig ca. {DateTime.Now + run.Remaining:HH:mm} Uhr";
                    _progress.Value = run.Progress;
                }
                else if (cur != null)
                {
                    _step.Text = "";
                    if (cur.Duration is TimeSpan d)
                    {
                        _time.Text = $"{TestSession.Format(cur.Elapsed)} von {TestSession.Format(d)} · noch {TestSession.Format(Max0(d - cur.Elapsed))}";
                        _progress.Value = Math.Clamp(cur.Elapsed / d, 0, 1);
                    }
                    else
                    {
                        _time.Text = $"{TestSession.Format(cur.Elapsed)}{(run.Steps[0].Duration == null && _testPage == Page.Benchmark ? " · endet automatisch" : " · unbegrenzt")}";
                        _progress.Value = 0;
                    }
                }
            }
            else if (run.EndTime != null && !run.Assessed)
            {
                _state.Text = "Auswertung läuft …";
                _state.Foreground = Palette.Accent;
            }
            else if (run.EndTime != null)
            {
                _state.Text = run.VerdictText.Length > 0 ? run.VerdictText : run.ResultText;
                _state.Foreground = run.Verdict switch
                {
                    Verdict.Green => Palette.Green,
                    Verdict.Red => Palette.Red,
                    Verdict.Yellow => Palette.Orange,
                    _ => Palette.Muted,
                };
                if (_findingsShownFor != run.Id)
                {
                    _findingsShownFor = run.Id;
                    _findingsPanel.Children.Clear();
                    var important = run.Findings.Where(x => x.Severity >= Severity.Warning).OrderByDescending(x => x.Severity).ToList();
                    foreach (var x in important.Take(6)) _findingsPanel.Children.Add(FindingRow(x, 12));
                    if (important.Count > 6) _findingsPanel.Children.Add(Label($"+ {important.Count - 6} weitere im Bericht", 11.5));
                    if (important.Count == 0 && run.Findings.Count > 0) _findingsPanel.Children.Add(Label($"{run.Findings.Count(x => x.Severity == Severity.Ok)} Prüfpunkte in Ordnung – Details im Bericht.", 11.5, Palette.Green));
                }
                _step.Text = "";
                _time.Text = $"{run.StartTime:HH:mm} – {run.EndTime:HH:mm} Uhr · Dauer {TestSession.Format(run.Elapsed)}";
                if (run.Result is RunResult.Passed or RunResult.PassedWithNotes) _progress.Value = 1;
                if (_startBtn.Content as string == "STOPP") UpdateControls();
            }

            // step status in the complete-check list
            if (run.IsCompleteCheck)
            {
                foreach (var row in _checkRows)
                {
                    var st = run.Steps.FirstOrDefault(x => x.Name == row.info.Name);
                    if (st == null) { row.status.Text = ""; continue; }
                    bool active = run.IsRunning && run.Current == st;
                    row.status.Text = active ? "● läuft" : st.ResultLabel;
                    row.status.Foreground = active ? Palette.Accent : st.SkipReason != null ? Palette.Muted : st.Session?.Result switch
                    {
                        SessionResult.Passed or SessionResult.PassedManualStop => Palette.Green,
                        SessionResult.Failed => Palette.Red,
                        SessionResult.Crashed => Palette.Orange,
                        null => Palette.Muted,
                        _ => Palette.Orange,
                    };
                }
            }
        }

        if (force || _tick % 2 == 0)
        {
            var latest = _hub.Latest;
            if (latest != null) UpdateSummary(latest);
            if (latest != null) UpdatePerf();
            if (_content.Content == _shell) UpdateCharts(run);
            if (_content.Content == _sensorsPage) _sensorTable.Update(_hub.Stats());
        }
    }

    private static TimeSpan Max0(TimeSpan t) => t > TimeSpan.Zero ? t : TimeSpan.Zero;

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

    private void UpdatePerf()
    {
        var st = Performance.Live(_hub.History(TimeSpan.FromSeconds(10)), SystemInfo.CpuName);
        static IBrush Col(bool? bad) => bad == true ? Palette.Orange : bad == false ? Palette.Green : Palette.Text;
        _perfCpu.Text = st.CpuText; _perfCpu.Foreground = Col(st.CpuThrottle);
        _perfGpu.Text = st.GpuText; _perfGpu.Foreground = Col(st.GpuThrottle);
        _perfBottleneck.Text = st.BottleneckText;
        _perfBottleneck.Foreground = st.Bottleneck switch { Bottleneck.Cpu => Palette.Orange, Bottleneck.Gpu => Palette.Green, _ => Palette.Text };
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
