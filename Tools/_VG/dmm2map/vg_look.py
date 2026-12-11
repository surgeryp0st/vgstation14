"""What a vg13 atom on a map looks like: its icon file, icon_state and dir (the map's vars over the type's own, from the
DM), and the picture for it out of the .dmi. Shared by the converter and the generators of the tiles, decals and signs
it places."""
import os
import re
import subprocess
import sys

from PIL import Image

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), ".."))
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "items"))
import dm_types
import dmi2rsi

# The order of a state's dirs in a .dmi.
DMI_DIRS = [2, 1, 4, 8, 6, 10, 5, 9]
REPO_URL = "https://github.com/vgstation-coders/vgstation13"


class Looks:
    PREFIXES = ("/turf", "/obj/effect/decal", "/obj/structure/sign", "/obj/structure/cable")

    def __init__(self, vg13, prefixes=PREFIXES):
        self.vg13 = vg13
        self.types = {}
        for p in prefixes:
            self.types.update(dm_types.read_types(os.path.join(vg13, "code"), p))
        self._dmi = {}
        self._commit = None

    def var(self, atom, key, default=None):
        """The map's value of a var, or the type's (strings unquoted)."""
        if key in atom.vars:
            return dm_types.strip(atom.vars[key])
        v = dm_types.var(self.types, atom.path, key, stop="")
        return default if v is None else v

    def look(self, atom):
        """(icon path relative to vg13, icon_state, dir) or None when the atom has no icon file."""
        icon = self.var(atom, "icon")
        if not icon or not icon.endswith(".dmi"):
            return None
        state = self.var(atom, "icon_state", "")
        try:
            d = int(self.var(atom, "dir", "2"))
        except ValueError:
            d = 2
        return icon, state, d

    def dmi(self, icon):
        if icon not in self._dmi:
            path = os.path.join(self.vg13, icon)
            entry = None
            if os.path.exists(path):
                sheet = Image.open(path)
                desc = sheet.info.get("Description")
                if desc is not None:
                    w, h, states = dmi2rsi.parse_description(desc)
                    index, table = 0, {}
                    for s in states:
                        # The first state of a name wins, as in BYOND (movement states aside).
                        if not s.movement:
                            table.setdefault(s.name, (index, s.dirs, s.frames))
                        index += s.dirs * s.frames
                    entry = (sheet.convert("RGBA"), w, h, table)
            self._dmi[icon] = entry
        return self._dmi[icon]

    def dirs(self, icon, state):
        entry = self.dmi(icon)
        if entry is None or state not in entry[3]:
            return 0
        return entry[3][state][1]

    def image(self, icon, state, d=2):
        """The first frame of the state facing d, or None when the file or the state is missing."""
        entry = self.dmi(icon)
        if entry is None or state not in entry[3]:
            return None
        sheet, w, h, table = entry
        index, dirs, _ = table[state]
        k = 0
        if dirs > 1:
            if dirs == 4 and d not in (1, 2, 4, 8):
                # A diagonal on a four-dir state shows its east or west.
                d = 4 if d & 4 else 8 if d & 8 else 2
            k = DMI_DIRS.index(d) if d in DMI_DIRS[:dirs] else 0
        cols = sheet.width // w
        i = index + k
        x, y = (i % cols) * w, (i // cols) * h
        return sheet.crop((x, y, x + w, y + h))

    def commit(self):
        if self._commit is None:
            try:
                self._commit = subprocess.run(["git", "-C", self.vg13, "rev-parse", "HEAD"], capture_output=True,
                                              text=True, check=True).stdout.strip()
            except (subprocess.CalledProcessError, FileNotFoundError):
                self._commit = ""
        return self._commit

    def credit(self, icon):
        c = self.commit()
        return f"Taken from vgstation13 at {REPO_URL}/blob/{c}/{icon}" if c else f"Taken from vgstation13 ({REPO_URL})"


def ident(text):
    """A prototype-id piece out of an icon_state: 'warning_stripes' -> 'WarningStripes'."""
    parts = re.split(r"[^A-Za-z0-9]+", text)
    return "".join(p[:1].upper() + p[1:] for p in parts if p)


def floor_key(rule, look):
    return "|".join((rule["tile"], look[0], look[1], str(look[2])))


def wants_look(path, rule):
    """Floors whose picture comes from the map: not walls (plating under an object), not space, not terrain that
    picks its own icon when the round starts."""
    return (rule is not None and "proto" not in rule and rule.get("look", True) and rule["tile"] != "Space"
            and (path.startswith("/turf/simulated/floor") or path.startswith("/turf/unsimulated/floor")
                 or path.startswith("/turf/unsimulated/beach")))
