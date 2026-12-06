#!/usr/bin/env python3
"""
Builds RSI states out of other states of the same RSI, for vg13 icons whose overlays SS14 draws as one layer.

    rsi_compose.py Resources/Textures/_VG/obj/apc.rsi channel-on apco0-2 apco1-2 apco2-2
    rsi_compose.py apc.rsi display-lack apco3-0          # a copy under SS14's state name
    rsi_compose.py apc.rsi --drop apco0-2 apco1-2         # removes states
    rsi_compose.py cab.rsi --diff extinguisher extinguisher_empty extinguisher_full   # what the second adds
    rsi_compose.py cab.rsi --diff blank extinguisher_empty extinguisher_empty         # an empty state

Inputs are stacked bottom to top. They must have the same directions; single-frame inputs are repeated over the
frames of an animated one, whose delays the result keeps. vg13's icons are 32x32.
"""

import argparse
import json
import math
import os

from PIL import Image


def load_meta(rsi):
    with open(os.path.join(rsi, "meta.json"), encoding="utf-8") as f:
        return json.load(f)


def save_meta(rsi, meta):
    with open(os.path.join(rsi, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2)
        f.write("\n")


def frames(rsi, meta, name):
    """[dir][frame] images of a state, and its delays."""
    st = next((s for s in meta["states"] if s["name"] == name), None)
    if st is None:
        raise SystemExit(f"{rsi}: no state {name}")
    w, h = meta["size"]["x"], meta["size"]["y"]
    dirs = st.get("directions", 1)
    delays = st.get("delays") or [[1.0]] * dirs
    img = Image.open(os.path.join(rsi, name + ".png")).convert("RGBA")
    cols = img.width // w
    out, i = [], 0
    for d in range(dirs):
        row = []
        for _ in delays[d]:
            x, y = (i % cols) * w, (i // cols) * h
            row.append(img.crop((x, y, x + w, y + h)))
            i += 1
        out.append(row)
    return out, st.get("delays"), dirs


def write_state(rsi, meta, name, images, delays):
    w, h = meta["size"]["x"], meta["size"]["y"]
    flat = [f for row in images for f in row]
    cols = math.ceil(math.sqrt(len(flat)))
    rows = math.ceil(len(flat) / cols)
    sheet = Image.new("RGBA", (cols * w, rows * h))
    for i, f in enumerate(flat):
        sheet.paste(f, ((i % cols) * w, (i // cols) * h))
    sheet.save(os.path.join(rsi, name + ".png"))
    state = {"name": name}
    if len(images) > 1:
        state["directions"] = len(images)
    if delays:
        state["delays"] = delays
    meta["states"] = [s for s in meta["states"] if s["name"] != name] + [state]


def compose(rsi, name, inputs):
    meta = load_meta(rsi)
    layers = [frames(rsi, meta, s) for s in inputs]
    dirs = max(l[2] for l in layers)
    anim = next((l[1] for l in layers if l[1] and any(len(d) > 1 for d in l[1])), None)
    out = []
    for d in range(dirs):
        n = len(anim[d]) if anim else 1
        row = []
        for i in range(n):
            base = Image.new("RGBA", (meta["size"]["x"], meta["size"]["y"]))
            for imgs, _, ldirs in layers:
                src = imgs[d if ldirs > 1 else 0]
                base.alpha_composite(src[i % len(src)])
            row.append(base)
        out.append(row)
    write_state(rsi, meta, name, out, anim)
    save_meta(rsi, meta)


def diff(rsi, name, under, over):
    """The pixels of `over` that differ from `under`: an overlay that turns one icon into the other."""
    meta = load_meta(rsi)
    a, _, _ = frames(rsi, meta, under)
    b, delays, _ = frames(rsi, meta, over)
    out = []
    for d, row in enumerate(b):
        new = []
        for i, img in enumerate(row):
            ref = a[min(d, len(a) - 1)][0]
            px, rp = img.load(), ref.load()
            res = Image.new("RGBA", img.size)
            rs = res.load()
            for y in range(img.height):
                for x in range(img.width):
                    if px[x, y] != rp[x, y]:
                        rs[x, y] = px[x, y]
            new.append(res)
        out.append(new)
    write_state(rsi, meta, name, out, delays)
    save_meta(rsi, meta)


def drop(rsi, names):
    meta = load_meta(rsi)
    for n in names:
        meta["states"] = [s for s in meta["states"] if s["name"] != n]
        p = os.path.join(rsi, n + ".png")
        if os.path.exists(p):
            os.remove(p)
    save_meta(rsi, meta)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("rsi")
    ap.add_argument("--drop", nargs="+")
    ap.add_argument("--diff", nargs=3, metavar=("NAME", "UNDER", "OVER"))
    ap.add_argument("state", nargs="?")
    ap.add_argument("inputs", nargs="*")
    a = ap.parse_args()
    if a.drop:
        drop(a.rsi, a.drop)
    elif a.diff:
        diff(a.rsi, *a.diff)
    else:
        compose(a.rsi, a.state, a.inputs)


if __name__ == "__main__":
    main()
