#!/usr/bin/env python3
"""Converts the art behind vg13's character setup: underwear and the messenger bags.

Usage: python3 Tools/_VG/preferences/convert.py ../vgstation13
"""
import json
import subprocess
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
COMMIT = "23f25f386f7a6c75b1a604029848d798e8b7ec06"
SOURCE = f"https://github.com/vgstation-coders/vgstation13/tree/{COMMIT}"

# SS14 backpack suffix -> vg13 messenger bag state
BAGS = {
    "": "courierbag",
    "Chemistry": "courierbagchem",
    "Medical": "courierbagmed",
    "Virology": "courierbagviro",
    "Science": "courierbagtox",
    "Captain": "courierbagcom",
    "Engineering": "courierbagengi",
    "Hydroponics": "courierbaghyd",
    "Security": "courierbagsec",
}


def dmi_frames(path):
    """state name -> list of 32x32 frames (one per direction) for the first animation frame."""
    image = Image.open(path)
    lines = image.info["Description"].splitlines()
    sheet = image.convert("RGBA")
    columns = sheet.width // 32
    states = {}
    index = 0
    name, dirs = None, 1
    for line in lines + ["state = \"\""]:
        line = line.strip()
        if line.startswith("state"):
            if name is not None:
                frames = []
                for i in range(index, index + dirs):
                    x, y = i % columns * 32, i // columns * 32
                    frames.append(sheet.crop((x, y, x + 32, y + 32)))
                states.setdefault(name, frames)
                index += dirs * count
            name, dirs, count = line.split('"')[1], 1, 1
        elif line.startswith("dirs"):
            dirs = int(line.split("=")[1])
        elif line.startswith("frames"):
            count = int(line.split("=")[1])
    return states


def write_rsi(folder, states, copyright_files):
    folder.mkdir(parents=True, exist_ok=True)
    meta = {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": f"Taken from vgstation13, {copyright_files} at {SOURCE}",
        "size": {"x": 32, "y": 32},
        "states": [],
    }
    for name, frames in states.items():
        # RSI directions are laid out in a grid, in DMI order (south, north, east, west).
        grid = 2 if len(frames) == 4 else 1
        sheet = Image.new("RGBA", (32 * grid, 32 * grid))
        for i, frame in enumerate(frames):
            sheet.paste(frame, (i % grid * 32, i // grid * 32))
        sheet.save(folder / f"{name}.png")
        state = {"name": name}
        if len(frames) == 4:
            state["directions"] = 4
        meta["states"].append(state)
    (folder / "meta.json").write_text(json.dumps(meta, indent=4) + "\n")


def main():
    vg = Path(sys.argv[1])
    textures = ROOT / "Resources/Textures/_VG"

    human = dmi_frames(vg / "icons/mob/human.dmi")
    underwear = {}
    for gender in "mf":
        # Entry 1 of vg13's lists is "None", whose state is blank.
        for i in range(2, 20):
            underwear[f"underwear{i}_{gender}"] = human[f"underwear{i}_{gender}_s"]
    write_rsi(textures / "mob/underwear.rsi", underwear, "icons/mob/human.dmi")

    back = dmi_frames(vg / "icons/mob/back.dmi")
    items = dmi_frames(vg / "icons/obj/storage/storage.dmi")
    prototypes = ["# vg13's messenger bags (backpack.dm), made by Tools/_VG/preferences/convert.py."]
    for suffix, state in BAGS.items():
        write_rsi(textures / f"clothing/back/{state}.rsi",
                  {"icon": items[state], "equipped-BACKPACK": back[state]},
                  "icons/obj/storage/storage.dmi and icons/mob/back.dmi")
        prototypes.append(f"""
- type: entity
  id: VgClothingBackpackMessenger{suffix}
  parent: ClothingBackpack{suffix}
  name: {"messenger bag" if not suffix else suffix.lower() + " messenger bag"}
  description: A sturdy backpack worn over one shoulder.
  components:
  - type: Sprite
    sprite: _VG/clothing/back/{state}.rsi
  - type: Clothing
    sprite: _VG/clothing/back/{state}.rsi""")

    out = ROOT / "Resources/Prototypes/_VG/Entities/Objects/messenger_bags.yml"
    out.write_text("\n".join(prototypes) + "\n")


if __name__ == "__main__":
    main()
