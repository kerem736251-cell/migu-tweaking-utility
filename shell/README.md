# Migu Shell

Ein eigenes, von Grund auf geschriebenes Windows-11-UI-Tool im Stil von StartAllBack/Open-Shell – ohne fremden Code,
ohne Eingriffe in Systemdateien und ohne DLL-Injection in den Explorer.

## Funktionen

**Eigenes Startmenü (klassisch, zweispaltig)**
- Links: angeheftete Programme, „Häufig verwendet“, „Alle Programme“ als Ordnerbaum, Suche mit Tastatursteuerung
  (↑/↓, Enter, Esc, → öffnet Ordner, Strg+Shift+Enter startet als Admin).
- Rechts: Benutzerordner, Dieser PC, Netzwerk, Einstellungen, Systemsteuerung, Geräte, Ausführen, Ein/Aus-Menü
  (Herunterfahren, Neu starten, Energie sparen, Abmelden, Sperren).
- Rechtsklick auf Programme: anheften/lösen, sortieren, als Admin starten, Dateispeicherort öffnen.
- Findet Desktop-Programme (Startmenü-Ordner) und Store-Apps (shell:AppsFolder).
- Öffnet per Win-Taste, Strg+Esc und Klick auf den Start-Knopf. **Shift+Win** öffnet weiterhin das Windows-Startmenü.
- Hell/Dunkel/System, Akzentfarbe, runde oder eckige Ecken, Deckkraft.

**Taskleiste:** linksbündig, Suche/Task-View/Widgets/Copilot aus, nie gruppieren, Sekunden in der Uhr,
„Task beenden“ im Rechtsklick, automatisch ausblenden, Animationen aus, plus ein experimenteller Live-Hintergrund
(deckend, durchsichtig, Weichzeichner, Acryl).

**Explorer:** klassisches Rechtsklick-Menü, Dateiendungen, versteckte Dateien, „Dieser PC“ als Start, Kompaktansicht,
Home/Katalog ausblenden, vollständiger Pfad, Schnellzugriff ohne Verlauf.

**Darstellung:** dunkler Modus, Akzentfarbe auf Start/Taskleiste, Transparenz aus, Snap-Popup aus, Minimier-Animation aus.

**Profile:** „Klassisch (Windows 7/10-Stil)“, „Aufgeräumtes Windows 11“, „Windows-Standard“.

## Sicherheit / Rückgängig

- Läuft als normaler Benutzer. Nur HKLM-Tweaks (Widgets-Richtlinie) fragen per UAC nach Adminrechten.
- Vor jeder Änderung wird der alte Wert in `%AppData%\MiguShell\backup.json` (bzw. `backup-hklm.json`) gesichert.
  Ausschalten eines Tweaks oder das Profil „Windows-Standard“ stellt genau diesen Wert wieder her.
- Profile schalten nur Tweaks ab, die Migu Shell selbst eingeschaltet hat – eigene Windows-Einstellungen bleiben.
- Beenden über das Tray-Symbol stellt die Taskleisten-Farbe sofort wieder her. Log: `%AppData%\MiguShell\migushell.log`.

## Bauen

```
cd shell/MiguShell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o out
```
Baut auch unter Linux (.NET 8 SDK). Die kleine EXE braucht die „.NET 8 Desktop Runtime“; mit
`--self-contained true` entsteht eine große EXE ohne Voraussetzungen.

## Technik

| Datei | Inhalt |
|---|---|
| `InputHooks.cs` | Low-Level-Tastatur-/Maus-Hooks. Win allein → Migu-Menü (Windows' eigenes Start wird mit einer unbelegten Taste maskiert); Win+X-Kombinationen bleiben unberührt. |
| `Taskbar.cs` | Start-Knopf per UI Automation finden, Taskleisten-Position, Live-Hintergrund über `SetWindowCompositionAttribute`. |
| `AppCatalog.cs` | Programme aus beiden Startmenü-Ordnern + Store-Apps, Suche mit Ranking, Start/Admin-Start, Icon-Cache. |
| `StartMenuForm.cs`, `ItemList.cs`, `Theme.cs` | Das Startmenü, selbst gezeichnet. |
| `Tweaks.cs` | Alle Registry-Tweaks, Profile, Backup/Restore, UAC-Helfer (`MiguShell.exe --tweak <id> 1|0 …`). |
| `SettingsForm.cs`, `Program.cs` | Einstellungsfenster, Tray-Symbol, Autostart, Einzelinstanz. |
