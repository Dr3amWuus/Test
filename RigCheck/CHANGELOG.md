# RigCheck – Änderungen

## v5.0.0

- **Fadenkreuz in den Diagrammen:** Maus über ein Diagramm halten zeigt eine Linie mit Uhrzeit und allen Werten zu diesem Zeitpunkt. Im Live-Modus bleibt das Diagramm dabei stehen („angehalten“). Der Höchstwert ist immer markiert („max 85 °C · 14:32:10“).
- **Drosselung & Engpass:** neue Anzeige rechts mit Thermal Throttling von CPU und GPU und dem Engpass (GPU-Limit / CPU-Limit / kein Engpass) – live, z. B. während eines Spiels.
  - CPU: Intel über den Abstand zu TjMax, AMD über die bekannte Temperaturgrenze des Modells (z. B. 7800X3D 89 °C, Ryzen 9000 95 °C).
  - NVIDIA: Grund der Taktabsenkung direkt vom Treiber (nvidia-smi: Temperatur oder Power-Limit), sonst über Hotspot/Temperatur.
  - Bericht: neuer Abschnitt „Drosselung & Engpass“ (gesamt und je Test), Befunde in der Bewertung.
- **Komplettcheck:** Knöpfe „Alle auswählen“ und „Alle abwählen“.
- **PDF-Bericht:** vor dem Erstellen auswählen, was in den Bericht kommt (Bewertung, System, Laufwerke, Testübersicht, Details, Drosselung, Diagramme, Sensortabelle, WHEA, Fehlerliste, Protokoll), mit Vorschau im Browser. Die Auswahl gilt auch für den automatischen Bericht.
- **Fix GPU-Auslastung 0 %:** bei manchen Karten (z. B. RTX 50) liefert der Sensor „GPU Core“ immer 0 %; jetzt zählt die tatsächliche Auslastung (3D/Compute). Außerdem wird bei Ryzen mit integrierter Grafik immer die richtige Grafikkarte angezeigt.
- Bericht: neues Diagramm „GPU-Auslastung“.
- **Vorher / Nachher:** jeder Test wird gespeichert (Ordner „Verlauf“, reist mit dem USB-Stick mit). Beim PDF-Bericht kann ein früherer Test dieses PCs gewählt werden – der Bericht zeigt dann alle Messwerte nebeneinander mit Änderung (grün = besser, rot = schlechter), die größten Verbesserungen als Kacheln und die Testschritte vorher → nachher.
- **Teileliste mit Seriennummern:** Mainboard, BIOS, RAM-Module, Grafikkarte (mit Boardpartner, bei NVIDIA Seriennummer/VBIOS), Laufwerke, Netzwerk (MAC), Monitore – unter „System & Prüfung“ (kopieren für Excel/Rechnung oder als CSV speichern) und im PDF-Bericht.
- **BIOS:** unter „System & Prüfung“ und im Bericht eigene Zeile „BIOS: Version F12c vom 21.07.2026 (4 Monate alt)“, mit Knopf „Nach neuerem BIOS suchen“ (öffnet die BIOS-Downloads des Mainboard-Herstellers). Teileliste: BIOS-Version klar benannt, Platzhalter wie „x.x“ ausgeblendet.
- **Werkstatt-Übersicht im Hub:** jeder fertige Test wird mit Kunde, Hardware, Messwerten, Befunden und Teileliste (Seriennummern) an den Heimserver geschickt. Neuer Tab „Werkstatt“ in der Handy-App: alle PCs mit Verlauf, durchsuchbar nach Kunde, PC, Modell oder Seriennummer, Änderungen zum vorherigen Test, PDF-Berichte. Ältere Tests aus dem Ordner „Verlauf“ (auch offline gemachte) werden beim Verbinden nachgeladen.
- **Neuer Reiter „Treiber & Abstürze“:**
  - **Absturz-Analyse:** Bluescreens der letzten 90 Tage nach Stopcode gruppiert und auf Deutsch erklärt (z. B. „4× 0x116 VIDEO_TDR_FAILURE – Grafikkarte/Grafiktreiber“), mit wahrscheinlicher Ursache und „Was tun“. Unerwartete Neustarts ohne Bluescreen (Strom/Netzteil/Einfrieren) und Grafiktreiber-Abstürze („nvlddmkm reagiert nicht mehr“) werden getrennt gezählt. Knöpfe für Minidump-Ordner und Zuverlässigkeitsverlauf.
  - **Treiber-Check:** Geräte ohne Treiber (rot), Grafikkarte nur mit Windows-Standardtreiber oder Grafiktreiber älter als ein Jahr (Hinweis), fehlender AMD-Chipsatztreiber, Audio/LAN/WLAN mit Windows-Standardtreiber (Info) – jeweils mit Version und Alter. Links zu den Treiberseiten von NVIDIA/AMD/Intel, Knopf „Windows Update nach Treibern fragen“ (zeigt nur an, installiert nichts).
  - Beides auch im PDF-Bericht (abwählbar) und in der Bewertung.
- **Diagramm-Zeiträume überarbeitet:** über den Diagrammen steht jetzt genau, was angezeigt wird („Letzte 5 Minuten (14:02 – jetzt)“, „Komplettcheck: 13:10 – jetzt (1 Std. 52 min, läuft)“). Die Zeitachse hat echte Uhrzeiten mit Hilfslinien.
  „Gesamter Test“: die 30 s vor dem Start sind grau hinterlegt, beim Komplettcheck markieren gestrichelte Linien mit Nummer den Beginn jedes Testschritts, das Fadenkreuz zeigt den Schritt an, und je Diagramm steht Ø und Maximum während des Tests.

## v4.0.1

- Cinebench: Punktzahl wird jetzt auch gelesen, wenn Cinebench sie direkt ins Konsolenfenster schreibt (vorher „fehlgeschlagen“, obwohl Cinebench getestet hatte).

## v4.0.0

Korrekturen von zwei Fehlbewertungen, die bei einem echten Testlauf aufgefallen sind
(Ryzen 7 9850X3D, RTX 5080, Samsung 970 EVO / 970 EVO Plus). Alle bisherigen Funktionen bleiben erhalten.

**SSD-Temperatur: kein Fehlalarm mehr**
- Bisher wurde der Wert, den Windows bei NVMe-SSDs als „TemperatureMax“ liefert, als gemessene Höchsttemperatur
  gewertet. Tatsächlich ist das die Warnschwelle des Herstellers (WCTEMP, z. B. 85 °C bei der 970 EVO).
  Deshalb kam „Hohe Temperatur (bis 85 °C)“, obwohl nur 37–42 °C gemessen wurden.
- Bewertet werden jetzt nur noch tatsächlich gemessene Temperaturen: der aktuelle Wert und das Maximum während des Tests,
  das aus dem Sensorverlauf ermittelt wird.
- WCTEMP und CCTEMP dienen nur als Grenzwerte:
  - Warnung ab 10 °C unter der Herstellergrenze („nahe“)
  - Warnung über der Grenze („über“)
  - kritisch über CCTEMP
- Bericht und Befunde zeigen beide Werte getrennt: „gemessen max. 42 °C · Herstellergrenze 85 °C“.

**Grafiktreiber-Prüfung: alle Adapter**
- Jetzt werden alle Grafikadapter geprüft, mit Hersteller (NVIDIA/AMD/Intel), Treiber und Fehlercode im Geräte-Manager.
- „Kein Grafiktreiber installiert“ erscheint nur noch, wenn **kein** Adapter einen funktionierenden Herstellertreiber hat.
- Läuft eine dedizierte GPU korrekt und ist zusätzlich die CPU-Grafik ohne Treiber vorhanden (erscheint als
  „Microsoft Basic Display Adapter“, Code 10), kommt keine Warnung mehr, sondern ein Hinweis: „Integrierte Grafik ohne
  Treiber – im BIOS deaktivieren oder Herstellertreiber installieren (bei dedizierter GPU unkritisch).“
- Eine dedizierte Grafikkarte mit Fehler (z. B. Code 43) wird weiterhin gewarnt.
- „Gerät(e) ohne funktionierenden Treiber“ nennt jetzt Gerätename, Typ und Fehler in Klartext, z. B.
  „Realtek Gaming 2.5GbE Family Controller (Netzwerk, Code 28: kein Treiber installiert)“.

**Tests**
- Neuer Regressionstest `RigCheck --selftest --checktests` mit dem gemeldeten PC und Gegenproben
  (nur Standardtreiber, defekte dGPU, fehlender Netzwerktreiber, SSD nahe/über der Grenze). Er läuft automatisch in der CI.

## v3
- Live-Diagramme laufen flüssig durch. Umschaltbar zwischen Live (30 s), 5 Minuten und Gesamter Test.
- Ein Klick auf ein Diagramm zeigt es groß an.
- Trennlinien zum Protokoll und zur rechten Spalte lassen sich ziehen.

## v2
- Cinebench-Integration (falls vorhanden).
- PawnIO-Installation vom USB-Stick.
- Systemprüfung (XMP, Dual-Channel, PCIe, Treiber, SMART, WHEA), Ampel-Bewertung, 3D-Grafiktest.
- Handy-Fernstart über den RigCheck Hub, Benchmark-Vergleichswerte.
