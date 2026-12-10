using System.Globalization;
using System.Net;
using System.Text;
using RigCheck.Core.Hardware;
using RigCheck.Core.Sensors;

namespace RigCheck.Core;

/// <summary>Creates a self-contained HTML report (system, result, errors, sensor statistics, charts).</summary>
public static class Report
{
    public static string DefaultFolder
    {
        get
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(docs)) docs = Path.GetTempPath();
            return Path.Combine(docs, "RigCheck", "Berichte");
        }
    }

    public static string Save(TestSession session, SensorHub hub, string customer, string notes, string? folder = null)
    {
        folder ??= DefaultFolder;
        Directory.CreateDirectory(folder);
        string safeCustomer = string.Concat((customer ?? "").Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ')).Trim().Replace(' ', '_');
        string name = $"RigCheck_{session.StartTime:yyyy-MM-dd_HH-mm}{(safeCustomer.Length > 0 ? "_" + safeCustomer : "")}.html";
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, Build(session, hub, customer ?? "", notes ?? ""), Encoding.UTF8);
        return path;
    }

    private static string E(string s) => WebUtility.HtmlEncode(s);
    // InvariantGlobalization is on, so build the German number format by hand.
    private static readonly NumberFormatInfo De = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };
    private static string N(double v, string fmt = "0.0") => v.ToString(fmt, De);

    public static string Build(TestSession s, SensorHub hub, string customer, string notes)
    {
        var (totalRam, _) = SystemInfo.Memory();
        var sb = new StringBuilder();
        string color = s.Result switch
        {
            SessionResult.Passed or SessionResult.PassedManualStop => "#1f9d55",
            SessionResult.Failed or SessionResult.Crashed => "#d64545",
            _ => "#8a8f98",
        };

        sb.Append("<!DOCTYPE html><html lang=\"de\"><head><meta charset=\"utf-8\"><title>RigCheck Bericht</title><style>");
        sb.Append(@"body{font-family:Segoe UI,Inter,Arial,sans-serif;margin:32px auto;max-width:980px;color:#1d2026;background:#fff}
h1{margin:0;font-size:26px}h2{font-size:17px;margin:28px 0 8px;border-bottom:2px solid #e6e8ec;padding-bottom:4px}
.sub{color:#6b7280;margin-top:4px}.banner{margin-top:18px;padding:16px 20px;border-radius:10px;color:#fff;font-size:20px;font-weight:600}
table{border-collapse:collapse;width:100%;font-size:13.5px}td,th{padding:5px 8px;border-bottom:1px solid #eceef1;text-align:left;vertical-align:top}
th{background:#f6f7f9;font-weight:600}td.n{text-align:right;font-variant-numeric:tabular-nums}.k{width:190px;color:#4b5563}
.err{color:#b42318;font-family:Consolas,monospace;font-size:12.5px}.charts{display:grid;grid-template-columns:1fr 1fr;gap:14px}
.chart{border:1px solid #e6e8ec;border-radius:8px;padding:8px}.chart b{font-size:13px}.foot{margin-top:36px;color:#9ca3af;font-size:12px}
@media print{body{margin:10mm}}");
        sb.Append("</style></head><body>");
        sb.Append("<h1>RigCheck – Stabilitätsbericht</h1>");
        sb.Append($"<div class=\"sub\">{E(s.Title)} · {s.StartTime:dd.MM.yyyy HH:mm} Uhr · Dauer {E(TestSession.Format(s.Elapsed))}</div>");
        sb.Append($"<div class=\"banner\" style=\"background:{color}\">{E(s.ResultText)}</div>");

        if (!string.IsNullOrWhiteSpace(customer) || !string.IsNullOrWhiteSpace(notes))
        {
            sb.Append("<h2>Auftrag</h2><table>");
            if (!string.IsNullOrWhiteSpace(customer)) sb.Append($"<tr><td class=k>Kunde / Auftrag</td><td>{E(customer)}</td></tr>");
            if (!string.IsNullOrWhiteSpace(notes)) sb.Append($"<tr><td class=k>Notizen</td><td>{E(notes).Replace("\n", "<br>")}</td></tr>");
            sb.Append("</table>");
        }

        sb.Append("<h2>System</h2><table>");
        sb.Append($"<tr><td class=k>Prozessor</td><td>{E(SystemInfo.CpuName)} ({Topology.PhysicalCount} Kerne / {Topology.LogicalCount} Threads)</td></tr>");
        sb.Append($"<tr><td class=k>Befehlssätze</td><td>{E(SystemInfo.InstructionSets)}</td></tr>");
        sb.Append($"<tr><td class=k>Arbeitsspeicher</td><td>{E(SystemInfo.FormatBytes(totalRam))}");
        foreach (var m in SystemInfo.MemoryModules()) sb.Append($"<br><span style=\"color:#6b7280\">{E(m)}</span>");
        sb.Append("</td></tr>");
        foreach (var g in SystemInfo.Gpus) sb.Append($"<tr><td class=k>Grafikkarte</td><td>{E(g.Name)} ({E(SystemInfo.FormatBytes(g.DedicatedVideoMemory))})</td></tr>");
        sb.Append($"<tr><td class=k>Mainboard</td><td>{E(SystemInfo.Mainboard)}</td></tr>");
        sb.Append($"<tr><td class=k>Betriebssystem</td><td>{E(SystemInfo.OsName)}</td></tr>");
        sb.Append("</table>");

        sb.Append("<h2>Tests</h2><table><tr><th>Test</th><th>Einstellungen</th><th>Fehler</th><th>Leistung (zuletzt)</th></tr>");
        foreach (var t in s.Tests)
            sb.Append($"<tr><td>{E(t.Name)}</td><td>{E(t.Settings)}</td><td class=n>{t.ErrorCount}</td><td>{E(t.LiveStatus)}</td></tr>");
        sb.Append("</table>");
        foreach (var t in s.Tests)
        {
            var lines = t.ReportLines().ToList();
            if (lines.Count == 0) continue;
            sb.Append($"<p><b>{E(t.Name)}</b><br>{string.Join("<br>", lines.Select(E))}</p>");
        }
        sb.Append($"<p>Temperaturlimits: CPU {s.CpuTempLimit:0} °C, GPU {s.GpuTempLimit:0} °C · Bei Fehler stoppen: {(s.StopOnError ? "ja" : "nein")}</p>");

        var history = hub.HistorySince(s.StartTime.AddSeconds(-1));
        if (history.Length > 2)
        {
            sb.Append("<h2>Verlauf</h2><div class=\"charts\">");
            sb.Append(Chart("CPU-Temperatur", "°C", history, h => h.CpuTemp, "#e4572e"));
            sb.Append(Chart("CPU-Leistung", "W", history, h => h.CpuPower, "#f3a712"));
            sb.Append(Chart("CPU-Takt (Ø)", "MHz", history, h => h.CpuClock, "#29b6f6"));
            sb.Append(Chart("GPU-Temperatur", "°C", history, h => h.GpuTemp, "#a259ff"));
            sb.Append(Chart("GPU-Leistung", "W", history, h => h.GpuPower, "#7bc950"));
            sb.Append(Chart("Auslastung CPU", "%", history, h => h.CpuLoad, "#5c7cfa"));
            sb.Append("</div>");
        }

        var stats = hub.Stats().Where(x => x.Count > 0 && x.Last.Type is "Temperature" or "Power" or "Clock" or "Voltage" or "Fan" or "Load")
            .OrderBy(x => x.Last.Kind).ThenBy(x => x.Last.Hardware).ThenBy(x => x.Last.Type).ThenBy(x => x.Last.Name).ToList();
        if (stats.Count > 0)
        {
            sb.Append("<h2>Sensoren während des Tests</h2><table><tr><th>Hardware</th><th>Sensor</th><th>Min</th><th>Ø</th><th>Max</th></tr>");
            foreach (var st in stats)
            {
                string fmt = st.Last.Unit == "V" ? "0.000" : st.Last.Unit is "MHz" or "U/min" ? "0" : "0.0";
                sb.Append($"<tr><td>{E(st.Last.Hardware)}</td><td>{E(st.Last.Name)}</td><td class=n>{N(st.Min, fmt)} {E(st.Last.Unit)}</td><td class=n>{N(st.Avg, fmt)} {E(st.Last.Unit)}</td><td class=n>{N(st.Max, fmt)} {E(st.Last.Unit)}</td></tr>");
            }
            sb.Append("</table>");
        }

        var errors = s.Errors;
        if (errors.Count > 0)
        {
            sb.Append($"<h2>Fehler ({s.ErrorCount})</h2><table>");
            foreach (var e in errors.Take(200))
                sb.Append($"<tr><td style=\"width:80px\">{e.Time:HH:mm:ss}</td><td style=\"width:90px\">{E(e.Source)}</td><td class=err>{E(e.Message)}</td></tr>");
            sb.Append("</table>");
        }

        sb.Append("<h2>Protokoll</h2><pre style=\"font-size:12px;background:#f6f7f9;padding:10px;border-radius:8px;white-space:pre-wrap\">");
        foreach (var l in s.FullLog.TakeLast(400)) sb.Append(E(l)).Append('\n');
        sb.Append("</pre>");
        sb.Append($"<div class=\"foot\">Erstellt mit RigCheck {typeof(Report).Assembly.GetName().Version?.ToString(3)} am {DateTime.Now:dd.MM.yyyy HH:mm}</div>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static string Chart(string title, string unit, SensorSnapshot[] h, Func<SensorSnapshot, double?> sel, string color)
    {
        var pts = h.Select(x => (t: x.Time, v: sel(x))).Where(p => p.v.HasValue).Select(p => (p.t, v: p.v!.Value)).ToList();
        if (pts.Count < 2) return "";
        const double W = 460, H = 150, L = 42, B = 18;
        double min = pts.Min(p => p.v), max = pts.Max(p => p.v);
        if (max - min < 1) { max += 1; min -= 1; }
        double pad = (max - min) * 0.1; bool nonNeg = min >= 0; min -= pad; max += pad;
        if (nonNeg && min < 0) min = 0;
        string axisFmt = max - min < 10 ? "0.0" : "0";
        var t0 = pts[0].t; double span = Math.Max(1, (pts[^1].t - t0).TotalSeconds);
        var ci = CultureInfo.InvariantCulture;
        string path = string.Join(" ", pts.Select((p, i) =>
            $"{(i == 0 ? "M" : "L")}{(L + (p.t - t0).TotalSeconds / span * (W - L - 6)).ToString("0.0", ci)},{(6 + (1 - (p.v - min) / (max - min)) * (H - B - 6)).ToString("0.0", ci)}"));
        var sb = new StringBuilder();
        sb.Append($"<div class=\"chart\"><b>{E(title)}</b> <span style=\"color:#6b7280;font-size:12px\">min {N(pts.Min(p => p.v), "0")} · Ø {N(pts.Average(p => p.v), "0")} · max {N(pts.Max(p => p.v), "0")} {E(unit)}</span>");
        sb.Append($"<svg viewBox=\"0 0 {W} {H}\" width=\"100%\">");
        for (int i = 0; i <= 3; i++)
        {
            double y = 6 + i * (H - B - 6) / 3; double val = max - i * (max - min) / 3;
            sb.Append($"<line x1=\"{L}\" x2=\"{W - 6}\" y1=\"{y.ToString("0.0", ci)}\" y2=\"{y.ToString("0.0", ci)}\" stroke=\"#eceef1\"/>");
            sb.Append($"<text x=\"{L - 4}\" y=\"{(y + 4).ToString("0.0", ci)}\" font-size=\"10\" text-anchor=\"end\" fill=\"#6b7280\">{N(val, axisFmt)}</text>");
        }
        sb.Append($"<text x=\"{L}\" y=\"{H - 3}\" font-size=\"10\" fill=\"#6b7280\">0</text>");
        sb.Append($"<text x=\"{W - 6}\" y=\"{H - 3}\" font-size=\"10\" text-anchor=\"end\" fill=\"#6b7280\">{E(TestSession.Format(TimeSpan.FromSeconds(span)))}</text>");
        sb.Append($"<path d=\"{path}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"1.6\"/></svg></div>");
        return sb.ToString();
    }
}
