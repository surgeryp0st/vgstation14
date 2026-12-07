#!/usr/bin/env python3
"""vg13 tints reagent fillings with `icon += colour` (added to a dark sprite); SS14 multiplies a layer by its colour.
Rewrites the given filling PNGs so multiplying gives the same picture: white, darkened by how far each pixel is below
the sprite's brightest one.

    python Tools/_VG/drinks/fill_white.py Resources/Textures/_VG/obj/containers/beaker.rsi/fill*.png
"""
import sys
from PIL import Image

for path in sys.argv[1:]:
    im = Image.open(path).convert('RGBA')
    px = im.load()
    top = max((max(px[x, y][:3]) for x in range(im.width) for y in range(im.height) if px[x, y][3]), default=0)
    for x in range(im.width):
        for y in range(im.height):
            r, g, b, a = px[x, y]
            if a:
                px[x, y] = (255 - (top - r), 255 - (top - g), 255 - (top - b), a)
    im.save(path)
    print(path, top)
