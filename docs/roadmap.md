# Roadmap AV Tray Controller
Zielbild: Mikrofon, Lautsprecher und Kamera unter Windows mit einem Klick in der Taskleiste oder per Tastenkürzel steuern – kostenlos und Open Source auf GitHub, bequem installierbar (winget, signierter Installer) und auf xandi.org vorgestellt.
Stand: 28.12.2026
Strategie: Die App ist veröffentlicht (1.0.0 am 23.12., 1.1.0 am 26.12.2026). Jetzt geht es um Verbreitung ohne Warnungen (winget, Signatur) und um kleine Verbesserungen; neue Versionen nur nach Andreas’ Okay (CHANGELOG, Versionsnummer, Tag). Die Kurzanleitung entsteht gemeinsam mit dem W2D Tray Controller (gleicher Aufbau).
Phasen: 1 = Erste Versionen · 2 = Verbreiten · 3 = Weiterentwickeln

## Version 1.0 und 1.1 (Gewicht 3 · Phase 1 · Technik)
Erste öffentliche Versionen, Quelle: CHANGELOG.md.
- [x] Umbenennung zu „AV Tray Controller“ (vorher „MicMute“ bzw. „AVC“) ^av-1
- [x] Taskleisten-Symbole für Mikrofon, Lautsprecher und Kamera mit Linksklick-Belegungen und Geräteauswahl ^av-2
- [x] Schnelleinstellungen (Panel) und kompaktes Menü ^av-3
- [x] Befehle, Sets und frei belegbare Tastenkürzel ^av-4
- [x] Statusmeldungen beim Umschalten, Live-Warnung bei aktiver Kamera bzw. aktivem Mikrofon ^av-5
- [x] Autostart, auch mit Admin-Rechten (geplante Aufgabe), auf Andreas’ Laptop bestätigt ^av-6
- [x] Release 1.0.0 auf GitHub mit EXE und Installer (GitHub Actions) ^av-7
- [x] 1.1.0: „Zurücksetzen“ je Reiter in den Einstellungen, Symbolstil und Farbe direkt unter den Symbolen, kompaktes Menü mit Abstand zur Taskleiste ^av-8

## Version 1.2 (Gewicht 1 · Phase 1 · Technik)
- [x] Statusmeldungen: Größe „Sehr klein“ wie beim W2D Tray Controller ^av-9
- [x] Statusmeldungen: schärfere Schrift (ClearType, ganze Pixel) ^av-10
- [x] Release 1.2.0 auf GitHub (28.12.2026), winget-Manifest auf 1.2.0 ^av-11

## Verbreitung (Gewicht 3 · Phase 2 · Marketing)
Reihenfolge: Ohne Signatur zeigt Windows beim Installieren eine SmartScreen-Warnung; winget macht die Installation per Befehl möglich.
- [ ] winget-Paket einreichen (Manifeste liegen in `packaging/winget`, Einreichen per wingetcreate) #andreas ^av-12
- [ ] Code-Signatur über SignPath beantragen (Unterlagen in `packaging/signpath`), danach EXE und Installer signiert bauen #andreas ^av-13
- [x] Projektseite auf xandi.org hochladen (lokal fertig, Upload nur nach Okay) #andreas ^av-14

## Ideen (Gewicht 1 · Phase 3 · Technik)
- [ ] Kurze Hilfe / Kurzanleitung: eigenes Fenster im Stil des Info-Fensters mit den eingestellten Tasten, Button „Hilfe“ neben „Über …“, einmal nach dem ersten Start – gemeinsam mit dem W2D Tray Controller ^av-15
- [ ] Kompaktes Menü selbst zeichnen statt Windows-Menü mit eigenem Renderer ^av-17
