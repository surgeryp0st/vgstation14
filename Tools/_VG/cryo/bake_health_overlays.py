#!/usr/bin/env python3
"""Bake vg13's cryo cell health monitor masks into the converted RSI.

vg13 (cryo.dm handle_update_icon) draws moverlay_health or moverlay_crit with moverlay_mask on top, coloured black,
blended BLEND_INSET_OVERLAY (clipped to the overlay) and shifted right by max(3, 3 + 14 * |health / maxHealth|) pixels.
SS14 sprites can't inset-blend, so this writes one state per shift: moverlay_health_3 .. moverlay_health_17 and the
same for moverlay_crit.

Usage: bake_health_overlays.py Resources/Textures/_VG/obj/cryogenics.rsi
"""
import json
import sys
from pathlib import Path

from PIL import Image

SHIFTS = range(3, 18)


def frames(image, count, size):
    per_row = image.width // size[0]
    for i in range(count):
        x = (i % per_row) * size[0]
        y = (i // per_row) * size[1]
        yield (x, y)


def main():
    rsi = Path(sys.argv[1])
    meta_path = rsi / "meta.json"
    meta = json.loads(meta_path.read_text())
    size = (meta["size"]["x"], meta["size"]["y"])
    states = {s["name"]: s for s in meta["states"]}
    mask = Image.open(rsi / "moverlay_mask.png").convert("RGBA")

    for base in ("moverlay_health", "moverlay_crit"):
        source = Image.open(rsi / f"{base}.png").convert("RGBA")
        state = states[base]
        count = len(state["delays"][0]) if "delays" in state else 1
        for shift in SHIFTS:
            out = source.copy()
            for ox, oy in frames(source, count, size):
                for y in range(size[1]):
                    for x in range(size[0]):
                        mx = x - shift
                        if mx < 0 or mask.getpixel((mx, y))[3] == 0:
                            continue
                        if source.getpixel((ox + x, oy + y))[3] == 0:
                            continue
                        out.putpixel((ox + x, oy + y), (0, 0, 0, 255))
            name = f"{base}_{shift}"
            out.save(rsi / f"{name}.png")
            new_state = {"name": name}
            if "delays" in state:
                new_state["delays"] = state["delays"]
            states[name] = new_state

    meta["states"] = list(states.values())
    meta_path.write_text(json.dumps(meta, indent=2) + "\n")


if __name__ == "__main__":
    main()
