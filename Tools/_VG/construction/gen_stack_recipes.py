#!/usr/bin/env python3
"""vg13's stack recipes (code/game/objects/items/stacks: metal_recipes, glass_recipes, ...) as vgStackRecipes
prototypes, one per stack type, for VgStackRecipeSystem.

    python3 Tools/_VG/construction/gen_stack_recipes.py ../vgstation13

Writes Resources/Prototypes/_VG/Construction/stack_recipes.yml (don't edit it). A recipe whose result we don't have
yet (no entity in Tools/_VG/items/items.yml or dmm2map's mapping.yml) is left out and listed, so the list fills in as
more of vg13 is ported; run it again then.
"""
import os
import re
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, os.path.join(HERE, '..', 'robotics'))
from gen_mech_build import tokens  # noqa: E402

OUT = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Construction', 'stack_recipes.yml')
ITEMS = os.path.join(ROOT, 'Tools', '_VG', 'items', 'items.yml')
MAPPING = os.path.join(ROOT, 'Tools', '_VG', 'dmm2map', 'mapping.yml')
STACKS_DIR = os.path.join('code', 'game', 'objects', 'items', 'stacks')

# vg13 list -> our stack type. Lists for stacks we don't have (leather, wax, feathers, ...) are left out.
LISTS = {'metal_recipes': 'Steel', 'plasteel_recipes': 'Plasteel', 'wood_recipes': 'WoodPlank',
         'cardboard_recipes': 'Cardboard', 'cloth_recipes_by_hand': 'Cloth', 'brass_recipes': 'Brass',
         'glass_recipes': 'Glass', 'rglass_recipes': 'ReinforcedGlass', 'plasmaglass_recipes': 'PlasmaGlass',
         'plasmarglass_recipes': 'ReinforcedPlasmaGlass', 'diamond_recipes': 'Diamond', 'uranium_recipes': 'Uranium',
         'plasma_recipes': 'Plasma', 'plastic_recipes': 'Plastic', 'gold_recipes': 'Gold', 'silver_recipes': 'Silver',
         'clown_recipes': 'Bananium', 'sandstone_recipes': 'VgSandstone', 'cable_recipes': 'Cable',
         'wax_recipes': 'VgWax', 'sand_recipes': 'SpaceQuartz', 'feather_recipes': ['VgFeatherBrown', 'VgFeatherWhite', 'VgFeatherBlack']}
# Results that depend on the stack: vg13 gives the made thing the stack's colour (wax and feather finish_building).
FEATHER = {'/obj/item/clothing/suit/feathercoat': 'VgClothingOuterFeatherCoat',
           '/obj/item/clothing/suit/feathervest': 'VgClothingOuterFeatherVest',
           '/obj/item/clothing/head/headdress': 'VgClothingHeadFeatherHeaddress',
           '/obj/item/weapon/pillow': 'VgFeatherPillow', '/obj/item/weapon/featherduster': 'VgFeatherDuster',
           '/obj/item/weapon/pen/quill': 'VgFeatherQuill',
           '/obj/item/mounted/frame/wreath/featherwreath': 'VgFeatherWreath',
           '/obj/item/mounted/frame/wreath/dreamcatcher': 'VgFeatherDreamcatcher'}
STACK_RESULTS = {'VgWax': {'/obj/item/candle': 'VgCandleWax'}}
for colour in ('Brown', 'White', 'Black'):
    STACK_RESULTS['VgFeather' + colour] = {path: base + colour for path, base in FEATHER.items()}
# Results items.yml and mapping.yml don't name that have an SS14 counterpart.
EXTRA = {'/obj/item/stack/tile/metal': 'FloorTileItemSteel', '/obj/item/mounted/frame/extinguisher_cabinet': 'VgExtinguisherCabinetFrame', '/obj/item/mounted/frame/apc_frame': 'VgApcFrame', '/obj/item/mounted/frame/alarm_frame': 'VgAirAlarmFrame', '/obj/item/mounted/frame/firealarm': 'VgFireAlarmFrame', '/obj/item/stack/tile/wood': 'FloorTileItemWood',
         '/obj/item/stack/conveyor_assembly': 'ConveyorBeltAssembly',
         '/obj/structure/reagent_dispensers/cauldron': 'VgCauldron',
         '/obj/structure/reagent_dispensers/cauldron/barrel': 'VgMetalBarrel',
         '/obj/structure/reagent_dispensers/cauldron/barrel/wood': 'VgWoodenBarrel',
         '/obj/item/stack/sheet/mineral/sandstone': 'VgSheetSandstone1', '/obj/item/claypot': 'VgClayPot', '/obj/item/weapon/peglimb': 'VgPegLimb',
         '/obj/machinery/portable_atmospherics/hydroponics/soil': 'VgSoil',
         '/obj/machinery/portable_atmospherics/hydroponics/plastic': 'VgHydroponicsTrayPlastic'}
ARGS = ['title', 'result_type', 'req_amount', 'res_amount', 'max_res_amount', 'time', 'one_per_turf', 'on_floor',
        'start_unanchored', 'other_reqs', 'z_up_required', 'z_down_required', 'cargonia_boost']
FIELDS = {'req_amount': 'cost', 'res_amount': 'amount', 'max_res_amount': 'max'}


def read_lists(vg):
    """{list name: token list of its `list(...)`}."""
    out = {}
    for root, _, files in os.walk(os.path.join(vg, STACKS_DIR)):
        for f in sorted(files):
            if not f.endswith('.dm'):
                continue
            text = open(os.path.join(root, f), encoding='utf-8', errors='replace').read()
            text = re.sub(r'\\\n', '\n', text)
            text = re.sub(r'/\*.*?\*/', '', text, flags=re.S)
            text = re.sub(r'^\s*//[^\n]*$', '', text, flags=re.M)
            text = re.sub(r'//[^\n"]*$', '', text, flags=re.M)
            for m in re.finditer(r'^var/(?:global/)?list/(?:datum/stack_recipe/)?(\w+)\s*=\s*list\s*\(', text, re.M):
                depth, i = 1, m.end()
                while depth and i < len(text):
                    depth += {'(': 1, ')': -1}.get(text[i], 0) if text[i] not in '"' else 0
                    if text[i] == '"':
                        i = text.index('"', i + 1)
                    i += 1
                out[m.group(1)] = list(tokens('list(' + text[m.end():i]))
    return out


def parse(toks, i):
    """A value at toks[i]: a list, a `new` datum (as ('new', path, args, named)), or a literal."""
    kind, v = toks[i]
    if kind == 'id' and v == 'new':
        path = toks[i + 1][1]
        i += 2
        args, named = [], {}
        if i < len(toks) and toks[i] == ('p', '('):
            i += 1
            while toks[i] != ('p', ')'):
                if toks[i] == ('p', ','):
                    i += 1
                    continue
                if toks[i][0] == 'id' and toks[i + 1] == ('p', '='):
                    name = toks[i][1]
                    value, i = parse(toks, i + 2)
                    named[name] = value
                else:
                    value, i = parse(toks, i)
                    args.append(value)
            i += 1
        return ('new', path, args, named), i
    if kind == 'id' and v == 'list' and toks[i + 1] == ('p', '('):
        i += 2
        out = []
        while toks[i] != ('p', ')'):
            if toks[i] == ('p', ','):
                i += 1
                continue
            value, i = parse(toks, i)
            if toks[i] == ('p', '='):
                value, i = parse(toks, i + 1)
            out.append(value)
        return out, i + 1
    if kind == 'id' and v == 'null':
        return None, i + 1
    # An expression such as 2*X or a define: keep the raw text up to the next , or ).
    raw, depth = [], 0
    while not (depth == 0 and toks[i] in (('p', ','), ('p', ')'))):
        depth += {('p', '('): 1, ('p', ')'): -1}.get(toks[i], 0)
        raw.append(toks[i][1])
        i += 1
    return (raw[0] if len(raw) == 1 else ('expr', ' '.join(str(r) for r in raw))), i


def number(v, what, report):
    if v is None:
        return None
    if isinstance(v, (int, float)):
        return v
    if isinstance(v, tuple) and v[0] == 'expr' and v[1].endswith(' SECONDS'):
        return float(v[1].split()[0]) * 10
    if v in ('TRUE', 'FALSE'):
        return 1 if v == 'TRUE' else 0
    report.append(f'{what}: not a number: {v}')
    return None


def main():
    vg = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, '..', 'vgstation13')
    items = yaml.safe_load(open(ITEMS, encoding='utf-8'))
    items.update(EXTRA)
    atoms = yaml.safe_load(open(MAPPING, encoding='utf-8'))['atoms']
    lists = read_lists(vg)
    report, missing = [], {}

    stack_results = {}

    def resolve(path):
        if path in stack_results:
            return stack_results[path]
        if items.get(path):
            return items[path]
        rule = atoms.get(path)
        return rule.get('proto') if isinstance(rule, dict) else None

    def recipe(value, where):
        if value is None:
            return {}  # a rule between groups
        if isinstance(value, str):
            return {'title': value}  # a heading
        if not isinstance(value, tuple) or value[0] != 'new':
            report.append(f'{where}: {value}')
            return None
        _, path, args, named = value
        fields = dict(zip(ARGS, args))
        fields.update(named)
        if path.startswith('/datum/stack_recipe_list'):
            title, sub = args[0], args[1] if len(args) > 1 else []
            recipes = [r for r in (recipe(e, f'{where} > {title}') for e in sub) if r is not None]
            recipes = [r for r in recipes if r]
            if not any('result' in r for r in recipes):
                return None
            out = {'title': title, 'recipes': recipes}
            cost = number(args[2] if len(args) > 2 else None, title, report)
            if cost and cost != 1:
                out['cost'] = int(cost)
            return out
        title = fields.get('title')
        path = fields.get('result_type') or ''
        path = path if isinstance(path, str) else ''
        # vg13 /loose subtypes are the same thing made unanchored.
        loose = path.rstrip('/').endswith('/loose')
        if loose:
            path = path.rstrip('/')[:-len('/loose')]
            fields['start_unanchored'] = 1
        result = resolve(path)
        if not result:
            missing[fields.get('result_type')] = title
            return None
        out = {'title': title, 'result': result}
        for key, field in FIELDS.items():
            v = number(fields.get(key), title, report)
            if v is not None and v != 1:
                out[field] = int(v)
        t = number(fields.get('time'), title, report)
        if t:
            out['time'] = t / 10
        for key, field in (('one_per_turf', 'onePerTurf'), ('on_floor', 'onFloor'), ('start_unanchored', 'unanchored')):
            if number(fields.get(key), title, report):
                out[field] = True
        if fields.get('other_reqs'):
            report.append(f'{title}: other_reqs not ported, made without them')
        return out

    protos = []
    for name, stack in [(n, st) for n, sts in LISTS.items() for st in (sts if isinstance(sts, list) else [sts])]:
        if name not in lists:
            report.append(f'no list {name}')
            continue
        stack_results.clear()
        stack_results.update(STACK_RESULTS.get(stack, {}))
        value, _ = parse(lists[name], 0)
        recipes = [r for r in (recipe(e, name) for e in value) if r is not None]
        # No rule at either end or two in a row.
        tidy = []
        for r in recipes:
            if not r and (not tidy or not tidy[-1]):
                continue
            tidy.append(r)
        while tidy and not tidy[-1]:
            tidy.pop()
        if any('result' in r or 'recipes' in r for r in tidy):
            protos.append({'type': 'vgStackRecipes', 'id': stack, 'recipes': tidy, '_list': name})

    lines = ['# vg13\'s stack recipes. Generated by Tools/_VG/construction/gen_stack_recipes.py; do not edit.', '']
    for p in protos:
        lines.append(f'# vg13 {p.pop("_list")}')
        lines.append(yaml.safe_dump([p], sort_keys=False, allow_unicode=True, width=120).rstrip())
        lines.append('')
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    open(OUT, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines))
    count = sum(len(r.get('recipes', [r])) for p in protos for r in p['recipes'] if r)
    print(f'{len(protos)} stacks, about {count} recipes; {len(missing)} results not ported yet')
    for path, title in sorted(missing.items(), key=lambda x: str(x[0])):
        print(f'  no entity: {path} ({title})')
    for r in report:
        print(' ', r)


if __name__ == '__main__':
    main()
