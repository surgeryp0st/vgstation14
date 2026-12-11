#!/usr/bin/env python3
"""Converts a vgstation13 .dmm map level into an SS14 map file.

    python3 Tools/_VG/dmm2map/dmm2map.py ../vgstation13/maps/bagelstation.dmm Resources/Maps/_VG/bagel.yml [--z 1]

Types are translated through mapping.yml (longest path prefix wins). Anything without a rule is dropped and counted in
the report printed at the end (and written next to the map as <name>.unmapped.txt), so mapping.yml can grow by
coverage. `--check` validates every prototype in mapping.yml against Resources/Prototypes and exits.
"""
import argparse
import base64
import collections
import json
import glob
import math
import os
import re
import struct
import sys

import yaml

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import dmm  # noqa: E402
import vg_look  # noqa: E402

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
CHUNK = 16

# BYOND dir -> SS14 rotation (radians, counterclockwise from facing south).
DIR_ROT = {1: math.pi, 2: 0.0, 4: math.pi / 2, 8: 3 * math.pi / 2}
# With the diagonals, for vg13 icons drawn in 8 directions (`rot: dir8`).
DIR8_ROT = {**DIR_ROT, 6: math.pi / 4, 5: 3 * math.pi / 4, 9: 5 * math.pi / 4, 10: 7 * math.pi / 4}

# vg13 conveyor_directions(): a conveyor's forward and backward dirs by its dir; a diagonal one is a corner.
CONVEYOR_DIRS = {1: (1, 2), 2: (2, 1), 4: (4, 8), 8: (8, 4), 5: (1, 4), 9: (8, 1), 6: (4, 2), 10: (2, 8)}


def conveyor_forward(atom):
    """The dir a vg13 conveyor moves things when running forward (in_reverse swaps its two dirs)."""
    fwd, back = CONVEYOR_DIRS.get(dir_of(atom), (2, 1))
    return back if var_flag(atom, "in_reverse") else fwd


def switch_links(belts, convdir):
    """DeviceLinkSource lines linking an SS14 two-way lever to the belts (their uid keys) of a vg13 conveyor switch.
    The lever's right is forward and its left reverse; a one-way switch (convdir 1 or -1) runs one way either side."""
    right = "Reverse" if convdir == -1 else "Forward"
    left = "Forward" if convdir == 1 else "Reverse"
    lines = ["    - type: DeviceLinkSource", "      linkedPorts:"]
    for key in belts:
        lines += [f"        {{uid:{key}}}:", "        - source: Middle", "          sink: Off",
                  "        - source: Right", f"          sink: {right}", "        - source: Left", f"          sink: {left}"]
    return lines


class _Loader(yaml.SafeLoader):
    pass


def _tagged(loader, suffix, node):
    # Keep what a tagged node holds (e.g. `id: !type:CreateVariants {values: [...]}`), dropping the tag.
    if isinstance(node, yaml.MappingNode):
        return loader.construct_mapping(node, deep=True)
    if isinstance(node, yaml.SequenceNode):
        return loader.construct_sequence(node, deep=True)
    return loader.construct_scalar(node)


_Loader.add_multi_constructor("!", _tagged)


def _parents(p):
    par = p.get("parent")
    return par if isinstance(par, list) else [par] if par else []


def _norot(p):
    for c in p.get("components") or []:
        if isinstance(c, dict) and c.get("type") == "Transform" and "noRot" in c:
            return bool(c["noRot"])
    return None


def load_prototypes():
    """Entity and tile ids, and the entities whose Transform is noRot (own or inherited), which must not be rotated."""
    entities, tiles, protos = set(), set(), {}
    for f in glob.glob(os.path.join(ROOT, "Resources", "Prototypes", "**", "*.yml"), recursive=True):
        try:
            data = yaml.load(open(f, encoding="utf-8"), Loader=_Loader)
        except yaml.YAMLError:
            continue
        for p in data or []:
            if not isinstance(p, dict):
                continue
            if p.get("type") == "entity" and not p.get("abstract"):
                pid = p["id"]
                # CreateVariants: one prototype per listed id.
                entities.update(pid.get("values", []) if isinstance(pid, dict) else [pid])
            if p.get("type") == "entity" and isinstance(p.get("id"), str):
                protos[p["id"]] = p
            elif p.get("type") == "tile":
                tiles.add(p["id"])

    def norot(pid, seen=()):
        p = protos.get(pid)
        if p is None or pid in seen:
            return False
        own = _norot(p)
        if own is not None:
            return own
        return any(norot(par, seen + (pid,)) for par in _parents(p))

    no_rotation = {pid for pid in protos if norot(pid)}

    def receiver(pid, seen=()):
        # Takes power from LV cable: an APC power receiver (own or inherited) that isn't marked as needing none.
        p = protos.get(pid)
        if p is None or pid in seen:
            return None
        for c in p.get("components") or []:
            if isinstance(c, dict) and c.get("type") in ("ApcPowerReceiver", "ExtensionCableReceiver"):
                return c.get("needsPower", True) is not False
        return next((r for r in (receiver(par, seen + (pid,)) for par in _parents(p)) if r is not None), None)

    powered = {pid for pid in protos if receiver(pid)}
    return entities, tiles, no_rotation, powered


class Rules:
    def __init__(self, path):
        data = yaml.safe_load(open(path, encoding="utf-8"))
        self.tiles = data["tiles"]
        # Generated rules under the hand-written ones: vg13 items (Tools/_VG/items/items.yml; null, no SS14
        # counterpart, stays unmapped instead of falling back to a parent's entity), then closets and crates.
        self.atoms = {}
        here = os.path.dirname(os.path.abspath(__file__))
        items = os.path.join(here, "..", "items", "items.yml")
        if os.path.exists(items):
            for path, proto in (yaml.safe_load(open(items, encoding="utf-8")) or {}).items():
                self.atoms[path] = {"proto": proto} if proto else None
        closets = os.path.join(here, "..", "closets", "rules.yml")
        if os.path.exists(closets):
            self.atoms.update(yaml.safe_load(open(closets, encoding="utf-8")) or {})
        self.atoms.update(data["atoms"])

    @staticmethod
    def _find(table, path):
        best = None
        for prefix in table:
            if path == prefix or path.startswith(prefix + "/"):
                if best is None or len(prefix) > len(best):
                    best = prefix
        return table[best] if best else None

    def tile(self, path):
        return self._find(self.tiles, path)

    def atom(self, path):
        return self._find(self.atoms, path)

    def check(self):
        entities, tiles, _, _ = load_prototypes()
        bad = []
        for table in (self.tiles, self.atoms):
            for k, v in table.items():
                if v is None:
                    continue
                if "disposal" in v and v["disposal"] not in ("segment", "junction", "sort", "trunk"):
                    bad.append(f"{k}: unknown disposal kind {v['disposal']}")
                if "pipe" in v and v["pipe"] not in ("simple", "manifold", "manifold4w", "unary"):
                    bad.append(f"{k}: unknown pipe kind {v['pipe']}")
                for name, proto in (v.get("names") or {}).items():
                    if proto not in entities:
                        bad.append(f"{k} {name}: unknown entity {proto}")
                for key in ("proto", "open", "also", "atmos"):
                    if key in v and v[key] not in entities:
                        bad.append(f"{k}: unknown entity {v[key]}")
                if "tile" in v and v["tile"] not in tiles:
                    bad.append(f"{k}: unknown tile {v['tile']}")
        return bad


def vg_text(v):
    """A DM string from a map as plain text."""
    v = v.strip().strip('"')
    v = re.sub(r"\\(improper|proper) ?", "", v)
    return v.replace("\\'", "'").replace('\\"', '"')


def dir_of(atom, rule=None):
    """The atom's dir; a rule's `dir` is its type's default (vg13 mapping subtypes like urinal/east set dir by type)."""
    # vg13 /obj/machinery/door has dir = EAST (door.dm), and the map only writes a dir that differs from the type's:
    # a windoor, shutter, morgue or table door with no dir faces east. Fire doors set theirs back to south.
    default = "4" if atom.path.startswith("/obj/machinery/door/") and not atom.path.startswith("/obj/machinery/door/firedoor") else "2"
    try:
        return int(atom.vars.get("dir", (rule or {}).get("dir", default)))
    except ValueError:
        return 2


# SS14 PipeDirection bits, and the BYOND dir bits (1 north, 2 south, 4 east, 8 west) they come from.
P_N, P_S, P_W, P_E = 1, 2, 4, 8
BYOND_TO_PIPE = {1: P_N, 2: P_S, 4: P_E, 8: P_W}
# One counterclockwise quarter turn (what a positive entity rotation does): south -> east -> north -> west -> south.
TURN = {P_S: P_E, P_E: P_N, P_N: P_W, P_W: P_S}
# Open sides of each pipe prototype at rotation 0, which faces south.
PIPE_SHAPES = {
    1: ("GasPipeHalf", P_S),
    "straight": ("GasPipeStraight", P_N | P_S),
    "bend": ("GasPipeBend", P_S | P_W),
    3: ("GasPipeTJunction", P_S | P_W | P_E),
    4: ("GasPipeFourway", P_N | P_S | P_W | P_E),
}


def pipe_mask(kind, byond_dir):
    """The sides a vg13 pipe is open on. Simple pipes face their dir (or are bent by it), manifolds lack it."""
    bits = 0
    for b, p in BYOND_TO_PIPE.items():
        if byond_dir & b:
            bits |= p
    if kind == "simple":
        return bits if bin(bits).count("1") == 2 else (P_E | P_W if bits & (P_E | P_W) else P_N | P_S)
    if kind == "manifold":
        return (P_N | P_S | P_W | P_E) & ~(bits & -bits if bits else 0)
    if kind == "manifold4w":
        return P_N | P_S | P_W | P_E
    return bits & -bits if bits else P_S  # unary (caps): the one side it opens on


def pipe_proto(mask):
    """(prototype, rotation in radians) for a pipe open on `mask`."""
    n = bin(mask).count("1")
    key = ("straight" if mask in (P_N | P_S, P_E | P_W) else "bend") if n == 2 else n
    proto, base = PIPE_SHAPES[key]
    for k in range(4):
        if base == mask:
            return proto, k * math.pi / 2
        base = sum(TURN[b] for b in (P_N, P_S, P_W, P_E) if base & b)
    raise ValueError(mask)


def disposal_proto(kind, atom):
    """SS14 disposal prototype for a vg13 disposal pipe. Both games name the sides relative to the dir the same way: a bend
    joins dir and the side clockwise of it, junctions are dir plus two more (j1: clockwise and back, j2: counterclockwise and
    back, y: both sides), and a sort junction is a junction that sends tagged things out of its side."""
    icon = atom.vars.get("icon_state", "").strip('"')
    if kind == "segment":
        return "DisposalBend" if icon == "pipe-c" else "DisposalPipe"
    if kind == "junction":
        return {"pipe-j2": "DisposalJunctionFlipped", "pipe-y": "DisposalYJunction"}.get(icon, "DisposalJunction")
    if kind == "sort":
        return "DisposalRouterFlipped" if icon == "pipe-j2s" or atom.path.endswith("/mirrored") else "DisposalRouter"
    return "DisposalTrunk"


def var_flag(atom, name, default=False):
    return atom.vars.get(name, "1" if default else "0").strip() in ("1", "TRUE")


def device_state(rule, atom):
    """Extra components setting a pump's or valve's initial state from the vg13 vars (vg13 starts them off/closed)."""
    lines = []
    if "enabled" in rule:
        # `on: true`: a vg13 subtype that starts on (vent_pump/on) unless the map turns it off.
        lines += ["    - type: " + rule["enabled"], f"      enabled: {str(var_flag(atom, 'on', rule.get('on', False))).lower()}"]
    if "id_tag" in rule:
        # `id_tag: Component` copies vg13's id_tag onto that component's idTag (flashers and their buttons; pumps
        # and the other devices automation consoles drive).
        tag = atom.vars.get("id_tag", "").strip().strip('"') or rule.get("tag", "")
        if not tag:
            return lines or None
        lines += ["    - type: " + rule["id_tag"], f"      idTag: {json.dumps(tag)}"]
        if rule.get("on_var") and var_flag_value(atom, "on") is not None:
            # `on_var: true` also copies vg13's on var (igniters mapped off).
            lines.append(f"      on: {str(var_flag_value(atom, 'on')).lower()}")
        return lines
    if lines:
        return lines
    if rule.get("valve"):
        is_open = atom.path.endswith("/open") or var_flag(atom, "openDuringInit") or var_flag(atom, "open")
        return ["    - type: GasValve", f"      open: {str(is_open).lower()}"]
    return None


class DmDefines:
    """vg13's simple #defines (numbers, strings and arithmetic on them), to read the vars of mapped atmos types."""

    FILES = ("__DEFINES", "code/__DEFINES", "code/game/machinery/ATMOSPHERICS/pipe_defines_for_mapping.dm")

    def __init__(self, vg13):
        self.raw = {}
        for rel in self.FILES:
            path = os.path.join(vg13, rel)
            files = glob.glob(os.path.join(path, "*.dm")) if os.path.isdir(path) else [path] if os.path.exists(path) else []
            for f in files:
                for line in open(f, encoding="utf-8", errors="replace"):
                    m = re.match(r"#define\s+(\w+)\s+(.+?)\s*(?://.*)?$", line)
                    if m:
                        self.raw.setdefault(m[1], m[2])

    def value(self, text, depth=0):
        """A var's text as a number or string, or None if it isn't one."""
        if text is None or depth > 10:
            return None
        text = text.strip()
        if len(text) >= 2 and text[0] == text[-1] == '"':
            return text[1:-1]
        if text in self.raw:
            return self.value(self.raw[text], depth + 1)
        expr = re.sub(r"[A-Za-z_]\w*", lambda m: repr(self.value(m[0], depth + 1)), text)
        if not re.fullmatch(r"[\d\s.+\-*/()eE]+", expr):
            return None
        try:
            return eval(expr, {"__builtins__": {}})  # noqa: S307 - digits and operators only
        except Exception:
            return None


# vg13 gas ids (filter_type) as SS14 gases.
VG_GASES = {"oxygen": "Oxygen", "nitrogen": "Nitrogen", "carbon_dioxide": "CarbonDioxide", "plasma": "Plasma",
            "sleeping_agent": "NitrousOxide"}


def atmos_entity(rule, atom, looks, defines):
    """(prototype, rotation, extra lines) for a vg13 pipe or atmos device on vg13's pipe networks (VgAtmos): turned to
    its vg13 dir, on its piping layer, above or below the floor as its level says, in its colour, with the vars of its
    device copied (`vars: {Component: {field: dmVar}}`, `?` for a boolean, `gas:` for a gas id)."""
    def var(name):
        return defines.value(looks.var(atom, name))

    d = var("dir")
    d = int(d) if isinstance(d, (int, float)) else 2
    lines = ["    - type: VgAtmos"]
    layer = var("piping_layer")
    if isinstance(layer, (int, float)) and int(layer) != 3:
        lines.append(f"      layer: {int(layer)}")
    level = var("level")
    hidden = level is None or int(level) == 1 if isinstance(level, (int, float)) or level is None else True
    if rule.get("hidden") is not None:
        hidden = rule["hidden"]
    lines.append(f"      hidden: {str(hidden).lower()}")
    color = var("color") if rule.get("color", True) else None
    if isinstance(color, str) and re.fullmatch(r"#[0-9a-fA-F]{6}", color):
        lines.append(f"      color: '{color.upper()}'")
    if len(lines) == 2 and lines[1] == "      hidden: true":
        lines = []
    for comp, fields in rule.get("vars", {}).items():
        comp_lines = []
        for field, name in fields.items():
            # YAML reads an `on:` key as true.
            field = "on" if field is True else field
            flag, gas = name.startswith("?"), name.startswith("gas:")
            v = var(name.lstrip("?").removeprefix("gas:"))
            if v is None:
                continue
            if flag:
                comp_lines.append(f"      {field}: {str(bool(v) and v != '0').lower()}")
            elif gas:
                if v in VG_GASES:
                    comp_lines.append(f"      {field}: {VG_GASES[v]}")
            elif isinstance(v, (int, float)):
                comp_lines.append(f"      {field}: {v:g}")
        if comp_lines:
            lines += ["    - type: " + comp] + comp_lines
    tag = (atom.vars.get("id_tag") or "").strip().strip('"')
    if tag:
        lines += ["    - type: VgIdTag", f"      idTag: {json.dumps(tag)}"]
    return rule["atmos"], DIR8_ROT.get(d, 0.0), lines


# vg13's access numbers as access levels (Tools/_VG/access); set by main() from the map's vg13 checkout.
ACCESS_LEVELS = None

# req_access that vg13's code, not the map, gives a mapped type.
CODE_ACCESS = {
    "/obj/machinery/door/window/brigdoor": ["access_brig"],
    "/obj/machinery/door_control/mapped/box_armoury": ["access_security"],
}


def access_reader(atom):
    """vg13 req_access_txt (all of them) and req_one_access_txt (any of them) as an AccessReader, or None if open."""
    if ACCESS_LEVELS is None:
        return None

    def numbers(name):
        raw = atom.vars.get(name, "").strip().strip('"')
        return [a.strip() for a in raw.split(";") if a.strip() not in ("", "0")] if raw else []
    every, one = numbers("req_access_txt"), numbers("req_one_access_txt")
    for var, into in (("req_access", every), ("req_one_access", one)):
        # A map that sets the list itself (numbers or constants) rather than the _txt var.
        listed = re.fullmatch(r"list\((.*)\)", atom.vars.get(var, "").strip())
        if listed and not into:
            into += [a.strip() for a in listed.group(1).split(",") if a.strip()]
    if not every and not one:
        every = list(CODE_ACCESS.get(atom.path, []))
    groups = ACCESS_LEVELS.reader(every, one)
    if not groups:
        return None
    return ["    - type: AccessReader", "      access: " + json.dumps(groups)]


def var_flag_value(atom, name):
    """A vg13 boolean var as mapped: True, False, or None when the map leaves it at the type's default."""
    v = atom.vars.get(name)
    if v is None:
        return None
    return v.strip() not in ("0", "null", "FALSE")


def pixel_offset(atom, rule):
    """vg13 pixel_x/pixel_y on anything that isn't an item (or is a wall object under an item path, `wall: true`): wall
    objects stand on the floor and are drawn onto the wall."""
    if atom.path.startswith("/obj/item") and not rule.get("wall"):
        return []
    if "pixel_dir" in rule:
        # vg13 door timers set their own offset from their dir at initialize(), whatever the map says.
        d, n = dir_of(atom, rule), rule["pixel_dir"]
        px, py = {1: (0, n), 2: (0, -n), 4: (n, 0), 8: (-n, 0)}.get(d, (0, -n))
        return ["    - type: VgPixelOffset", f"      pixels: {px},{py}"]
    try:
        # `pixel: [x, y]` is the type's own default (vg13 urinals hang on the wall by their type, not the map).
        dx, dy = rule.get("pixel", (0, 0))
        px, py = int(atom.vars.get("pixel_x", dx)), int(atom.vars.get("pixel_y", dy))
    except ValueError:
        return []
    # `shift: [x, y]` is added to whatever the map says: BYOND draws a wide icon from its tile's corner, SS14 centres it.
    sx, sy = rule.get("shift", (0, 0))
    px, py = px + sx, py + sy
    if not px and not py:
        return []
    return ["    - type: VgPixelOffset", f"      pixels: {px},{py}"]


def decal_lines(decals):
    """The DecalGrid's decals, (x, y, id, color, cleanable, z) each: grouped by what they are, with their places."""
    if not decals:
        return []
    groups = collections.defaultdict(list)
    for x, y, pid, color, cleanable, z in decals:
        groups[(pid, color, cleanable, z)].append((x, y))
    out = ["      chunkCollection:", "        version: 2", "        nodes:"]
    n = 0
    for (pid, color, cleanable, z), spots in sorted(groups.items()):
        out += ["        - node:", *(["            cleanable: True"] if cleanable else []),
                f"            color: '{color}'", f"            id: {pid}", *([f"            zIndex: {z}"] if z else []),
                "          decals:"]
        for x, y in sorted(spots):
            out.append(f"            {n}: {x:g},{y:g}")
            n += 1
    return out


def atmosphere_lines(tiles, vacuum=(), size=4):
    """Standard air (one unique mix) on every tile that has a floor, except vg13's airless ones (vacuum)."""
    flags = collections.defaultdict(int)
    for (x, y), t in tiles.items():
        if t != 0 and (x, y) not in vacuum:
            flags[(x // size, y // size)] |= 1 << (x % size + (y % size) * size)
    out = ["      data:", "        tiles:"]
    for (cx, cy), f in sorted(flags.items()):
        out += [f"          {cx},{cy}:", f"            0: {f}"]
    moles = [21.824879, 82.10312] + [0] * 11
    out += ["        uniqueMixes:", "        - volume: 2500", "          temperature: 293.15", "          moles:"]
    out += [f"          - {m}" for m in moles]
    out.append(f"        chunkSize: {size}")
    return out


def write_map(dst, tilemap, tiles, placed, station=None, inherent_gravity=False, vacuum=(), grid_extra=(), decals=(),
              grid_only=False):
    """Writes an SS14 map: tilemap {name: id}, tiles {(x, y): id}, placed {proto: [(x, y, rot)]}.

    inherent_gravity gives the grid gravity without a gravity generator. grid_only writes a lone grid (a shuttle, loaded
    with MapLoaderSystem.TryLoadGrid) instead of a map holding it."""
    out = ["meta:", "  format: 6", "  postmapinit: false", "tilemap:"]
    for name, i in sorted(tilemap.items(), key=lambda kv: kv[1]):
        out.append(f"  {i}: {name}")

    grid_uid, map_uid = 1, 2
    out += ["entities:", '- proto: ""', "  entities:", f"  - uid: {grid_uid}", "    components:", "    - type: MetaData",
            f"      name: {os.path.splitext(os.path.basename(dst))[0]}",
            "    - type: Transform", f"      parent: {'invalid' if grid_only else map_uid}", "    - type: MapGrid", "      chunks:"]
    chunks = collections.defaultdict(dict)
    for (gx, gy), t in tiles.items():
        chunks[(gx // CHUNK, gy // CHUNK)][(gx % CHUNK, gy % CHUNK)] = t
    for (cx, cy), tl in sorted(chunks.items()):
        # A chunk of nothing but space is left out (the engine warns about empty chunks while loading).
        if not any(tl.values()):
            continue
        raw = bytearray()
        # The engine reads a chunk row by row: y is the outer loop.
        for ly in range(CHUNK):
            for lx in range(CHUNK):
                raw += struct.pack("<iBB", tl.get((lx, ly), 0), 0, 0)
        out += [f"        {cx},{cy}:", f"          ind: {cx},{cy}", f"          tiles: {base64.b64encode(bytes(raw)).decode()}",
                "          version: 6"]
    out += ["    - type: Broadphase", "    - type: Physics", "      bodyStatus: InAir", "      angularDamping: 0.05",
            "      linearDamping: 0.05", "      fixedRotation: False", "      bodyType: Dynamic", "    - type: Fixtures",
            "      fixtures: {}", "    - type: Gravity", "      enabled: true", *(["      inherent: true"] if inherent_gravity else []), "    - type: DecalGrid", *decal_lines(decals), "    - type: OccluderTree",
            "    - type: Shuttle", "    - type: RadiationGridResistance", "    - type: GridAtmosphere", "      version: 2", *atmosphere_lines(tiles, vacuum),
            "    - type: GasTileOverlay", "    - type: SpreaderGrid", "    - type: GridPathfinding", "    - type: NavMap",
            *(["    - type: BecomesStation", f"      id: {station}"] if station else []), *grid_extra]
    if not grid_only:
        out += [f"  - uid: {map_uid}", "    components:", "    - type: MetaData", "    - type: Transform", "    - type: Map",
                "      mapPaused: True", "    - type: GridTree",
                "    - type: Broadphase", "    - type: OccluderTree", "    - type: LoadedMap"]

    # The engine refuses to start a noRot entity with a rotation.
    no_rotation = load_prototypes()[2]
    # An entry may end with a key, which other entries' extra lines name as {uid:KEY} (device links).
    keys, uid = {}, 3
    for proto in sorted(placed):
        for entry in placed[proto]:
            if len(entry) > 4:
                keys[entry[4]] = uid
            uid += 1
    uid = 3
    for proto in sorted(placed):
        if not placed[proto]:
            continue
        out += [f"- proto: {proto}", "  entities:"]
        for gx, gy, rot, *extra in placed[proto]:
            if proto in no_rotation:
                rot = 0.0
            out += [f"  - uid: {uid}", "    components:", "    - type: Transform"]
            if rot:
                out.append(f"      rot: {rot} rad")
            out += [f"      pos: {gx + 0.5},{gy + 0.5}", f"      parent: {grid_uid}"]
            if extra and extra[0]:
                out += [re.sub(r"\{uid:([^}]+)\}", lambda m: str(keys[m.group(1)]), line) for line in extra[0]]
            uid += 1

    os.makedirs(os.path.dirname(os.path.abspath(dst)), exist_ok=True)
    with open(dst, "w", encoding="utf-8") as f:
        f.write("\n".join(out) + "\n")
    return uid - 3



CABLE_STEP = {1: (0, 1), 2: (0, -1), 4: (1, 0), 8: (-1, 0), 5: (1, 1), 6: (1, -1), 9: (-1, 1), 10: (-1, -1)}


def cable_neighbours(cable, cable_dirs):
    """The cables vg13 joins to `cable` ((x, y, index)): through each end, a cable on the next tile with an end pointing
    back, one on the same tile with the same end, and for diagonal ends the two tiles around the corner (get_connections)."""
    opp = lambda d: ((d & 1) << 1) | ((d & 2) >> 1) | ((d & 4) << 1) | ((d & 8) >> 1)
    x, y, i = cable
    ends = cable_dirs[(x, y)][i]

    def on(tile, end, skip=None):
        for j, pair in enumerate(cable_dirs.get(tile, [])):
            if end in pair and (tile[0], tile[1], j) != skip:
                yield (tile[0], tile[1], j)

    for d in ends:
        if d in CABLE_STEP:  # up/down (multi-z) ends have no neighbour on this level
            dx, dy = CABLE_STEP[d]
            yield from on((x + dx, y + dy), opp(d))
            if d & (d - 1):  # diagonal: the two tiles around the corner
                for part in (d & 3, d & 12):
                    px, py = CABLE_STEP[part]
                    yield from on((x + px, y + py), d ^ (3 if part == d & 3 else 12))
        yield from on((x, y), d, skip=cable)  # same tile, same end (end 0 joins the node cables)


def wire_smes(smes_tiles, terminals, cable_dirs, placed):
    """vg13's SMES wiring, kept as it is: an SMES where vg13 has one and its terminal on the turf beside it, facing it.
    The wires under the terminal charge the SMES and the knot under the SMES is its output, in both games.

    An SMES whose two sides are one network (a bypass) gets no terminal: SS14's power solver cannot run a battery on
    the network it charges from, so that one only gives out what it starts with. Returns a summary."""
    step = {1: (0, 1), 2: (0, -1), 4: (1, 0), 8: (-1, 0)}  # BYOND dir -> grid step (y grows north)

    def flood(starts):
        comp, stack = set(starts), list(starts)
        while stack:
            cur = stack.pop()
            for nb in cable_neighbours(cur, cable_dirs):
                if nb not in comp and (nb[0], nb[1]) not in smes_tiles:
                    comp.add(nb)
                    stack.append(nb)
        return comp

    def at(tile):
        return [(tile[0], tile[1], i) for i in range(len(cable_dirs.get(tile, [])))]

    paired = looped = 0
    for sx, sy in sorted(smes_tiles):
        placed["SMESBasic"].append((sx, sy, 0.0))
        term = next(((tx, ty, d) for tx, ty, d in terminals
                     if (tx + step.get(d, (0, 0))[0], ty + step.get(d, (0, 0))[1]) == (sx, sy)), None)
        if term is None:
            continue
        tt = (term[0], term[1])
        t_side = flood(at(tt))
        out_starts = {nb for c in at((sx, sy)) for nb in cable_neighbours(c, cable_dirs)
                      if (nb[0], nb[1]) not in smes_tiles and (nb[0], nb[1]) != tt}
        if t_side & flood(sorted(out_starts)):
            looped += 1
            continue
        paired += 1
        placed["CableTerminal"].append((term[0], term[1], DIR_ROT.get(term[2], 0.0)))
    return (f"{len(smes_tiles)} SMES, {paired} with a terminal, {looped} bypassed (both sides one network, no terminal); "
            f"{sum(len(v) for v in cable_dirs.values())} cables")


AREA_VARS = ("requires_power", "name", "holomap_color", "holomap_marker", "holomap_filter", "holomap_draw_override")


def area_vars(vg13):
    """vg13's area definitions (code/**.dm): lookup(path, var) gives a var's text, own or inherited, or None."""
    own = collections.defaultdict(dict)
    for f in glob.glob(os.path.join(vg13, "code", "**", "*.dm"), recursive=True):
        current = None
        for line in open(f, encoding="utf-8", errors="replace"):
            if line.startswith("/area"):
                current = line.split("//")[0].strip().rstrip("{").strip()
                continue
            if current and line.strip() and not line[0].isspace():
                current = None
            m = re.match(r"\s+(?:var/)?(\w+)\s*=\s*(.*?)\s*(?://.*)?$", line)
            if current and m and m.group(1) in AREA_VARS:
                own[current][m.group(1)] = m.group(2)

    def lookup(path, var):
        while path.startswith("/area"):
            if var in own.get(path, ()):
                return own[path][var]
            path = path.rsplit("/", 1)[0]
        return None

    return lookup


def unpowered_areas(vg13):
    """vg13 areas with requires_power = 0 (own or inherited; code/game/area): shuttles, pods and the like run without
    an APC."""
    lookup = area_vars(vg13)
    return lambda path: lookup(path, "requires_power") not in ("0", "FALSE", "null")


# vg13 __DEFINES/setup.dm.
HOLOMAP_COLORS = {
    "HOLOMAP_AREACOLOR_COMMAND": "#447FC299", "HOLOMAP_AREACOLOR_SECURITY": "#AE121299",
    "HOLOMAP_AREACOLOR_MEDICAL": "#35803099", "HOLOMAP_AREACOLOR_SCIENCE": "#A154A699",
    "HOLOMAP_AREACOLOR_ENGINEERING": "#F1C23199", "HOLOMAP_AREACOLOR_CARGO": "#E06F0099",
    "HOLOMAP_AREACOLOR_HALLWAYS": "#FFFFFF66", "HOLOMAP_AREACOLOR_ARRIVALS": "#0000FFCC",
    "HOLOMAP_AREACOLOR_ESCAPE": "#FF0000CC",
}
HOLOMAP_DRAW = {"HOLOMAP_DRAW_FULL": "Full", "HOLOMAP_DRAW_EMPTY": "Empty", "HOLOMAP_DRAW_PATH": "Path"}
HOLOMAP_FILTERS = {"HOLOMAP_FILTER_STATIONMAP": "Station", "HOLOMAP_FILTER_STATIONMAP_STRATEGIC": "Strategic",
                   "HOLOMAP_FILTER_TAXI": "Taxi"}


def area_map_lines(vg13, areas, origin, size):
    """The grid's VgAreaMap component: vg13's areas (name and holomap settings) and which one each tile is in, as runs
    of "index*count" row by row from the grid's (0, 0). origin is the vg13 turf of that tile."""
    lookup = area_vars(vg13)
    paths = ["/area"] + sorted(set(areas.values()) - {"/area"})
    index = {p: i for i, p in enumerate(paths)}
    out = ["    - type: VgAreaMap", f"      origin: {origin[0]},{origin[1]}", f"      width: {size[0]}", "      areas:"]
    for p in paths:
        name = (lookup(p, "name") or '"Space"').strip('"').replace("\\improper ", "").replace("\\improper", "")
        out += [f"      - path: {p}", f"        name: {json.dumps(name)}"]
        color = HOLOMAP_COLORS.get(lookup(p, "holomap_color") or "")
        if color:
            out.append(f'        holomapColor: "{color}"')
        marker = lookup(p, "holomap_marker")
        if marker and marker != "null":
            out.append(f"        holomapMarker: {marker}")
            filters = [n for k, n in HOLOMAP_FILTERS.items()
                       if k in re.split(r"\W+", lookup(p, "holomap_filter") or "")]
            if filters:
                out.append(f"        holomapFilters: [{', '.join(filters)}]")
        draw = HOLOMAP_DRAW.get(lookup(p, "holomap_draw_override") or "")
        if draw:
            out.append(f"        holomapDraw: {draw}")
    runs, last, n = [], None, 0
    for gy in range(size[1]):
        for gx in range(size[0]):
            i = index[areas.get((gx, gy), "/area")]
            if i == last:
                n += 1
                continue
            if last is not None:
                runs.append(f"{last}*{n}")
            last, n = i, 1
    runs.append(f"{last}*{n}")
    out.append("      tiles: " + json.dumps(" ".join(runs)))
    return out


# vg13 grille_window_spawner.dm: the grille puts a window (window_path) on each side whose neighbour, in the same area,
# has no grille, and the /full ones a full window (full_path) too. Expanded here into the grille and its windows.
WINDOW_SPAWNERS = {
    "/obj/structure/grille/window_spawner": ("/obj/structure/window", None),
    "/obj/structure/grille/window_spawner/full": ("/obj/structure/window", "/obj/structure/window/full"),
    "/obj/structure/grille/window_spawner/reinforced": ("/obj/structure/window/reinforced", None),
    "/obj/structure/grille/window_spawner/reinforced/tinted": ("/obj/structure/window/reinforced/tinted", None),
    "/obj/structure/grille/window_spawner/reinforced/full": ("/obj/structure/window/reinforced", "/obj/structure/window/full/reinforced"),
    "/obj/structure/grille/window_spawner/plasma": ("/obj/structure/window/plasma", None),
    "/obj/structure/grille/window_spawner/plasma/full": ("/obj/structure/window/plasma", "/obj/structure/window/full/plasma"),
    "/obj/structure/grille/window_spawner/reinforced_plasma": ("/obj/structure/window/reinforced/plasma", None),
    "/obj/structure/grille/window_spawner/reinforced_plasma/full": ("/obj/structure/window/reinforced/plasma", "/obj/structure/window/full/reinforced/plasma"),
}


def expand_window_spawners(defs, level, x, y, key):
    """The cell's atoms, with vg13 window spawners turned into a grille and the windows they make."""
    atoms = defs[key]
    if not any(a.path in WINDOW_SPAWNERS for a in atoms):
        return atoms

    def area(k):
        return next((a.path for a in defs[k] if a.path.startswith("/area")), None)

    out = []
    for a in atoms:
        spawn = WINDOW_SPAWNERS.get(a.path)
        if spawn is None:
            out.append(a)
            continue
        window, full = spawn
        out.append(dmm.Atom("/obj/structure/grille", {}))
        if full:
            out.append(dmm.Atom(full, {}))
        for d, (dx, dy) in ((1, (0, 1)), (2, (0, -1)), (4, (1, 0)), (8, (-1, 0))):
            there = level.get((x + dx, y + dy))
            if there is not None and area(there) == area(key) and any(b.path.startswith("/obj/structure/grille") for b in defs[there]):
                continue
            out.append(dmm.Atom(window, {"dir": str(d)}))
    return out


def convert(src, dst, z, margin, rules, rig_power=False, station=None, area=None, zlevel=False):
    defs, cells = dmm.parse(src)
    level = {(x, y): k for (x, y, zz), k in cells.items() if zz == z}
    if area:
        # One area cut out as a grid of its own: a shuttle (--area /area/shuttle/supply --z 2).
        level = {p: k for p, k in level.items() if any(a.path == area for a in defs[k])}
        margin = 0
    if not level:
        sys.exit(f"no cells on z={z}" + (f" in {area}" if area else ""))

    # Crop to everything that is not plain space.
    def interesting(key):
        for a in defs[key]:
            if a.path.startswith("/turf") and a.path != "/turf/space":
                return True
        return False

    pts = [p for p, k in level.items() if interesting(k)]
    x0, x1 = min(p[0] for p in pts) - margin, max(p[0] for p in pts) + margin
    y0, y1 = min(p[1] for p in pts) - margin, max(p[1] for p in pts) + margin
    if zlevel:
        # The whole z-level, as BYOND has it: every square a turf, space included (VgSpace).
        x0, x1 = min(p[0] for p in level), max(p[0] for p in level)
        y0, y1 = min(p[1] for p in level), max(p[1] for p in level)

    tilemap = {"Space": 0}
    tiles = {}
    placed = collections.defaultdict(list)  # proto -> [(x, y, rot)]
    unmapped = collections.Counter()
    lattice = []
    vacuum = set()  # vg13 airless turfs: floor without air
    areas = {}  # tile -> area path
    walls = set()
    apc_tiles = set()
    cables = set()
    pipe_tiles = set()
    pipe_conflicts = 0
    smes_tiles = set()
    docks = []  # (x, y, proto, rot)
    terminals = []  # (x, y, vg13 dir): the dir points at the machine the terminal feeds
    cable_dirs = collections.defaultdict(list)
    belts = collections.defaultdict(list)  # vg13 conveyor id_tag -> uid keys of its belts
    conveyor_keys = []
    switches = []  # (x, y, id_tag, convdir, extra)
    run_doors = []  # (proto, index in placed[proto]): turned to lie along their run once everything is placed

    vg13 = os.path.dirname(os.path.dirname(os.path.abspath(src)))
    looks = vg_look.Looks(vg13, prefixes=vg_look.Looks.PREFIXES + ("/obj/machinery/atmospherics",))
    defines = DmDefines(vg13)
    floors_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "floors.json")
    floors = json.load(open(floors_path, encoding="utf-8")) if os.path.exists(floors_path) else {}
    decor_path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "decor.json")
    decor = json.load(open(decor_path, encoding="utf-8")) if os.path.exists(decor_path) else {}
    decals = []  # (x, y, decal id, color, cleanable, z index)
    plain_floors = collections.Counter()  # floors left as the SS14 tile: no vg13 picture for their look

    def tile_id(name):
        if name not in tilemap:
            tilemap[name] = len(tilemap)
        return tilemap[name]

    for (x, y), key in level.items():
        if not (x0 <= x <= x1 and y0 <= y <= y1):
            continue
        gx, gy = x - x0, y - y0
        tile_area = next((a.path for a in defs[key] if a.path.startswith("/area")), "")
        for a in expand_window_spawners(defs, level, x, y, key):
            if a.path.startswith("/turf"):
                rule = rules.tile(a.path)
                if rule is None:
                    unmapped[a.path] += 1
                    continue
                name = rule["tile"]
                if vg_look.wants_look(a.path, rule):
                    # vg13's picture for this turf's icon_state and dir, as a tile of that kind (gen_floors.py).
                    look = looks.look(a)
                    name = floors.get(vg_look.floor_key(rule, look), name) if look else name
                    if name == rule["tile"]:
                        plain_floors[(a.path, look[1] if look else "")] += 1
                tiles[(gx, gy)] = tile_id(name)
                if "airless" in a.path or a.path.endswith("/vacuum"):
                    vacuum.add((gx, gy))
                if "proto" in rule:
                    walls.add((gx, gy))
                    placed[rule["proto"]].append((gx, gy, 0.0))
                if "also" in rule:
                    # Something that comes with the turf, such as what makes deep water impassable.
                    placed[rule["also"]].append((gx, gy, 0.0))
            elif a.path.startswith("/area"):
                areas[(gx, gy)] = a.path
            else:
                rule = rules.atom(a.path)
                if rule is None:
                    unmapped[a.path] += 1
                    continue
                if "dock" in rule:
                    # A docking port on an airlock: SS14's docking airlock replaces it, facing the port's dir.
                    docks.append((gx, gy, rule["dock"], DIR_ROT.get(dir_of(a), 0.0)))
                    continue
                if "names" in rule:
                    # Landmarks say what they are by name (a job's start, latejoin, the observer start).
                    name = a.vars.get("name", "").strip('"')
                    proto = rule["names"].get(name)
                    if proto is None:
                        unmapped[f"{a.path} {name}"] += 1
                    else:
                        placed[proto].append((gx, gy, 0.0))
                    continue
                if rule.get("drop"):
                    continue
                if rule.get("decal"):
                    # Drawn on the floor (vg13's warning stripes add themselves to the turf): an SS14 decal.
                    look = looks.look(a)
                    pid = decor.get("decals", {}).get("|".join((look[0], look[1], str(look[2])))) if look else None
                    if pid is None:
                        unmapped[f"{a.path} {look[1] if look else ''}".strip()] += 1
                        continue
                    try:
                        px, py = int(looks.var(a, "pixel_x", 0)), int(looks.var(a, "pixel_y", 0))
                        alpha = max(0, min(255, int(looks.var(a, "alpha", 255))))
                    except ValueError:
                        px, py, alpha = 0, 0, 255
                    color = looks.var(a, "color", "") or ""
                    color = color.upper() if re.fullmatch(r"#[0-9a-fA-F]{6}", color) else "#FFFFFF"
                    decals.append((gx + px / 32, gy + py / 32, pid, f"{color}{alpha:02X}", bool(rule.get("cleanable")),
                                   1 if rule.get("cleanable") else 0))
                    continue
                if rule.get("poster") or rule.get("sign"):
                    if rule.get("poster"):
                        # A vg13 poster picks its design when it is made, whatever the map shows.
                        proto, rot = rule["poster"], 0.0
                    else:
                        look = looks.look(a)
                        sign = decor.get("signs", {}).get("|".join((a.path, look[0], look[1]))) if look else None
                        if sign is None:
                            unmapped[a.path] += 1
                            continue
                        proto, rot = sign["proto"], DIR_ROT.get(dir_of(a), 0.0) if sign["dirs"] > 1 else 0.0
                    extra = pixel_offset(a, rule)
                    meta = [f"      {k}: " + json.dumps(vg_text(a.vars[v]))
                            for k, v in (("name", "name"), ("desc", "desc")) if a.vars.get(v) and not rule.get("poster")]
                    if meta:
                        extra += ["    - type: MetaData", *meta]
                    placed[proto].append((gx, gy, rot, extra))
                    continue
                if "conveyor" in rule:
                    tag = a.vars.get("id_tag", "").strip('"')
                    if rule["conveyor"] == "switch":
                        convdir = int(a.vars.get("convdir", "1" if "/oneway" in a.path else "0"))
                        switches.append((gx, gy, tag, convdir, pixel_offset(a, rule)))
                    else:
                        key = f"conveyor{len(conveyor_keys)}"
                        conveyor_keys.append(key)
                        belts[tag].append(key)
                        placed[rule["proto"]].append((gx, gy, DIR_ROT[conveyor_forward(a)], [], key))
                    continue
                if "tile" in rule:
                    # Lattice and the like are tiles in SS14; they only apply over bare space.
                    lattice.append((gx, gy, rule["tile"]))
                    continue
                if "under" in rule:
                    # An object vg13 stands on bare space: a clear tile for it to anchor to (still space to atmos).
                    lattice.append((gx, gy, rule["under"]))
                if "disposal" in rule:
                    placed[disposal_proto(rule["disposal"], a)].append((gx, gy, DIR_ROT.get(dir_of(a), 0.0)))
                    continue
                if rule.get("cable"):
                    # vg13's wire with its own two ends (the icon_state is "d1-d2") and colour.
                    m = re.fullmatch(r"(\d+)-(\d+)", looks.var(a, "icon_state", "0-1") or "")
                    d1, d2 = (int(m[1]), int(m[2])) if m else (0, 1)
                    cable_dirs[(gx, gy)].append((d1, d2))
                    color = looks.var(a, "color", "#FF0000") or "#FF0000"
                    extra = ["    - type: VgCable", f"      d1: {d1}", f"      d2: {d2}"]
                    if color.upper() != "#FF0000" and re.fullmatch(r"#[0-9a-fA-F]{6}", color):
                        extra.append(f"      color: '{color.upper()}'")
                    placed[rule["cable"]].append((gx, gy, 0.0, extra))
                    cables.add((gx, gy))
                    continue
                if "atmos" in rule:
                    proto, rot, extra = atmos_entity(rule, a, looks, defines)
                    if proto.startswith("VgAtmosPipe") or proto.startswith("VgAtmosHeat"):
                        pipe_tiles.add((gx, gy))
                    placed[proto].append((gx, gy, rot, extra) if extra else (gx, gy, rot))
                    continue
                if "pipe" in rule:
                    if (gx, gy) in pipe_tiles and rule["pipe"] != "unary":
                        # vg13 stacks pipes on a tile in different layers; SS14 has none and would join them.
                        pipe_conflicts += 1
                        continue
                    proto, rot = pipe_proto(pipe_mask(rule["pipe"], dir_of(a)))
                    if rule["pipe"] != "unary":
                        pipe_tiles.add((gx, gy))
                    color = ["    - type: AtmosPipeColor", f"      color: '{rule['color']}'"] if "color" in rule else None
                    placed[proto].append((gx, gy, rot, color) if color else (gx, gy, rot))
                    continue
                rot = DIR_ROT.get(dir_of(a, rule), 0.0) if rule.get("rot") == "dir" else                     DIR8_ROT.get(dir_of(a, rule), 0.0) if rule.get("rot") == "dir8" else 0.0
                if rule.get("apc"):
                    apc_tiles.add((gx, gy))
                if rule.get("smes"):
                    smes_tiles.add((gx, gy))
                    continue
                if rule.get("terminal"):
                    terminals.append((gx, gy, dir_of(a)))
                    continue
                proto = rule["proto"]
                if "states" in rule:
                    # A variant picked by the map's icon_state (or base_state): a windoor's hinge side.
                    var = (a.vars.get("base_state") or a.vars.get("icon_state") or "").strip('"')
                    proto = rule["states"].get(var, proto)
                if "open" in rule and var_flag_value(a, "density") is False:
                    # Mapped open (density = 0): the open variant.
                    proto = rule["open"]
                extra = (device_state(rule, a) or []) + pixel_offset(a, rule)
                if rule.get("iconstate") and a.vars.get("icon_state"):
                    # `iconstate: true`: the map's icon_state is the sprite's state (a shuttle window's piece).
                    extra += ["    - type: Sprite", "      state: " + json.dumps(a.vars["icon_state"].strip().strip('"'))]
                if rule.get("paint") and a.vars.get("icon_state"):
                    # `paint: true`: a painting's picture is its icon_state.
                    extra += ["    - type: VgPainting", "      paint: " + json.dumps(a.vars["icon_state"].strip().strip('"'))]
                if rule.get("name") and a.vars.get("name"):
                    # `name: true` keeps the name vg13's map gives it ("Confession Booth").
                    extra += ["    - type: MetaData", "      name: " + json.dumps(a.vars["name"].strip().strip('"'))]
                if a.path.startswith("/obj/machinery/door/airlock") and "id_tag" not in rule:
                    # vg13 airlocks keep their id_tag (access controllers find them by it) and start bolted when
                    # mapped locked.
                    tag = a.vars.get("id_tag", "").strip().strip('"')
                    if tag:
                        extra += ["    - type: VgIdTag", f"      idTag: {json.dumps(tag)}"]
                    if var_flag_value(a, "locked"):
                        extra += ["    - type: DoorBolt", "      boltsDown: true"]
                if "fields" in rule:
                    # `fields: {Component: {yamlField: dmVar}}` copies vg13 vars the map sets (a requests console's
                    # department). Text stays text; numbers stay numbers.
                    for comp, fields in rule["fields"].items():
                        lines = []
                        for field, var in fields.items():
                            # A `?` in front marks a vg13 boolean (1/0) for a bool field.
                            flag = var.startswith("?")
                            v = a.vars.get(var.lstrip("?"))
                            if v is None:
                                continue
                            v = v.strip()
                            if flag:
                                lines.append(f"      {field}: " + ("false" if v in ("0", "null", "FALSE") else "true"))
                                continue
                            lines.append(f"      {field}: " + (json.dumps(v.strip('"')) if v.startswith('"') else v))
                        if lines:
                            extra += ["    - type: " + comp] + lines
                if rule.get("gas_sensor"):
                    # `gas_sensor: true`: vg13 air sensors report pressure and temperature, plus what the map adds.
                    metrics = re.findall(r'"([^"]*)"', a.vars.get("metrics_monitored", ""))
                    extra += ["    - type: VgGasSensor"] + (["      metrics: " + json.dumps(metrics)] if metrics else [])
                if rule.get("air_control"):
                    # `air_control: true`: a vg13 air control console's sensors (id_tag = name) and tank devices.
                    lines = []
                    sensors = re.findall(r'"([^"]*)"\s*=\s*"([^"]*)"', a.vars.get("sensors", ""))
                    if sensors:
                        lines.append("      sensors:")
                        for tag, name in sensors:
                            lines += [f"      - tag: {json.dumps(tag)}", f"        name: {json.dumps(name)}"]
                    for field, var in (("inputTag", "input_tag"), ("outputTag", "output_tag")):
                        v = a.vars.get(var, "").strip().strip('"')
                        if v:
                            lines.append(f"      {field}: {json.dumps(v)}")
                    if lines:
                        extra += ["    - type: VgAirControl"] + lines
                if rule.get("vent_off"):
                    # `vent_off: true`: vg13 vents start off unless the map turns them on (dual-port airlock vents).
                    extra += ["    - type: GasVentPump", f"      enabled: {str(var_flag(a, 'on')).lower()}"]
                if rule.get("access") or a.path.startswith(("/obj/machinery/door/airlock", "/obj/machinery/door/window")):
                    # `access: true` copies vg13's req_access_txt / req_one_access_txt; airlocks and windoors always do.
                    extra += access_reader(a) or []
                    side = a.vars.get("req_access_dir", "").strip()
                    if side.isdigit() and int(side):
                        # req_access_dir (a BYOND dir bitfield): access is only checked from those sides.
                        flags = [name for bit, name in ((1, "North"), (2, "South"), (4, "East"), (8, "West")) if int(side) & bit]
                        extra += ["    - type: VgAccessDir", "      dir: " + ", ".join(flags)]
                        if a.vars.get("access_not_dir", "").strip() in ("0", "FALSE"):
                            extra.append("      notDir: false")
                if "area_tag" in rule:
                    # `area_tag: Component` tags it with its vg13 area, for things vg13 links by area (morgue signs).
                    extra += ["    - type: " + rule["area_tag"], f"      idTag: {json.dumps(tile_area)}"]
                if rule.get("rot") == "run":
                    run_doors.append((proto, len(placed[proto])))
                placed[proto].append((gx, gy, rot, extra) if extra else (gx, gy, rot))

    # `rot: run`: a blast door's halves meet across the run it closes (walls, windows, grilles and doors on either side),
    # so one in a north-south run is turned a quarter.
    solid = set(walls)
    for proto, entries in placed.items():
        if any(k in proto for k in ("Grille", "Window", "BlastDoor", "Shutters", "Airlock", "Windoor")):
            solid.update((e[0], e[1]) for e in entries)
    for proto, i in run_doors:
        e = placed[proto][i]
        x, y = e[0], e[1]
        ns = ((x, y + 1) in solid) + ((x, y - 1) in solid)
        ew = ((x + 1, y) in solid) + ((x - 1, y) in solid)
        if ns > ew:
            placed[proto][i] = (x, y, math.pi / 2, *e[3:])

    for gx, gy, tag, convdir, extra in switches:
        placed["TwoWayLever"].append((gx, gy, 0.0, extra + (switch_links(belts[tag], convdir) if belts[tag] else [])))
    print(f"{len(conveyor_keys)} conveyor belts, {len(switches)} switches")
    for dx, dy, proto, rot in docks:
        for other in placed:
            if "Airlock" in other:
                placed[other] = [e for e in placed[other] if (e[0], e[1]) != (dx, dy)]
        placed[proto].append((dx, dy, rot))
    print(f"{len(docks)} docks")
    # vg13's power as it is (the decision in docs/_VG/port-decisions.md): its one kind of cable with its own ends,
    # SMES and terminals where the map has them, and no cable from an APC to its machines (an APC powers its area).
    print(wire_smes(smes_tiles, terminals, cable_dirs, placed))
    if rig_power:
        # Development: a debug generator on each SMES, on the knot it gives out through, so the station has power
        # without the engine.
        placed["DebugGenerator"] = [(x, y, 0.0) for x, y in sorted(smes_tiles)]
        print(f"rigged power: {len(smes_tiles)} debug generators")
    apc_areas = {areas[t] for t in apc_tiles if t in areas}
    powered = load_prototypes()[3]
    in_area = sum(1 for proto in placed if proto in powered for e in placed[proto]
                  if areas.get((e[0], e[1])) in apc_areas)
    print(f"{in_area} of {sum(len(placed[p]) for p in placed if p in powered)} powered machines are in an area with an APC")
    # vg13 areas that need no power (shuttles, pods): their machines need none either.
    requires = unpowered_areas(os.path.join(os.path.dirname(os.path.abspath(src)), ".."))
    free = 0
    for proto in list(placed):
        if proto not in powered:
            continue
        entries = []
        for e in placed[proto]:
            if not requires(areas.get((e[0], e[1]), "/area")):
                extra = list(e[3]) if len(e) > 3 and e[3] else []
                e = (e[0], e[1], e[2], extra + ["    - type: ApcPowerReceiver", "      needsPower: false"]) + tuple(e[4:])
                free += 1
            entries.append(e)
        placed[proto] = entries
    print(f"{free} machines in vg13 areas that need no power")

    # Anything else vg13 stands on bare space (a shuttle cut out as its own grid: its nozzles and corner walls) gets a
    # space tile to anchor to: RT anchors only to a tile, and off one it would float off the grid. On a whole z-level
    # every square is a tile already.
    on_space = collections.Counter()
    covered = {(gx, gy) for gx, gy, _ in lattice}
    for proto, entries in placed.items():
        for e in entries:
            if not zlevel and tiles.get((e[0], e[1]), 0) == 0 and (e[0], e[1]) not in covered:
                lattice.append((e[0], e[1], "VgSpace"))
                covered.add((e[0], e[1]))
                on_space[proto] += 1
    if on_space:
        print(f"{sum(on_space.values())} things on bare space given a space tile: "
              + ", ".join(f"{p} x{n}" for p, n in on_space.most_common(8)))

    for gx, gy, name in lattice:
        if tiles.get((gx, gy), 0) == 0:
            tiles[(gx, gy)] = tile_id(name)
            vacuum.add((gx, gy))

    if zlevel:
        space = tile_id("VgSpace")
        filled = 0
        for gx in range(x1 - x0 + 1):
            for gy in range(y1 - y0 + 1):
                if tiles.get((gx, gy), 0) == 0:
                    tiles[(gx, gy)] = space
                    vacuum.add((gx, gy))
                    filled += 1
        print(f"{filled} squares of space")

    # vg13 has gravity per area, not from a generator, so a station grid gets gravity of its own.
    # vg13's areas, for the grid to know them by (holomap, "Current Location").
    vg13 = os.path.join(os.path.dirname(os.path.abspath(src)), "..")
    area_lines = area_map_lines(vg13, areas, (x0, y0), (x1 - x0 + 1, y1 - y0 + 1))
    entities = write_map(dst, tilemap, tiles, placed, station=station, inherent_gravity=station is not None or bool(area),
                         vacuum=vacuum, grid_extra=area_lines + (["    - type: VgZLevel"] if zlevel else []),
                         decals=decals, grid_only=bool(area))

    # SS14 splits a grid into pieces that touch only at corners; report them, since cables and pipes do not cross.
    todo = {t for t, i in tiles.items() if i != 0}
    sizes = []
    while todo:
        stack, n = [todo.pop()], 0
        while stack:
            cx, cy = stack.pop()
            n += 1
            for nb in ((cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1)):
                if nb in todo:
                    todo.remove(nb)
                    stack.append(nb)
        sizes.append(n)
    sizes.sort(reverse=True)
    print(f"{len(sizes)} separate pieces of floor; largest {sizes[:5]}, {sum(1 for n in sizes if n < 10)} under 10 tiles")

    if plain_floors:
        print(f"{sum(plain_floors.values())} floors of {len(plain_floors)} looks have no vg13 tile (run gen_floors.py?): "
              + ", ".join(f"{p} {s!r} x{n}" for (p, s), n in plain_floors.most_common(8)))
    print(f"{len(decals)} decals")
    report = os.path.splitext(dst)[0] + ".unmapped.txt"
    with open(report, "w", encoding="utf-8") as f:
        for path, n in unmapped.most_common():
            f.write(f"{n}\t{path}\n")
    print(f"{dst}: {len(tiles)} tiles, {entities} entities, {sum(unmapped.values())} dropped atoms of "
          f"{len(unmapped)} types (see {report}); {len(cables)} cable tiles, {len(apc_areas)} powered areas, "
          f"{len(pipe_tiles)} pipe tiles, {pipe_conflicts} stacked pipes dropped")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("src", nargs="?")
    ap.add_argument("dst", nargs="?")
    ap.add_argument("--z", type=int, default=1)
    ap.add_argument("--margin", type=int, default=3)
    ap.add_argument("--mapping", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "mapping.yml"))
    ap.add_argument("--check", action="store_true", help="validate mapping.yml against the prototypes and exit")
    ap.add_argument("--rig-power", action="store_true",
                    help="development: a debug generator on each SMES, so the station is powered without the engine")
    ap.add_argument("--station", help="make the grid this station (the gameMap's station id), with inherent gravity")
    ap.add_argument("--zlevel", action="store_true",
                    help="the whole z-level as one grid, space as VgSpace tiles (a station's level, as BYOND has it)")
    ap.add_argument("--area", help="convert only this vg13 area, as a lone grid (a shuttle), e.g. /area/shuttle/supply")
    args = ap.parse_args()

    rules = Rules(args.mapping)
    bad = rules.check()
    for b in bad:
        print("mapping:", b)
    if args.check:
        sys.exit(1 if bad else 0)
    if bad:
        sys.exit("fix mapping.yml first")
    if not args.src or not args.dst:
        ap.error("src and dst are required")
    # The map's own checkout (<vg13>/maps/x.dmm) says what its access numbers are.
    global ACCESS_LEVELS
    vg13 = os.path.dirname(os.path.dirname(os.path.abspath(args.src)))
    if os.path.exists(os.path.join(vg13, "code/modules/jobs/access.dm")):
        sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "access"))
        import vg_access
        ACCESS_LEVELS = vg_access.load(vg13)
    else:
        print("no code/modules/jobs/access.dm beside the map: doors get no access", file=sys.stderr)
    convert(args.src, args.dst, args.z, args.margin, rules, args.rig_power, args.station, args.area, args.zlevel)


if __name__ == "__main__":
    main()
