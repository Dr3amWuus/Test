using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using RigCheck.Core.Sensors;

namespace RigCheck.UI;

public sealed record ChartSeries(string Name, Color Color, Func<SensorSnapshot, double?> Selector);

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

    private static readonly IBrush TitleBrush = new SolidColorBrush(Color.Parse("#9aa3b2"));
    private static readonly IBrush AxisBrush = new SolidColorBrush(Color.Parse("#6b7280"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#262b35")), 1);
    private static readonly IBrush CardBrush = new SolidColorBrush(Color.Parse("#1a1e26"));
    private static readonly IPen CardPen = new Pen(new SolidColorBrush(Color.Parse("#272c36")), 1);

    public LineChart()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) Clicked?.Invoke(this); };
    }

    /// <summary>Live mode: the last <paramref name="window"/> up to now, scrolling.</summary>
    public void SetLive(SensorSnapshot[] data, TimeSpan window)
    {
        ResetScaleIf($"live{window.TotalSeconds}");
        _data = data; _window = window; _live = true;
        InvalidateVisual();
    }

    /// <summary>Fixed range, e.g. the whole test.</summary>
    public void SetRange(SensorSnapshot[] data, DateTime start, DateTime end)
    {
        ResetScaleIf($"range{start.Ticks}");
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
        double top = 34;
        if (Series.Count > 1)
        {
            double x = 14;
            foreach (var s in Series)
            {
                var brush = new SolidColorBrush(s.Color);
                ctx.DrawEllipse(brush, null, new Point(x + 3, 37), 3, 3);
                var t = Text($"{s.Name} {Val(s)}", 10.5, TitleBrush);
                ctx.DrawText(t, new Point(x + 10, 30));
                x += t.Width + 24;
            }
            top = 50;
        }

        var plot = new Rect(44, top, Math.Max(10, b.Width - 58), Math.Max(10, b.Height - top - 22));
        if (_data.Length == 0) { DrawNoData(ctx, plot); return; }

        DateTime start, end;
        if (_live) { end = DateTime.Now - LiveDelay; start = end - _window; }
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

    private void DrawTimeAxis(DrawingContext ctx, Rect plot, DateTime start, DateTime end)
    {
        double y = plot.Bottom + 4;
        if (_live)
        {
            string w = _window.TotalMinutes >= 1 ? $"−{_window.TotalMinutes:0} min" : $"−{_window.TotalSeconds:0} s";
            ctx.DrawText(Text(w, 10, AxisBrush), new Point(plot.Left, y));
            var now = Text("jetzt", 10, AxisBrush);
            ctx.DrawText(now, new Point(plot.Right - now.Width, y));
            return;
        }
        // whole test: clock times at start, middle and end
        string F(DateTime t) => t.ToString("HH:mm", CultureInfo.InvariantCulture);
        var a = Text($"{F(start)}  ·  {Duration(end - start)}", 10, AxisBrush);
        ctx.DrawText(a, new Point(plot.Left, y));
        var e = Text(F(end), 10, AxisBrush);
        ctx.DrawText(e, new Point(plot.Right - e.Width, y));
        if (plot.Width > 360)
        {
            var m = Text(F(start + (end - start) / 2), 10, AxisBrush);
            ctx.DrawText(m, new Point(plot.Left + plot.Width / 2 - m.Width / 2, y));
        }
    }

    private static string Duration(TimeSpan d) => d.TotalHours >= 1 ? $"{(int)d.TotalHours} Std. {d.Minutes} min" : d.TotalMinutes >= 1 ? $"{(int)d.TotalMinutes} min" : $"{d.Seconds} s";

    private static void DrawNoData(DrawingContext ctx, Rect plot)
    {
        var t = Text("keine Sensordaten", 11, AxisBrush);
        ctx.DrawText(t, new Point(plot.Center.X - t.Width / 2, plot.Center.Y - t.Height / 2));
    }
}
