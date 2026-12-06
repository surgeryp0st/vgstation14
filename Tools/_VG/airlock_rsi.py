#!/usr/bin/env python3
"""
Turns a vg13 airlock icon (icons/obj/doors/*.dmi) into an RSI with the state names SS14's airlock visuals use.

    airlock_rsi.py ../vgstation13/icons/obj/doors/Doorint.dmi Resources/Textures/_VG/obj/doors/Doorint.rsi
    airlock_rsi.py ../vgstation13/icons/obj/doors/windoor.dmi .../windoor_left.rsi --windoor left

--windoor BASE converts a windoor (windowdoor.dm): its states are BASE, BASEopen, BASEopening, BASEclosing, BASEdeny and
BASEspark, drawn in four directions; it has no bolt, panel or weld icons.

vg13 bakes the door's lights into its door_closed/door_open icons, so SS14's separate light layers (closed_unlit,
open_unlit, opening_unlit, closing_unlit) are left blank. door_locked (bolted) and door_deny are whole-door icons and
are drawn over the base door; lights_overlay is tinted #ffee00 as update_icon() does for emergency access.
"""
import json
import os
import shutil
import sys
import tempfile

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import dmi2rsi  # noqa: E402

# SS14 state <- vg13 state (None: blank).
STATES = {
    "closed": "door_closed",
    "open": "door_open",
    "opening": "door_opening",
    "closing": "door_closing",
    "closed_unlit": None,
    "open_unlit": None,
    "opening_unlit": None,
    "closing_unlit": None,
    "bolted_unlit": "door_locked",
    "deny_unlit": "door_deny",
    "emergency_unlit": "lights_overlay",
    "panel_open": "panel_open",
    "panel_opening": "o_door_opening",
    "panel_closing": "o_door_closing",
    "welded": "welded",
    "sparks": "door_spark",
}
TINT = {"emergency_unlit": (0xFF, 0xEE, 0x00)}


def windoor_states(base):
    states = {name: None for name in STATES}
    states.update({"closed": base, "open": base + "open", "opening": base + "opening", "closing": base + "closing",
                   "deny_unlit": base + "deny", "sparks": base + "spark"})
    return states


def main():
    src, dst = sys.argv[1], sys.argv[2]
    mapping = windoor_states(sys.argv[4]) if len(sys.argv) > 4 and sys.argv[3] == "--windoor" else STATES
    tmp = tempfile.mkdtemp(dir=os.path.dirname(os.path.abspath(dst)))
    try:
        dmi2rsi.convert(src, os.path.join(tmp, "x.rsi"), quiet=True)
        rsi = os.path.join(tmp, "x.rsi")
        meta = json.load(open(os.path.join(rsi, "meta.json"), encoding="utf-8"))
        have = {s["name"]: s for s in meta["states"]}
        w, h = meta["size"]["x"], meta["size"]["y"]
        os.makedirs(dst, exist_ok=True)
        out = {"version": 1, "license": meta["license"],
               "copyright": meta["copyright"] + ". Renamed to SS14's airlock states (Tools/_VG/airlock_rsi.py).",
               "size": meta["size"], "states": []}
        dirs = max((have[vg].get("directions", 1) for vg in mapping.values() if vg in have), default=1)
        for name, vg in mapping.items():
            state = {"name": name}
            if dirs > 1:
                state["directions"] = dirs
            if vg and vg in have:
                shutil.copy(os.path.join(rsi, vg + ".png"), os.path.join(dst, name + ".png"))
                if have[vg].get("delays"):
                    state["delays"] = have[vg]["delays"]
                if name in TINT:
                    img = Image.open(os.path.join(dst, name + ".png")).convert("RGBA")
                    r, g, b = TINT[name]
                    px = img.load()
                    for y in range(img.height):
                        for x in range(img.width):
                            p = px[x, y]
                            px[x, y] = (p[0] * r // 255, p[1] * g // 255, p[2] * b // 255, p[3])
                    img.save(os.path.join(dst, name + ".png"))
            else:
                Image.new("RGBA", (w * (2 if dirs > 1 else 1), h * (2 if dirs > 2 else 1))).save(
                    os.path.join(dst, name + ".png"))
            out["states"].append(state)
        with open(os.path.join(dst, "meta.json"), "w", encoding="utf-8") as f:
            json.dump(out, f, indent=2)
            f.write("\n")
        missing = [vg for vg in mapping.values() if vg and vg not in have]
        if missing:
            print(f"{src}: blank for {', '.join(missing)}")
    finally:
        shutil.rmtree(tmp)


if __name__ == "__main__":
    main()
