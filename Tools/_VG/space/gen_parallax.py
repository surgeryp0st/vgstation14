#!/usr/bin/env python3
"""
Bakes vg13's space parallax (code/_onclick/hud/parallax.dm, create_global_parallax_icons) into three tileable
textures for SS14's parallax: Resources/Textures/_VG/Parallaxes/vg_space_{far,mid,near}.png.

vg13 builds each layer from a 3x3 grid of 8x8-tile images; every tile rolls rand(1,26) and draws that star icon
when the roll is at most the layer's icon count (20 for space_parallax4, 14 for space_parallax3, 10 for
space_parallax2). This does the same with a fixed seed and bakes the whole 24x24-tile grid into one image, which
SS14 tiles. Animated stars keep their first frame.

    gen_parallax.py ../vgstation13
"""
import json
import os
import random
import sys
import tempfile

from PIL import Image

here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.dirname(here))
import dmi2rsi  # noqa: E402

vg13 = sys.argv[1] if len(sys.argv) > 1 else "../vgstation13"
repo = os.path.dirname(os.path.dirname(os.path.dirname(here)))
out_dir = os.path.join(repo, "Resources/Textures/_VG/Parallaxes")

# vg13 commit the icons were taken from, for the attribution when the vg13 path isn't a git checkout.
REFERENCE_COMMIT = "23f25f386f7a6c75b1a604029848d798e8b7ec06"
TILE = 32
GRID = 24  # 3x3 images of 8x8 tiles
# (output name, vg13 icon, icon count, seed)
LAYERS = [
    ("vg_space_far", "space_parallax4", 20, 1),
    ("vg_space_mid", "space_parallax3", 14, 2),
    ("vg_space_near", "space_parallax2", 10, 3),
]

os.makedirs(out_dir, exist_ok=True)
sources = []
for name, icon, count, seed in LAYERS:
    dmi = os.path.join(vg13, "icons/turf", icon + ".dmi")
    with tempfile.TemporaryDirectory() as tmp:
        rsi = os.path.join(tmp, icon + ".rsi")
        dmi2rsi.convert(dmi, rsi, quiet=True)
        meta = json.load(open(os.path.join(rsi, "meta.json")))
        stars = {}
        for state in meta["states"]:
            sheet = Image.open(os.path.join(rsi, state["name"] + ".png")).convert("RGBA")
            stars[state["name"]] = sheet.crop((0, 0, TILE, TILE))  # first direction, first frame

    rng = random.Random(seed)
    image = Image.new("RGBA", (GRID * TILE, GRID * TILE), (0, 0, 0, 0))
    for y in range(GRID):
        for x in range(GRID):
            roll = rng.randint(1, 26)
            if roll <= count and str(roll) in stars:
                image.alpha_composite(stars[str(roll)], (x * TILE, y * TILE))

    path = os.path.join(out_dir, name + ".png")
    image.save(path, optimize=True)
    with open(path + ".yml", "w", newline="\n") as f:
        f.write("preload: false\n")
    copyright = dmi2rsi.copyright_for(dmi)
    if "/blob/" not in copyright:
        copyright = f"Taken from vgstation13 at {dmi2rsi.REPO_URL}/blob/{REFERENCE_COMMIT}/icons/turf/{icon}.dmi"
    sources.append((name + ".png", copyright))
    print(f"{icon} -> {path}")

with open(os.path.join(out_dir, "attributions.yml"), "w", newline="\n") as f:
    for i, (file, copyright) in enumerate(sources):
        if i:
            f.write("\n")
        f.write(f'- files: ["{file}"]\n')
        f.write('  license: "CC-BY-SA-3.0"\n')
        f.write(f'  copyright: "{copyright}, baked into a parallax layer by Tools/_VG/space/gen_parallax.py"\n')
        f.write('  source: "https://github.com/vgstation-coders/vgstation13"\n')
