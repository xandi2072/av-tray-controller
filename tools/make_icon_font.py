"""Erzeugt assets/FluentIcons.ttf – einen Auszug aus "Fluent UI System Icons" (Microsoft, MIT-Lizenz)
mit genau den Symbolen, die AV Tray Controller braucht, und gibt die Codepunkt-Tabelle für
FluentIcons.Table in src/AVTrayController.cs aus.

Benötigt: Python 3 und fontTools (pip install fonttools).
Aufruf:   python tools/make_icon_font.py
Neue Symbole: Namen unten in NAMES ergänzen, Skript laufen lassen, Tabelle in den Code übernehmen.
Namen nachschlagen: https://github.com/microsoft/fluentui-system-icons (Ordner assets/)
"""
import json, os, re, urllib.request
from fontTools import subset

BASE = "https://raw.githubusercontent.com/microsoft/fluentui-system-icons/main/fonts/"
NAMES = ["mic", "mic_off", "speaker_0", "speaker_1", "speaker_2", "speaker_mute", "video", "video_off",
         "power", "important", "checkmark", "square_multiple"]
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "assets", "FluentIcons.ttf")
TMP = os.path.join(HERE, "_fluent")


def fetch(name):
    os.makedirs(TMP, exist_ok=True)
    path = os.path.join(TMP, name)
    if not os.path.exists(path):
        urllib.request.urlretrieve(BASE + name, path)
    return path


codes = json.load(open(fetch("FluentSystemIcons-Regular.json"), encoding="utf-8"))
table = {}
for n in NAMES:
    for key, cp in codes.items():
        m = re.fullmatch(r"ic_fluent_%s_(\d+)_regular" % n, key)
        if m and int(m.group(1)) <= 48:
            table.setdefault(n, {})[int(m.group(1))] = cp

opts = subset.Options()
opts.layout_features = []
opts.name_IDs = ["*"]
opts.notdef_outline = True
font = subset.load_font(fetch("FluentSystemIcons-Regular.ttf"), opts)
sub = subset.Subsetter(opts)
sub.populate(unicodes=sorted({cp for t in table.values() for cp in t.values()}))
sub.subset(font)
subset.save_font(font, OUT, opts)
print("geschrieben:", os.path.normpath(OUT), os.path.getsize(OUT), "Bytes")
print("Tabelle für FluentIcons.Table:")
for n in NAMES:
    t = table[n]
    print('    "%s:%s",' % (n, ",".join("%d=%X" % (s, t[s]) for s in sorted(t))))
