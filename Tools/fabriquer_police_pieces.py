"""Fabrique Assets/Fonts/coins.ttf : les quatre pièces du jeu, en couleurs, comme des caractères.

Une somme s'écrit ainsi dans n'importe quel texte (étal, bouton, dialogue, annonce) sans mise en page
particulière. Création originale, sans autre outil que Python.  Usage : python Tools/fabriquer_police_pieces.py

Format : TrueType, avec les tables COLR (couches) et CPAL (couleurs) que Godot sait afficher.
"""
import math
import pathlib
import struct

UNITS = 1000
RADIUS = 370
CENTER = (500, 330)
ADVANCE = 930
FIRST = 0xE000  # Zone d'usage privé d'Unicode : aucune écriture ne s'en sert.

# Cuivre, argent, or, platine : (tranche, dessus, frappe, reflet), mêmes teintes que PurseView.
METALS = [
    ((0.86, 0.50, 0.30), "copper"),
    ((0.80, 0.84, 0.90), "silver"),
    ((1.00, 0.80, 0.36), "gold"),
    ((0.72, 0.93, 1.00), "platinum"),
]


def circle(r, cx=CENTER[0], cy=CENTER[1], n=20):
    return [(round(cx + r * math.sin(math.tau * i / n)), round(cy + r * math.cos(math.tau * i / n))) for i in range(n)]


def hexagon(r):
    return circle(r, n=6)


def glint():
    """Croissant de lumière en haut à gauche."""
    a = [math.radians(x) for x in range(-78, -11, 11)]
    out = [(round(CENTER[0] + 285 * math.sin(t)), round(CENTER[1] + 285 * math.cos(t))) for t in a]
    back = [(round(CENTER[0] + 232 * math.sin(t)), round(CENTER[1] + 232 * math.cos(t))) for t in reversed(a)]
    return out + back


SHAPES = [circle(RADIUS), circle(300), hexagon(175), glint()]


def glyph(points):
    if not points:
        return b""
    xs, ys = [p[0] for p in points], [p[1] for p in points]
    data = struct.pack(">hhhhh", 1, min(xs), min(ys), max(xs), max(ys)) + struct.pack(">HH", len(points) - 1, 0)
    data += bytes([1] * len(points))
    for values in (xs, ys):
        last = 0
        for v in values:
            data += struct.pack(">h", v - last)
            last = v
    return data + b"\0" * (-len(data) % 4)


def shade(color, factor):
    return tuple(min(1.0, c * factor) if factor <= 1 else c + (1 - c) * (factor - 1) for c in color)


# Glyphes : 0 vide, 1 à 4 les pièces (leur contour sert aux lettres cernées), 5 à 8 les couches.
glyphs = [glyph([])] + [glyph(SHAPES[0])] * 4 + [glyph(s) for s in SHAPES]
loca, body = [0], b""
for g in glyphs:
    body += g
    loca.append(len(body))

count = len(glyphs)
xmax = CENTER[0] + RADIUS
bounds = (CENTER[0] - RADIUS, CENTER[1] - RADIUS, xmax, CENTER[1] + RADIUS)
tables = {}
tables["glyf"] = body
tables["loca"] = b"".join(struct.pack(">I", o) for o in loca)
tables["head"] = struct.pack(">IIIIHHQQhhhhHHhhh", 0x00010000, 0x00010000, 0, 0x5F0F3CF5, 0x0009, UNITS, 0, 0, *bounds, 0, 8, 2, 1, 0)
tables["hhea"] = struct.pack(">IhhhHhhhhhhhhhhhH", 0x00010000, 800, -200, 0, ADVANCE, bounds[0], ADVANCE - xmax, xmax, 1, 0, 0, 0, 0, 0, 0, 0, count)
tables["hmtx"] = b"".join(struct.pack(">Hh", ADVANCE, left) for left in [0] + [bounds[0]] * 4 + [min(p[0] for p in s) for s in SHAPES])
tables["maxp"] = struct.pack(">IHHHHHHHHHHHHHH", 0x00010000, count, 24, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0)
tables["post"] = struct.pack(">IIhhIIIII", 0x00030000, 0, -100, 50, 0, 0, 0, 0, 0)

segment = struct.pack(">HHHHHHH", 4, 32, 0, 4, 4, 1, 0) + struct.pack(">HH", FIRST + 3, 0xFFFF) + struct.pack(">H", 0)
segment += struct.pack(">HH", FIRST, 0xFFFF) + struct.pack(">HH", (1 - FIRST) & 0xFFFF, 1) + struct.pack(">HH", 0, 0)
tables["cmap"] = struct.pack(">HHHHI", 0, 1, 3, 1, 12) + segment

names = {1: "Isekai Coins", 2: "Regular", 4: "Isekai Coins", 6: "IsekaiCoins"}
records, texts = b"", b""
for key, text in sorted(names.items()):
    raw = text.encode("utf-16-be")
    records += struct.pack(">HHHHHH", 3, 1, 0x409, key, len(raw), len(texts))
    texts += raw
tables["name"] = struct.pack(">HHH", 0, len(names), 6 + len(records)) + records + texts
tables["OS/2"] = struct.pack(">HhHHHhhhhhhhhhhh10sIIII4sHHHhhhHHIIhhHHH", 4, ADVANCE, 400, 5, 0, 650, 700, 0, 140, 650, 700, 0, 480, 50, 250, 0, bytes(10), 0, 0, 0, 0, b"ISEK", 0x40, FIRST, FIRST + 3, 800, -200, 0, 800, 200, 1, 0, 500, 700, 0, 32, 1)

layers = b"".join(struct.pack(">HH", 5 + shape, metal * 4 + shape) for metal in range(4) for shape in range(4))
bases = b"".join(struct.pack(">HHH", 1 + metal, metal * 4, 4) for metal in range(4))
tables["COLR"] = struct.pack(">HHIIH", 0, 4, 14, 14 + len(bases), 16) + bases + layers
colors = b""
for base, _ in METALS:
    for factor in (0.62, 1.0, 0.58, 1.6):
        r, g, b = shade(base, factor)
        colors += bytes((round(b * 255), round(g * 255), round(r * 255), 255))
tables["CPAL"] = struct.pack(">HHHHIH", 0, 16, 1, 16, 14, 0) + colors


def checksum(data):
    data += b"\0" * (-len(data) % 4)
    return sum(struct.unpack(f">{len(data) // 4}I", data)) & 0xFFFFFFFF


tags = sorted(tables)
power = int(math.log2(len(tags)))
font = struct.pack(">IHHHH", 0x00010000, len(tags), 16 << power, power, len(tags) * 16 - (16 << power))
offset, content = 12 + 16 * len(tags), b""
places = {}
for tag in tags:
    data = tables[tag]
    places[tag] = offset + len(content)
    font += struct.pack(">4sIII", tag.encode(), checksum(data), places[tag], len(data))
    content += data + b"\0" * (-len(data) % 4)
font = bytearray(font + content)
struct.pack_into(">I", font, places["head"] + 8, (0xB1B0AFBA - checksum(bytes(font))) & 0xFFFFFFFF)
target = pathlib.Path(__file__).resolve().parent.parent / "Assets" / "Fonts" / "coins.ttf"
target.write_bytes(font)
print(f"{target} : {len(font)} octets")
