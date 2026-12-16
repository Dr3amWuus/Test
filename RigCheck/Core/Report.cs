using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using RigCheck.Core.Checks;
using RigCheck.Core.Hardware;
using RigCheck.Core.Sensors;
using RigCheck.Core.Tests;

namespace RigCheck.Core;

/// <summary>Creates the customer report (HTML, converted to PDF with the Edge/Chrome print engine).</summary>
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

    public sealed record SaveResult(string? PdfPath, string? HtmlPath, string? Problem);

    /// <summary>Sections of the report that can be switched off (key, label, short description).</summary>
    public static readonly (string Key, string Label, string Hint)[] Sections =
    {
        ("assessment", "Bewertung", "Handlungsbedarf, Hinweise und was in Ordnung ist"),
        ("system", "System", "Prozessor, Arbeitsspeicher, Grafikkarte, Mainboard, Windows"),
        ("compare", "Vorher / Nachher", "Vergleich mit einem früheren Test dieses PCs (oben auswählen)"),
        ("inventory", "Teileliste mit Seriennummern", "Mainboard, BIOS, RAM, Grafikkarte, Laufwerke, Netzwerk, Monitore"),
        ("drives", "Laufwerke", "SMART-Zustand, Lebensdauer, Temperaturen"),
        ("drivers", "Treiber", "Grafik-, Chipsatz-, Audio- und Netzwerktreiber mit Version und Alter"),
        ("crashes", "Abstürze & Bluescreens", "Bluescreens der letzten 90 Tage mit Erklärung und wahrscheinlicher Ursache"),
        ("overview", "Testübersicht", "Tabelle aller Tests mit Ergebnis und Höchstwerten"),
        ("details", "Details je Test", "Einstellungen und Messwerte jedes Tests"),
        ("perf", "Drosselung & Engpass", "Thermal Throttling von CPU/GPU und CPU- oder GPU-Limit"),
        ("charts", "Verlaufsdiagramme", "Temperaturen, Leistung, Takt und Auslastung über die Zeit"),
        ("sensors", "Sensorwerte-Tabelle", "Min / Ø / Max aller Sensoren"),
        ("whea", "Hardwarefehler (WHEA)", "Von Windows gemeldete Hardwarefehler während des Tests"),
        ("errors", "Fehlerliste", "Jeder gefundene Rechen-/Speicherfehler mit Uhrzeit"),
        ("log", "Komplettes Protokoll", "Das ganze Testprotokoll (letzte 250 Zeilen)"),
    };

    /// <summary>Saves the report as PDF (and HTML if requested or if the PDF could not be created).</summary>
    public static SaveResult Save(TestRun run, SensorHub hub, string customer, string notes, string technician, string? folder = null, bool keepHtml = false, ICollection<string>? excluded = null, RunSummary? compare = null)
    {
        folder = string.IsNullOrWhiteSpace(folder) ? DefaultFolder : folder;
        Directory.CreateDirectory(folder);
        string safe = string.Concat((customer ?? "").Where(c => char.IsLetterOrDigit(c) || c is '-' or '_' or ' ' or '.')).Trim();
        if (safe.Length > 60) safe = safe[..60];
        string baseName = $"{run.StartTime:yyyy-MM-dd HH-mm} RigCheck {(run.IsCompleteCheck ? "Komplettcheck" : run.Title)}{(safe.Length > 0 ? " - " + safe : "")}";
        foreach (var c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');

        string html = Build(run, hub, customer ?? "", notes ?? "", technician ?? "", excluded, compare);
        string htmlPath = Path.Combine(folder, baseName + ".html");
        string pdfPath = Path.Combine(folder, baseName + ".pdf");

        string? problem = HtmlToPdf(html, pdfPath);
        if (problem == null)
        {
            if (keepHtml) File.WriteAllText(htmlPath, html, Encoding.UTF8);
            return new SaveResult(pdfPath, keepHtml ? htmlPath : null, null);
        }
        File.WriteAllText(htmlPath, html, Encoding.UTF8);
        return new SaveResult(null, htmlPath, problem);
    }

    // =====================================================================  PDF

    /// <summary>Finds Microsoft Edge (installed on every Windows 10/11) or Chrome/Chromium.</summary>
    public static string? FindBrowser()
    {
        var env = Environment.GetEnvironmentVariable("RIGCHECK_BROWSER");
        if (!string.IsNullOrEmpty(env) && File.Exists(env)) return env;
        var candidates = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            foreach (var root in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     })
            {
                if (string.IsNullOrEmpty(root)) continue;
                candidates.Add(Path.Combine(root, @"Microsoft\Edge\Application\msedge.exe"));
                candidates.Add(Path.Combine(root, @"Google\Chrome\Application\chrome.exe"));
            }
        }
        else
        {
            candidates.AddRange(new[] { "/usr/bin/chromium", "/usr/bin/chromium-browser", "/usr/bin/google-chrome", "/usr/bin/microsoft-edge" });
        }
        return candidates.FirstOrDefault(File.Exists);
    }

    /// <summary>Converts HTML to PDF with the headless browser. Returns null on success, otherwise the problem.</summary>
    public static string? HtmlToPdf(string html, string pdfPath)
    {
        string? browser = FindBrowser();
        if (browser == null) return "Microsoft Edge / Chrome wurde nicht gefunden – Bericht wurde als HTML gespeichert.";
        string tmp = Path.Combine(Path.GetTempPath(), "RigCheck_pdf_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            string htmlFile = Path.Combine(tmp, "report.html");
            File.WriteAllText(htmlFile, html, Encoding.UTF8);
            if (File.Exists(pdfPath)) File.Delete(pdfPath);

            var psi = new ProcessStartInfo(browser) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in new[]
                     {
                         "--headless", "--disable-gpu", "--no-first-run", "--no-default-browser-check", "--disable-extensions",
                         "--disable-sync", "--no-pdf-header-footer", "--print-to-pdf-no-header",
                         $"--user-data-dir={Path.Combine(tmp, "profile")}", $"--print-to-pdf={pdfPath}", new Uri(htmlFile).AbsoluteUri,
                     })
                psi.ArgumentList.Add(a);
            if (!OperatingSystem.IsWindows() && Environment.UserName == "root") psi.ArgumentList.Insert(0, "--no-sandbox");

            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEndAsync();
            p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(120_000)) { try { p.Kill(true); } catch { } return "PDF-Erstellung hat zu lange gedauert – Bericht wurde als HTML gespeichert."; }
            for (int i = 0; i < 20 && !(File.Exists(pdfPath) && new FileInfo(pdfPath).Length > 0); i++) Thread.Sleep(100);
            return File.Exists(pdfPath) && new FileInfo(pdfPath).Length > 0 ? null : "PDF konnte nicht erstellt werden – Bericht wurde als HTML gespeichert.";
        }
        catch (Exception ex) { return $"PDF konnte nicht erstellt werden ({ex.Message}) – Bericht wurde als HTML gespeichert."; }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    // =====================================================================  HTML

    private static string E(string s) => WebUtility.HtmlEncode(s);
    private static string Col(Severity s) => s switch { Severity.Critical => "#d64545", Severity.Warning => "#d08a12", Severity.Info => "#3b82f6", _ => "#1f9d55" };
    // InvariantGlobalization is on, so build the German number format by hand.
    private static readonly NumberFormatInfo De = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };
    private static string N(double v, string fmt = "0.0") => v.ToString(fmt, De);
    private static string N(double? v, string fmt, string unit) => v is double d ? $"{N(d, fmt)} {unit}" : "–";

    private static string ResultColor(RunResult r) => r switch
    {
        RunResult.Passed => "#1f9d55",
        RunResult.PassedWithNotes => "#3d8f5a",
        RunResult.Failed => "#d64545",
        _ => "#8a8f98",
    };

    private static string StepColor(RunStep s) => s.SkipReason != null ? "#8a8f98" : s.Session?.Result switch
    {
        SessionResult.Passed or SessionResult.PassedManualStop => "#1f9d55",
        SessionResult.Failed => "#d64545",
        SessionResult.Crashed => "#c07a00",
        _ => "#8a8f98",
    };

    public static string Build(TestRun run, SensorHub hub, string customer, string notes, string technician, ICollection<string>? excluded = null, RunSummary? compare = null)
    {
        bool Has(string key) => excluded == null || !excluded.Contains(key);
        var (totalRam, _) = SystemInfo.Memory();
        var history = hub.HistorySince(run.StartTime.AddSeconds(-1)).Where(h => h.Time <= (run.EndTime ?? DateTime.Now).AddSeconds(1)).ToArray();
        var sb = new StringBuilder();
        string title = $"RigCheck Stabilitätsbericht {run.StartTime:dd.MM.yyyy}{(string.IsNullOrWhiteSpace(customer) ? "" : " – " + customer)}";

        sb.Append($"<!DOCTYPE html><html lang=\"de\"><head><meta charset=\"utf-8\"><title>{E(title)}</title><style>");
        sb.Append(@"@page{size:A4;margin:13mm 12mm}
*{-webkit-print-color-adjust:exact;print-color-adjust:exact;box-sizing:border-box}
body{font-family:'Segoe UI',Inter,Arial,sans-serif;margin:28px auto;max-width:1000px;color:#1d2026;background:#fff;font-size:13px}
@media print{body{margin:0;max-width:none}}
h1{margin:0;font-size:24px}h2{font-size:15.5px;margin:22px 0 8px;border-bottom:2px solid #e6e8ec;padding-bottom:4px;break-after:avoid}
.sub{color:#6b7280;margin-top:3px}.head{display:flex;justify-content:space-between;align-items:flex-end;gap:20px}
.by{text-align:right;color:#4b5563;font-size:12px}
.banner{margin-top:14px;padding:14px 18px;border-radius:10px;color:#fff;font-size:18px;font-weight:600}
.tiles{display:grid;grid-template-columns:repeat(4,1fr);gap:8px;margin-top:12px}
.tile{border:1px solid #e6e8ec;border-radius:8px;padding:8px 10px;break-inside:avoid}.tile b{display:block;font-size:17px}.tile span{color:#6b7280;font-size:11px}
table{border-collapse:collapse;width:100%;font-size:12px}td,th{padding:4px 7px;border-bottom:1px solid #eceef1;text-align:left;vertical-align:top}
tr{break-inside:avoid}th{background:#f4f5f7;font-weight:600}td.n,th.n{text-align:right;font-variant-numeric:tabular-nums;white-space:nowrap}.k{width:160px;color:#4b5563}
.pill{display:inline-block;padding:1px 8px;border-radius:10px;color:#fff;font-size:11px;font-weight:600;white-space:nowrap}
.step{border:1px solid #e6e8ec;border-radius:8px;padding:8px 12px;margin-bottom:8px;break-inside:avoid}.step .d{color:#4b5563;font-size:12px}
.err{color:#b42318;font-family:Consolas,monospace;font-size:11.5px}
.charts{display:grid;grid-template-columns:1fr 1fr;gap:10px}.chart{border:1px solid #e6e8ec;border-radius:8px;padding:6px 8px;break-inside:avoid}.chart b{font-size:12px}
pre{font-size:10.5px;background:#f6f7f9;padding:10px;border-radius:8px;white-space:pre-wrap}
.foot{margin-top:24px;color:#9ca3af;font-size:11px}.page{break-before:page}
.fd{display:flex;gap:9px;padding:5px 0;border-bottom:1px solid #f0f1f3;break-inside:avoid}.fd:last-child{border-bottom:0}
.ic{flex:none;width:17px;height:17px;border-radius:50%;color:#fff;font-size:10.5px;font-weight:700;display:flex;align-items:center;justify-content:center;margin-top:1px}
.fd .t{font-weight:600}.fd .x{color:#4b5563;font-size:12px}.fd .c{color:#9ca3af;font-size:11px;margin-left:6px;font-weight:400}
.oks{columns:2;column-gap:22px}.oks .fd{border-bottom:0;padding:2px 0}.oks .fd .t{font-weight:400}
.box{border:1px solid #e6e8ec;border-radius:10px;padding:6px 14px;margin-top:8px}");
        sb.Append("</style></head><body>");

        // ---- header ----
        sb.Append("<div class=\"head\"><div><h1>RigCheck – Stabilitätsbericht</h1>");
        sb.Append($"<div class=\"sub\">{E(run.IsCompleteCheck ? "Komplettcheck" : run.Title)} · {run.StartTime:dd.MM.yyyy HH:mm} – {(run.EndTime ?? DateTime.Now):HH:mm} Uhr · Dauer {E(TestSession.Format(run.Elapsed))}</div></div>");
        if (!string.IsNullOrWhiteSpace(technician)) sb.Append($"<div class=\"by\">Geprüft von<br><b>{E(technician)}</b></div>");
        sb.Append("</div>");
        string bannerColor = run.Assessed ? Ampel.Color(run.Verdict) : ResultColor(run.Result);
        sb.Append($"<div class=\"banner\" style=\"background:{bannerColor}\">{E(run.Assessed && run.VerdictText.Length > 0 ? run.VerdictText : run.ResultText)}</div>");

        // ---- key values ----
        var tiles = new List<(string v, string l)>();
        double? Max(Func<SensorSnapshot, double?> f) { var l = history.Select(f).Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Max(); }
        double? Min(Func<SensorSnapshot, double?> f) { var l = history.Select(f).Where(x => x.HasValue).Select(x => x!.Value).ToList(); return l.Count == 0 ? null : l.Min(); }
        if (Max(h => h.CpuTemp) is double ct) tiles.Add(($"{N(ct, "0")} °C", $"CPU-Temperatur max. (min. {N(Min(h => h.CpuTemp), "0", "°C")})"));
        if (Max(h => h.CpuPower) is double cp) tiles.Add(($"{N(cp, "0")} W", "CPU-Leistung max."));
        if (Max(h => h.GpuTemp) is double gt) tiles.Add(($"{N(gt, "0")} °C", $"GPU-Temperatur max.{(Max(h => h.GpuHotspot) is double hs ? $" (Hotspot {N(hs, "0")} °C)" : "")}"));
        if (Max(h => h.GpuPower) is double gp) tiles.Add(($"{N(gp, "0")} W", "GPU-Leistung max."));
        var bench = run.AllTests.OfType<CpuBenchmark>().FirstOrDefault(b => b.Results.Count > 0);
        if (bench != null)
        {
            tiles.Add(($"{N(bench.Score, "0")}", "CPU-Benchmark (Punkte)"));
            var st = bench.Results.FirstOrDefault(r => r.name.StartsWith("FP Single"));
            var mt = bench.Results.FirstOrDefault(r => r.name.StartsWith("FP Multi"));
            if (st.value > 0) tiles.Add(($"{N(st.value, "0.0")} / {N(mt.value, "0")}", "GFLOPS Single / Multi"));
        }
        if (run.AllTests.OfType<CinebenchTest>().FirstOrDefault(c => c.MultiScore > 0) is { } cbt)
            tiles.Add(($"{N(cbt.MultiScore, "0")}{(cbt.SingleScore > 0 ? $" / {N(cbt.SingleScore, "0")}" : "")}", $"Cinebench {cbt.Version} Multi{(cbt.SingleScore > 0 ? " / Single" : "")}"));
        var gpuBench = run.AllTests.OfType<GpuStressTest>().FirstOrDefault(g => g.StopAfterSeconds > 0 && g.AverageGflops > 0)
                       ?? run.AllTests.OfType<GpuStressTest>().FirstOrDefault(g => g.AverageGflops > 0);
        if (gpuBench != null) tiles.Add(($"{N(gpuBench.AverageGflops, "0")}", "GPU-Rechenleistung (GFLOPS)"));
        var g3d = run.AllTests.OfType<Gpu3dTest>().FirstOrDefault(g => g.AverageFps > 0);
        if (g3d != null) tiles.Add(($"{N(g3d.AverageFps, "0")} FPS", "GPU 3D-Last (Ø Bilder/s)"));
        var disk = run.AllTests.OfType<DiskStressTest>().FirstOrDefault(d => d.BestRead > 0);
        if (disk != null) tiles.Add(($"{N(disk.BestRead, "0")} / {N(disk.BestWrite, "0")}", "Datenträger Lesen / Schreiben (MB/s)"));
        tiles.Add(($"{run.ErrorCount}", "Fehler gesamt"));
        sb.Append("<div class=\"tiles\">");
        foreach (var (v, l) in tiles) sb.Append($"<div class=\"tile\"><b>{E(v)}</b><span>{E(l)}</span></div>");
        sb.Append("</div>");

        // ---- before / after ----
        if (compare != null && Has("compare")) sb.Append(CompareSection(compare, RunSummary.From(run, hub)));

        // ---- assessment ----
        if (run.Findings.Count > 0 && Has("assessment"))
        {
            static string Icon(Severity v) => v switch
            {
                Severity.Ok => "<span class=ic style=\"background:#1f9d55\">✓</span>",
                Severity.Info => "<span class=ic style=\"background:#3b82f6\">i</span>",
                Severity.Warning => "<span class=ic style=\"background:#d08a12\">!</span>",
                _ => "<span class=ic style=\"background:#d64545\">✕</span>",
            };
            string Row(Finding f, bool showDetail = true) =>
                $"<div class=fd>{Icon(f.Severity)}<div><span class=t>{E(f.Title)}</span><span class=c>{E(f.Category)}</span>" +
                (showDetail && !string.IsNullOrEmpty(f.Detail) ? $"<div class=x>{E(f.Detail)}</div>" : "") + "</div></div>";
            var action = run.Findings.Where(f => f.Severity >= Severity.Warning).OrderByDescending(f => f.Severity).ToList();
            var infos = run.Findings.Where(f => f.Severity == Severity.Info).ToList();
            var oks = run.Findings.Where(f => f.Severity == Severity.Ok).ToList();
            sb.Append("<h2>Bewertung</h2>");
            if (action.Count > 0) sb.Append("<b>Handlungsbedarf</b><div class=box>" + string.Concat(action.Select(f => Row(f))) + "</div>");
            if (infos.Count > 0) sb.Append("<div style=\"margin-top:10px\"><b>Hinweise</b></div><div class=box>" + string.Concat(infos.Select(f => Row(f))) + "</div>");
            if (oks.Count > 0) sb.Append("<div style=\"margin-top:10px\"><b>In Ordnung</b></div><div class=\"box oks\">" + string.Concat(oks.Select(f => Row(f, false))) + "</div>");
        }

        // ---- order ----
        if (!string.IsNullOrWhiteSpace(customer) || !string.IsNullOrWhiteSpace(notes))
        {
            sb.Append("<h2>Auftrag</h2><table>");
            if (!string.IsNullOrWhiteSpace(customer)) sb.Append($"<tr><td class=k>Kunde / Auftrag</td><td>{E(customer)}</td></tr>");
            if (!string.IsNullOrWhiteSpace(notes)) sb.Append($"<tr><td class=k>Notizen</td><td>{E(notes).Replace("\n", "<br>")}</td></tr>");
            sb.Append("</table>");
        }

        // ---- system ----
        var chk = run.Check;
        if (Has("system"))
        {
        sb.Append("<h2>System</h2><table>");
        sb.Append($"<tr><td class=k>Prozessor</td><td>{E(SystemInfo.CpuName)} ({Topology.PhysicalCount} Kerne / {Topology.LogicalCount} Threads, {E(SystemInfo.InstructionSets)})</td></tr>");
        sb.Append($"<tr><td class=k>Arbeitsspeicher</td><td>{E(SystemInfo.FormatBytes(totalRam))}");
        if (chk != null && chk.Ram.Count > 0)
            foreach (var m in chk.Ram)
                sb.Append($"<br><span style=\"color:#6b7280\">{E(m.Text)}{(m.RatedMts > 0 ? $" (Modul ausgelegt für {m.RatedMts} MT/s)" : "")}</span>");
        else foreach (var m in SystemInfo.MemoryModules()) sb.Append($"<br><span style=\"color:#6b7280\">{E(m)}</span>");
        sb.Append("</td></tr>");
        foreach (var g in SystemInfo.Gpus)
        {
            var link = chk?.Pcie.FirstOrDefault(p => p.Kind == "GPU" && (p.Name.Contains(g.Name, StringComparison.OrdinalIgnoreCase) || g.Name.Contains(p.Name, StringComparison.OrdinalIgnoreCase)))
                       ?? (chk?.Pcie.Count(p => p.Kind == "GPU") == 1 ? chk.Pcie.First(p => p.Kind == "GPU") : null);
            var drv = chk?.GpuDrivers.FirstOrDefault(d => d.HasVendorDriver && (d.Name.Contains(g.Name, StringComparison.OrdinalIgnoreCase) || g.Name.Contains(d.Name, StringComparison.OrdinalIgnoreCase)));
            sb.Append($"<tr><td class=k>Grafikkarte</td><td>{E(g.Name)} ({E(SystemInfo.FormatBytes(g.DedicatedVideoMemory))})");
            if (link != null) sb.Append($" · {E(link.Text)}{(link.CurWidth < link.MaxWidth || link.CurGen < link.MaxGen ? $" (möglich {E(link.MaxText)})" : "")}");
            if (drv != null) sb.Append($"<br><span style=\"color:#6b7280\">Treiber {E(drv.Version)}{(drv.Date is DateTime dd ? $" vom {dd:dd.MM.yyyy}" : "")}</span>");
            sb.Append("</td></tr>");
        }
        var bios = SystemInfo.Bios;
        sb.Append($"<tr><td class=k>Mainboard</td><td>{E(bios.Board)}</td></tr>");
        if (bios.Version != null)
            sb.Append($"<tr><td class=k>BIOS</td><td>Version {E(bios.Version)}{(bios.Date is DateTime bd ? $" vom {bd:dd.MM.yyyy}" : "")}{(bios.AgeText.Length > 0 ? $" <span style=\"color:#6b7280\">({E(bios.AgeText)})</span>" : "")}</td></tr>");
        string winExtra = chk == null ? "" : string.Join(" · ", new[]
        {
            chk.WindowsActivated is bool a ? (a ? "aktiviert" : "nicht aktiviert") : null,
            chk.SecureBoot is bool sbt ? $"Secure Boot {(sbt ? "an" : "aus")}" : null,
            chk.Tpm != null ? $"TPM {chk.Tpm}" : null,
        }.Where(x => x != null));
        sb.Append($"<tr><td class=k>Betriebssystem</td><td>{E(SystemInfo.OsName)}{(winExtra.Length > 0 ? " · " + E(winExtra) : "")}</td></tr>");
        sb.Append("</table>");
        }

        // ---- parts list ----
        if (Has("inventory"))
        {
            var inv = Inventory.Collect();
            if (inv.Count > 0)
            {
                sb.Append("<h2>Teileliste mit Seriennummern</h2><table><tr><th>Komponente</th><th>Hersteller / Modell</th><th>Seriennummer</th><th>Details</th></tr>");
                foreach (var i in inv)
                    sb.Append($"<tr><td>{E(i.Kind)}</td><td>{E(i.Model)}</td><td style=\"font-family:Consolas,monospace\">{E(i.Serial ?? "–")}</td><td style=\"color:#6b7280\">{E(i.Details)}</td></tr>");
                sb.Append("</table><p style=\"color:#6b7280;font-size:11px\">Prozessor, Netzteil, Gehäuse und Kühler haben keine per Software lesbare Seriennummer.</p>");
            }
        }

        // ---- drives ----
        if (chk != null && chk.Drives.Count > 0 && Has("drives"))
        {
            sb.Append("<h2>Laufwerke</h2><table><tr><th>Laufwerk</th><th>Typ</th><th>Zustand</th><th class=n>Lebensdauer</th><th class=n>Betriebsstd.</th><th class=n>Temperatur</th><th>Auffälligkeiten</th></tr>");
            foreach (var d in chk.Drives)
            {
                string col = d.Severity switch { Severity.Critical => "#d64545", Severity.Warning => "#d08a12", _ => "#1f9d55" };
                sb.Append($"<tr><td>{E(d.Name)}</td><td>{E($"{d.Bus} {d.Media}".Trim())}</td><td><span class=pill style=\"background:{col}\">{E(d.State)}</span></td>");
                sb.Append($"<td class=n>{(d.LifeLeft is int l ? $"{l} %" : "–")}</td><td class=n>{(d.PowerOnHours is long h ? h.ToString("N0", De) : "–")}</td><td class=n>{(d.MeasuredMax is double mt ? $"gemessen max. {mt:0} °C" : "–")}{(d.TemperatureLimit is double tl ? $"<br><span style=\"color:#6b7280\">Herstellergrenze {tl:0} °C</span>" : "")}</td>");
                sb.Append($"<td>{E(string.Join("; ", d.Notes))}</td></tr>");
            }
            sb.Append("</table>");
        }

        // ---- drivers ----
        if (chk?.Drivers is { Supported: true } drvRep && drvRep.Important.Count > 0 && Has("drivers"))
        {
            sb.Append("<h2>Treiber</h2>");
            foreach (var h in drvRep.Hints.Where(h => h.Severity >= Severity.Info))
                sb.Append($"<p style=\"margin:4px 0\"><span class=pill style=\"background:{Col(h.Severity)}\">{(h.Severity >= Severity.Warning ? "Hinweis" : "Info")}</span> <b>{E(h.Title)}</b> <span style=\"color:#4b5563\">{E(h.Detail ?? "")}</span></p>");
            sb.Append("<table><tr><th>Gerät</th><th>Art</th><th>Anbieter</th><th>Version</th><th>Datum</th><th>Bewertung</th></tr>");
            foreach (var d in drvRep.Important)
                sb.Append($"<tr><td>{E(d.Device)}</td><td>{E(d.ClassText)}</td><td>{E(d.Provider ?? "–")}</td><td>{E(d.Version ?? "–")}</td><td style=\"white-space:nowrap\">{(d.Date is DateTime dd ? $"{dd:dd.MM.yyyy}<br><span style=\"color:#6b7280\">{E(d.AgeText)}</span>" : "–")}</td><td style=\"color:{(d.Severity >= Severity.Info ? Col(d.Severity) : "#4b5563")}\">{E(d.Note ?? "")}</td></tr>");
            sb.Append($"</table><p style=\"color:#6b7280;font-size:11px\">Dazu {drvRep.OtherCount} weitere Geräte mit Windows-eigenen Treibern (Tastatur, Maus, USB usw.).</p>");
        }

        // ---- crashes ----
        if (chk?.Crashes is { Supported: true } cr && Has("crashes"))
        {
            sb.Append($"<h2>Abstürze &amp; Bluescreens (letzte {cr.Days} Tage)</h2>");
            if (!cr.Any) sb.Append("<p>Keine Bluescreens, unerwarteten Neustarts oder Grafiktreiber-Abstürze gefunden.</p>");
            else
            {
                if (cr.MainCause is CrashCause mc)
                    sb.Append($"<p><b>Wahrscheinliche Ursache: {E(CrashReport.CauseText(mc))}</b><br><span style=\"color:#4b5563\">{E(CrashReport.Advice(mc))}</span></p>");
                if (cr.Groups.Count > 0)
                {
                    sb.Append("<table><tr><th class=n>Anzahl</th><th>Stopcode</th><th>Bedeutung</th><th>Zuletzt</th></tr>");
                    foreach (var g in cr.Groups)
                        sb.Append($"<tr><td class=n>{g.Count}×</td><td style=\"white-space:nowrap\"><b>{g.Code.Short}</b><br><span style=\"color:#6b7280;font-size:11px\">{E(g.Code.Name)}</span></td><td>{E(g.Code.Meaning)}</td><td style=\"white-space:nowrap\">{g.Last:dd.MM.yyyy HH:mm}</td></tr>");
                    sb.Append("</table>");
                }
                var extra = new List<string>();
                if (cr.PowerLosses.Count > 0) extra.Add($"{cr.PowerLosses.Count}× ohne Bluescreen ausgegangen bzw. neu gestartet (zuletzt {cr.PowerLosses[0]:dd.MM. HH:mm}) – Stromversorgung, Reset oder Einfrieren");
                if (cr.DriverResets.Count > 0) extra.Add($"{cr.DriverResets.Count}× Grafiktreiber abgestürzt und wiederhergestellt ({E(cr.DriverResets[0].Driver)}, zuletzt {cr.DriverResets[0].Time:dd.MM. HH:mm})");
                int hw = cr.Whea.Count(w => w.Kind != WheaKind.Pcie);
                if (hw > 0) extra.Add($"{hw} Hardwarefehler laut WHEA");
                if (extra.Count > 0) sb.Append("<ul style=\"margin:6px 0;padding-left:18px\">" + string.Concat(extra.Select(x => $"<li>{x}</li>")) + "</ul>");
            }
        }

        // ---- step overview ----
        int idx = 0;
        if (Has("overview"))
        {
        sb.Append("<h2>Testübersicht</h2><table><tr><th>#</th><th>Test</th><th class=n>Dauer</th><th>Ergebnis</th><th class=n>Fehler</th><th class=n>CPU max</th><th class=n>CPU W</th><th class=n>GPU max</th><th class=n>GPU W</th></tr>");
        foreach (var step in run.Steps)
        {
            idx++;
            var s = step.Session;
            var pk = s != null ? TestRun.Peaks(hub, s) : default;
            sb.Append($"<tr><td>{idx}</td><td>{E(step.Name)}</td><td class=n>{(s != null ? E(TestSession.Format(s.Elapsed)) : "–")}</td>");
            sb.Append($"<td><span class=pill style=\"background:{StepColor(step)}\">{E(step.ResultLabel)}</span></td><td class=n>{s?.ErrorCount.ToString() ?? "–"}</td>");
            sb.Append($"<td class=n>{N(pk.CpuTemp, "0", "°C")}</td><td class=n>{N(pk.CpuPower, "0", "W")}</td><td class=n>{N(pk.GpuTemp, "0", "°C")}</td><td class=n>{N(pk.GpuPower, "0", "W")}</td></tr>");
        }
        sb.Append("</table>");
        sb.Append($"<p style=\"color:#6b7280\">Temperaturlimits: CPU {run.CpuTempLimit:0} °C, GPU {run.GpuTempLimit:0} °C · Jeder Test prüft seine Rechen- bzw. Speicherergebnisse; ein einziger Fehler gilt als instabil.</p>");
        }

        // ---- step details ----
        if (Has("details")) sb.Append("<h2>Details</h2>");
        idx = 0;
        foreach (var step in run.Steps.Where(_ => Has("details")))
        {
            idx++;
            sb.Append($"<div class=\"step\"><b>{idx}. {E(step.Name)}</b> <span class=pill style=\"background:{StepColor(step)}\">{E(step.ResultLabel)}</span>");
            var s = step.Session;
            if (s == null) { sb.Append($"<div class=d>{E(step.SkipReason ?? "")}</div></div>"); continue; }
            var lines = new List<string>();
            foreach (var t in s.Tests)
            {
                lines.Add($"{t.Name}: {t.Settings}");
                lines.AddRange(t.ReportLines().Select(l => "   " + l));
            }
            var pk = TestRun.Peaks(hub, s);
            var peaks = new List<string>();
            if (pk.CpuClockAvg is double clk) peaks.Add($"CPU-Takt Ø {N(clk, "0")} MHz");
            if (pk.Vcore is double vc) peaks.Add($"Vcore max {N(vc, "0.000")} V");
            if (pk.GpuHotspot is double hs) peaks.Add($"GPU-Hotspot max {N(hs, "0")} °C");
            if (peaks.Count > 0) lines.Add(string.Join(" · ", peaks));
            if (s.Result is not (SessionResult.Passed or SessionResult.PassedManualStop)) lines.Add(s.ResultText);
            sb.Append($"<div class=d>{string.Join("<br>", lines.Select(l => E(l).Replace("   ", "&nbsp;&nbsp;&nbsp;")))}</div></div>");
        }

        // ---- throttling / bottleneck ----
        if (Has("perf") && history.Length > 10) sb.Append(PerfSection(run, history));

        // ---- charts ----
        if (history.Length > 2 && Has("charts"))
        {
            var markers = run.Sessions.Select((s, i) => (s.StartTime, (i + 1).ToString())).ToList();
            if (!run.IsCompleteCheck) markers.Clear();
            sb.Append("<h2>Verlauf</h2><div class=\"charts\">");
            sb.Append(Chart("CPU-Temperatur", "°C", history, h => h.CpuTemp, "#e4572e", markers));
            sb.Append(Chart("CPU-Leistung", "W", history, h => h.CpuPower, "#f3a712", markers));
            sb.Append(Chart("CPU-Takt (Ø)", "MHz", history, h => h.CpuClock, "#29b6f6", markers));
            sb.Append(Chart("GPU-Temperatur", "°C", history, h => h.GpuTemp, "#a259ff", markers));
            sb.Append(Chart("GPU-Leistung", "W", history, h => h.GpuPower, "#7bc950", markers));
            sb.Append(Chart("CPU-Auslastung", "%", history, h => h.CpuLoad, "#5c7cfa", markers));
            sb.Append(Chart("GPU-Auslastung", "%", history, h => h.GpuLoad, "#3fae6a", markers));
            sb.Append("</div>");
            if (markers.Count > 0) sb.Append("<p style=\"color:#6b7280;font-size:11px\">Die gestrichelten Linien markieren den Beginn der Testschritte (Nummern wie in der Testübersicht).</p>");
        }

        // ---- sensors ----
        var stats = hub.Stats().Where(x => x.Count > 0 && x.Last.Type is "Temperature" or "Power" or "Clock" or "Voltage" or "Fan" or "Load")
            .OrderBy(x => x.Last.Kind).ThenBy(x => x.Last.Hardware).ThenBy(x => x.Last.Type).ThenBy(x => x.Last.Name).ToList();
        if (stats.Count > 0 && Has("sensors"))
        {
            sb.Append("<h2>Sensorwerte während der Tests</h2><table><tr><th>Hardware</th><th>Sensor</th><th class=n>Min</th><th class=n>Ø</th><th class=n>Max</th></tr>");
            foreach (var st in stats)
            {
                string fmt = st.Last.Unit == "V" ? "0.000" : st.Last.Unit is "MHz" or "U/min" ? "0" : "0.0";
                sb.Append($"<tr><td>{E(st.Last.Hardware)}</td><td>{E(st.Last.Name)}</td><td class=n>{N(st.Min, fmt)} {E(st.Last.Unit)}</td><td class=n>{N(st.Avg, fmt)} {E(st.Last.Unit)}</td><td class=n>{N(st.Max, fmt)} {E(st.Last.Unit)}</td></tr>");
            }
            sb.Append("</table>");
        }

        // ---- WHEA ----
        var whea = run.WheaDuringRun;
        if (whea.Count > 0 && Has("whea"))
        {
            sb.Append($"<h2>Hardwarefehler laut Windows (WHEA) während des Tests ({whea.Count})</h2><table>");
            foreach (var w in whea.Take(50))
                sb.Append($"<tr><td style=\"width:70px\">{w.Time:HH:mm:ss}</td><td style=\"width:170px\">{E(w.KindText)}</td><td>{E(w.Component)}</td></tr>");
            sb.Append("</table>");
        }

        // ---- errors ----
        var errors = run.Sessions.SelectMany(s => s.Errors).OrderBy(e => e.Time).ToList();
        if (errors.Count > 0 && Has("errors"))
        {
            sb.Append($"<h2>Fehler ({run.ErrorCount})</h2><table>");
            foreach (var e in errors.Take(150))
                sb.Append($"<tr><td style=\"width:70px\">{e.Time:HH:mm:ss}</td><td style=\"width:90px\">{E(e.Source)}</td><td class=err>{E(e.Message)}</td></tr>");
            sb.Append("</table>");
        }

        // ---- log ----
        var log = run.FullLog;
        if (Has("log"))
        {
            sb.Append("<h2 class=\"page\">Protokoll</h2><pre>");
            if (log.Count > 250) sb.Append(E($"… ({log.Count - 250} ältere Zeilen ausgelassen)\n"));
            foreach (var l in log.TakeLast(250)) sb.Append(E(l)).Append('\n');
            sb.Append("</pre>");
        }
        sb.Append($"<div class=\"foot\">Erstellt mit RigCheck {typeof(Report).Assembly.GetName().Version?.ToString(3)} am {DateTime.Now:dd.MM.yyyy HH:mm} Uhr</div>");
        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>"Vorher / Nachher": the key figures of an earlier run of this PC next to this run.</summary>
    public static string CompareSection(RunSummary before, RunSummary after)
    {
        var sb = new StringBuilder();
        sb.Append("<h2>Vorher / Nachher</h2>");
        sb.Append($"<p style=\"margin:0 0 8px\"><b>Vorher:</b> {E(before.Label)}<br><b>Nachher:</b> {E(after.Start.ToString("dd.MM.yyyy HH:mm"))} · {E(after.CompleteCheck ? "Komplettcheck" : after.Title)} · {E(after.VerdictShort)}</p>");
        var rows = new List<(string label, string b, string a, string change, string color, double weight)>();
        foreach (var (key, label, unit, fmt, higher) in RunSummary.Definitions)
        {
            bool hb = before.Metrics.TryGetValue(key, out var vb), ha = after.Metrics.TryGetValue(key, out var va);
            if (!hb && !ha) continue;
            if ((key is "errors" or "whea") && vb == 0 && va == 0 && hb && ha) { rows.Add((label, "0", "0", "gleich", "#6b7280", 0)); continue; }
            string F(bool has, double v) => has ? $"{N(v, fmt)} {unit}".Trim() : "–";
            string change = "", color = "#6b7280";
            double weight = 0;
            if (hb && ha)
            {
                double diff = va - vb;
                bool percent = unit is "MHz" or "Punkte" or "GFLOPS" or "FPS" or "MB/s" or "W";
                double rel = vb != 0 ? diff / Math.Abs(vb) : 0;
                bool same = percent ? Math.Abs(rel) < 0.01 : Math.Abs(diff) < 1;
                change = same ? "gleich" : percent ? $"{(rel > 0 ? "+" : "−")}{N(Math.Abs(rel) * 100, "0")} %" : $"{(diff > 0 ? "+" : "−")}{N(Math.Abs(diff), fmt)} {(unit == "% der Lastzeit" ? "Prozentpunkte" : unit)}".Trim();
                if (!same && higher != null)
                {
                    bool better = higher.Value ? diff > 0 : diff < 0;
                    color = better ? "#1f9d55" : "#d64545";
                    change += better ? " ✓" : "";
                    weight = (better ? 1 : -1) * (percent ? Math.Abs(rel) * 100 : Math.Abs(diff));
                }
            }
            rows.Add((label, F(hb, vb), F(ha, va), change, color, weight));
        }
        // the biggest improvements as tiles
        var best = rows.Where(r => r.weight > 0).OrderByDescending(r => r.weight).Take(3).ToList();
        if (best.Count > 0)
        {
            sb.Append("<div class=\"tiles\">");
            foreach (var r in best) sb.Append($"<div class=\"tile\"><b style=\"color:#1f9d55\">{E(r.change.Replace(" ✓", ""))}</b><span>{E(r.label)}</span></div>");
            sb.Append("</div>");
        }
        sb.Append("<table><tr><th>Messwert</th><th class=n>Vorher</th><th class=n>Nachher</th><th class=n>Änderung</th></tr>");
        foreach (var r in rows)
            sb.Append($"<tr><td>{E(r.label)}</td><td class=n>{E(r.b)}</td><td class=n>{E(r.a)}</td><td class=n style=\"color:{r.color};font-weight:600\">{E(r.change)}</td></tr>");
        sb.Append("</table>");

        // results of the steps that both runs contain
        var common = after.Steps.Where(a => before.Steps.Any(b => b.Name == a.Name) && a.Result != "übersprungen").ToList();
        if (common.Count > 1)
        {
            sb.Append("<table style=\"margin-top:8px\"><tr><th>Test</th><th>Vorher</th><th>Nachher</th><th class=n>CPU max vorher → nachher</th><th class=n>GPU max vorher → nachher</th></tr>");
            foreach (var a in common)
            {
                var b = before.Steps.First(x => x.Name == a.Name);
                string T(double? v) => v is double d ? $"{N(d, "0")} °C" : "–";
                sb.Append($"<tr><td>{E(a.Name)}</td><td>{E(b.Result)}</td><td>{E(a.Result)}</td><td class=n>{T(b.CpuTempMax)} → {T(a.CpuTempMax)}</td><td class=n>{T(b.GpuTempMax)} → {T(a.GpuTempMax)}</td></tr>");
            }
            sb.Append("</table>");
        }
        if (before.CompleteCheck != after.CompleteCheck || (!after.CompleteCheck && before.Title != after.Title))
            sb.Append("<p style=\"color:#6b7280;font-size:11px\">Hinweis: Vorher und nachher wurden unterschiedliche Tests durchgeführt – direkt vergleichbar sind nur die Werte, die in beiden vorkommen.</p>");
        else
            sb.Append("<p style=\"color:#6b7280;font-size:11px\">Grün = verbessert, rot = verschlechtert. Temperaturen hängen auch von der Raumtemperatur ab (±2–3 °C sind normal).</p>");
        return sb.ToString();
    }

    private static string PerfSection(TestRun run, SensorSnapshot[] history)
    {
        var sb = new StringBuilder();
        string cpu = SystemInfo.CpuName;
        var total = Performance.Summarize(history, cpu);
        sb.Append("<h2>Drosselung &amp; Engpass</h2><table>");
        sb.Append($"<tr><td class=k>CPU – Thermal Throttling</td><td>{E(total.CpuText)}</td></tr>");
        sb.Append($"<tr><td class=k>GPU – Thermal Throttling</td><td>{E(total.GpuText)}{(total.GpuDriverFlags ? " <span style=\"color:#6b7280\">(laut NVIDIA-Treiber)</span>" : "")}</td></tr>");
        sb.Append($"<tr><td class=k>Engpass (Bottleneck)</td><td>{E(total.BottleneckText)}</td></tr>");
        sb.Append("</table>");
        var rows = new List<string>();
        int idx = 0;
        foreach (var step in run.Steps)
        {
            idx++;
            var s = step.Session;
            if (s == null) continue;
            var h = history.Where(x => x.Time >= s.StartTime && x.Time <= (s.EndTime ?? DateTime.Now)).ToArray();
            if (h.Length < 10) continue;
            var p = Performance.Summarize(h, cpu);
            if (p.CpuLoadedSeconds < 20 && p.GpuLoadedSeconds < 20 && p.MainBottleneck == null) continue;
            rows.Add($"<tr><td>{idx}</td><td>{E(step.Name)}</td><td>{E(p.CpuText)}</td><td>{E(p.GpuText)}</td><td>{E(p.BottleneckText)}</td></tr>");
        }
        if (rows.Count > 1)
            sb.Append("<table style=\"margin-top:8px\"><tr><th>#</th><th>Test</th><th>CPU-Drosselung</th><th>GPU-Drosselung</th><th>Engpass</th></tr>" + string.Concat(rows) + "</table>");
        sb.Append("<p style=\"color:#6b7280;font-size:11px\">Thermal Throttling = die CPU/GPU senkt ihren Takt, weil sie ihre Temperaturgrenze erreicht. " +
                  "Engpass: GPU-Limit (Grafikkarte voll ausgelastet) ist der Normalfall; CPU-Limit bedeutet, dass die CPU die Grafikkarte ausbremst. " +
                  "Bei den RigCheck-Tests belasten CPU- und GPU-Tests gezielt nur eine Komponente – aussagekräftig für Spiele ist der Engpass vor allem im Live-Monitoring während eines Spiels.</p>");
        return sb.ToString();
    }

    private static string Chart(string title, string unit, SensorSnapshot[] h, Func<SensorSnapshot, double?> sel, string color, List<(DateTime t, string label)> markers)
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
        double X(DateTime t) => L + (t - t0).TotalSeconds / span * (W - L - 6);
        string path = string.Join(" ", pts.Select((p, i) =>
            $"{(i == 0 ? "M" : "L")}{X(p.t).ToString("0.0", ci)},{(6 + (1 - (p.v - min) / (max - min)) * (H - B - 6)).ToString("0.0", ci)}"));
        var sb = new StringBuilder();
        sb.Append($"<div class=\"chart\"><b>{E(title)}</b> <span style=\"color:#6b7280;font-size:11px\">min {N(pts.Min(p => p.v), "0")} · Ø {N(pts.Average(p => p.v), "0")} · max {N(pts.Max(p => p.v), "0")} {E(unit)}</span>");
        sb.Append($"<svg viewBox=\"0 0 {W} {H}\" width=\"100%\">");
        for (int i = 0; i <= 3; i++)
        {
            double y = 6 + i * (H - B - 6) / 3; double val = max - i * (max - min) / 3;
            sb.Append($"<line x1=\"{L}\" x2=\"{W - 6}\" y1=\"{y.ToString("0.0", ci)}\" y2=\"{y.ToString("0.0", ci)}\" stroke=\"#eceef1\"/>");
            sb.Append($"<text x=\"{L - 4}\" y=\"{(y + 4).ToString("0.0", ci)}\" font-size=\"10\" text-anchor=\"end\" fill=\"#6b7280\">{N(val, axisFmt)}</text>");
        }
        foreach (var (t, label) in markers)
        {
            if (t < t0 || t > pts[^1].t) continue;
            string x = X(t).ToString("0.0", ci);
            sb.Append($"<line x1=\"{x}\" x2=\"{x}\" y1=\"6\" y2=\"{H - B}\" stroke=\"#b8bec8\" stroke-dasharray=\"3,3\"/>");
            sb.Append($"<text x=\"{x}\" y=\"{H - B + 11}\" font-size=\"9\" text-anchor=\"middle\" fill=\"#6b7280\">{E(label)}</text>");
        }
        sb.Append($"<text x=\"{L}\" y=\"{H - 1}\" font-size=\"9\" fill=\"#9ca3af\">0</text>");
        sb.Append($"<text x=\"{W - 6}\" y=\"{H - 1}\" font-size=\"9\" text-anchor=\"end\" fill=\"#9ca3af\">{E(TestSession.Format(TimeSpan.FromSeconds(span)))}</text>");
        sb.Append($"<path d=\"{path}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"1.5\"/></svg></div>");
        return sb.ToString();
    }
}
