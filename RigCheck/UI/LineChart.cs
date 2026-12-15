using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RigCheck.Core.Sensors;

namespace RigCheck.UI;

public sealed record ChartSeries(string Name, Color Color, Func<SensorSnapshot, double?> Selector);

/// <summary>"Gesamter Test": when the test started (the time before is shaded) and where its steps begin.</summary>
public sealed record ChartContext(DateTime TestStart, IReadOnlyList<(DateTime Time, string Label, string Name)> Steps);

/// <summary>
/// Line chart for sensor history. Two kinds of time axis:
/// <list type="bullet">
/// <item>live: a fixed window (e.g. 30 s) that scrolls smoothly to the left (the right edge is "now")</item>
/// <item>range: a fixed start/end, e.g. the whole test</item>
/// </list>
/// </summary>
public sealed class LineChart : Control
{
    public string Title { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Format { get; set; } = "0";
    public double? MinRange { get; set; }
    public double? FixedMin { get; set; }
    public double? FixedMax { get; set; }
    public List<ChartSeries> Series { get; } = new();

    /// <summary>Raised when the chart is clicked (used to enlarge it).</summary>
    public event Action<LineChart>? Clicked;

    /// <summary>Live mode: samples are drawn this much behind "now", so the newest sample is always present.</summary>
    public static readonly TimeSpan LiveDelay = TimeSpan.FromSeconds(1.1);

    private SensorSnapshot[] _data = Array.Empty<SensorSnapshot>();
    private TimeSpan _window = TimeSpan.FromSeconds(30);
    private bool _live = true;
    private DateTime _start, _end;
    private double _yMin = double.NaN, _yMax = double.NaN;
    private string _scaleKey = "";
    private ChartContext? _ctx;
    private Point? _hover;
    private DateTime? _frozenEnd;

    private static readonly IBrush TitleBrush = new SolidColorBrush(Color.Parse("#9aa3b2"));
    private static readonly IBrush AxisBrush = new SolidColorBrush(Color.Parse("#6b7280"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#262b35")), 1);
    private static readonly IBrush CardBrush = new SolidColorBrush(Color.Parse("#1a1e26"));
    private static readonly IPen CardPen = new Pen(new SolidColorBrush(Color.Parse("#272c36")), 1);

    public LineChart()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) Clicked?.Invoke(this); };
        // crosshair: shows time and values under the mouse; the live chart stops scrolling while the mouse is on it
        PointerMoved += (_, e) => ShowCursorAt(e.GetPosition(this));
        PointerExited += (_, _) => { _hover = null; _frozenEnd = null; InvalidateVisual(); };
    }

    /// <summary>Shows the crosshair at <paramref name="p"/> (null = hide). Public for screenshots / tests.</summary>
    public void ShowCursorAt(Point? p)
    {
        _hover = p;
        if (p == null) _frozenEnd = null;
        else if (_live && _frozenEnd == null) _frozenEnd = DateTime.Now - LiveDelay;
        InvalidateVisual();
    }

    /// <summary>Live mode: the last <paramref name="window"/> up to now, scrolling.</summary>
    public void SetLive(SensorSnapshot[] data, TimeSpan window)
    {
        ResetScaleIf($"live{window.TotalSeconds}");
        _data = data; _window = window; _live = true; _ctx = null;
        InvalidateVisual();
    }

    /// <summary>Fixed range, e.g. the whole test.</summary>
    public void SetRange(SensorSnapshot[] data, DateTime start, DateTime end, ChartContext? context = null)
    {
        ResetScaleIf($"range{start.Ticks}");
        _ctx = context;
        _data = data; _start = start; _end = end > start.AddSeconds(10) ? end : start.AddSeconds(10); _live = false;
        InvalidateVisual();
    }

    private void ResetScaleIf(string key)
    {
        if (key == _scaleKey) return;
        _scaleKey = key;
        _yMin = _yMax = double.NaN;
    }

    private static FormattedText Text(string s, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(FontFamily.Default, FontStyle.Normal, weight), size, brush);

    public override void Render(DrawingContext ctx)
    {
        var b = new Rect(Bounds.Size);
        if (b.Width < 40 || b.Height < 40) return;
        ctx.DrawRectangle(CardBrush, CardPen, b.Deflate(0.5), 10, 10);

        ctx.DrawText(Text(Title, 12.5, TitleBrush, FontWeight.SemiBold), new Point(14, 10));

        // Primary value top right, further series as a small legend line below the title.
        string Val(ChartSeries s)
        {
            double? v = _data.Length > 0 ? s.Selector(_data[^1]) : null;
            return v is double d ? $"{d.ToString(Format, CultureInfo.InvariantCulture)} {Unit}" : "–";
        }
        if (Series.Count > 0)
        {
            var main = Text(Val(Series[0]), 15, new SolidColorBrush(Series[0].Color), FontWeight.Bold);
            ctx.DrawText(main, new Point(b.Width - 14 - main.Width, 8));
        }
        // whole test: Ø and max of every series during the test (without the 30 s before the start)
        string Stats(ChartSeries s)
        {
            var v = _data.Where(d => d.Time >= _ctx!.TestStart && d.Time <= _end).Select(s.Selector).Where(x => x.HasValue).Select(x => x!.Value).ToList();
            return v.Count == 0 ? "–" : $"Ø {v.Average().ToString(Format, CultureInfo.InvariantCulture)} · max {V(v.Max())}";
        }
        bool stats = !_live && _ctx != null;
        double top = 34;
        if (Series.Count > 1 || stats)
        {
            double x = 14;
            foreach (var s in Series)
            {
                var brush = new SolidColorBrush(s.Color);
                ctx.DrawEllipse(brush, null, new Point(x + 3, 37), 3, 3);
                string name = Series.Count > 1 ? s.Name + " " : stats ? "im Test " : "";
                var t = Text(name + (stats ? Stats(s) : Val(s)), 10.5, TitleBrush);
                ctx.DrawText(t, new Point(x + 10, 30));
                x += t.Width + 24;
            }
            top = 50;
        }

        var plot = new Rect(44, top, Math.Max(10, b.Width - 58), Math.Max(10, b.Height - top - 22));
        if (_data.Length == 0) { DrawNoData(ctx, plot); return; }

        DateTime start, end;
        if (_live) { end = _frozenEnd ?? DateTime.Now - LiveDelay; start = end - _window; }
        else { start = _start; end = _end; }
        double span = Math.Max(1, (end - start).TotalSeconds);

        // one point list per series; long ranges are reduced to min/max per pixel column (peaks stay visible)
        var series = Series.Select(s => Reduce(_data.Select(d => (d.Time, v: s.Selector(d)))
            .Where(p => p.v.HasValue && p.Time >= start.AddSeconds(-2) && p.Time <= end.AddSeconds(2))
            .Select(p => (p.Time, v: p.v!.Value)).ToList(), start, span, plot.Width)).ToList();
        var all = series.SelectMany(x => x).ToList();
        if (all.Count == 0) { DrawNoData(ctx, plot); return; }

        var (min, max) = Scale(all.Min(p => p.v), all.Max(p => p.v));

        for (int i = 0; i <= 4; i++)
        {
            double y = plot.Top + i * plot.Height / 4;
            ctx.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            double val = max - i * (max - min) / 4;
            var lbl = Text(val.ToString(Math.Abs(max - min) < 5 ? "0.0" : "0", CultureInfo.InvariantCulture), 10, AxisBrush);
            ctx.DrawText(lbl, new Point(plot.Left - 6 - lbl.Width, y - lbl.Height / 2));
        }
        DrawTimeAxis(ctx, plot, start, end);
        if (_ctx != null && !_live) DrawSteps(ctx, plot, start, span);

        using (ctx.PushClip(plot.Inflate(1)))
        {
            for (int si = series.Count - 1; si >= 0; si--)
            {
                var pts = series[si];
                if (pts.Count < 2) continue;
                Point P((DateTime t, double v) p) => new(
                    plot.Left + (p.t - start).TotalSeconds / span * plot.Width,
                    plot.Bottom - (p.v - min) / (max - min) * plot.Height);

                var color = Series[si].Color;
                if (si == 0)
                {
                    var area = new StreamGeometry();
                    using (var g = area.Open())
                    {
                        g.BeginFigure(new Point(P(pts[0]).X, plot.Bottom), true);
                        foreach (var p in pts) g.LineTo(P(p));
                        g.LineTo(new Point(P(pts[^1]).X, plot.Bottom));
                        g.EndFigure(true);
                    }
                    var fill = new LinearGradientBrush
                    {
                        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                        GradientStops = { new GradientStop(Color.FromArgb(70, color.R, color.G, color.B), 0), new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1) },
                    };
                    ctx.DrawGeometry(fill, null, area);
                }
                var line = new StreamGeometry();
                using (var g = line.Open())
                {
                    g.BeginFigure(P(pts[0]), false);
                    foreach (var p in pts.Skip(1)) g.LineTo(P(p));
                    g.EndFigure(false);
                }
                ctx.DrawGeometry(null, new Pen(new SolidColorBrush(color), si == 0 ? 2 : 1.4), line);
            }
        }

        Point At(DateTime t, double v) => new(plot.Left + (t - start).TotalSeconds / span * plot.Width, plot.Bottom - (v - min) / (max - min) * plot.Height);
        DrawMaxMarker(ctx, plot, start, end, At);
        if (_hover is Point hp && hp.X >= plot.Left - 2 && hp.X <= plot.Right + 2 && hp.Y >= 0 && hp.Y <= b.Height)
            DrawCursor(ctx, b, plot, start.AddSeconds((Math.Clamp(hp.X, plot.Left, plot.Right) - plot.Left) / plot.Width * span), At);
    }

    private static readonly IBrush TipBrush = new SolidColorBrush(Color.Parse("#0d1016"), 0.94);
    private static readonly IPen TipPen = new Pen(new SolidColorBrush(Color.Parse("#3a4150")), 1);
    private static readonly IPen CursorPen = new Pen(new SolidColorBrush(Color.Parse("#c9ced8"), 0.55), 1, new DashStyle(new double[] { 3, 3 }, 0));
    private static readonly IBrush TextBrush = new SolidColorBrush(Color.Parse("#e6e8eb"));

    /// <summary>Sample closest to <paramref name="t"/> (the data is sorted by time), null if none within 3 s.</summary>
    private SensorSnapshot? Nearest(DateTime t)
    {
        var d = _data;
        if (d.Length == 0) return null;
        int lo = 0, hi = d.Length - 1;
        while (lo < hi) { int mid = (lo + hi) / 2; if (d[mid].Time < t) lo = mid + 1; else hi = mid; }
        var best = d[lo];
        if (lo > 0 && (t - d[lo - 1].Time).Duration() < (best.Time - t).Duration()) best = d[lo - 1];
        return (best.Time - t).Duration() <= TimeSpan.FromSeconds(3) ? best : null;
    }

    private string V(double v) => $"{v.ToString(Format, CultureInfo.InvariantCulture)} {Unit}".TrimEnd();

    /// <summary>Marks the highest value of the main series in the visible range ("max 85 °C · 14:32:10").</summary>
    private void DrawMaxMarker(DrawingContext ctx, Rect plot, DateTime start, DateTime end, Func<DateTime, double, Point> at)
    {
        if (Series.Count == 0) return;
        if (!_live && _ctx != null && _ctx.TestStart > start) start = _ctx.TestStart; // only the test itself
        var sel = Series[0].Selector;
        SensorSnapshot? top = null; double topV = double.MinValue;
        foreach (var d in _data)
        {
            if (d.Time < start || d.Time > end || sel(d) is not double v) continue;
            if (v > topV) { topV = v; top = d; }
        }
        if (top == null) return;
        var p = at(top.Time, topV);
        var brush = new SolidColorBrush(Series[0].Color);
        ctx.DrawEllipse(TipBrush, new Pen(brush, 2), p, 4, 4);
        if (plot.Height < 45) return; // small charts: only the ring, no label
        var t = Text($"max {V(topV)} · {top.Time:HH:mm:ss}", 10, TextBrush, FontWeight.SemiBold);
        double x = Math.Clamp(p.X - t.Width / 2, plot.Left + 2, plot.Right - t.Width - 2);
        double y = p.Y - t.Height - 9;
        if (y < plot.Top - 2) y = p.Y + 8;
        ctx.DrawRectangle(TipBrush, null, new Rect(x - 5, y - 1, t.Width + 10, t.Height + 2), 4, 4);
        ctx.DrawText(t, new Point(x, y));
    }

    /// <summary>Vertical line under the mouse with the time and the values of all series at that moment.</summary>
    private void DrawCursor(DrawingContext ctx, Rect bounds, Rect plot, DateTime t, Func<DateTime, double, Point> at)
    {
        var snap = Nearest(t);
        double x = Math.Clamp(snap != null ? at(snap.Time, 0).X : _hover!.Value.X, plot.Left, plot.Right);
        ctx.DrawLine(CursorPen, new Point(x, plot.Top), new Point(x, plot.Bottom));

        var lines = new List<(Color? c, FormattedText text)>();
        var when = snap?.Time ?? t;
        string head = when.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        if (_live) head += $"  ·  vor {Math.Max(0, (DateTime.Now - when).TotalSeconds):0} s";
        lines.Add((null, Text(head, 11, TitleBrush, FontWeight.SemiBold)));
        if (!_live && _ctx != null)
        {
            string phase = when < _ctx.TestStart ? "vor dem Teststart"
                : _ctx.Steps.LastOrDefault(st => st.Time <= when) is { Name: not null } st && _ctx.Steps.Count > 0 ? $"{st.Label}. {st.Name}" : "";
            if (phase.Length > 0) lines.Add((null, Text(phase, 10.5, TitleBrush)));
        }
        foreach (var s in Series)
        {
            double? v = snap != null ? s.Selector(snap) : null;
            if (v is double d) ctx.DrawEllipse(new SolidColorBrush(s.Color), new Pen(TipBrush, 2), at(snap!.Time, d), 4.5, 4.5);
            string name = Series.Count > 1 ? s.Name + ": " : "";
            lines.Add((s.Color, Text(name + (v is double vv ? V(vv) : "–"), 12, TextBrush, FontWeight.SemiBold)));
        }

        double w = lines.Max(l => l.text.Width + (l.c != null ? 14 : 0)) + 18;
        double h = lines.Sum(l => l.text.Height + 2) + 12;
        double bx = x + 12 + w <= bounds.Width - 4 ? x + 12 : x - 12 - w;
        double by = Math.Clamp((_hover?.Y ?? plot.Top) - h / 2, 4, bounds.Height - h - 4);
        ctx.DrawRectangle(TipBrush, TipPen, new Rect(bx, by, w, h), 6, 6);
        double y = by + 6;
        foreach (var (c, text) in lines)
        {
            double tx = bx + 9;
            if (c is Color col) { ctx.DrawEllipse(new SolidColorBrush(col), null, new Point(tx + 4, y + text.Height / 2), 4, 4); tx += 14; }
            ctx.DrawText(text, new Point(tx, y));
            y += text.Height + 2;
        }
    }

    /// <summary>
    /// Y axis range. Rounded to steps of 5 and kept stable: it only changes when values leave it
    /// or the values use less than 40 % of it (prevents the axis from jumping every second).
    /// </summary>
    private (double min, double max) Scale(double lo, double hi)
    {
        double range = Math.Max(hi - lo, MinRange ?? 1);
        double min = FixedMin ?? Math.Floor((lo - range * 0.15) / 5) * 5;
        double max = FixedMax ?? Math.Ceiling((hi + range * 0.15) / 5) * 5;
        if (FixedMin == null && min < 0 && lo >= 0) min = 0;
        if (max <= min) max = min + 1;

        bool keep = !double.IsNaN(_yMin) && lo >= _yMin && hi <= _yMax && (max - min) >= 0.4 * (_yMax - _yMin);
        if (!keep) { _yMin = min; _yMax = max; }
        return (_yMin, _yMax);
    }

    private static List<(DateTime t, double v)> Reduce(List<(DateTime t, double v)> pts, DateTime start, double span, double width)
    {
        int buckets = Math.Max(10, (int)width);
        if (pts.Count <= buckets * 2) return pts;
        var result = new List<(DateTime, double)>(buckets * 2);
        int i = 0;
        for (int bkt = 0; bkt < buckets && i < pts.Count; bkt++)
        {
            double limit = (bkt + 1) * span / buckets;
            (DateTime t, double v)? lo = null, hi = null;
            while (i < pts.Count && ((pts[i].t - start).TotalSeconds < limit || bkt == buckets - 1))
            {
                var p = pts[i++];
                if (lo == null || p.v < lo.Value.v) lo = p;
                if (hi == null || p.v > hi.Value.v) hi = p;
            }
            if (lo == null) continue;
            if (lo.Value.t <= hi!.Value.t) { result.Add(lo.Value); if (hi.Value.t != lo.Value.t) result.Add(hi.Value); }
            else { result.Add(hi.Value); result.Add(lo.Value); }
        }
        return result;
    }

    private static readonly IPen TickPen = new Pen(new SolidColorBrush(Color.Parse("#20252e")), 1);
    private static readonly int[] TickSteps = { 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600, 7200, 10800, 21600 };

    /// <summary>Clock times along the bottom (e.g. every minute) with faint vertical lines.</summary>
    private void DrawTimeAxis(DrawingContext ctx, Rect plot, DateTime start, DateTime end)
    {
        double y = plot.Bottom + 4;
        double span = Math.Max(1, (end - start).TotalSeconds);
        int step = TickSteps.FirstOrDefault(st => span / st <= Math.Max(2, plot.Width / 62), TickSteps[^1]);
        string fmt = step < 60 ? "HH:mm:ss" : "HH:mm";
        double rightReserve = 0;
        if (_live)
        {
            var now = Text(_frozenEnd != null ? "angehalten" : "jetzt", 10, _frozenEnd != null ? TitleBrush : AxisBrush);
            ctx.DrawText(now, new Point(plot.Right - now.Width, y));
            rightReserve = now.Width + 8;
        }
        long firstTick = (long)Math.Ceiling(start.Ticks / (double)TimeSpan.TicksPerSecond / step) * step;
        for (long t = firstTick; ; t += step)
        {
            var when = new DateTime(t * TimeSpan.TicksPerSecond);
            if (when > end) break;
            double x = plot.Left + (when - start).TotalSeconds / span * plot.Width;
            ctx.DrawLine(TickPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var lbl = Text(when.ToString(fmt, CultureInfo.InvariantCulture), 10, AxisBrush);
            double lx = x - lbl.Width / 2;
            if (lx < plot.Left - 4 || lx + lbl.Width > plot.Right - rightReserve) continue;
            ctx.DrawText(lbl, new Point(lx, y));
        }
    }

    private static readonly IBrush PreBrush = new SolidColorBrush(Color.Parse("#000000"), 0.28);
    private static readonly IPen StepPen = new Pen(new SolidColorBrush(Color.Parse("#7b8494"), 0.7), 1, new DashStyle(new double[] { 4, 3 }, 0));

    /// <summary>Shades the time before the test and marks where each step of a complete check begins.</summary>
    private void DrawSteps(DrawingContext ctx, Rect plot, DateTime start, double span)
    {
        double X(DateTime t) => plot.Left + (t - start).TotalSeconds / span * plot.Width;
        double xs = Math.Clamp(X(_ctx!.TestStart), plot.Left, plot.Right);
        if (xs > plot.Left + 1)
        {
            ctx.DrawRectangle(PreBrush, null, new Rect(plot.Left, plot.Top, xs - plot.Left, plot.Height));
            var pre = Text("vor Start", 9.5, AxisBrush);
            if (xs - plot.Left > pre.Width + 6) ctx.DrawText(pre, new Point(plot.Left + 3, plot.Top + 2));
        }
        double lastLabel = double.MinValue;
        foreach (var (time, label, _) in _ctx.Steps)
        {
            double x = X(time);
            if (x < plot.Left || x > plot.Right) continue;
            ctx.DrawLine(StepPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var t = Text(label, 9.5, TitleBrush, FontWeight.SemiBold);
            if (x - lastLabel < t.Width + 6) continue;
            ctx.DrawText(t, new Point(x + 3, plot.Top + 2));
            lastLabel = x;
        }
    }

    private static string Duration(TimeSpan d) => d.TotalHours >= 1 ? $"{(int)d.TotalHours} Std. {d.Minutes} min" : d.TotalMinutes >= 1 ? $"{(int)d.TotalMinutes} min" : $"{d.Seconds} s";

    private static void DrawNoData(DrawingContext ctx, Rect plot)
    {
        var t = Text("keine Sensordaten", 11, AxisBrush);
        ctx.DrawText(t, new Point(plot.Center.X - t.Width / 2, plot.Center.Y - t.Height / 2));
    }
}
