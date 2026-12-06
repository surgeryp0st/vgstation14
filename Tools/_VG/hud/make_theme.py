#!/usr/bin/env python3
"""vg13's Midnight HUD (icons/mob/screen1_Midnight.dmi) as an SS14 UI theme: the inventory boxes under SS14's slot
texture names, in the directions vg13's hud/human.dm draws them.

    python3 Tools/_VG/hud/make_theme.py ../vgstation13/icons/mob/screen1_Midnight.dmi Resources/Textures/Interface/_VG/Midnight
"""
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.join(os.path.dirname(__file__), ".."))
from dmi2rsi import parse_description  # noqa: E402

DIRS = {"S": 0, "N": 1, "E": 2, "W": 3}

# SS14 texture -> (vg13 state, dir) as hud/human.dm and hud.dm set them.
SLOTS = {
    "Slots/shoes": ("shoes", "S"),
    "Slots/uniform": ("center", "S"),
    "Slots/suit": ("equip", "S"),
    "Slots/gloves": ("gloves", "S"),
    "Slots/glasses": ("glasses", "S"),
    "Slots/mask": ("equip", "N"),
    "Slots/ears": ("ears", "S"),
    "Slots/head": ("hair", "S"),
    "Slots/id": ("id", "N"),
    "Slots/belt": ("belt", "S"),
    "Slots/back": ("back", "N"),
    "Slots/pocket": ("pocket", "S"),
    "Slots/suit_storage": ("belt", "W"),  # "The sprite at dir=8 has the background whereas the others don't."
    "Slots/hand_r": ("hand_inactive", "W"),
    "Slots/hand_r_no_letter": ("hand_inactive", "W"),
    "Slots/hand_l": ("hand_inactive", "E"),
    "Slots/hand_l_no_letter": ("hand_inactive", "E"),
    "Slots/hand_m": ("hand_inactive", "S"),
    "Slots/toggle": ("other", "S"),
    "Slots/neck": ("equip", "S"),  # vg13 has no neck slot
    "SlotBackground": ("template", "S"),
    "blocked": ("blocked", "S"),
}

COPYRIGHT = ("Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/blob/"
             "8283d8295a928d6319a6c785733881876e389ecb/icons/mob/screen1_Midnight.dmi")


def main():
    dmi, out = sys.argv[1], sys.argv[2]
    sheet = Image.open(dmi)
    width, height, states = parse_description(sheet.info["Description"])
    sheet = sheet.convert("RGBA")
    columns = sheet.width // width
    first = {}
    index = 0
    for state in states:
        first.setdefault(state.name, (index, state.dirs))
        index += state.dirs * state.frames

    def frame(state, d):
        start, dirs = first[state]
        i = start + (DIRS[d] if dirs > 1 else 0)
        x, y = (i % columns) * width, (i // columns) * height
        return sheet.crop((x, y, x + width, y + height))

    files = []
    for name, (state, d) in SLOTS.items():
        path = os.path.join(out, name + ".png")
        os.makedirs(os.path.dirname(path), exist_ok=True)
        frame(state, d).save(path, optimize=True)
        files.append(name + ".png")

    # vg13 lights the active hand by swapping to hand_active; SS14 draws a highlight over the slot, so the highlight is
    # what hand_active adds.
    # Only the box's frame, which both hands share, not the hand drawn in it.
    active, inactive = frame("hand_active", "W"), frame("hand_inactive", "W")
    other = frame("hand_inactive", "E")
    highlight = Image.new("RGBA", active.size)
    for x in range(active.width):
        for y in range(active.height):
            if active.getpixel((x, y)) != inactive.getpixel((x, y)) and inactive.getpixel((x, y)) == other.getpixel((x, y)):
                highlight.putpixel((x, y), active.getpixel((x, y)))
    highlight.save(os.path.join(out, "slot_highlight.png"), optimize=True)
    files.append("slot_highlight.png")

    with open(os.path.join(out, "attributions.yml"), "w", newline="\n") as f:
        f.write(f'- files: {sorted(n for n in files if "/" not in n)}\n'.replace("'", '"'))
        f.write('  license: "CC-BY-SA-3.0"\n')
        f.write(f'  copyright: "{COPYRIGHT}"\n')
        f.write('  source: "https://github.com/vgstation-coders/vgstation13"\n')
    with open(os.path.join(out, "Slots", "attributions.yml"), "w", newline="\n") as f:
        f.write(f'- files: {sorted(n.split("/")[-1] for n in files if "/" in n)}\n'.replace("'", '"'))
        f.write('  license: "CC-BY-SA-3.0"\n')
        f.write(f'  copyright: "{COPYRIGHT}"\n')
        f.write('  source: "https://github.com/vgstation-coders/vgstation13"\n')


if __name__ == "__main__":
    main()
