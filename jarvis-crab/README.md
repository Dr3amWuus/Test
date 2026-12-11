# jarvis-crab 🦀

Eine Mod für Claude Code: ein Jarvis-HUD mit einer animierten 8-Bit-Krabbe, die zeigt, was Claude gerade macht.

- **Panel** neben dem Chat mit ASCII-Krabbe, Status, Zählern für Turns und Tools und einem Live-Log der letzten Aktionen (`/jarvis` öffnet es)
- **Mini-Krabbe** in einer Zeile über dem Eingabefeld
- **Animierter Pixel-Hintergrund** mit HUD-Ringen, nur in der Desktop-App

Stimmungen: BEREIT (wartet auf dich), DENKE NACH, ARBEITE, JUHU! (fertig) und BRAUCHE DICH (Bestätigung nötig).

## Installieren

Im Repo-Ordner auf deinem Rechner:

```sh
git fetch origin claude/keen-gates-qos9xj
git checkout claude/keen-gates-qos9xj
claude --plugin-dir ./jarvis-crab
```
