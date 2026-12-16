# Prompt für Claude Code auf dem Heimserver

Den Block unten komplett kopieren und auf dem Heimserver in Claude Code einfügen.

---

```text
Richte auf diesem Server den „RigCheck Hub“ ein. Das ist ein kleiner Docker-Dienst, an den meine
Test-PCs (Programm RigCheck) ihren Stresstest-Status melden. Ich schaue mir den Status dann auf dem Handy
in einer Web-App an und bekomme Push-Nachrichten. Bitte arbeite die Schritte der Reihe nach ab. Erkläre
kurz und auf Deutsch, was du tust, und frag mich, bevor du etwas installierst oder am System änderst.

QUELLE
- GitHub-Repository: dr3amwuus/test (privat), Branch: claude/amazing-edison-it522q
  (falls es den Branch nicht mehr gibt: Standard-Branch). Der Hub liegt im Ordner RigCheckHub/,
  Anleitung: RigCheckHub/README.md, Einstellungen: RigCheckHub/.env.example.
- Zum Klonen: prüfe, ob `gh auth status` oder ein SSH-Schlüssel für GitHub funktioniert. Wenn nicht,
  erkläre mir kurz, wie ich mich anmelde (z. B. `gh auth login`), und warte. Frag mich niemals nach
  Passwörtern im Chat.
- Zielordner: /opt/rigcheck. Wenn es dort schon eine Installation gibt (Hub läuft bereits):
  Schritt 2 überspringen, mit git pull aktualisieren, die vorhandene .env und den Ordner data/
  behalten, `docker compose up -d --build` ausführen und direkt mit Schritt 4 weitermachen.
  Prüfe dabei, ob in .env.example neue Einstellungen dazugekommen sind, und zeig sie mir.

1. BESTANDSAUFNAHME
   - Betriebssystem, freier Speicher, Docker und „docker compose“ (v2) vorhanden? Fehlt etwas,
     schlag mir die passende offizielle Installation vor und warte auf mein OK.
   - Laufen schon Container (docker ps)? Achte besonders auf Paperless-ngx, ntfy, einen Reverse-Proxy
     (Nginx Proxy Manager, Traefik, Caddy) und Tailscale (`tailscale status`).
   - Ermittle die LAN-IP des Servers.
   - Prüfe, ob Port 8088 frei ist (ss -ltn). Wenn nicht, nimm den nächsten freien Port.

2. FRAGEN AN MICH (alle auf einmal, mit deinen Empfehlungen als Standard)
   a) Port für die Web-App (Vorschlag aus Schritt 1)
   b) Passwort für die Web-App? (Empfehlung: ja, wenn sie per VPN von unterwegs erreichbar ist)
   c) Push-Nachrichten: ntfy (Empfehlung: einfach, kostenlos; App „ntfy“ aufs Handy), Telegram oder keine?
      Bei ntfy: läuft schon ein eigener ntfy-Server? Sonst ntfy.sh mit einem zufälligen, schwer zu
      ratenden Thema (z. B. rigcheck-<16 Zufallszeichen>).
   d) Paperless-ngx: Sollen Berichte automatisch hochgeladen werden? Falls Paperless hier läuft, nenne
      mir die gefundene URL. Den API-Token soll ich selbst in Paperless erzeugen (Profil → API-Token)
      und in die Datei schreiben, oder du liest ihn über die Paperless-Verwaltung aus, wenn ich zustimme.
      Optional: Tag-IDs für die Berichte.
   e) Zugriff von unterwegs: nur im Heimnetz, oder über Tailscale/WireGuard (falls vorhanden)?
      Richte KEINE Portweiterleitung ins Internet ein.

3. EINRICHTEN
   - Repository klonen bzw. aktualisieren, dann in /opt/rigcheck/RigCheckHub:
     .env aus .env.example erstellen (Rechte 600). HUB_TOKEN mit `openssl rand -hex 16` erzeugen,
     sofern noch keiner gesetzt ist.
   - Die Antworten aus Schritt 2 eintragen. PUBLIC_URL ist die Adresse, unter der ich die Web-App auf
     dem Handy öffne: LAN-IP, Tailscale-Name/IP oder die Reverse-Proxy-Domain.
   - `docker compose up -d --build`
   - Wenn eine Firewall aktiv ist (ufw/firewalld): den Port nur fürs lokale Netz
     (und ggf. das Tailscale-Interface) freigeben.
   - Optional, nur wenn ich einen Reverse-Proxy nutze und es möchte: einen Eintrag dafür vorschlagen.

4. PRÜFEN
   - `docker compose ps` muss „healthy“ zeigen. Danach muss `curl http://localhost:PORT/healthz` antworten.
   - `curl -H "X-RigCheck-Token: <TOKEN>" http://localhost:PORT/api/ping` liefert die hubName-Antwort.
   - `GET /api/benchmarks` und `GET /api/workshop` müssen mit JSON antworten, z. B. `[]` bei einer neuen Installation. Ist ein
     Passwort gesetzt, vorher das Login-Cookie holen.
   - Falls Benachrichtigungen eingerichtet sind, eine Testnachricht schicken:
     ohne Passwort `curl -X POST http://localhost:PORT/api/test-notification`. Mit Passwort vorher über
     POST /api/login {"password": "..."} ein Cookie holen. Frag mich, ob sie auf dem Handy angekommen ist.
   - Optionaler Ende-zu-Ende-Test, falls das .NET 8 SDK vorhanden ist oder ich zustimme, den Test in einem
     Container auszuführen (mcr.microsoft.com/dotnet/sdk:8.0, Netzwerk „host“, Repo als Volume):
     `dotnet run --project RigCheck -- --selftest --only RAM --step-seconds 20 --demo-sensors --report
      --hub http://localhost:PORT --token <TOKEN> --pc-name "Testplatz"`
     Danach muss der „Testplatz“ in der Web-App erscheinen, mit grünem Online-Punkt und IP-Adresse
     sowie der Ampel-Bewertung (z. B. „IN ORDNUNG“). Der Bericht muss unter „Berichte“ liegen, und im
     Tab „Werkstatt“ muss der Test mit Kunde „Max Mustermann“ und Teileliste stehen.
     Den Test-PC danach über die Web-App („PC aus der Liste entfernen“) oder
     DELETE /api/pcs/<id> wieder entfernen, ebenso in der Werkstatt („PC mit allen Tests … löschen“
     bzw. DELETE /api/workshop/<pcId>).

5. UPDATE-HILFE
   - Lege /opt/rigcheck/update-hub.sh an: git pull, dann docker compose up -d --build im Ordner
     RigCheckHub. Ausführbar machen.

6. ZUSAMMENFASSUNG FÜR MICH (kurz, zum Abschreiben)
   - In RigCheck unter „Fernüberwachung (Handy)“ eintragen: Server (LAN-IP:PORT) und Token.
     Tipp: Mit „Einstellungen auf USB-Stick mitnehmen“ muss ich das nur einmal machen.
   - Test vom Handy starten: RigCheck auf dem PC öffnen. Der PC erscheint dann in der Web-App als
     „Online · bereit“ mit seiner IP. Antippen → Kunde, Notizen und Umfang wählen → Starten.
   - Handy: URL der Web-App, ggf. Passwort, und wie man sie als App installiert
     (iPhone: Teilen → Zum Home-Bildschirm; Android: Menü → App installieren)
   - ntfy: welches Thema ich in der ntfy-App abonnieren muss (bzw. Telegram-Hinweis)
   - Wo die Berichte liegen (/opt/rigcheck/RigCheckHub/data/reports) und wie ich aktualisiere
   - Was du an meinem System verändert hast

Wichtig: Ändere keine anderen Container oder Dienste, öffne nichts ins Internet und lege keine Geheimnisse
(Token, Passwörter) in Git ab. Die .env ist bereits in .gitignore.
```
