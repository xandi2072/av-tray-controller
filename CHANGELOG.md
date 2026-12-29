# Changelog

## [1.2.1] – 2026-12-29

- Nach dem Anmelden (v. a. mit Admin-Start) fehlten manchmal alle Tray-Symbole, obwohl die App lief – sie prüft jetzt in den ersten 3 Minuten, ob Windows die Symbole angenommen hat, und meldet fehlende neu an

## [1.2.0] – 2026-12-28

- Statusmeldungen: neue Größe „Sehr klein“ (wie beim W2D Tray Controller)
- Statusmeldungen: Schrift schärfer – mit ClearType wie im übrigen Windows und auf ganzen Pixeln (war grau geglättet, vor allem bei „Sehr klein“ unscharf)

## [1.1.0] – 2026-12-26

- Einstellungen: Button „… zurücksetzen“ für den offenen Reiter (links neben „Schließen“, wie beim Desktop-Werfer) – Allgemein: Sprache, Darstellung und Tastenkürzel; Taskleiste: Symbole, Linksklick-Belegungen, Rechtsklick, Geräteauswahl, Symbolstil, Farbe, Live-Warnung; Meldungen: alle Meldungs-Optionen und Ton. Autostart, Kamerasteuerung/Admin-Start und Sets bleiben
- Einstellungen → Taskleiste: „Symbolstil“ und „Farbe“ stehen jetzt direkt unter den Symbolen (sie verändern genau diese), „Rechtsklick öffnet“ danach
- Kompaktes Menü öffnet wie das Panel mit Abstand über der Taskleiste und zum Bildschirmrand (ragte bei 1.0.0 in die Taskleiste)

## [1.0.0] – 2026-12-23

Erste Version als **AV Tray Controller** (vorher „MicMute“ bzw. „AVC“).

### Taskleiste
- App-Symbol („AV“) immer sichtbar, Symbole für Kamera, Ton und Mikrofon einzeln einblendbar – in der Reihenfolge Kamera, Ton, Mikrofon
- Linksklick je Symbol frei belegbar (Standard: App-Symbol öffnet das Schnelleinstellungen-Panel, Geräte-Symbole schalten ihr Gerät aus/an)
- Tray-Symbole in der Windows-Symbolschrift (wie WLAN und Lautsprecher daneben), scharf bei jeder Skalierung, hell/dunkel passend zur Taskleiste; Ton-Symbol zeigt die Lautstärke (0–3 Schallwellen)
- Symbole in Statusmeldungen und Panel aus „Fluent UI System Icons“ (Microsoft, MIT), je Größe die passende Variante
- Symbolstil „Windows (schlicht)“, „Farbig“ oder „Farbig mit Glanz“; Farbe: Windows-Akzentfarbe oder eigene Farbe aus einem Farbraster (78 Farben) bzw. „Weitere Farben…“; automatisch lesbar auf heller und dunkler Taskleiste
- Live-Warnung: roter Punkt, solange eine App Kamera oder Mikrofon benutzt – am jeweiligen Symbol oder am App-Symbol, wenn dieses ausgeblendet ist; optional Statusmeldung bei Nutzungsbeginn
- Tooltip am App-Symbol mit Nutzung, aktivem Set, Kamera, Wiedergabegerät (mit Lautstärke) und Mikrofon
- Hinweisfenster beim ersten Start, wie man die Symbole aus dem Überlauf in die Taskleiste holt

### Schnelleinstellungen und Menü
- Schnelleinstellungen-Panel per Rechtsklick: Kacheln für Kameras, Ton und Mikrofone, „Alles aus“, Geräteauswahl, Lautstärke für Wiedergabe und Mikrofon, Sets mit einem Klick
- Alternativ kompaktes Menü mit Schaltern, Geräten und Sets; Menü immer über der Taskleiste (ragt nicht hinein); Untermenüs mit sauberem Abstand und auf Höhe des öffnenden Eintrags, Pfeile bündig mit den Schaltern
- Geräteauswahl als Liste (ein Klick) oder zum Aufklappen – für Panel und Menü getrennt einstellbar, für Kameras, Wiedergabe und Mikrofon; bei mehreren Kameras zusätzlich „Alle Kameras“ (oben), markiert ist überall dasselbe (eine aktive Kamera oder „Alle Kameras“); Gerätenamen ohne den Windows-Zusatz in Klammern (voller Name als Tooltip); Gruppen ohne Gerät zeigen nur eine Zeile „Kamera/Mikrofon … nicht gefunden“ und stehen zusammen oben
- Ton beim Einstellen der Lautstärke im Panel: Windows-Ton oder ein eigener kurzer „Plopp“ (abschaltbar)

### Befehle, Sets und Tastenkürzel
- Befehle für Kameras, Ton, Mikrofone und „Alles“: aus, an, umschalten, nächstes Gerät, bestimmtes Gerät, Lautstärke setzen; dazu „Kameras + Mikrofone umschalten“ (sind Kamera oder Mikro an, gehen beide aus, sonst beide an) für Sets, Klicks und Tastenkürzel
- Sets als frei zusammenstellbare Befehlslisten, auch verschachtelt; „Zustand übernehmen“ (ersetzt die Befehle durch den aktuellen Zustand); Reihenfolge per Drag & Drop im Panel oder in den Einstellungen frei festlegbar
- Sets bearbeiten im Einstellungs-Reiter „Sets“: Liste aller Sets (ziehen oder Alt+↑/↓ zum Sortieren), Befehle des gewählten Sets mit Speichern/Verwerfen
- Befehle in Sets, Klick- und Tastenkürzel-Belegungen ebenfalls per Drag & Drop (oder Alt+↑/↓) sortieren
- Globales Tastenkürzel (Standard Strg+Alt+M): Tastenkombination frei wählbar, Befehle frei belegbar, ganz abschaltbar; Hinweis, wenn die Kombination schon von einem anderen Programm belegt ist

### Statusmeldungen
- Dezente Einblendung am Bildschirm (Symbole auf abgerundeten Farbfeldern wie im Panel), immer im Vordergrund (auch vor anderen „immer oben“-Fenstern), folgt Hell/Dunkel
- Position (3×3 Felder: oben/Mitte/unten, links/Mitte/rechts), Größe (klein/mittel/groß), Anzeigedauer (0,5–10 s) und ausführliche Anzeige einstellbar – ausführlich steht jeder Schritt in einer eigenen Zeile mit farbigem Symbol (grün an, rot aus, blau Gerät/Wert); ausführlich mit Symbolfeld und farbigem Balken („Set:“ fett, Name normal), Zeilen als Block mittig darunter; Gerätenamen gekürzt, lange Überschriften brechen um, Set-Hinweise als gedämpfte zweite Zeile (ein Hinweis wörtlich, sonst „2 Geräte des Sets nicht angeschlossen“ bzw. „2 Hinweise“); Symbolfeld ringsum mit gleichem Rand
- Farben der Meldungen: Windows-Akzentfarbe, Farbe der Tray-Symbole (aus jeweils in Grau; Hinweise bleiben orange, „wird benutzt“ rot) oder Ampel (grün an, rot aus, blau Gerät/Wert)
- Aufmerksamkeits-Effekte: „Leuchtring“ (Standard, ein Schein läuft einmal um die Karte), „Feld pulsiert“ (zweimal), „Schütteln + Puls“, „Dreh-Schütteln“, „Symbol pendelt“ – wahlweise nur bei Hinweisen und Gerätezugriff (Standard) oder bei allen Meldungen, abschaltbar; entfällt, wenn in Windows die Animationseffekte aus sind
- Meldung festhalten: Maustaste auf der Meldung gedrückt halten – dabei lässt sie sich auch verschieben; Loslassen bzw. Klick schließt sie

### Kameras
- Kameras aus/an schaltet die Kamera-Geräte selbst (wirkt sofort, auch auf laufende Videos) und zusätzlich den Windows-Datenschutzschalter; „an“ stellt genau die vorher aktiven Kameras wieder her
- Zwischen mehreren Kameras wechseln; Infrarot-Kameras (Windows Hello) bleiben unberührt
- Option „Mit Admin-Rechten starten“ – Kamera-Befehle ohne UAC-Abfrage; abgelehnte Abfrage lässt alles unverändert; auch ein Start von Hand läuft dann automatisch mit Admin-Rechten (Neustart über die Aufgabe)
- Kamerasteuerung abschaltbar (beim ersten Start nur an, wenn das Benutzerkonto Admin-Rechte bekommen kann) – dann verschwinden alle Kamera-Optionen, Kamera-Befehle in Sets werden übersprungen

### Allgemein
- Einstellungen in vier Reitern: Allgemein (Sprache, Darstellung, Start, Tastenkürzel, Kameras), Taskleiste (Symbole, Klicks, Rechtsklick, Geräteauswahl, Stil), Meldungen, Sets
- Moderne Fenster im Windows-11-Stil, hell/dunkel wie Windows oder fest eingestellt, scharf bei hoher Skalierung; Auswahllisten klappen beim erneuten Klick wieder zu
- Deutsch und Englisch über Sprachdateien (`lang/*.lang`), weitere Sprachen ohne Neubau möglich
- Autostart, Installer (pro Benutzer, ohne Admin-Rechte), Fenster „Über AV Tray Controller“ mit Lizenz und Link zur Projektseite; kein doppelter Start beim Anmelden (Admin-Start ersetzt den normalen Autostart, Autostart-Starts beenden sich still, falls das Programm schon läuft)
- Automatische Übernahme der Einstellungen aus MicMute/AVC
- Voreinstellungen: nur das App-Symbol sichtbar (Geräte-Symbole einblendbar), Rechtsklick öffnet das kompakte Menü, Meldungen oben Mitte, 3 Sekunden, in Windows-Akzentfarbe; Installer und App in der Windows-Sprache (Deutsch, sonst Englisch)
