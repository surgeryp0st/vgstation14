#!/usr/bin/env python3
"""vg13's exosuit assembly (code/modules/mecha/mecha_construction_chassis.dm and mecha_construction_paths.dm) as
vgBuild prototypes, one per chassis: the parts that go on the chassis in any order, then each stage's step forward and
back, as vg13's /datum/construction/reversible/mecha lists them.

    python3 Tools/_VG/robotics/gen_mech_build.py ../vgstation13

Writes Resources/Prototypes/_VG/Construction/mech_build.yml and Resources/Locale/en-US/_VG/construction/mech_build.ftl
(don't edit them) and the sprites into Resources/Textures/_VG/mecha/mech_construct.rsi and mech_construction.rsi. Run
gen_robot_parts.py after it: a chassis with a build here becomes a VgMechaChassisBase with a VgBuild component.
A build that needs something we don't have (the Roswell's alien parts) is left out, with a line saying what.
"""
import json
import os
import re
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, os.path.join(HERE, '..'))
sys.path.insert(0, os.path.join(HERE, '..', 'research'))
import dmi2rsi  # noqa: E402
import vg_research  # noqa: E402

OUT = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Construction', 'mech_build.yml')
FTL = os.path.join(ROOT, 'Resources', 'Locale', 'en-US', '_VG', 'construction', 'mech_build.ftl')
TEXTURES = os.path.join(ROOT, 'Resources', 'Textures', '_VG', 'mecha')
ITEMS = os.path.join(ROOT, 'Tools', '_VG', 'items', 'items.yml')

TOOLS = {'is_screwdriver': 'Screwing', 'is_wrench': 'Anchoring', 'is_wirecutter': 'Cutting',
         '/obj/item/tool/crowbar': 'Prying', '/obj/item/tool/weldingtool': 'Welding'}
STACKS = {'/obj/item/stack/sheet/metal': 'Steel', '/obj/item/stack/sheet/plasteel': 'Plasteel',
          '/obj/item/stack/rods': 'MetalRod', '/obj/item/stack/cable_coil': 'Cable'}
# Items items.yml doesn't name.
EXTRA_ITEMS = {'/obj/item/clothing/suit/fire': 'ClothingOuterSuitFire',
               '/obj/item/weapon/stock_parts/scanning_module/adv': 'VgScanningModuleAdv',
               '/obj/item/weapon/stock_parts/capacitor/adv': 'VgCapacitorAdv',
               # The built Marauder: vg13's only difference is that it comes without the equipment, which we don't
               # give the Marauder yet either.
               '/obj/mecha/combat/marauder/series': 'VgMechCombatMarauder'}
# vg13 construct_sound(): a circuit board, cable, and the honker's horn (its custom_action()).
SOUND_BOARD = '/Audio/_VG/items/deconstruct.ogg'
SOUND_CABLE = '/Audio/Items/zip.ogg'
SOUND_HORN = '/Audio/Items/bikehorn.ogg'
# /datum/construction/reversible/mecha add_board_keys(): steps.len - N, which is stage N.
BOARD_STAGES = {'mainboard': 4, 'peripherals': 6, 'targeting': 8, 'armor_plates': 17}

TOKEN = re.compile(r'\s*(?:("(?:\\.|[^"\\])*")|(/[\w/]+)|([A-Za-z_]\w*)|(-?\d+(?:\.\d+)?)|(.))', re.S)


def tokens(text):
    pos = 0
    while pos < len(text):
        m = TOKEN.match(text, pos)
        if not m or m.end() == pos:
            break
        pos = m.end()
        s, path, ident, num, punct = m.groups()
        if s is not None:
            yield ('str', s[1:-1].replace('\\"', '"'))
        elif path is not None:
            yield ('path', path)
        elif ident is not None:
            yield ('id', ident)
        elif num is not None:
            yield ('num', float(num))
        elif punct is not None and punct.strip():
            yield ('p', punct)


def parse_value(toks, i):
    """A DM value at toks[i]: list(...) becomes a list of (key or None, value). Returns (value, next index)."""
    kind, v = toks[i]
    if kind == 'id' and v == 'list' and toks[i + 1] == ('p', '('):
        i += 2
        out = []
        while toks[i] != ('p', ')'):
            if toks[i] == ('p', ','):
                i += 1
                continue
            first, i = parse_value(toks, i)
            if toks[i] == ('p', '='):
                value, i = parse_value(toks, i + 1)
                out.append((first, value))
            else:
                out.append((None, first))
        return out, i + 1
    if kind == 'id' and v == 'null':
        return None, i + 1
    return v, i + 1


def as_dict(lst):
    return {k: v for k, v in (lst or []) if k is not None}


def blocks(path):
    """{header line: body text} for each top-level block (type or proc) in a .dm file, comments stripped."""
    out, head, body = {}, None, []
    for line in open(path, encoding='utf-8', errors='replace'):
        line = line.rstrip('\n')
        indent = line[:len(line) - len(line.lstrip())]
        line = indent + vg_research.strip_comment(line.lstrip()) if line.strip() else ''
        if line and not line[0].isspace():
            if head:
                out[head] = out.get(head, '') + '\n'.join(body)
            head, body = line.strip(), []
        elif head:
            body.append(line)
    if head:
        out[head] = out.get(head, '') + '\n'.join(body)
    return out


def own_vars(body):
    """Single-line vars and the steps list of a type's body."""
    out = {}
    toks = list(tokens(body))
    i = 0
    while i < len(toks):
        if toks[i][0] == 'id' and i + 1 < len(toks) and toks[i + 1] == ('p', '=') and \
                (i == 0 or toks[i - 1] != ('p', '/')):
            name = toks[i][1]
            value, i = parse_value(toks, i + 2)
            out[name] = value
            continue
        if toks[i][0] == 'path' and toks[i][1].startswith('/') and i + 1 < len(toks) and toks[i + 1] == ('p', '='):
            # var/x = y arrives as the identifier var and the path /x.
            name = toks[i][1].rsplit('/', 1)[-1]
            value, i = parse_value(toks, i + 2)
            out[name] = value
            continue
        i += 1
    return out


def inherited(types, path, key):
    p = path
    while p:
        if key in types.get(p, {}):
            return types[p][key]
        p = p.rsplit('/', 1)[0] if p.count('/') > 1 else ''
    return None


def fluent(text, user):
    """vg13 fixText(): for the user ("You weld") or everyone else ("Bob welds")."""
    text = ' '.join(text.split())
    for k, (them, you) in {'{s}': ('s', ''), '{es}': ('es', ''), '{ies}': ('ies', 'y')}.items():
        text = text.replace(k, you if user else them)
    text = text.replace('{USER}', 'You' if user else '{ $user }')
    return text.replace('{HOLDER}', '{ THE($holder) }')


def main():
    vg = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, '..', 'vgstation13')
    mecha = os.path.join(vg, 'code', 'modules', 'mecha')
    items = yaml.safe_load(open(ITEMS, encoding='utf-8'))
    items.update(EXTRA_ITEMS)

    paths = blocks(os.path.join(mecha, 'mecha_construction_paths.dm'))
    chassis = blocks(os.path.join(mecha, 'mecha_construction_chassis.dm'))
    datums = {h: own_vars(b) for h, b in paths.items() if '(' not in h}
    chassis_types = {h: own_vars(b) for h, b in chassis.items() if '(' not in h}
    part_types = vg_research.read_blocks(os.path.join(vg, 'code'), '/obj/item/mecha_parts')

    def key_of(key, what):
        """vg13 Co_KEY -> (field, value) of a VgBuildStep, or None if we have no such thing."""
        if key in TOOLS:
            return 'tool', TOOLS[key]
        if key in STACKS:
            return 'stack', STACKS[key]
        if isinstance(key, str) and key in items and items[key]:
            return 'item', items[key]
        print(f'{what}: nothing for {key}')
        return None

    messages, ftl = {}, []

    def message(text):
        if not text:
            return None
        if text not in messages:
            mid = f'vg-build-mech-msg-{len(messages) + 1}'
            messages[text] = mid
            ftl.extend([f'{mid} = {fluent(text, False)}', f'{mid}-self = {fluent(text, True)}'])
        return messages[text]

    def step(raw, what, board_key=None):
        d = as_dict(raw)
        key = board_key if board_key is not None else d.get('Co_KEY')
        k = key_of(key, what)
        if not k:
            return None
        out = {k[0]: k[1]}
        if d.get('Co_AMOUNT'):
            out['amount'] = int(d['Co_AMOUNT'])
        if d.get('Co_DELAY'):
            out['delay'] = d['Co_DELAY'] / 10
        if (m := message(d.get('Co_VIS_MSG'))):
            out['message'] = m
        if (m := message(d.get('Co_START_MSG'))):
            out['startMessage'] = m
        if isinstance(key, str) and key.startswith('/obj/item/weapon/circuitboard'):
            out['sound'] = SOUND_BOARD
        elif key == '/obj/item/stack/cable_coil':
            out['sound'] = SOUND_CABLE
        elif key == '/obj/item/weapon/bikehorn':
            out['sound'] = SOUND_HORN
        return out

    sheets = {'mech_construct': set(), 'mech_construction': set()}
    builds = []
    for head, cvars in sorted(chassis_types.items()):
        name = head.rsplit('/', 1)[-1]
        cid = items.get(f'/obj/item/mecha_parts/chassis/{name}')
        spawn = chassis.get(f'{head}/spawn_result(mob/user as mob)', '')
        datum = re.search(r'new (/datum/construction/reversible/mecha[\w/]*)', spawn)
        if not cid or not datum or not cvars.get('steps'):
            print(f'{head}: no chassis or no construction')
            continue
        datum = datum.group(1)
        what = f'{name} exosuit'
        ok = True
        wanted = {'mech_construct': set(), 'mech_construction': set()}

        parts = []
        for _, raw in cvars['steps']:
            part = as_dict(raw).get('Co_KEY')
            k = key_of(part, what)
            if not k or k[0] != 'item':
                ok = False
                continue
            state = vg_research.inherited(part_types, part, 'icon_state') if part.startswith('/obj/item/mecha_parts') \
                else None
            # Anything else on a chassis (the firefighter's suit) draws as its own "+o" in mech_construct.dmi too.
            state = vg_research.unquote(state) if state else {'/obj/item/clothing/suit/fire': 'firesuit'}.get(part)
            entry = {'id': k[1]}
            if state:
                entry['overlay'] = f'{state}+o'
                wanted['mech_construct'].add(entry['overlay'])
            parts.append(entry)

        steps = inherited(datums, datum, 'steps') or []
        base = inherited(datums, datum, 'base_icon') or ''
        boards = {}
        if paths.get(f'{datum}/add_board_keys()', '').strip() != 'return':
            combat = datum.startswith('/datum/construction/reversible/mecha/combat')
            for var, stage_no in BOARD_STAGES.items():
                v = inherited(datums, datum, var)
                if v and (combat or var in ('mainboard', 'peripherals')):
                    boards[stage_no] = v
        custom = paths.get(f'{datum}/custom_action(index, diff, atom/used_atom, mob/user)', '')
        fixed = re.search(r'icon_state = "(\w+)"', custom)
        initial = re.search(r'icon_state = "([^"]+)"', spawn)

        # The frame's sprite once the parts are in (the honker's chassis keeps its own until the first step, whose
        # honker_chassis is in mech_construct.dmi, and keeps its part overlays).
        sheet = 'mech_construction' if initial else 'mech_construct'
        stages = []
        n = len(steps)
        for s in range(n):
            raw = as_dict(steps[n - 1 - s][1])
            stage = {}
            if s == 0:
                state = initial.group(1) if initial else None
            elif fixed:
                state = fixed.group(1)
            elif custom and 'roswell' in datum:
                state = f'{base}{1 if s > 8 else 0}'
            else:
                state = f'{base}{s}'
            if state:
                stage['state'] = state
                wanted[sheet].add(state)
            if raw.get('Co_DESC'):
                did = f'vg-build-{name}-{s}'
                ftl.append(f'{did} = {" ".join(raw["Co_DESC"].split())}')
                stage['desc'] = did
            if 'Co_NEXTSTEP' in raw:
                st = step(raw['Co_NEXTSTEP'], what, boards.get(s))
                ok &= st is not None
                stage['next'] = st
            if 'Co_BACKSTEP' in raw:
                st = step(raw['Co_BACKSTEP'], what)
                ok &= st is not None
                stage['back'] = st
            stages.append(stage)

        result = items.get(vg_research.unquote(inherited(datums, datum, 'result') or ''))
        if not ok or not result:
            print(f'{what}: left out')
            continue
        for k, v in wanted.items():
            sheets[k] |= v
        build = {'type': 'vgBuild', 'id': cid, 'parts': parts}
        if initial:
            build['sprite'] = '/Textures/_VG/mecha/mech_construction.rsi'
        build.update({'stages': stages, 'result': result, '_path': f'{head} -> {datum}'})
        builds.append(build)

    # Sprites.
    for sheet, wanted in sheets.items():
        out = os.path.join(TEXTURES, f'{sheet}.rsi')
        dmi2rsi.convert(os.path.join(vg, 'icons', 'mecha', f'{sheet}.dmi'), out, sorted(wanted), quiet=True, merge=True)
        have = {st['name'] for st in json.load(open(os.path.join(out, 'meta.json'), encoding='utf-8'))['states']}
        for missing in sorted(wanted - have):
            print(f'{sheet}.dmi has no {missing}')

    lines = ['# vg13\'s exosuit assembly. Generated by Tools/_VG/robotics/gen_mech_build.py; do not edit.', '']
    for b in builds:
        lines.append(f'# vg13 {b.pop("_path")}')
        lines.append(yaml.safe_dump([b], sort_keys=False, allow_unicode=True, width=120).rstrip())
        lines.append('')
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    open(OUT, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines))
    os.makedirs(os.path.dirname(FTL), exist_ok=True)
    open(FTL, 'w', encoding='utf-8', newline='\n').write(
        '# vg13\'s exosuit assembly. Generated by Tools/_VG/robotics/gen_mech_build.py; do not edit.\n\n'
        + '\n'.join(ftl) + '\n')
    print(f'{len(builds)} builds, {len(messages)} messages')


if __name__ == '__main__':
    main()
