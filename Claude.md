# AV Tray Controller – Übergabe

Windows-Tray-Tool (C# WinForms, .NET Framework 4.x) zum Steuern von Kameras, Ton und Mikrofonen.
Open Source (MIT, © 2026 Andreas Stegmann), Installer per Inno Setup.

## Build
- `build.bat` → `dist\AVTrayController.exe` (+ Installer, falls Inno Setup 6/7 installiert); `build.bat ci` = nur EXE
- Kompiliert mit dem in Windows enthaltenen `csc.exe` (C# 5!) – kein NuGet, kein SDK; `/codepage:65001`, da die Quelldatei UTF-8 ohne BOM ist
- **Nur C# 5:** kein `$""`, kein `?.`, keine Auto-Property-Initialisierer, kein `nameof`, keine Expression-bodied Members
- Eingebettete Ressourcen: `lang\*.lang` (als `lang.<code>.lang`), `assets\app.ico` (`app.ico`), `LICENSE`
- build.bat beendet vorher laufende Instanzen (sonst CS0016 „Datei wird verwendet“)
- Zeilenenden: Quellen mit LF; `.bat`/`.iss` per `.gitattributes` mit CRLF (Windows-Werkzeuge brauchen das)
- Hier (Linux) kein Compiler: Andi baut unter Windows, nach Änderungen Klammer-Bilanz und C#-5-Regeln prüfen

## Struktur
- `src/AVTrayController.cs` – gesamte App in einer Datei (~5700 Zeilen, Abschnitte mit `// =======================`)
- `lang/de.lang`, `lang/en.lang` – `key = value`, beide müssen identische Keys haben
- `installer/AVTrayController.iss` (UTF-8 mit BOM), `.github/workflows/build.yml` (Build bei Push, Release bei Tag `v*`)
- `README.md`, `CHANGELOG.md`, `LICENSE`, `assets/` (Programmsymbol), `tools/make_app_icon.py` (erzeugt es)
- `docs/screenshots/` – README-Bilder, je dunkel und `-light`; freigestellt aus Ganzbild-Aufnahmen bei 200 % auf schwarzem und weißem Desktop (Alpha = 255 − (Weiß − Schwarz)), Taskleiste deckend
- Nicht im Repo (`.gitignore`): `dist/`, `_design/` (Andis PSD), `assets/*-alt.*` (altes Mikrofon-Symbol)

## Wichtige Bausteine (in AVTrayController.cs)
- **Audio**: Core-Audio-COM-Interop (IMMDeviceEnumerator, IAudioEndpointVolume, IPolicyConfig für Standardgerät,
  IAudioSessionManager2 → `CaptureSessionActive()` für Mikrofon-Live-Erkennung)
- **Camera/Cameras**: WMI Win32_PnPEntity; an/aus per `pnputil /enable-device|/disable-device` (braucht Admin → UAC
  bzw. Admin-Autostart per Aufgabenplanung `AdminAutostart`); IR-Kameras werden ausgefiltert
- **Kamerasteuerung** abschaltbar: `Settings.CameraControl` (Standard beim ersten Start = `Elevation.CanElevate`); aus → Kamera überall
  ausgeblendet, Kamera-Befehle liefern „übersprungen“
- **LiveUse**: Mikro = aktive Aufnahme-Sitzungen; Kamera = `CameraMonitor` (Media Foundation
  `MFCreateSensorActivityMonitor`, mfsensorgroup.dll). Registry-Fallback (ConsentStore) nur für ältere Windows –
  neuere Win11 schreiben dort keine LastUsedTime-Werte mehr
- **Commands/Bindings/Profiles(=Sets)/Settings**: Registry `HKCU\Software\AVTrayController`
  (Unterschlüssel `Bindings`, `Profiles`; Befehle als Multi-String `"type\targ\targName"`). `Migration` übernimmt alte
  Einstellungen von `Software\AVC` und `Software\MicMute`
- **Trigger**: `LeftClick` (= App-Symbol, Standard: Panel öffnen), `LeftClick.mic|sound|cam` (Standard: eigenes Gerät
  umschalten) und `Hotkey` (global); Doppelklick wurde bewusst entfernt (Linksklick musste sonst warten)
- **L**: Sprachsystem, `L.T(key, args)`; Englisch als Fallback; externe `lang\`-Dateien überschreiben eingebettete
- **UI**: eigene Controls (ModernForm, ModernButton, ModernDropDown, ModernSlider, ToggleSwitch, ModernCheckBox,
  ModernTextBox, Tile, ChipBar), `Palette` (hell/dunkel), `Theme` (System/Hell/Dunkel, DWM-Rundungen), `Dpi`
  (SetProcessDPIAware, Dpi.S()/Dpi.F; Layout in logischen Einheiten, ModernForm skaliert beim Laden)
- **QuickPanel** (Rechtsklick-Stil „Panel“, Standard) bzw. klassisches `ContextMenuStrip` (Stil „Kompakt“, `ModernRenderer`)
- **Overlay**: Statusmeldung per Layered Window (UpdateLayeredWindow)
- **VolumeFeedback**: Ton nach Lautstärkeänderung im Panel (`ModernSlider.ValueCommitted`); „Plopp“ wird im Code erzeugt – keine fremden Tondateien (Mac-Ton wäre Apple-Material)
- **FluentIcons**: Symbole aus „Fluent UI System Icons“ (MIT) als eingebetteter Schrift-Auszug `assets/FluentIcons.ttf` (14 KB, Umriss-Symbole plus ausgefülltes Hinweis-Symbol „important_filled“ aus der Filled-Schrift; `tools/make_icon_font.py` kopiert die Glyphen unverändert – nicht fontTools.merge, das verschiebt die Symbole; Codepunkt-Tabelle `FluentIcons.Table`); GDI per AddFontMemResourceEx (Tray), GDI+ per PrivateFontCollection (Meldungen, Kacheln). Nichts mehr selbst zeichnen (Andi, 23.12.2026); Tray-Symbole aber wieder aus „Segoe Fluent Icons“ (Windows-Schrift mit Hinting – Fluent UI System Icons ohne Hinting sahen bei 100 % neben den Windows-Symbolen unsauber aus), Fluent UI nur als Ersatz – Selbstgezeichnetes nur noch als Ersatz, falls die Schrift nicht lädt. Lizenzhinweis in `THIRD-PARTY-NOTICES.txt` (eingebettet, im Lizenz-Dialog)
- **TrayIcons/IconRenderer**: App-Symbol (immer sichtbar, „AV“-Ligatur /\/ mit Querstrich, `RenderAppIcon`) +
  optionale Symbole Mic/Ton/Kamera (Glyphen aus „Segoe Fluent Icons“ bzw. „Segoe MDL2 Assets“, Fallback selbst
  gezeichnet). Stile: „Wie Windows“ oder farbig (`TrayIcons.Effect` flat/gradient/gloss/glossStrong, `TrayIcons.ColorSetting` "accent" oder #RRGGBB, Auswahl per `ColorSwatches` (zwei Zeilen: Akzentfarbe / eigene Farbe, Klick auf eigene öffnet immer das `ColorGrid`-Popup; Andi wollte bewusst keine anklickbaren Vorgaben), letzte eigene Farbe in `IconColorCustom`; `IconRenderer.Adapt` hält die Farbe lesbar, `GlossAt`/`Tint` färben; `TrayIcons.Look`, Registry `IconLook`; Akzentstrich und eigene Pixel-Symbole ausprobiert und verworfen; alter Wert `IconStyle` wird gelöscht, Farbig/Warnfarbe bewusst entfernt); roter Live-Punkt an Mic/Kamera; am App-Symbol nur, wenn das zuständige Symbol fehlt (ausgeblendet/Kamerasteuerung aus). `TrayIcons.LiveMessages`: Statusmeldung bei Nutzungsbeginn
- **TrayHintForm** („Symbole in die Taskleiste holen“, mit „Nicht mehr anzeigen“ + Schalter in den Einstellungen),
  **AboutForm**, **SettingsForm** (Tabs „Allgemein“ [Sprache, Darstellung, Start, Tastenkürzel, Kameras], „Taskleiste“ [Symbole+Linksklick, Rechtsklick, Geräteauswahl, Stil/Farbe, Live-Punkt], „Meldungen“ [Statusmeldungen, Meldung bei Nutzungsbeginn, Ton bei Lautstärke], „Sets“ = `SetsPage` mit `SetList` + `CommandListEditor`; ersetzt das frühere Sets-Fenster)

## Konventionen
- Farbige Buttons (`Primary = true`) nur für Bestätigen/Abschließen (OK, Speichern, Schließen) – alle anderen neutral (Andi, 21.12.2026)
- Selbst gezeichnete Controls: `Palette.PrepareBackground` setzt `PixelOffsetMode.Half` → Koordinate n = Pixelkante; 1-px-Rahmen auf x,5 legen, Flächen auf ganze Zahlen
- Tray-Icons nie mit `Bitmap.GetHicon()` erzeugen (verfälscht halbtransparente Kanten) – `IconRenderer.CreateAlphaIcon` nutzen
- Reihenfolge überall: Kamera → Ton/Wiedergabe → Mikrofon (Andi, 20.12.2026) – Schalter, Geräte, Kacheln, Symbole, Befehlsauswahl, Tooltip
- Kommentare und UI-Texte deutsch; jeder neue UI-Text als Key in **beiden** lang-Dateien
- Nach Änderungen: Klammer-Bilanz prüfen, Key-Parität de/en prüfen, CHANGELOG ergänzen
- Optik: Windows-11-Stil, flach, filigran; neben WLAN/Lautstärke/OneDrive dürfen Symbole nicht klobig wirken

## Offen / Ideen
- GitHub: https://github.com/xandi2072/av-tray-controller – Push von UGDEV über Deploy-Key (`~/.ssh/github_av_tray`,
  SSH-Alias `github-avtray`, Remote `origin`). Push auf `main` = Build (Artefakt), Tag `v*` = öffentliches Release
- Release 1.0.0 am 23.12.2026, 1.1.0 am 26.12.2026, 1.2.0 am 28.12.2026, 1.2.1 am 29.12.2026 veröffentlicht (Tag `v1.0.0`, GitHub Actions baut EXE + Installer ins Release). Nächste Version: CHANGELOG-Abschnitt anlegen, `AssemblyVersion` anheben, Tag `vX.Y.Z` pushen – nur nach Andis Okay
- Kompaktes Menü ist noch das Windows-Menü (`ContextMenuStrip` mit eigenem Renderer) – eigenes gezeichnetes Menü wäre schöner
- Installer und EXE sind nicht signiert (SmartScreen-Warnung)
- Admin-Autostart: mit Admin-Rechten angelegte Aufgabe war ohne Admin-Rechte nicht per `schtasks /query` abfragbar → Aufgabe bekommt per `<SecurityDescriptor>` Lese- und Startrecht (FRFX, kein Schreibrecht!) für den Benutzer; Neustart per `schtasks /run`, sonst UAC; neue Instanz mit `--autostart` wartet bis 8 s auf den Mutex; Fallback TaskCache-Registry bzw. Merker `AdminTask`. Auf Andis Laptop bestätigt (23.12.2026)
- Schrägstrich beim Kamera-aus-Symbol ist selbst gezeichnet (kein Glyph in der Symbolschrift)
- Programmsymbol: silberne Kachel, schwarze AV-Ligatur (Andi: kein Blau-Lila); Tray-Symbole bewusst schlicht im Windows-Stil
- **Offen (Andi 27.12.2026):** kleine Kurzanleitung/Hilfe – in einer eigenen Session gemeinsam für AV Tray Controller und W2D Tray Controller (gleicher Aufbau). Vorschlag aus der W2D-Session: eigenes Fenster im Stil des Info-Fensters, kurze Abschnitte mit den aktuell eingestellten Tasten, Button „Hilfe“ in den Einstellungen neben „Über …“, einmal nach dem ersten Start
