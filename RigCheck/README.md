# RigCheck – PC-Stabilitätstest

Eigenes, kostenloses und werbefreies Stresstest-Tool für Windows-PCs, z. B. um Kunden-PCs nach Aufbau
oder Reparatur durchzuchecken. **Kein Countdown, keine Zeitlimits, keine Werbung.**

Eine einzige `RigCheck.exe` (keine Installation nötig, .NET ist eingebaut).

## Komplettcheck (ein Klick)

Alle Tests laufen nacheinander, danach wird automatisch ein **Gesamtbericht als PDF** erstellt:

| # | Schritt | Standard | Schnell | Gründlich |
|---|---|---|---|---|
| 1 | Leerlauf-Messung (Ausgangstemperaturen) | 2 min | 1 min | 3 min |
| 2 | CPU-Benchmark (Punkte, Single/Multi) | auto ~40 s | | |
| 3 | GPU-Benchmark (GFLOPS) | auto ~45 s | | |
| 4 | Datenträger-Schnelltest (MB/s, Datenprüfung) | auto ~1 min | | |
| 5 | CPU – Volllast | 30 min | 10 | 60 |
| 6 | CPU – Kern-Zyklus | 15 min | 5 | 30 |
| 7 | Arbeitsspeicher | 30 min | 10 | 60 |
| 8 | CPU + Arbeitsspeicher | 20 min | 5 | 30 |
| 9 | Grafikkarte – Rechenlast | 30 min | 10 | 60 |
| 10 | Grafikkarte – VRAM | 10 min | 5 | 20 |
| 11 | CPU + GPU (Netzteil) | 30 min | 10 | 60 |

Jeder Schritt lässt sich abwählen und in der Dauer anpassen (wird gespeichert). Zwischen den Schritten gibt es
eine kurze Abkühlpause. Nach einem Fehler läuft der Check standardmäßig weiter, damit der Bericht alles zeigt.

**Bericht (PDF, A4):** Gesamtergebnis, Kunde/Auftrag, „Geprüft von“, wichtigste Werte (max. Temperaturen und
Leistung, Benchmark-Punkte, Datenträger-MB/s), Systemdaten inkl. RAM-Module, Testübersicht mit Maximalwerten pro
Test, Details, Verlaufsdiagramme, alle Sensoren (min/Ø/max), Fehler und Protokoll. Der Speicherort ist frei
wählbar, z. B. der **Paperless-Eingangsordner**. Das PDF wird mit dem in Windows enthaltenen Microsoft Edge erzeugt.

## Einzeltests

| Test | Was wird geprüft | Findet |
|---|---|---|
| **CPU** | Alle Threads rechnen deterministische Aufgaben (AVX-512 / AVX2+FMA / SSE / Integer) und vergleichen jedes Ergebnis mit einer Referenz | Instabile Übertaktung/Undervolting, Curve-Optimizer-Werte, zu wenig Spannung, Hitzeprobleme |
| ↳ Kern-Zyklus | Jeder Kern einzeln mit maximalem Boost | Einzelne instabile Kerne, inkl. Fehleranzahl pro Kern |
| ↳ Variable Last | Schnelle Lastwechsel | Probleme der Spannungsversorgung (VRM / LLC) |
| **Arbeitsspeicher** | Muster (Zufall, Moving Inversions, Adresstest, Walking Ones/Zeros, Schachbrett) über bis zu 95 % des freien RAMs | Defekte Module, instabiles XMP/EXPO, RAM-OC; zeigt gekippte Bits |
| **Grafikkarte** | ~1 Mio. GPU-Threads (Direct3D 11 Compute) mit Ergebnisprüfung auf der GPU | Instabiles GPU-OC/UV, Kühlprobleme, Treiberabstürze (TDR) |
| ↳ VRAM | Füllt den Grafikspeicher mit Mustern und prüft ihn | Speicher-OC, defekter VRAM |
| **Kombi-Tests** | CPU + GPU · CPU + RAM · CPU + GPU + RAM gleichzeitig | Zu schwaches/defektes Netzteil, Gehäusekühlung, instabiler Speichercontroller |
| **Datenträger** | Schreiben/Lesen am Windows-Cache vorbei mit Datenprüfung | Datenfehler, Geschwindigkeit (MB/s) |
| **Benchmark** | CPU: Single-/Multi-Thread (FP + Integer), Punktzahl · GPU: Rechenleistung (GFLOPS) | Drosselung, falsche BIOS-Limits, Vergleich gleicher Systeme |

Außerdem:

- **Live-Diagramme** für CPU-Temperatur, -Leistung, -Takt, GPU-Temperatur/Hotspot, GPU-Leistung, Auslastung
- **Sensor-Übersicht** mit allen Werten (aktuell / min / Ø / max), z. B. Spannungen und Lüfter
- **Sicherheitsabschaltung** bei einstellbarer CPU-/GPU-Temperatur
- **PDF-Bericht** auch für jeden Einzeltest (Standard-Speicherort `Dokumente\RigCheck\Berichte`, änderbar)
- Einstellungen (Speicherort, Techniker, Limits, Komplettcheck-Plan) werden in `%AppData%\RigCheck\settings.json` gespeichert

## Fernüberwachung per Handy (RigCheck Hub)

Mehrere Test-PCs gleichzeitig im Blick: RigCheck meldet seinen Status alle 3 s an den **RigCheck Hub** auf dem
Heimserver. Das ist eine Web-App fürs Handy mit Live-Werten, Verlauf, Fernstopp und Fernstart, den PDF-Berichten und
Push-Nachrichten bei Testende, Fehler oder Absturz.
Einrichtung: siehe [`../RigCheckHub/README.md`](../RigCheckHub/README.md). Für Claude Code auf dem Server gibt es
einen fertigen Prompt: [`../RigCheckHub/SERVER_PROMPT.md`](../RigCheckHub/SERVER_PROMPT.md).

In RigCheck: rechte Spalte → **Fernüberwachung (Handy)** → Server-Adresse, Token und PC-Name eintragen,
„Verbindung testen“.

## Hinweise

- RigCheck fragt beim Start nach **Administratorrechten**, die zum Auslesen von CPU-Temperatur und Spannungen nötig sind.
- Für CPU-Temperaturen nutzt die Sensorbibliothek (LibreHardwareMonitor) den kostenlosen, signierten Treiber
  **PawnIO** (<https://pawnio.eu>). Ist er nicht installiert, zeigt RigCheck einen Hinweis an; GPU-Werte funktionieren auch ohne.
- Windows SmartScreen kann beim ersten Start warnen, da die exe nicht signiert ist („Weitere Informationen“ → „Trotzdem ausführen“).

## Bauen

Die exe wird automatisch per GitHub Actions auf Windows gebaut (Workflow *RigCheck (Windows-Build)*, Artefakt `RigCheck-win-x64`).

Lokal (Windows, .NET 8 SDK):

```powershell
dotnet publish RigCheck/RigCheck.csproj -c Release -r win-x64 -o publish
```

Entwicklerwerkzeuge:

```bash
dotnet run -- --selftest [--only "CPU auto"] [--report]   # Engines in der Konsole testen
dotnet run -- --selftest --complete --report                # verkürzter Komplettcheck (6 s pro Schritt) + PDF
RIGCHECK_INJECT_FAULTS=1 dotnet run -- --selftest           # simuliert Hardwarefehler -> prüft die Fehlererkennung
dotnet run -- --screenshot out.png --page Cpu [--run 5]     # Oberfläche mit Demo-Sensordaten rendern
```

## Aufbau

```
Core/Hardware   Systeminfos, CPU-Topologie, Thread-Pinning
Core/Sensors    Sensoren (LibreHardwareMonitor unter Windows), Verlauf und Statistik
Core/Tests      CPU-, RAM-, GPU-, Datenträger-Test, Benchmark
Core/TestSession.cs  ein Testschritt: Dauer, Temperaturlimits, Ergebnis
Core/TestRun.cs      Einzeltest oder Komplettcheck (mehrere Schritte), Gesamtergebnis
Core/CompleteCheck.cs  Ablaufplan und Voreinstellungen des Komplettchecks
Core/AppSettings.cs  gespeicherte Einstellungen
Core/Report.cs  Kundenbericht (HTML → PDF über Edge/Chrome)
UI/             Oberfläche (Avalonia), Diagramme
```
