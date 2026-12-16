# RigCheck Hub – Teststatus aufs Handy

Kleiner Server für den Heimserver. Die RigCheck-PCs melden alle 3 Sekunden ihren Status hierhin.
Auf dem Handy siehst du dann alle laufenden Tests in einer Web-App, die sich als App installieren lässt.

- **PC-Liste wie bei Tailscale:** online/offline, IP-Adresse, bereit/testet, Ampel des letzten Tests
- Live-Übersicht aller PCs: aktueller Schritt, Fortschritt, Restzeit, CPU/GPU-Temperatur, Fehler
- Detailansicht mit Temperatur- und Leistungsverlauf, allen Testschritten (inkl. Maximalwerten), Protokoll, Systemdaten
- **Fernsteuerung:** PC auswählen und Test starten (Kunde, Notizen, Schnell/Standard/Gründlich oder Einzeltest mit
  Dauer) oder stoppen. RigCheck muss auf dem PC geöffnet und mit dem Hub verbunden sein.
- **Bewertung:** Ampel und Befunde (WHEA, Drosselung, XMP, PCIe, SMART …) direkt in der App
- **Vergleichswerte:** Benchmark-Ergebnisse pro CPU-/GPU-Modell werden gesammelt (Tab „Mehr“); RigCheck warnt, wenn
  ein PC deutlich unter dem Durchschnitt gleicher Modelle liegt
- **Werkstatt (Tab „Werkstatt“):** jeder getestete PC mit Kunde, Hardware, Testverlauf (Ampel, Messwerte mit Änderung zum
  vorherigen Test, Testschritte, Befunde, PDF-Bericht) und Teileliste mit Seriennummern. Suche nach Kunde, PC-Name,
  Modell oder Seriennummer. Tests, die ohne Verbindung gemacht wurden (Ordner „Verlauf“, z. B. auf dem USB-Stick),
  werden beim nächsten Verbinden automatisch nachgeladen. Gespeichert in `werkstatt.json` im Datenordner.
- **Berichte:** Die PDF-Berichte landen automatisch auf dem Server (Tab „Berichte“), auf Wunsch auch direkt in **Paperless-ngx**
- **Push-Nachrichten** (ntfy oder Telegram):
  - ✅ / ⚠️ / ❌ wenn ein Test fertig ist, mit Ampel, wichtigsten Befunden und maximalen Temperaturen
  - ⚠️ beim ersten Fehler
  - ⚡ wenn ein PC während des Tests nicht mehr antwortet (Absturz, Neustart, Netzteil)

## Installation (Docker)

```bash
git clone <repo> rigcheck && cd rigcheck/RigCheckHub
cp .env.example .env          # HUB_TOKEN setzen (z. B. openssl rand -hex 16), Rest optional
docker compose up -d --build
```

Danach erreichst du die Web-App unter `http://SERVER-IP:8088`.

**Update:** `git pull && docker compose up -d --build`

Alle Daten liegen in `./data`: Status, Berichte unter `data/reports` sowie die Login-Schlüssel.

## RigCheck verbinden

In RigCheck rechts unten auf der Karte **Fernüberwachung (Handy)**:

1. „Status an Heimserver senden“ anhaken
2. Server: `192.168.x.x:8088`
3. Token: der Wert von `HUB_TOKEN`
4. Optional einen Namen vergeben, z. B. „Werkbank 1“
5. Auf **Verbindung testen** klicken

## Einstellungen (`.env`)

| Variable | Bedeutung |
|---|---|
| `HUB_PORT` | Port auf dem Server (Standard 8088) |
| `HUB_TOKEN` | Geheimer Schlüssel der RigCheck-PCs (Pflicht) |
| `HUB_PASSWORD` | Passwort für die Web-App (leer = kein Login) |
| `PUBLIC_URL` | Adresse der Web-App, wird in Push-Nachrichten verlinkt |
| `OFFLINE_SECONDS` | Ab wann ein laufender PC als „antwortet nicht“ gilt (Standard 45) |
| `NTFY_URL`, `NTFY_TOKEN` | ntfy-Thema, z. B. `https://ntfy.sh/rigcheck-abc123`, oder eigener ntfy-Server |
| `TELEGRAM_BOT_TOKEN`, `TELEGRAM_CHAT_ID` | Telegram-Bot als Alternative zu ntfy |
| `NOTIFY_START` | `1` = auch beim Teststart benachrichtigen |
| `PAPERLESS_URL`, `PAPERLESS_TOKEN`, `PAPERLESS_TAGS` | Berichte automatisch an Paperless-ngx senden (Tag-IDs kommagetrennt) |

## Sicherheit

Den Hub **nicht per Portweiterleitung ins Internet stellen.** Von unterwegs ist ein VPN der richtige Weg,
z. B. Tailscale oder WireGuard. Im Heimnetz reicht der Token für die PCs, optional mit Passwort für die Web-App.

## Entwicklung

```bash
dotnet run --project RigCheckHub          # http://localhost:8088, Daten in bin/.../data
# Testclient (simulierter PC mit Demo-Sensoren):
dotnet run --project RigCheck -- --selftest --complete --step-seconds 20 --demo-sensors --report \
    --hub localhost:8088 --token <HUB_TOKEN> --pc-name "Testplatz"
```

API: `POST /api/status` und `POST /api/report` (Header `X-RigCheck-Token`), `GET /api/overview`,
`POST /api/benchmark` (Token), `GET /api/pcs/{id}`,
`POST /api/pcs/{id}/command` (`{"type":"start","preset":"quick|standard|thorough|custom"}` oder
`{"type":"start","test":"cpu","minutes":30}`, optional `customer`/`notes`; `{"type":"stop"}`), `GET /api/reports`,
`GET /api/benchmarks`.
Das Protokoll ist in `RigCheck/Core/Remote/HubProtocol.cs` definiert und wird von beiden Projekten genutzt.
