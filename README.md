<p align="center"><img src="assets/icon.png" width="96" alt="AV Tray Controller"></p>

<h1 align="center">AV Tray Controller</h1>

<p align="center">Kameras, Ton und Mikrofone unter Windows direkt aus der Taskleiste steuern.</p>

> **English summary:** A small Windows tray tool (UI in English and German) to switch cameras, sound and microphones on and off, pick playback, microphone and camera devices, and run your own command lists ("sets") on click or hotkey. It shows a red dot while an app is using the camera or microphone, has a quick settings panel with a modern light/dark UI and on-screen status messages. No runtime installation needed – .NET Framework 4.x ships with Windows.

---

## Funktionen

- **Tray-Symbole** für Kamera, Ton und Mikrofon (einzeln einblendbar) plus App-Symbol – ein Klick schaltet um, frei belegbar
- **Roter Live-Punkt**, solange eine App Kamera oder Mikrofon benutzt – auf Wunsch zusätzlich als Statusmeldung
- **Schnelleinstellungen-Panel** per Rechtsklick: Kacheln für Kameras, Ton und Mikrofone, Geräteauswahl, Lautstärke, Sets mit einem Klick – alternativ ein kompaktes Menü
- **Alles aus / alles an** mit einem Klick
- **Geräte wählen**: Kamera, Wiedergabegerät und Mikrofon – als Liste (ein Klick) oder zum Aufklappen
- **Lautstärke** für Wiedergabe und Mikrofon, auf Wunsch mit Ton beim Einstellen
- **Sets**: eigene Befehlslisten, z. B. „Headset + Webcam, Mikros an, Lautsprecher stumm“
- **Linksklick je Symbol und ein Tastenkürzel** (Standard Strg+Alt+M, frei wählbar) mit beliebigen Befehlslisten belegen
- **Tooltip am App-Symbol** mit aktuellen Geräten, Lautstärke und aktivem Set
- **Statusmeldungen** am Bildschirm – Position, Größe, Anzeigedauer und Ausführlichkeit einstellbar
- **Symbolstil** schlicht wie Windows oder farbig (einfarbig oder mit Glanz) – Windows-Akzentfarbe oder eigene Farbe
- **Hell-/Dunkelmodus** wie Windows oder fest eingestellt
- **Kamerasteuerung abschaltbar** – für Rechner ohne Admin-Rechte
- **Deutsch und Englisch** – weitere Sprachen über einfache Sprachdateien

## Screenshots

Hell oder dunkel – je nach Darstellung von GitHub.

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/panel.png"><img src="docs/screenshots/panel-light.png" width="398" alt="Schnelleinstellungen-Panel"></picture>
  &nbsp;
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/menu-compact.png"><img src="docs/screenshots/menu-compact-light.png" width="362" alt="Kompaktes Menü"></picture>
</p>
<p align="center"><em>Schnelleinstellungen-Panel und kompaktes Menü (Rechtsklick aufs App-Symbol)</em></p>

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/message-short.png"><img src="docs/screenshots/message-short-light.png" width="263" alt="Statusmeldung"></picture>
  &nbsp;
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/message-in-use.png"><img src="docs/screenshots/message-in-use-light.png" width="260" alt="Meldung bei Kamera-Nutzung"></picture>
  <br>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/message-detailed.png"><img src="docs/screenshots/message-detailed-light.png" width="452" alt="Ausführliche Statusmeldung"></picture>
</p>
<p align="center"><em>Statusmeldungen – kurz, bei Kamera-Nutzung und ausführlich mit jedem Schritt eines Sets</em></p>

<p align="center">
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/settings-general.png"><img src="docs/screenshots/settings-general-light.png" width="321" alt="Einstellungen: Allgemein"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/settings-taskbar.png"><img src="docs/screenshots/settings-taskbar-light.png" width="321" alt="Einstellungen: Taskleiste"></picture>
  <br>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/settings-notifications.png"><img src="docs/screenshots/settings-notifications-light.png" width="321" alt="Einstellungen: Meldungen"></picture>
  <picture><source media="(prefers-color-scheme: dark)" srcset="docs/screenshots/settings-sets.png"><img src="docs/screenshots/settings-sets-light.png" width="321" alt="Einstellungen: Sets"></picture>
</p>
<p align="center"><em>Einstellungen: Allgemein, Taskleiste, Meldungen, Sets</em></p>

## Installation

1. Unter [Releases](../../releases) die neueste `AVTrayController-Setup-x.y.z.exe` herunterladen.
2. Installer starten. Admin-Rechte sind nicht nötig (Installation pro Benutzer).
3. Die Symbole erscheinen unten rechts in der Taskleiste – ggf. unter **^** und von dort in die Taskleiste ziehen. Ein kleines Fenster erklärt das beim ersten Start.

> Der Installer ist (noch) nicht signiert. Zeigt Windows „Der Computer wurde durch Windows geschützt“, auf **Weitere Informationen → Trotzdem ausführen** klicken.

Voraussetzung: Windows 10 oder 11.

## Bedienung

| Aktion | Wirkung |
|---|---|
| Linksklick aufs App-Symbol | Standard: Schnelleinstellungen-Panel – änderbar |
| Linksklick auf Kamera, Ton, Mikrofon | Standard: das jeweilige Gerät aus/an – je Symbol änderbar |
| Rechtsklick | Standard: kompaktes Menü – oder Schnelleinstellungen-Panel, umschaltbar in den Einstellungen |
| Strg+Alt+M | Standard: Mikrofone stumm/an – Tastenkombination und Befehle änderbar, abschaltbar |

**Symbole:** Das App-Symbol („AV“) ist immer sichtbar, Kamera, Ton und Mikrofon lassen sich in den Einstellungen einzeln einblenden. Durchgestrichen bzw. mit × = aus/stumm. Das Ton-Symbol zeigt wie der Windows-Lautsprecher die Lautstärke (0–3 Schallwellen).

**Live-Warnung:** Ein **roter Punkt** zeigt, dass eine App Kamera bzw. Mikrofon gerade benutzt – am jeweiligen Symbol oder, wenn dieses ausgeblendet ist, am App-Symbol. Auf Wunsch erscheint zusätzlich eine Statusmeldung, sobald eine App damit beginnt.

**Tooltip am App-Symbol:** zeigt, was gerade benutzt wird, das zuletzt ausgeführte Set (solange der Zustand noch dazu passt) sowie Kamera, Wiedergabegerät mit Lautstärke und Mikrofon.

> Windows legt neue Symbole zuerst in den Überlauf (**^**). Einfach von dort nebeneinander in die Taskleiste ziehen.

## Einstellungen

Rechtsklick → **Einstellungen…**

**Allgemein**

| Option | Auswahl |
|---|---|
| Sprache | automatisch (Windows-Sprache), Deutsch, English |
| Darstellung | wie Windows, hell, dunkel |
| Start | mit Windows starten |
| Tastenkürzel | an/aus · Tastenkombination (anklicken und drücken, mit Strg und/oder Alt) · Befehle |
| Kameras | Kameras über AV Tray steuern (Windows fragt bei Kamera-Befehlen nach) · mit Admin-Rechten starten (ohne Rückfrage) · Anzeige, ob die App gerade mit Admin-Rechten läuft |

**Taskleiste**

| Option | Auswahl |
|---|---|
| Symbole in der Taskleiste | Kamera, Ton, Mikrofon einzeln ein/aus, Linksklick je Symbol belegen |
| Anleitung zum Anordnen | Hinweisfenster „Symbole in die Taskleiste holen“ an/aus |
| Rechtsklick öffnet | Schnelleinstellungen-Panel oder kompaktes Menü |
| Geräteauswahl | als Liste (ein Klick) oder zum Aufklappen – für Panel und Menü getrennt einstellbar |
| Symbolstil | Windows (schlicht), farbig oder farbig mit Glanz |
| Farbe | Windows-Akzentfarbe oder eigene Farbe (Farbraster bzw. „Weitere Farben…“) – wird für helle/dunkle Taskleiste automatisch lesbar gehalten |
| Live-Warnung | roter Punkt, solange eine App Kamera oder Mikrofon benutzt |

**Meldungen**

| Option | Auswahl |
|---|---|
| Statusmeldungen | an/aus · Position (3×3 Felder: oben/Mitte/unten, links/Mitte/rechts; Standard oben Mitte) · Größe (sehr klein, klein, mittel, groß; Standard klein) · Anzeigedauer 0,5–10 s (Standard 3 s) · ausführlich (bei Sets jeder Schritt in einer Zeile mit farbigem Symbol) – Maustaste auf der Meldung halten = festhalten und verschieben, loslassen/Klick = schließen |
| Farben | Windows-Akzentfarbe (Standard), Farbe der Tray-Symbole oder Ampel (grün/rot/blau) |
| Effekt | Leuchtring um die Meldung (Standard), Feld pulsiert, Schütteln + Puls, Dreh-Schütteln, Symbol pendelt oder keiner – bei Hinweisen und Gerätezugriff (Standard) oder bei allen Meldungen |
| Kamera und Mikrofon | Statusmeldung, wenn eine App beginnt, Kamera oder Mikrofon zu benutzen |
| Ton bei Lautstärke | aus, Windows-Ton oder „Plopp“ – beim Einstellen der Lautstärke im Panel |

## Sets und Befehlslisten

Sets, Linksklick und Tastenkürzel führen jeweils eine **Liste von Befehlen** der Reihe nach aus. Die Reihenfolge der Befehle änderst du per Drag & Drop an den Griff-Punkten (oder mit **Alt+↑/↓**).
Sets bearbeiten: **Einstellungen → Sets** – oben alle Sets (neu, umbenennen, löschen), darunter die Befehle des gewählten Sets mit **Speichern** und **Verwerfen**. Direkt dorthin führen **Bearbeiten…** bei den Sets im Panel und **Sets → Sets bearbeiten…** im kompakten Menü. Linksklick je Symbol: **Einstellungen → Taskleiste**, Tastenkürzel: **Einstellungen → Allgemein**.

| Bereich | Befehle |
|---|---|
| Alles | alles aus · alles an · alles aus/an umschalten (Kameras, Ton, Mikros) |
| Kameras | alle aus · alle an · umschalten · nächste Kamera · bestimmte Kamera verwenden · alle Kamera-Geräte aktivieren |
| Wiedergabe / Ton | alle stumm · alle an · umschalten · nächstes Gerät · Lautstärke setzen · bestimmtes Gerät verwenden |
| Mikrofone | alle stumm · alle an · umschalten · nächstes Mikrofon · Lautstärke setzen · bestimmtes Mikrofon verwenden |
| Kombiniert | Kameras + Mikrofone aus/an umschalten |
| Andere Sets | anderes Set ausführen (Bausteine) · zum nächsten Set wechseln (nur Klicks/Tastenkürzel) |
| Sonstiges | Schnelleinstellungen-Panel öffnen |

Beispiel-Set „Meeting mit Headset“:

1. Kamera verwenden: Logitech C920
2. Wiedergabegerät verwenden: Headset
3. Mikrofon verwenden: Headset-Mikrofon
4. Alle Mikrofone einschalten
5. Alle Kameras einschalten
6. Wiedergabe-Lautstärke: 60 %

Die **Reihenfolge** der Sets änderst du direkt im Panel per **Drag & Drop**: Chip mit gedrückter Maustaste an die gewünschte Stelle ziehen (ein normaler Klick führt das Set aus). Alternativ unter **Einstellungen → Sets**: an den Griff-Punkten ziehen oder mit **Alt+↑/↓** verschieben. Die Reihenfolge gilt im Panel, im Menü und für „zum nächsten Set wechseln“.

Mit **„Zustand übernehmen“** ersetzt du die Befehle eines Sets mit einem Klick durch das, was gerade eingestellt ist: Wiedergabegerät, Mikrofon, Lautstärken, stumm/an und Kameras an/aus.

## Hinweise zu Kameras

- **Kameras aus** schaltet die Kamera-Geräte selbst ab – das wirkt sofort, auch auf ein laufendes Bild in Teams, Zoom & Co. Zusätzlich wird der Windows-Datenschutzschalter für den Kamerazugriff gesperrt. **Kameras an** schaltet genau die Kameras wieder ein, die vorher aktiv waren.
- **Kamera wechseln** aktiviert die gewählte Kamera und deaktiviert die anderen, da Windows keine systemweite Standardkamera kennt.
- Das Ein-/Ausschalten von Geräten braucht **Admin-Rechte**. Ohne sie fragt Windows jedes Mal nach (UAC). Wird die Abfrage abgelehnt, bleibt alles wie vorher. Mit **Einstellungen → Allgemein → Kameras → „Mit Admin-Rechten starten“** startet das Tool beim Anmelden über die Aufgabenplanung mit Admin-Rechten – dann entfallen die Rückfragen.
- Deaktivierte Kameras bleiben auch nach einem Neustart deaktiviert, bis sie über das Tool oder den Geräte-Manager wieder eingeschaltet werden.
- Infrarot-Kameras für **Windows Hello** werden bewusst nicht angefasst.
- Wer keine Admin-Rechte hat oder keine Kameras steuern will, schaltet unter **Einstellungen → Allgemein → Kameras** die Kamerasteuerung ab. Dann verschwinden alle Kamera-Optionen; dass eine App die Kamera benutzt, zeigt weiterhin der rote Punkt am App-Symbol. Beim ersten Start ist die Kamerasteuerung nur eingeschaltet, wenn das Benutzerkonto Admin-Rechte bekommen kann.

## Sprachen

Die Sprache folgt automatisch der Windows-Sprache und lässt sich unter **Einstellungen → Allgemein** ändern.
Mitgeliefert: **Deutsch** und **English** (Englisch ist auch die Rückfallsprache für fehlende Texte).

**Neue Sprache hinzufügen:**

1. `lang/en.lang` kopieren und nach dem zweistelligen Sprachcode benennen, z. B. `lang/fr.lang`.
2. Texte rechts vom `=` übersetzen (`{0}` = Platzhalter, `\n` = Zeilenumbruch) und `language.name` setzen, z. B. `Français`.
3. Entweder neu bauen (die Datei wird automatisch in die EXE eingebaut) – oder ohne Neubau die Datei in den Unterordner `lang` neben der installierten `AVTrayController.exe` legen.

Pull Requests mit neuen Übersetzungen sind willkommen.

## Selbst bauen

Voraussetzung: Windows 10/11 (der C#-Compiler des .NET Framework 4.x ist dort bereits enthalten).

```bat
build.bat
```

Ergebnis: `dist\AVTrayController.exe`. Ist [Inno Setup](https://jrsoftware.org/isinfo.php) (Version 7 oder 6) installiert, entsteht zusätzlich der Installer in `dist\`.

Das Programmsymbol (`assets/app.ico`, `assets/icon.png`) wird mit `python tools/make_app_icon.py` erzeugt (nur Python-Standardbibliothek).

### Release veröffentlichen

1. Version in `src/AVTrayController.cs` (`AssemblyVersion`) anpassen und `CHANGELOG.md` ergänzen (Datum statt „unveröffentlicht“).
2. Tag setzen und pushen, z. B. `git tag v1.0.0 && git push origin v1.0.0`.
3. GitHub Actions baut EXE und Installer und erstellt automatisch das Release mit beiden Dateien.

## Projektstruktur

```
src/AVTrayController.cs         Quellcode (eine Datei)
lang/*.lang                     Sprachdateien (de, en)
assets/app.ico, icon.png        Programmsymbol
tools/make_app_icon.py          erzeugt das Programmsymbol
installer/AVTrayController.iss  Inno-Setup-Skript
build.bat                       lokaler Build
.github/workflows/build.yml     automatischer Build und Release
```

## Gespeicherte Daten

Einstellungen, Sets und Belegungen liegen in der Registry unter `HKEY_CURRENT_USER\Software\AVTrayController`.
Einstellungen aus den Vorgängerversionen **MicMute** und **AVC** werden beim ersten Start automatisch übernommen.
Beim Deinstallieren werden Einstellungen und Autostart-Eintrag entfernt. Den Admin-Start vorher unter **Einstellungen → Allgemein → Kameras** ausschalten, sonst bleibt die Aufgabe „AV Tray Controller“ in der Aufgabenplanung stehen.

## Lizenz

[MIT](LICENSE) © 2026 Andreas Stegmann

Symbole: [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) von Microsoft, MIT-Lizenz – siehe [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
