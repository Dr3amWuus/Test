# RigCheck – PC-Stabilitätstest

Eigenes, kostenloses und werbefreies Stresstest-Tool für Windows-PCs, z. B. um Kunden-PCs nach Aufbau
oder Reparatur durchzuchecken. **Kein Countdown, keine Zeitlimits, keine Werbung.**

Eine einzige `RigCheck.exe` (keine Installation nötig, .NET ist eingebaut).

## Tests

| Test | Was wird geprüft | Findet |
|---|---|---|
| **CPU** | Alle Threads rechnen deterministische Aufgaben (AVX-512 / AVX2+FMA / SSE / Integer) und vergleichen jedes Ergebnis mit einer Referenz | Instabile Übertaktung/Undervolting, Curve-Optimizer-Werte, zu wenig Spannung, Hitzeprobleme |
| ↳ Kern-Zyklus | Jeder Kern einzeln mit maximalem Boost | Einzelne instabile Kerne, inkl. Fehleranzahl pro Kern |
| ↳ Variable Last | Schnelle Lastwechsel | Probleme der Spannungsversorgung (VRM / LLC) |
| **Arbeitsspeicher** | Muster (Zufall, Moving Inversions, Adresstest, Walking Ones/Zeros, Schachbrett) über bis zu 95 % des freien RAMs | Defekte Module, instabiles XMP/EXPO, RAM-OC; zeigt gekippte Bits |
| **Grafikkarte** | ~1 Mio. GPU-Threads (Direct3D 11 Compute) mit Ergebnisprüfung auf der GPU | Instabiles GPU-OC/UV, Kühlprobleme, Treiberabstürze (TDR) |
| ↳ VRAM | Füllt den Grafikspeicher mit Mustern und prüft ihn | Speicher-OC, defekter VRAM |
| **Kombi / Netzteil** | CPU + GPU gleichzeitig unter Volllast | Zu schwaches/defektes Netzteil, Gehäusekühlung |
| **Datenträger** | Schreiben/Lesen am Windows-Cache vorbei mit Datenprüfung | Datenfehler, Geschwindigkeit (MB/s) |
| **Benchmark** | Single-/Multi-Thread-Leistung (FP + Integer), Punktzahl | Drosselung, falsche BIOS-Limits, Vergleich gleicher Systeme |

Außerdem:

- **Live-Diagramme** für CPU-Temperatur, -Leistung, -Takt, GPU-Temperatur/Hotspot, GPU-Leistung, Auslastung
- **Sensor-Übersicht** mit allen Werten (aktuell / min / Ø / max), z. B. Spannungen und Lüfter
- **Sicherheitsabschaltung** bei einstellbarer CPU-/GPU-Temperatur
- **Kundenbericht** als HTML (Kunde/Auftrag, System, Ergebnis, Diagramme, Sensorwerte, Fehler), wird nach jedem Test automatisch unter `Dokumente\RigCheck\Berichte` gespeichert und lässt sich drucken bzw. als PDF speichern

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
RIGCHECK_INJECT_FAULTS=1 dotnet run -- --selftest           # simuliert Hardwarefehler -> prüft die Fehlererkennung
dotnet run -- --screenshot out.png --page Cpu [--run 5]     # Oberfläche mit Demo-Sensordaten rendern
```

## Aufbau

```
Core/Hardware   Systeminfos, CPU-Topologie, Thread-Pinning
Core/Sensors    Sensoren (LibreHardwareMonitor unter Windows), Verlauf und Statistik
Core/Tests      CPU-, RAM-, GPU-, Datenträger-Test, Benchmark
Core/TestSession.cs  Ablauf, Dauer, Temperaturlimits, Ergebnis
Core/Report.cs  HTML-Kundenbericht
UI/             Oberfläche (Avalonia), Diagramme
```
