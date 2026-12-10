#!/usr/bin/env python3
"""vg13's items on SS14's behaviour: for each row of reskin.yml, a Vg item whose parent is the SS14 item (kept dormant
as SS14<id> by alias_ss14.py), with vg13's name, description and sprites.

    python Tools/_VG/items/gen_reskin.py ../vgstation13 [--only VgId ...]

The new RSI keeps the state names the SS14 item's components ask for, so visualizers, in-hands and worn sprites keep
working: each state is drawn from vg13's sheets where the row (or the defaults below) names a source, and is SS14's
own picture otherwise (reported, so the row can be completed).

A row:
    - vg: /obj/item/weapon/storage/belt/utility   # vg13 type: name, desc, icon, in-hands, worn sprite
      id: VgBeltUtility
      ss14: ClothingBeltUtility                   # becomes an alias of the Vg item
      base: VgPen                                 # instead of ss14: a variant of another row, no alias
      states: { open: "icons/obj/x.dmi:x_open" }  # SS14 state: vg13 sheet:state (or just a state of the item's icon)
      icon: / held: / worn:                        # override the vg13 state used
      drop: [ state, ... ]                        # SS14 states to leave out
      layers: [ ... ]                             # the Sprite's layers, in place of SS14's
      color: "#rrggbb"                            # the Sprite's tint
      item: { ... } / clothing: { ... }           # more fields for the Item / Clothing component (untinted visuals)
      components: [ ... ]                         # more components
      fill: [ id, ... ]                           # what it holds, in place of SS14's fill
      all: false                                  # don't carry the SS14 sheet's unnamed states
      keep: "regex"                               # SS14 states to carry anyway (picked by name at run time)
      same: true                                  # a carried state vg13's sheet has under the same name is vg13's
      name: / desc:                               # override
      map: false                                  # leave items.yml alone (variants are written to it by default)
"""
import json
import os
import re
import shutil
import sys
import tempfile

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, '..'))
import dm_types  # noqa: E402
import dmi2rsi  # noqa: E402
from PIL import Image  # noqa: E402

VG = sys.argv[1]
ONLY = sys.argv[sys.argv.index('--only') + 1:] if '--only' in sys.argv else None
PROTO = os.path.join(ROOT, 'Resources', 'Prototypes')
TEX = os.path.join(ROOT, 'Resources', 'Textures')
NL = chr(10)

# SS14 worn state -> vg13 worn sheets
WORN = {
    'BELT': ['icons/mob/belt.dmi'],
    'BACKPACK': ['icons/mob/back.dmi'],
    'NECK': ['icons/mob/clothing_accessories.dmi', 'icons/mob/ties.dmi'],
    'EYES': ['icons/mob/eyes.dmi'],
    'HAND': ['icons/mob/hands.dmi'],
    'HELMET': ['icons/mob/head.dmi'],
    'MASK': ['icons/mob/mask.dmi'],
    'FEET': ['icons/mob/feet.dmi'],
    'OUTERCLOTHING': ['icons/mob/suit.dmi'],
    'INNERCLOTHING': ['icons/mob/uniform.dmi'],
    'EARS': ['icons/mob/ears.dmi'],
    'SUITSTORAGE': ['icons/mob/belt_mirror.dmi', 'icons/mob/belt.dmi'],
}
for _sheets in WORN.values():
    _sheets.append('icons/mob/clothing_accessories.dmi')
_unused = {
}
HANDS = ['icons/mob/in-hand/left/items_lefthand.dmi', 'icons/mob/in-hand/right/items_righthand.dmi']


class Loader(yaml.SafeLoader):
    pass


def _any(loader, suffix, node):
    if isinstance(node, yaml.MappingNode):
        return loader.construct_mapping(node, deep=True)
    if isinstance(node, yaml.SequenceNode):
        return loader.construct_sequence(node, deep=True)
    return loader.construct_scalar(node)


Loader.add_multi_constructor('!', _any)


def load_entities():
    ents = {}
    for root, _, files in os.walk(PROTO):
        for f in files:
            if not f.endswith('.yml'):
                continue
            text = open(os.path.join(root, f), encoding='utf-8').read()
            if '- type: entity' not in text:
                continue
            for d in yaml.load(text, Loader=Loader) or []:
                if isinstance(d, dict) and d.get('type') == 'entity' and isinstance(d.get('id'), str):
                    ents[d['id']] = d
    return ents


def chain(ents, i, seen=None):
    seen = [] if seen is None else seen
    if i not in ents or i in seen:
        return seen
    seen.append(i)
    p = ents[i].get('parent') or []
    for a in ([p] if isinstance(p, str) else p):
        chain(ents, a, seen)
    return seen


def comps(ents, i):
    """Component type -> fields, the nearest definition winning."""
    out = {}
    for a in reversed(chain(ents, i)):
        for c in ents[a].get('components') or []:
            if isinstance(c, dict) and 'type' in c:
                out.setdefault(c['type'], {}).update(c)
    return out


def strings(o):
    if isinstance(o, str):
        yield o
    elif isinstance(o, dict):
        for k, v in o.items():
            yield str(k)
            yield from strings(v)
    elif isinstance(o, list):
        for v in o:
            yield from strings(v)


_states = {}


def dmi_states(dmi):
    if dmi not in _states:
        try:
            _states[dmi] = set(re.findall('state = "([^"]*)"', Image.open(os.path.join(VG, dmi)).info['Description']))
        except (FileNotFoundError, KeyError):
            _states[dmi] = set()
    return _states[dmi]


def clean(text):
    if text is None:
        return None
    text = re.sub('<[^>]*>', '', text)
    text = re.sub(chr(92) * 2 + '(improper|proper|the|a|an) ?', '', text)
    text = text.replace(chr(92) + '"', '"').replace(chr(92) + "'", "'").replace(chr(92) + 'n', ' ')
    return text.strip()


def quote(text):
    return json.dumps(text, ensure_ascii=False)


def rsi_path(sprite):
    return os.path.join(TEX, sprite.replace('/Textures/', '').strip('/'))


def difference(picture, entry, sheet, plain, tmp):
    """The parts of each frame of `picture` that differ from the first frame of `plain` in `sheet`."""
    base_dir = os.path.join(tmp, 'base.rsi')
    if os.path.isdir(base_dir):
        shutil.rmtree(base_dir)
    dmi2rsi.convert(os.path.join(VG, sheet), base_dir, [plain], quiet=True)
    meta = json.load(open(os.path.join(base_dir, 'meta.json'), encoding='utf-8'))
    base = Image.open(os.path.join(base_dir, meta['states'][0]['name'] + '.png')).convert('RGBA')
    dirs = meta['states'][0].get('directions', 1)
    out = Image.new('RGBA', picture.size)
    cols = picture.size[0] // 32
    for i in range(cols * (picture.size[1] // 32)):
        x, y = (i % cols) * 32, (i // cols) * 32
        # An RSI sheet holds each direction's frames in turn; the plain picture's first frame of that direction.
        frames = len(entry['delays'][0]) if entry.get('delays') else 1
        bframes = len(meta['states'][0]['delays'][0]) if meta['states'][0].get('delays') else 1
        direction = i // frames
        bx = direction * bframes if dirs == entry.get('directions', 1) and direction < dirs else 0
        bcols = base.size[0] // 32
        b = base.crop(((bx % bcols) * 32, (bx // bcols) * 32, (bx % bcols) * 32 + 32, (bx // bcols) * 32 + 32))
        cell = picture.crop((x, y, x + 32, y + 32))
        bp, cp = b.load(), cell.load()
        for py in range(32):
            for px in range(32):
                if cp[px, py] == bp[px, py]:
                    cp[px, py] = (0, 0, 0, 0)
        out.paste(cell, (x, y))
    return out


def main():
    rows = yaml.safe_load(open(os.path.join(HERE, 'reskin.yml'), encoding='utf-8'))
    # vg13's numbers for the tools (gen_tools.py).
    stats_path = os.path.join(HERE, 'tool_stats.yml')
    stats = yaml.safe_load(open(stats_path, encoding='utf-8')) if os.path.exists(stats_path) else {}
    for row in rows:
        if row['id'] in stats:
            row['item'] = {**(row.get('item') or {}), **stats[row['id']]['item']}
            row['components'] = (row.get('components') or []) + stats[row['id']]['components']
    types = dm_types.read_types(os.path.join(VG, 'code'), '/obj/item')
    ents = load_entities()
    by_id = {r['id']: r for r in rows}
    # How many entities draw themselves from each sheet (their own or an inherited one).
    usage, resolved = {}, {}

    def sheet_of(i):
        if i not in resolved:
            resolved[i] = None
            e = ents.get(i)
            if e is not None:
                own = next((comp.get('sprite') for comp in e.get('components') or []
                            if isinstance(comp, dict) and comp.get('type') == 'Sprite' and comp.get('sprite')), None)
                p = e.get('parent') or []
                resolved[i] = own or next((sheet_of(a) for a in ([p] if isinstance(p, str) else p) if sheet_of(a)), None)
        return resolved[i]

    for i, e in ents.items():
        if not e.get('abstract') and sheet_of(i):
            usage[sheet_of(i)] = usage.get(sheet_of(i), 0) + 1
    out_dir = os.path.join(PROTO, '_VG', 'Entities', 'Objects', 'Reskin')
    os.makedirs(out_dir, exist_ok=True)
    tmp = tempfile.mkdtemp()
    protos = {}
    aliases = {}
    mapped = {}
    report = []

    for row in rows:
        path, vid = row['vg'], row['id']
        root = row
        while 'base' in root:
            root = by_id[root['base']]
        ss14 = root['ss14']
        src = 'SS14' + ss14 if 'SS14' + ss14 in ents else ss14
        if src not in ents:
            report.append(f'{vid}: no SS14 entity {ss14}')
            continue
        if 'ss14' in row:
            aliases[ss14] = vid
        elif row.get('map', True):
            mapped[path] = vid
        c = comps(ents, src)
        sprite = c.get('Sprite', {})
        layers = [l for l in sprite.get('layers') or [] if isinstance(l, dict)]
        old = sprite.get('sprite') or next((l['sprite'] for l in layers if l.get('sprite')), None)
        if not old:
            report.append(f'{vid}: {ss14} has no sprite')
            continue
        old_dir = rsi_path(old)
        old_meta = json.load(open(os.path.join(old_dir, 'meta.json'), encoding='utf-8-sig'))
        old_states = {s['name']: s for s in old_meta['states']}

        v = lambda key: dm_types.var(types, path, key)
        icon_dmi = v('icon')
        icon = row.get('icon') or v('icon_state')
        hands = re.findall("'([^']+)'", v('inhand_states') or '') or HANDS
        held = None
        left_dir = 'icons/mob/in-hand/left'
        sheets = [hands] + [[f'{left_dir}/{f}', f'icons/mob/in-hand/right/{f}']
                            for f in sorted(os.listdir(os.path.join(VG, left_dir))) if f.endswith('.dmi')]
        for pair in sheets:
            held = next((h for h in (row.get('held'), v('item_state'), v('icon_state'))
                         if h and all(h in dmi_states(d) for d in pair)), None)
            if held:
                hands = pair
                break

        # Which SS14 states the item needs.
        main_state = layers[0].get('state') if layers else sprite.get('state')
        if 'layers' in root:
            main_state = root['layers'][0]['state']
        named = set(strings(c)) & set(old_states)
        item, clothing = c.get('Item', {}), c.get('Clothing', {})
        need = set(named)
        for prefix, part in ((item.get('heldPrefix'), 'inhand-'), (clothing.get('equippedPrefix'), 'equipped-')):
            for s in old_states:
                if s.startswith((prefix + '-' if prefix else '') + part):
                    need.add(s)
        # Things that change their look pick states by name at run time: keep the whole sheet for those.
        # SS14 children that keep following the alias and pick another state of the same sheet.
        for d, e in ents.items():
            if d == src or not ({ss14, 'SS14' + ss14} & set(chain(ents, d))):
                continue
            for comp in e.get('components') or []:
                if isinstance(comp, dict) and comp.get('type') == 'Sprite' and 'sprite' not in comp:
                    need |= set(strings(comp)) & set(old_states)
        stack_states = set(c.get('Stack', {}).get('layerStates') or [])
        # A sheet of its own is kept whole (states are also picked by name at run time: lit, open, worn up); of a sheet
        # many items share, only what this one names.
        if row.get('all', usage.get(old, 0) <= 3):
            need = set(old_states)
        # States the game picks by name at run time (a paper's stamps).
        if 'keep' in row:
            need |= {s for s in old_states if re.fullmatch(row['keep'], s)}
        if main_state:
            need.add(main_state)
        # vg13's in-hands where SS14 drew nothing in the hand.
        if 'Item' in c and held and item.get('sprite') in (None, old) and not any(s.endswith('inhand-left') for s in need):
            prefix = item.get('heldPrefix')
            need |= {(prefix + '-' if prefix else '') + 'inhand-left', (prefix + '-' if prefix else '') + 'inhand-right'}
        need -= set(row.get('drop') or [])
        if 'layers' in root:
            # The row draws the item its own way: SS14's layers go.
            need -= {l.get('state') for l in layers} - {l.get('state') for l in root['layers']}

        sources = {}
        for s in sorted(need):
            if (s in (main_state, 'icon') or s in stack_states) and icon and icon in dmi_states(icon_dmi):
                sources[s] = (icon_dmi, icon)
            elif row.get('same') and s in dmi_states(icon_dmi):
                sources[s] = (icon_dmi, s)
            elif s.endswith('inhand-left') and held:
                sources[s] = (hands[0], held)
            elif s.endswith('inhand-right') and held:
                sources[s] = (hands[1], held)
            elif 'equipped-' in s:
                slot = s.split('equipped-')[1]
                cands = [row.get('worn'), v('icon_state'), v('item_state')]
                if slot == 'INNERCLOTHING':
                    cands = [row.get('worn'), (v('_color') or '') + '_s', (v('icon_state') or '') + '_s']
                for sheet in WORN.get(slot, []):
                    hit = next((w for w in cands if w and w in dmi_states(sheet)), None)
                    if hit:
                        sources[s] = (sheet, hit)
                        break
        # SS14's per-species versions of a worn sprite vg13 draws: vg13 has one for everybody.
        for s in list(need):
            m = re.match('(.*equipped-[A-Za-z]+)-[a-z]+$', s)
            if m and m.group(1) in sources and s not in sources:
                need.discard(s)
        # Row sources: "sheet:state"; the sheet may be empty (the item's icon sheet), L or R (its in-hand sheets). A
        # "a+b" draws b over a (single frames). A leading ~ keeps only what differs from the item's plain icon (or in-hand): an overlay for SS14's "lit" layers.
        # "-" is an empty picture, for an SS14 overlay vg13 has nothing for.
        diffs, blanks, overlays = {}, set(), {}
        for s, spec in (row.get('states') or {}).items():
            need.add(s)
            sources.pop(s, None)
            if spec == '-':
                blanks.add(s)
                continue
            if '+' in spec:
                spec, over = spec.split('+', 1)
                osheet, _, ostate = over.rpartition(':')
                overlays[s] = (osheet or icon_dmi, ostate)
            diff = spec.startswith('~')
            sheet, _, state = spec.lstrip('~').rpartition(':')
            sheet = {'': icon_dmi, 'L': hands[0], 'R': hands[1]}.get(sheet, sheet)
            sources[s] = (sheet, state)
            if diff:
                diffs[s] = (sheet, held if sheet in hands else icon)

        name = vid[2:].lower()
        rel = f'_VG/obj/reskin/{name}.rsi'
        dest = os.path.join(TEX, rel)
        if ONLY is None or vid in ONLY:
            if os.path.isdir(dest):
                shutil.rmtree(dest)
            os.makedirs(dest)
            states, rights, kept = [], [], []
            for s in sorted(need):
                if s in blanks:
                    Image.new('RGBA', (32, 32)).save(os.path.join(dest, s + '.png'))
                    states.append({'name': s})
                elif s in sources:
                    sheet, state = sources[s]
                    if state not in dmi_states(sheet):
                        report.append(f'{vid}: no state {state} in {sheet} (for {s})')
                        continue
                    one = os.path.join(tmp, 'one.rsi')
                    if os.path.isdir(one):
                        shutil.rmtree(one)
                    dmi2rsi.convert(os.path.join(VG, sheet), one, [state], quiet=True)
                    meta = json.load(open(os.path.join(one, 'meta.json'), encoding='utf-8'))
                    entry = meta['states'][0]
                    picture = Image.open(os.path.join(one, entry['name'] + '.png')).convert('RGBA')
                    if s in diffs:
                        picture = difference(picture, entry, *diffs[s], tmp)
                    if s in overlays:
                        over_dir = os.path.join(tmp, 'over.rsi')
                        if os.path.isdir(over_dir):
                            shutil.rmtree(over_dir)
                        dmi2rsi.convert(os.path.join(VG, overlays[s][0]), over_dir, [overlays[s][1]], quiet=True)
                        over = json.load(open(os.path.join(over_dir, 'meta.json'), encoding='utf-8'))['states'][0]['name']
                        picture.alpha_composite(Image.open(os.path.join(over_dir, over + '.png')).convert('RGBA'))
                    picture.save(os.path.join(dest, s + '.png'))
                    states.append(dict(entry, name=s))
                    if meta['copyright'] not in rights:
                        rights.append(meta['copyright'])
                elif old_meta['size'] == {'x': 32, 'y': 32}:
                    shutil.copy(os.path.join(old_dir, s + '.png'), os.path.join(dest, s + '.png'))
                    states.append(old_states[s])
                    kept.append(s)
                else:
                    report.append(f'{vid}: {s} left out (SS14 size {old_meta["size"]})')
            if kept:
                rights.append(f"{', '.join(kept)}: {old_meta['copyright']}")
                if old_meta['license'] != 'CC-BY-SA-3.0':
                    report.append(f'{vid}: kept SS14 states under {old_meta["license"]}')
                report.append(f'{vid}: SS14\'s {" ".join(kept)}')
            json.dump({'version': 1, 'license': 'CC-BY-SA-3.0', 'copyright': '; '.join(rights),
                       'size': {'x': 32, 'y': 32}, 'states': states},
                      open(os.path.join(dest, 'meta.json'), 'w', encoding='utf-8', newline=NL), indent=2)

        parent = row['base'] if 'base' in row else 'SS14' + ss14
        lines = ['', f'# vg13 {path}', '- type: entity', f'  parent: {parent}', f'  id: {vid}']
        nm, desc = row.get('name') or clean(v('name')), row.get('desc') or clean(v('desc'))
        if nm:
            lines.append(f'  name: {quote(nm)}')
        if desc:
            lines.append(f'  description: {quote(desc)}')
        lines += ['  components:', '  - type: Sprite', f'    sprite: {rel}']
        if 'color' in root:
            lines.append(f'    color: "{root["color"]}"')
        if 'layers' in row:
            lines += ['    layers:'] + ['    ' + l for l in yaml.safe_dump(row['layers'], default_flow_style=False).splitlines()]
        elif any(l.get('sprite') for l in layers):
            report.append(f'{vid}: {ss14} layers name their own sprite')
        # In-hands and worn sprites SS14 keeps in another sheet stay SS14's.
        def more(key):
            fields = {**(root.get(key) or {}), **(row.get(key) or {})}
            return ['    ' + l for l in yaml.safe_dump(fields, default_flow_style=False, sort_keys=False).splitlines()] if fields else []

        if 'Item' in c and item.get('sprite') in (None, old):
            lines += ['  - type: Item', f'    sprite: {rel}'] + more('item')
        elif 'Item' in c:
            report.append(f'{vid}: in-hands stay {item["sprite"]}')
        if 'Clothing' in c and clothing.get('sprite') in (None, old):
            lines += ['  - type: Clothing', f'    sprite: {rel}'] + more('clothing')
        elif 'Clothing' in c:
            report.append(f'{vid}: worn sprite stays {clothing["sprite"]}')
        if 'fill' in row:
            # vg13's contents in place of SS14's (an entity table needs a tag YAML rows can't carry).
            lines += ['  - type: EntityTableContainerFill', '    containers:', '      storagebase: !type:AllSelector',
                      '        children:' + ('' if row['fill'] else ' []')] + [f'        - id: {i}' for i in row['fill']]
        for extra in row.get('components') or []:
            dumped = yaml.safe_dump([extra], default_flow_style=False, sort_keys=False).splitlines()
            lines += ['  ' + l for l in dumped]
        elsewhere = [t for t, f in c.items() if t not in ('Sprite', 'Item', 'Clothing') and old in set(strings(f))]
        if elsewhere:
            report.append(f'{vid}: {old} also named by {" ".join(elsewhere)}')
        protos.setdefault(row.get('file', 'items'), []).extend(lines)

    shutil.rmtree(tmp)
    for name, lines in protos.items():
        head = ['# Generated by Tools/_VG/items/gen_reskin.py from vgstation13 and reskin.yml; edit those, not this.',
                "# vg13's items (name, description, sprites) on the SS14 items that do their job."]
        open(os.path.join(out_dir, name + '.yml'), 'w', encoding='utf-8', newline=NL).write(NL.join(head + lines) + NL)

    # aliases.yml and items.yml follow the table.
    apath = os.path.join(HERE, 'aliases.yml')
    text = open(apath, encoding='utf-8').read()
    have = yaml.safe_load(text)
    add = [f'{k}: {val}' for k, val in aliases.items() if k not in have]
    if add:
        open(apath, 'w', encoding='utf-8', newline=NL).write(text.rstrip(NL) + NL + NL.join(add) + NL)
    ipath = os.path.join(HERE, 'items.yml')
    text = open(ipath, encoding='utf-8').read()
    for path, vid in mapped.items():
        text, n = re.subn('(?m)^' + re.escape(path) + ': .*$', f'{path}: {vid}', text)
        if not n:
            report.append(f'{vid}: {path} is not in items.yml')
    open(ipath, 'w', encoding='utf-8', newline=NL).write(text)

    print(f'{len(rows)} items')
    for r in report:
        print('  ' + r)


if __name__ == '__main__':
    main()
