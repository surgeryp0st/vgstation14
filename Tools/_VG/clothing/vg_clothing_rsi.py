#!/usr/bin/env python3
"""
Builds an SS14 clothing RSI for a vg13 item out of its sheets: the item icon, the worn sprite and the in-hand sprites.

    vg_clothing_rsi.py ../vgstation13 Resources/Textures/_VG/obj/clothing/earmuffs.rsi \
        icon=icons/obj/items.dmi:earmuffs \
        equipped-EARS=icons/mob/ears.dmi:earmuffs \
        inhand-left=icons/mob/in-hand/left/items_lefthand.dmi:earmuffs \
        inhand-right=icons/mob/in-hand/right/items_righthand.dmi:earmuffs

Each argument is `ss14state=sheet:vg13state`. The worn and in-hand states keep vg13's four directions.
"""
import json
import os
import shutil
import sys
import tempfile

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import dmi2rsi  # noqa: E402


def main():
    vg13, out = sys.argv[1], sys.argv[2]
    pairs = [a.split("=", 1) for a in sys.argv[3:]]
    tmp = tempfile.mkdtemp()
    os.makedirs(out, exist_ok=True)
    states, copyrights, size = [], [], None
    for i, (name, src) in enumerate(pairs):
        sheet, state = src.rsplit(":", 1)
        rsi = os.path.join(tmp, f"{i}.rsi")
        dmi2rsi.convert(os.path.join(vg13, sheet), rsi, [state], quiet=True)
        meta = json.load(open(os.path.join(rsi, "meta.json"), encoding="utf-8"))
        # dmi2rsi renames states SS14 can't use (welding-g stays, a:b becomes a_b).
        entry = meta["states"][0]
        shutil.copy(os.path.join(rsi, entry["name"] + ".png"), os.path.join(out, name + ".png"))
        states.append(dict(entry, name=name))
        if meta["copyright"] not in copyrights:
            copyrights.append(meta["copyright"])
        size = size or meta["size"]
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": "; ".join(copyrights),
        "size": size,
        "states": states,
    }
    with open(os.path.join(out, "meta.json"), "w", encoding="utf-8") as f:
        json.dump(meta, f, indent=2)
        f.write("\n")
    shutil.rmtree(tmp)


if __name__ == "__main__":
    main()
