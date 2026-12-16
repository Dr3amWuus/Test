# RigCheck – PC-Stabilitätstest

Aktuelle Version: **5.0.0** – Änderungen siehe [CHANGELOG.md](CHANGELOG.md).

Eigenes, kostenloses und werbefreies Stresstest-Tool für Windows-PCs, z. B. um Kunden-PCs nach Aufbau
oder Reparatur durchzuchecken. **Kein Countdown, keine Zeitlimits, keine Werbung.**

Eine einzige `RigCheck.exe` (keine Installation nötig, .NET ist eingebaut).

## Komplettcheck (ein Klick)

Alle Tests laufen nacheinander, danach wird automatisch ein **Gesamtbericht als PDF** erstellt:

| # | Schritt | Standard | Schnell | Gründlich |
|---|---|---|---|---|
| 1 | Leerlauf-Messung (Ausgangstemperaturen) | 2 min | 1 min | 3 min |
| 2 | CPU-Benchmark (RigCheck-Punkte, Single/Multi) | auto ~40 s | | |
| 3 | **Cinebench** Multi + Single (nur wenn auf dem PC vorhanden) | auto ~6 min | | |
| 4 | GPU-Benchmark (GFLOPS) | auto ~45 s | | |
| 5 | Datenträger-Schnelltest (MB/s, Datenprüfung) | auto ~1 min | | |
| 6 | CPU – Volllast | 30 min | 10 | 60 |
| 7 | CPU – Kern-Zyklus | 15 min | 5 | 30 |
| 8 | Arbeitsspeicher | 30 min | 10 | 60 |
| 9 | CPU + Arbeitsspeicher | 20 min | 5 | 30 |
| 10 | Grafikkarte – Rechenlast | 30 min | 10 | 60 |
| 11 | Grafikkarte – 3D-Last (wie ein Spiel, mit Bildfehler-Prüfung) | 15 min | 5 | 30 |
| 12 | Grafikkarte – VRAM | 10 min | 5 | 20 |
| 13 | CPU + GPU (Netzteil) | 30 min | 10 | 60 |

Jeder Schritt lässt sich abwählen und in der Dauer anpassen (wird gespeichert). Zwischen den Schritten gibt es
eine kurze Abkühlpause. Nach einem Fehler läuft der Check standardmäßig weiter, damit der Bericht alles zeigt.

**Bericht (PDF, A4):** Gesamtergebnis, Kunde/Auftrag, „Geprüft von“, wichtigste Werte (max. Temperaturen und
Leistung, Benchmark-Punkte, Datenträger-MB/s), Systemdaten inkl. RAM-Module, Testübersicht mit Maximalwerten pro
Test, Details, Verlaufsdiagramme, alle Sensoren (min/Ø/max), Fehler und Protokoll. Der Speicherort ist frei
wählbar, z. B. der **Paperless-Eingangsordner**. Das PDF wird mit dem in Windows enthaltenen Microsoft Edge erzeugt.

**Cinebench:** RigCheck darf Cinebench nicht mitliefern (Lizenz von Maxon), nutzt es aber automatisch, wenn es da ist.
Einfach Cinebench kostenlos bei <https://www.maxon.net/de/cinebench> laden, entpacken bzw. installieren und **einmal von Hand
starten** (Lizenz bestätigen). RigCheck sucht es in Downloads, auf dem Desktop, unter „Programme“ und neben `RigCheck.exe`
(ideal für den USB-Stick) – oder über „Cinebench.exe wählen …“ im Komplettcheck. Die Punkte stehen im Bericht und werden
pro CPU-Modell und Cinebench-Version verglichen.

## Automatische Auswertung (Ampel)

Am Ende jedes Laufs bewertet RigCheck das Ergebnis selbst: **Grün** = in Ordnung, **Gelb** = stabil mit Hinweisen,
**Rot** = Fehler/Handlungsbedarf. Dieselbe Ampel steht im Programm, im PDF und auf dem Handy. Geprüft wird:

- **Stabilität:** Rechenfehler, Bildfehler, Abstürze, Temperaturlimits
- **WHEA-Hardwarefehler:** Windows-Ereignisprotokoll während des Tests. Korrigierte CPU-/RAM-Fehler gelten als instabil,
  auch wenn alle Tests „bestanden“ haben. Dazu kommen Bluescreens und unerwartete Neustarts der letzten 30 Tage.
- **Temperaturen & Drosselung:** max. CPU/GPU, Hotspot-Abstand, Leerlauftemperatur, Taktabfall im Laufe eines Tests
- **Benchmark-Vergleich:** Punktzahl gegen frühere Messungen des gleichen CPU-/GPU-Modells (lokal und auf dem Hub)
- **Konfiguration** (läuft auch ohne Test, Seite „System & Prüfung“):
  - RAM mit XMP/EXPO-Geschwindigkeit? Dual-Channel bzw. richtige Slots?
  - PCIe-Anbindung der Grafikkarte/NVMe (unter Last gemessen, z. B. x8 statt x16)
  - Grafiktreiber-Alter, Geräte ohne Treiber
  - Windows aktiviert, Secure Boot, TPM, BIOS-Alter, freier Speicher auf C:
- **Laufwerke (SMART):** Zustand, Restlebensdauer, ersetzte/schwebende Sektoren, Temperatur, Betriebsstunden

## Drosselung & Engpass

Rechts in der Seitenleiste zeigt RigCheck live, ob CPU oder GPU wegen Temperatur drosseln (Thermal Throttling) und wo der Engpass liegt:
GPU voll ausgelastet = **GPU-Limit** (Normalfall), GPU deutlich unter Volllast während ein CPU-Kern am Anschlag ist = **CPU-Limit**.
Am aussagekräftigsten nebenher während eines Spiels. Im Bericht steht die Auswertung gesamt und je Test.

## Diagramme

Maus über ein Diagramm halten: Fadenkreuz mit Uhrzeit und allen Werten (Live-Diagramme bleiben dabei stehen).
Der Höchstwert im sichtbaren Bereich ist immer markiert. Klick = Diagramm groß.

## PDF-Bericht

„PDF-Bericht erstellen …“ öffnet die Auswahl der Abschnitte (z. B. ohne Fehlerliste oder Protokoll) mit Vorschau im Browser.
Die Auswahl wird gespeichert und gilt auch für den automatischen Bericht nach Testende.

## Vorher / Nachher

Jeder Test wird mit seinen Kennwerten gespeichert (Ordner „Verlauf“ bei den RigCheck-Daten). Beim Erstellen des PDF-Berichts
„Vorher: …“ wählen – der Bericht zeigt dann z. B. „CPU-Temperatur −14 °C, Takt +7 %, Cinebench +9 %“.

## Teileliste mit Seriennummern

Unter „System & Prüfung“ und im Bericht: Mainboard, BIOS, RAM, Grafikkarte, Laufwerke, Netzwerk, Monitore mit Seriennummern –
kopierbar für Excel/Rechnung oder als CSV.

## Treiber & Abstürze

- **Absturz-Analyse:** Bluescreens der letzten 90 Tage aus dem Ereignisprotokoll, nach Stopcode gruppiert und erklärt (0x116 = Grafik, 0x124 = Hardware/WHEA, 0x1A = RAM, 0x101 = CPU-Übertaktung …), mit wahrscheinlicher Ursache und Empfehlung. Neustarts ohne Bluescreen und Grafiktreiber-Abstürze (Ereignis 4101) werden getrennt gezählt.
- **Treiber-Check:** Geräte ohne Treiber, Windows-Standardtreiber statt Herstellertreiber, Alter des Grafiktreibers, fehlender AMD-Chipsatztreiber. Links zu NVIDIA/AMD/Intel und Abfrage bei Windows Update – es wird nie automatisch etwas installiert.

## Einzeltests

| Test | Was wird geprüft | Findet |
|---|---|---|
| **CPU** | Alle Threads rechnen deterministische Aufgaben (AVX-512 / AVX2+FMA / SSE / Integer) und vergleichen jedes Ergebnis mit einer Referenz | Instabile Übertaktung/Undervolting, Curve-Optimizer-Werte, zu wenig Spannung, Hitzeprobleme |
| ↳ Kern-Zyklus | Jeder Kern einzeln mit maximalem Boost | Einzelne instabile Kerne, inkl. Fehleranzahl pro Kern |
| ↳ Variable Last | Schnelle Lastwechsel | Probleme der Spannungsversorgung (VRM / LLC) |
| **Arbeitsspeicher** | Muster (Zufall, Moving Inversions, Adresstest, Walking Ones/Zeros, Schachbrett) über bis zu 95 % des freien RAMs | Defekte Module, instabiles XMP/EXPO, RAM-OC; zeigt gekippte Bits |
| **Grafikkarte** | ~1 Mio. GPU-Threads (Direct3D 11 Compute) mit Ergebnisprüfung auf der GPU | Instabiles GPU-OC/UV, Kühlprobleme, Treiberabstürze (TDR) |
| ↳ 3D-Rendering | Echte 3D-Szene (Geometrie, Texturen, Tiefenpuffer) wie ein Spiel; ein Referenzbild wird regelmäßig nachgerechnet und verglichen, mit FPS-Anzeige | Instabilitäten, die nur unter Spiele-Last auftreten (ersetzt FurMark/3DMark-Loops) |
| ↳ VRAM | Füllt den Grafikspeicher mit Mustern und prüft ihn | Speicher-OC, defekter VRAM |
| **Kombi-Tests** | CPU + GPU · CPU + RAM · CPU + GPU + RAM gleichzeitig | Zu schwaches/defektes Netzteil, Gehäusekühlung, instabiler Speichercontroller |
| **Datenträger** | Schreiben/Lesen am Windows-Cache vorbei mit Datenprüfung | Datenfehler, Geschwindigkeit (MB/s) |
| **Benchmark** | CPU: Single-/Multi-Thread (FP + Integer), Punktzahl · GPU: Rechenleistung (GFLOPS) | Drosselung, falsche BIOS-Limits, Vergleich gleicher Systeme |

Außerdem:

- **Live-Diagramme** für CPU-Temperatur, -Leistung, -Takt, GPU-Temperatur/Hotspot, GPU-Leistung, Auslastung –
  umschaltbar: *Live (30 s)* läuft flüssig durch, *5 Minuten*, *Gesamter Test* für den Langzeitverlauf.
  Ein Klick auf ein Diagramm zeigt es groß an.
- **Anpassbares Layout:** Trennlinien zwischen Diagrammen und Protokoll sowie zur rechten Spalte lassen sich ziehen (wird gespeichert)
- **Sensor-Übersicht** mit allen Werten (aktuell / min / Ø / max), z. B. Spannungen und Lüfter
- **Sicherheitsabschaltung** bei einstellbarer CPU-/GPU-Temperatur
- **PDF-Bericht** auch für jeden Einzeltest (Standard-Speicherort `Dokumente\RigCheck\Berichte`, änderbar)
- Einstellungen (Speicherort, Techniker, Limits, Komplettcheck-Plan) werden in `%AppData%\RigCheck\settings.json` gespeichert
- **USB-Stick-Modus:** Button „Einstellungen auf USB-Stick mitnehmen“ legt neben der exe den Ordner `RigCheck-Daten` an.
  Danach nutzt RigCheck auf jedem PC dieselben Einstellungen (Hub, Techniker, Plan); jeder PC behält seinen eigenen Namen.
- Während eines Tests geht der PC nicht in den Energiesparmodus
- Die Einzeltests sind in der Seitenleiste einklappbar, damit standardmäßig nur der Komplettcheck sichtbar ist

## Fernüberwachung per Handy (RigCheck Hub)

Mehrere Test-PCs gleichzeitig im Blick: RigCheck meldet seinen Status alle 3 s an den **RigCheck Hub** auf dem
Heimserver. Das ist eine Web-App fürs Handy:

- **PC-Liste wie bei Tailscale:** online/offline, IP-Adresse, „bereit“ oder „testet“, Ampel des letzten Tests
- **Test vom Handy starten:** PC auswählen, Kunde/Auftrag und Notizen eintragen, Schnell/Standard/Gründlich oder
  einen Einzeltest mit Dauer wählen. RigCheck muss auf dem PC nur geöffnet sein.
- Live-Werte, Verlauf, Fernstopp, Bewertung mit Befunden, PDF-Berichte, Vergleichswerte (Benchmarks)
- Push-Nachrichten bei Testende (mit Ampel), Fehler oder Absturz
Einrichtung: siehe [`../RigCheckHub/README.md`](../RigCheckHub/README.md). Für Claude Code auf dem Server gibt es
einen fertigen Prompt: [`../RigCheckHub/SERVER_PROMPT.md`](../RigCheckHub/SERVER_PROMPT.md).

In RigCheck: rechte Spalte → **Fernüberwachung (Handy)** → Server-Adresse, Token und PC-Name eintragen,
„Verbindung testen“.

## Hinweise

- RigCheck fragt beim Start nach **Administratorrechten**, die zum Auslesen von CPU-Temperatur und Spannungen nötig sind.
- Für CPU-Temperaturen nutzt die Sensorbibliothek (LibreHardwareMonitor) den kostenlosen, signierten Treiber
  **PawnIO** (<https://pawnio.eu>). Ist er nicht installiert, zeigt RigCheck einen Hinweis an; GPU-Werte funktionieren auch ohne.
  **Tipp für den USB-Stick:** Die PawnIO-Setupdatei (z. B. `PawnIO_setup.exe`) einfach neben `RigCheck.exe` legen. Fehlt der
  Treiber auf einem PC, fragt RigCheck beim Start „Jetzt installieren?“ und installiert ihn mit einem Klick – ohne Neustart.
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
dotnet run -- --selftest --syscheck                         # Konfigurations-/Gesundheitsprüfung ausgeben
dotnet run -- --screenshot out.png --page Cpu [--run 5]     # Oberfläche mit Demo-Sensordaten rendern
RIGCHECK_DEMO_CHECKS=1    # Beispiel-Systemprüfung mit typischen Befunden (XMP aus, alte HDD, Bluescreen …)
RIGCHECK_INJECT_WHEA=1    # simuliert einen WHEA-Hardwarefehler während der Last
RIGCHECK_ALLOW_WARP=1     # GPU-Tests auf dem Software-Renderer (z. B. CI ohne Grafikkarte)
```

## Aufbau

```
Core/Hardware   Systeminfos, CPU-Topologie, Thread-Pinning
Core/Sensors    Sensoren (LibreHardwareMonitor unter Windows), Verlauf und Statistik
Core/Tests      CPU-, RAM-, GPU- (Compute/VRAM/3D), Datenträger-Test, Benchmark
Core/Checks     Systemprüfung (RAM, PCIe, Treiber, SMART, WHEA), Auswertung/Ampel, Benchmark-Vergleich
Core/TestSession.cs  ein Testschritt: Dauer, Temperaturlimits, Ergebnis
Core/TestRun.cs      Einzeltest oder Komplettcheck (mehrere Schritte), Gesamtergebnis
Core/CompleteCheck.cs  Ablaufplan und Voreinstellungen des Komplettchecks
Core/AppSettings.cs  gespeicherte Einstellungen
Core/Report.cs  Kundenbericht (HTML → PDF über Edge/Chrome)
UI/             Oberfläche (Avalonia), Diagramme
```
