# RigCheck – Änderungen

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
