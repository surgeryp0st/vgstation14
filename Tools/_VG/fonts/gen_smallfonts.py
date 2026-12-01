#!/usr/bin/env python3
"""
Builds BYOND's runechat font: Windows' "Small Fonts" bitmaps (smalle.fon, the 96 DPI set), as TrueType fonts the
engine can load, one per strike and style:

    Resources/Fonts/_VG/SmallFonts/SmallFonts-<points>pt[-Bold|-Italic|-BoldItalic].ttf

vg13's runechat is BYOND maptext in 'Small Fonts' at 7px (interface/skin.dmf). Windows can't scale a bitmap font, so
it draws the strike for that size: 7px is the 5pt strike, 6px and 5px the 4pt one. Every pixel of a glyph becomes a
square, so the outlines draw exactly the bitmap.

Sizes: a font pixel is 3/4 of the em. The engine's font sizes are points at 96 DPI (4/3 px each), so at size N
every font pixel is exactly N screen pixels (times the UI scale): set the size to the map's zoom.

Bold and italic are made the way Windows makes them for bitmap fonts: bold draws each glyph twice, one pixel apart;
italic slants the rows right going up, one pixel every three rows.

    gen_smallfonts.py [C:/Windows/Fonts/smalle.fon]
"""
import os
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from fon import read_fon  # noqa: E402

source = sys.argv[1] if len(sys.argv) > 1 else "C:/Windows/Fonts/smalle.fon"
repo = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
out_dir = os.path.join(repo, "Resources/Fonts/_VG/SmallFonts")

PX = 192          # font units per font pixel
EM = PX * 4 // 3  # 256: a pixel is 3/4 of the em
STRIKES = (4, 5, 6)


def styled(width, rows, ascent, bold, italic):
    """Applies Windows' synthetic bold and italic to a bitmap glyph. Returns the advance, which italic doesn't
    change (the slant overhangs the next character, as Windows draws it), and the rows."""
    advance = width + (1 if bold else 0)
    height = len(rows)
    if italic:
        lean = (height - 1) // 3
        new = []
        for y, row in enumerate(rows):
            shift = max(0, (ascent - 1 - y) // 3)
            new.append([0] * shift + row + [0] * (lean - shift))
        rows = [r[:width + lean] for r in new]
        width += lean
    if bold:
        rows = [[(row[x] if x < width else 0) | (row[x - 1] if x > 0 else 0) for x in range(width + 1)] for row in rows]
        width += 1
    return advance, rows


def glyph_contours(rows, ascent):
    """One rectangle per horizontal run of pixels, in font units with y up from the baseline."""
    contours = []
    for y, row in enumerate(rows):
        top = (ascent - y) * PX
        bottom = top - PX
        x = 0
        while x < len(row):
            if not row[x]:
                x += 1
                continue
            start = x
            while x < len(row) and row[x]:
                x += 1
            # Clockwise, as TrueType wants for filled outlines.
            contours.append([(start * PX, bottom), (start * PX, top), (x * PX, top), (x * PX, bottom)])
    return contours


def encode_glyph(contours):
    if not contours:
        return b""
    points = [p for c in contours for p in c]
    xs = [p[0] for p in points]
    ys = [p[1] for p in points]
    out = struct.pack(">hhhhh", len(contours), min(xs), min(ys), max(xs), max(ys))
    end = -1
    for c in contours:
        end += len(c)
        out += struct.pack(">H", end)
    out += struct.pack(">H", 0)  # no instructions
    out += bytes([0x01] * len(points))  # all on-curve, coordinates as shorts
    px = py = 0
    for x, _ in points:
        out += struct.pack(">h", x - px)
        px = x
    for _, y in points:
        out += struct.pack(">h", y - py)
        py = y
    if len(out) % 2:
        out += b"\0"
    return out


def checksum(data):
    data += b"\0" * (-len(data) % 4)
    return sum(struct.unpack(f">{len(data) // 4}I", data)) & 0xFFFFFFFF


def name_table(family, style, full, postscript):
    records = [(1, family), (2, style), (3, full), (4, full), (5, "Version 1.0"), (6, postscript)]
    strings = b""
    entries = []
    for name_id, text in records:
        encoded = text.encode("utf-16-be")
        entries.append(struct.pack(">HHHHHH", 3, 1, 0x409, name_id, len(encoded), len(strings)))
        strings += encoded
    header = struct.pack(">HHH", 0, len(entries), 6 + 12 * len(entries))
    return header + b"".join(entries) + strings


def cmap_table(char_to_glyph):
    codes = sorted(char_to_glyph)
    # Format 4, one segment per character (plus the 0xFFFF end segment): simple and small enough.
    segs = codes + [0xFFFF]
    n = len(segs)
    end_codes = b"".join(struct.pack(">H", c) for c in segs)
    start_codes = b"".join(struct.pack(">H", c) for c in segs)
    deltas = b"".join(struct.pack(">h", ((char_to_glyph[c] - c) + 0x10000) % 0x10000 - (0x10000 if ((char_to_glyph[c] - c) % 0x10000) >= 0x8000 else 0)) for c in codes) + struct.pack(">h", 1)
    offsets = b"\0\0" * n
    search = 2 ** (n.bit_length() - 1) * 2
    sub = struct.pack(">HHHHHHH", 4, 0, 0, n * 2, search, (search // 2).bit_length() - 1, n * 2 - search)
    sub += end_codes + b"\0\0" + start_codes + deltas + offsets
    sub = sub[:2] + struct.pack(">H", len(sub)) + sub[4:]
    return struct.pack(">HHHHI", 0, 1, 3, 1, 12) + sub


def build(strike, bold, italic):
    style = "Bold Italic" if bold and italic else "Bold" if bold else "Italic" if italic else "Regular"
    suffix = {"Regular": "", "Bold": "-Bold", "Italic": "-Italic", "Bold Italic": "-BoldItalic"}[style]
    family = f"VG Small Fonts {strike.points}pt"
    postscript = f"VGSmallFonts{strike.points}pt{suffix}"

    glyphs = [(b"", 0)]  # .notdef
    char_to_glyph = {}
    ascent = strike.ascent
    descent = strike.pix_height - strike.ascent
    max_points = max_contours = 0
    for code in range(strike.first_char, strike.last_char + 1):
        width, rows = strike.glyphs[code]
        width, rows = styled(width, rows, ascent, bold, italic)  # width is now the advance
        contours = glyph_contours(rows, ascent)
        max_points = max(max_points, sum(len(c) for c in contours))
        max_contours = max(max_contours, len(contours))
        try:
            uni = ord(bytes([code]).decode("cp1252"))
        except UnicodeDecodeError:
            continue
        char_to_glyph[uni] = len(glyphs)
        glyphs.append((encode_glyph(contours), width * PX))

    glyf = b""
    loca = []
    for data, _ in glyphs:
        loca.append(len(glyf))
        glyf += data
    loca.append(len(glyf))
    loca_data = b"".join(struct.pack(">I", o) for o in loca)
    hmtx = b"".join(struct.pack(">Hh", adv, 0) for _, adv in glyphs)
    max_adv = max(adv for _, adv in glyphs)

    asc = ascent * PX
    desc = -descent * PX
    tables = {
        b"head": struct.pack(">IIIIHHqqhhhhHHhhh", 0x00010000, 0x00010000, 0, 0x5F0F3CF5, 0x000B, EM, 0, 0,
                             0, desc, max_adv, asc, (1 if bold else 0) | (2 if italic else 0), 8, 2, 1, 0),
        b"hhea": struct.pack(">IhhhHhhhhhhhhhhhH", 0x00010000, asc, desc, 0, max_adv, 0, 0, max_adv, 1, 0, 0,
                             0, 0, 0, 0, 0, len(glyphs)),
        b"maxp": struct.pack(">IHHHHHHHHHHHHHH", 0x00010000, len(glyphs), max_points, max_contours, 0, 0, 2, 0, 0,
                             0, 0, 0, 0, 0, 0),
        b"OS/2": struct.pack(">HhHHHhhhhhhhhhhh10sIIIIIIHHHhhhHH", 1, max_adv, 700 if bold else 400, 5, 0,
                             PX * 3, PX * 3, 0, 0, PX * 3, PX * 3, 0, 0, PX, PX * 2, 0, b"\0" * 10, 0, 0, 0, 0,
                             0, 0, (0x21 if bold else 0) | (0x01 if italic else 0) or 0x40, 32, 0xFFFF, asc, desc,
                             0, asc, -desc)[:78] + struct.pack(">II", 1, 0),
        b"hmtx": hmtx,
        b"cmap": cmap_table(char_to_glyph),
        b"loca": loca_data,
        b"glyf": glyf,
        b"name": name_table(family, style, f"{family} {style}", postscript),
        b"post": struct.pack(">IIhhIIIII", 0x00030000, 0, -PX, PX, 0, 0, 0, 0, 0),
    }

    tags = sorted(tables)
    n = len(tags)
    search = 2 ** (n.bit_length() - 1) * 16
    header = struct.pack(">IHHHH", 0x00010000, n, search, (search // 16).bit_length() - 1, n * 16 - search)
    offset = 12 + 16 * n
    directory = b""
    body = b""
    for tag in tags:
        data = tables[tag]
        directory += struct.pack(">4sIII", tag, checksum(data), offset + len(body), len(data))
        body += data + b"\0" * (-len(data) % 4)
    font = bytearray(header + directory + body)
    head_offset = 12 + 16 * n + sum(len(tables[t]) + (-len(tables[t]) % 4) for t in tags[:tags.index(b"head")])
    adjust = (0xB1B0AFBA - checksum(bytes(font))) & 0xFFFFFFFF
    font[head_offset + 8:head_offset + 12] = struct.pack(">I", adjust)

    path = os.path.join(out_dir, f"SmallFonts-{strike.points}pt{suffix}.ttf")
    open(path, "wb").write(bytes(font))
    return path


os.makedirs(out_dir, exist_ok=True)
for strike in read_fon(source):
    if strike.face != "Small Fonts" or strike.points not in STRIKES:
        continue
    for bold in (False, True):
        for italic in (False, True):
            print(build(strike, bold, italic))
