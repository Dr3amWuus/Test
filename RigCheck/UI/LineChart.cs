using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using RigCheck.Core.Sensors;

namespace RigCheck.UI;

public sealed record ChartSeries(string Name, Color Color, Func<SensorSnapshot, double?> Selector);

/// <summary>Lightweight live line chart for sensor history.</summary>
public sealed class LineChart : Control
{
    public string Title { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Format { get; set; } = "0";
    public double? MinRange { get; set; }
    public double? FixedMin { get; set; }
    public double? FixedMax { get; set; }
    public List<ChartSeries> Series { get; } = new();

    private SensorSnapshot[] _data = Array.Empty<SensorSnapshot>();
    private TimeSpan _window = TimeSpan.FromMinutes(5);

    private static readonly Typeface Face = new(FontFamily.Default);
    private static readonly IBrush TitleBrush = new SolidColorBrush(Color.Parse("#9aa3b2"));
    private static readonly IBrush AxisBrush = new SolidColorBrush(Color.Parse("#6b7280"));
    private static readonly IPen GridPen = new Pen(new SolidColorBrush(Color.Parse("#262b35")), 1);
    private static readonly IBrush CardBrush = new SolidColorBrush(Color.Parse("#1a1e26"));
    private static readonly IPen CardPen = new Pen(new SolidColorBrush(Color.Parse("#272c36")), 1);

    public void SetData(SensorSnapshot[] data, TimeSpan window)
    {
        _data = data;
        _window = window;
        InvalidateVisual();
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

        DateTime now = _data[^1].Time, start = now - _window;
        var series = Series.Select(s => _data.Select(d => (d.Time, v: s.Selector(d))).Where(p => p.v.HasValue && p.Time >= start).Select(p => (p.Time, v: p.v!.Value)).ToList()).ToList();
        var all = series.SelectMany(x => x).ToList();
        if (all.Count == 0) { DrawNoData(ctx, plot); return; }

        double min = FixedMin ?? all.Min(p => p.v), max = FixedMax ?? all.Max(p => p.v);
        double range = Math.Max(max - min, MinRange ?? 1);
        if (FixedMin == null) min = Math.Floor((min - range * 0.15) / 5) * 5;
        if (FixedMax == null) max = Math.Ceiling((max + range * 0.15) / 5) * 5;
        if (FixedMin == null && min < 0 && all.Min(p => p.v) >= 0) min = 0;
        if (max <= min) max = min + 1;

        for (int i = 0; i <= 4; i++)
        {
            double y = plot.Top + i * plot.Height / 4;
            ctx.DrawLine(GridPen, new Point(plot.Left, y), new Point(plot.Right, y));
            double val = max - i * (max - min) / 4;
            var lbl = Text(val.ToString(Math.Abs(max - min) < 5 ? "0.0" : "0", CultureInfo.InvariantCulture), 10, AxisBrush);
            ctx.DrawText(lbl, new Point(plot.Left - 6 - lbl.Width, y - lbl.Height / 2));
        }
        string winTxt = _window.TotalMinutes >= 1 ? $"−{_window.TotalMinutes:0} min" : $"−{_window.TotalSeconds:0} s";
        ctx.DrawText(Text(winTxt, 10, AxisBrush), new Point(plot.Left, plot.Bottom + 4));
        var nowTxt = Text("jetzt", 10, AxisBrush);
        ctx.DrawText(nowTxt, new Point(plot.Right - nowTxt.Width, plot.Bottom + 4));

        using (ctx.PushClip(plot.Inflate(1)))
        {
            for (int si = series.Count - 1; si >= 0; si--)
            {
                var pts = series[si];
                if (pts.Count < 2) continue;
                Point P((DateTime t, double v) p) => new(
                    plot.Left + (p.t - start).TotalSeconds / _window.TotalSeconds * plot.Width,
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

    private static void DrawNoData(DrawingContext ctx, Rect plot)
    {
        var t = Text("keine Sensordaten", 11, AxisBrush);
        ctx.DrawText(t, new Point(plot.Center.X - t.Width / 2, plot.Center.Y - t.Height / 2));
    }
}
