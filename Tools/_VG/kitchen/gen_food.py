#!/usr/bin/env python3
"""Generates vg13's food (reagent_containers/food/snacks, without grown produce, which botany generates) as entity
prototypes, and converts the sprites they use.

    python3 Tools/_VG/kitchen/gen_food.py [../vgstation13]

Writes Resources/Prototypes/_VG/Entities/Objects/Consumable/food.yml (and trash.yml), the RSIs under
Resources/Textures/_VG/obj/, and prints vg13 reagents that have no port reagent yet (they're left out).
"""
import os
import re
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, '..'))

import vg_food  # noqa: E402

SNACKS = vg_food.SNACKS
TRASH = '/obj/item/trash'
OUT_DIR = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Entities', 'Objects', 'Consumable')
TEX = os.path.join(ROOT, 'Resources', 'Textures', '_VG')

# vg13 attackby() special cases: dough + rolling pin = flat dough.
ROLLABLE = {SNACKS + '/dough': SNACKS + '/sliceable/flatdough'}

# vg13 customizables.dm: what a snack starts when a snack is put on it (handle_customizable_addition()).
CUSTOM = SNACKS + '/customizable'
STARTERS = {SNACKS + '/breadslice': CUSTOM + '/sandwich',
            SNACKS + '/breadslice/nova': CUSTOM + '/sandwich/nova',
            SNACKS + '/sliceable/flatdough': CUSTOM + '/pizza',
            SNACKS + '/boiledspaghetti': CUSTOM + '/pasta'}
TRASH_STARTERS = {'/obj/item/trash/plate': CUSTOM + '/fullycustom',
                  '/obj/item/trash/bowl': CUSTOM + '/soup'}

# vg13 meat whose New() makes poisonsacs: the gland a food processor takes out.
# vg13 egg.dm: chicken eggs (and the crayon-coloured ones) crack, squash and hatch into chicks (VgFarmSystem).
EGGS = {SNACKS + '/egg'} | {SNACKS + '/egg/' + c for c in
                            ('blue', 'green', 'mime', 'orange', 'purple', 'rainbow', 'red', 'yellow')}

POISON_SACS = {SNACKS + '/meat/carpmeat': SNACKS + '/carppoisongland',
               SNACKS + '/meat/spiderleg': SNACKS + '/spiderpoisongland',
               SNACKS + '/meat/spidermeat': SNACKS + '/spiderpoisongland'}

# vg13 snacks that aren't kitchen food (botany's produce, mob-ish things) or need hand-written prototypes.
SKIP_PREFIXES = (SNACKS + '/grown',)


def camel(s):
    return ''.join(p[:1].upper() + p[1:] for p in re.split(r'[^A-Za-z0-9]+', s) if p)


def food_id(path):
    return 'VgFood' + camel(path[len(SNACKS):]) if path != SNACKS else 'VgFoodBase'


def trash_id(path):
    return 'VgTrash' + camel(path[len(TRASH):]) if path != TRASH else 'VgTrashBase'


def port_reagents():
    ids = set()
    for root, _, files in os.walk(os.path.join(ROOT, 'Resources', 'Prototypes')):
        for f in files:
            if f.endswith('.yml'):
                s = open(os.path.join(root, f), encoding='utf-8', errors='replace').read()
                for m in re.finditer(r'^- type: reagent\n(?:  .*\n)*?  id: (\S+)', s, re.M):
                    ids.add(m.group(1))
    return ids


def reagent_mapper():
    ids = port_reagents()
    low = {i.lower(): i for i in ids}
    flat = {i.lower().replace('_', ''): i for i in ids}
    manual = yaml.safe_load(open(os.path.join(HERE, 'reagents.yml'))) or {}

    def map_id(vg):
        if vg in manual:
            return manual[vg]
        if vg in ids:
            return vg
        return low.get(vg.lower()) or flat.get(vg.lower().replace('_', ''))
    return map_id


# Types vg13 never makes by themselves (and the boiled slime core, which no recipe makes and vg13's sheets don't draw).
ABSTRACT = {SNACKS + t for t in ('/multispawner', '/customizable', '/customizable/candy', '/sliceable/pizza', '/sushi',
                                 '/boiledslimecore')}
# Types whose New() picks the look: the icon states to pick from (None: the alien snack, which looks like a vending snack).
RANDOM_LOOK = {
    SNACKS + '/candyheart': ['conversationheart_' + c for c in 'pbwyg'],
    SNACKS + '/sweet': [f'sweet{i}' for i in range(1, 13)],
    SNACKS + '/PAIcookie': ['paicookie1', 'paicookie2', 'paicookie3'],
    SNACKS + '/artifact': None,
}
# Types whose New() rolls what's inside: the usual roll (Zamitos are Blue Goo flavour three times in ten in vg13).
ROLLED_REAGENTS = {
    SNACKS + '/zamitos': {'NUTRIMENT': 2, 'ZAMSPICES': 5},
}
ARTIFACT_LOOKS = [SNACKS + t for t in (
    '/candy', '/chips', '/sosjerky', '/no_raisin', '/spacetwinkie', '/cheesiehonkers', '/magbites',
    '/chocolatebar/wrapped/valentine', '/discountburger', '/cheap_raisins', '/danitos', '/discountburrito',
    '/pie/discount', '/zamitos', '/zam_mooncheese/wrapped', '/zambiscuit', '/zam_spiderslider/wrapped',
    '/zam_notraisins', '/zamitos_stokjerky', '/discountchocolate')]


def rsi_for(icon):
    """'icons/obj/food.dmi' -> ('obj/food.rsi' relative to _VG textures)."""
    rel = icon[len('icons/'):] if icon.startswith('icons/') else icon
    return rel[:-len('.dmi')] + '.rsi'


def dmi_states(path):
    from PIL import Image
    d = Image.open(path).info.get('Description', '')
    return set(re.findall(r'state = "([^"]*)"', d))


def fmt_num(x):
    return int(x) if float(x).is_integer() else round(float(x), 2)


def yaml_str(s):
    if s == '' or re.search(r'[:#\[\]{}&*!|>\'"%@`,]', s) or s.strip() != s or s.lower() in ('yes', 'no', 'true', 'false', 'null', 'on', 'off'):
        return '"' + s.replace('\\', '\\\\').replace('"', '\\"') + '"'
    return s


def main():
    vg_dir = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, '..', 'vgstation13')
    if not os.path.isdir(vg_dir):
        vg_dir = os.path.abspath(os.path.join(ROOT, '..', '..', '..', '..', 'vgstation13'))
    foods, types = vg_food.load(vg_dir)
    trash_types = vg_food.read(vg_dir, TRASH)
    map_id = reagent_mapper()

    inhand_left = dmi_states(os.path.join(vg_dir, 'icons', 'mob', 'in-hand', 'left', 'food.dmi'))
    missing = {}
    rsi_states = {}   # rsi -> set of states
    out = ['# Generated by Tools/_VG/kitchen/gen_food.py from vg13 reagent_containers/food/snacks; do not edit by hand.',
           '# Grown produce is botany\'s (Tools/_VG/botany).', '']
    trash_used = set()

    dmi_cache = {}

    def has_state(icon, state):
        if icon not in dmi_cache:
            f = os.path.join(vg_dir, icon)
            dmi_cache[icon] = dmi_states(f) if os.path.exists(f) else set()
        return state in dmi_cache[icon]

    paths = sorted(p for p in foods if p != SNACKS and not p.startswith(SKIP_PREFIXES))
    for path in paths:
        f = foods[path]
        parent = path.rsplit('/', 1)[0]
        parent_id = food_id(parent) if parent in foods and not parent.startswith(SKIP_PREFIXES) else 'VgFoodBase'
        rsi = rsi_for(f.icon)
        # vg13 types with no icon_state (spawners, ones set at runtime) or one their DMI lacks draw nothing.
        state = f.icon_state if f.icon_state and has_state(f.icon, f.icon_state) else None
        if state:
            rsi_states.setdefault(rsi, set()).add(state)
        lines = ['- type: entity']
        if path in ABSTRACT:
            lines.append('  abstract: true')
        lines += [f'  parent: {parent_id}', f'  id: {food_id(path)}', f'  name: {yaml_str(f.name or "snack")}']
        if f.desc:
            lines.append(f'  description: {yaml_str(f.desc)}')
        comps = []
        # Without a state of its own it keeps its parent's sprite whole (an RSI without the parent's state would error).
        if state:
            comps += ['  - type: Sprite', f'    sprite: _VG/{rsi}', f'    state: {yaml_str(state)}']
        elif path in RANDOM_LOOK:
            # vg13 picks one of these in New().
            looks = RANDOM_LOOK[path]
            if looks is None:
                looks = [foods[t].icon_state for t in ARTIFACT_LOOKS if t in foods and foods[t].icon == f.icon]
            looks = [l for l in looks if has_state(f.icon, l)]
            rsi_states.setdefault(rsi, set()).update(looks)
            comps += ['  - type: Sprite', f'    sprite: _VG/{rsi}', '    layers:', f'    - state: {yaml_str(looks[0])}',
                      '      map: ["enum.DamageStateVisualLayers.Base"]', '  - type: RandomSprite', '    available:',
                      '    - enum.DamageStateVisualLayers.Base:'] + [f'        {yaml_str(l)}: ""' for l in looks]
        elif path.startswith(SNACKS + '/multispawner/'):
            # A spawner is gone as soon as it spawns; in menus it shows what it makes.
            child_path = (f.var('child_type') or '').strip()
            look = None
            # The child's own look, the first of the ones it picks from, or what it inherits.
            while child_path in foods and not look:
                child = foods[child_path]
                if child.icon_state and has_state(child.icon, child.icon_state):
                    look = (child.icon, child.icon_state)
                elif RANDOM_LOOK.get(child_path):
                    look = (child.icon, RANDOM_LOOK[child_path][0])
                child_path = child_path.rsplit('/', 1)[0]
            if look:
                rsi_states.setdefault(rsi_for(look[0]), set()).add(look[1])
                comps += ['  - type: Sprite', f'    sprite: _VG/{rsi_for(look[0])}', f'    state: {yaml_str(look[1])}']
        if path.startswith(SNACKS + '/multispawner/'):
            child = (f.var('child_type') or '').strip()
            # vg13's masago spawner names a type that doesn't exist; it spawns nothing there either.
            if child.startswith(SNACKS + '/') and child in paths:
                comps += ['  - type: VgMultispawner', f'    child: {food_id(child)}',
                          f'    childVolume: {fmt_num(float(f.var("child_volume") or 3))}']
        item_state = vg_food.strip(f.var('item_state')) or f.icon_state
        if f.icon == 'icons/obj/food.dmi' and item_state in inhand_left:
            comps += ['  - type: Item', f'    heldPrefix: {yaml_str(item_state)}']
        reagents = []
        for vg, amount in (ROLLED_REAGENTS.get(path) or f.reagents).items():
            pid = map_id(vg)
            if pid is None:
                missing.setdefault(vg, []).append(path.rsplit('/', 1)[-1])
                continue
            reagents.append((pid, amount))
        volume = f.volume
        try:
            volume = float(volume) if volume is not None else 100.0
        except ValueError:
            volume = 100.0
        volume = max(volume, sum(a for _, a in reagents))
        comps += ['  - type: Solution', '    solution:', f'      maxVol: {fmt_num(volume)}']
        if reagents:
            comps.append('      reagents:')
            for pid, amount in reagents:
                comps += [f'      - ReagentId: {pid}', f'        Quantity: {fmt_num(amount)}']
        edible = ['  - type: Edible', f'    transferAmount: {fmt_num(f.bitesize)}']
        # vg13 valid_utensils (default UTENSILE_FORK, as SS14's Edible): what a fork, spoon or spork loads a bite from.
        utensils = f.var('valid_utensils')
        if utensils is not None:
            kinds = [k for k, flag in (('Fork', 'UTENSILE_FORK'), ('Spoon', 'UTENSILE_SPOON')) if flag in utensils]
            if utensils.strip() == '0':
                edible.append('    utensil: None')
            elif kinds and kinds != ['Fork']:
                edible.append('    utensil: [ ' + ', '.join(kinds) + ' ]')
        trash = (f.trash or '').strip()
        if trash.startswith(TRASH):
            trash_used.add(trash)
            edible += ['    trash:', f'    - {trash_id(trash)}']
        comps += edible
        if f.slice_path and f.slice_path.strip().startswith(SNACKS) and f.slices_num:
            try:
                n = int(float(f.slices_num))
                comps += ['  - type: VgSliceable', f'    slice: {food_id(f.slice_path.strip())}', f'    count: {n}']
            except ValueError:
                pass
        if path in ROLLABLE:
            comps += ['  - type: VgRollable', f'    result: {food_id(ROLLABLE[path])}']
        starter = STARTERS.get(path)
        if path == SNACKS + '/bun' or path.startswith(SNACKS + '/bun/'):
            starter = (vg_food.strip(f.var('custom_burger_path')) or '').strip() or CUSTOM + '/burger'
        if starter:
            comps += ['  - type: VgCustomizableStarter', f'    result: {food_id(starter)}']
        if path == CUSTOM or path.startswith(CUSTOM + '/'):
            def flag(key):
                return (vg_food.strip(f.var(key)) or '0').strip() not in ('0', '', 'FALSE', 'null')
            custom = ['  - type: VgCustomizable', f'    baseState: {yaml_str(f.icon_state or "")}',
                      f'    ingMax: {int(float(vg_food.strip(f.var("ingMax")) or 100))}']
            if flag('stackIngredients'):
                custom.append('    stack: true')
            if flag('addTop'):
                custom.append('    addTop: true')
            if flag('fullyCustom'):
                custom.append('    fullyCustom: true')
            comps += custom
        plate_icon = (vg_food.strip(f.var('plate_icon')) or '').strip()
        if plate_icon and plate_icon != 'fullycustom':
            comps += ['  - type: VgPlateIcon', f'    state: {yaml_str(plate_icon)}']
        if path == SNACKS + '/pie' or path.startswith(SNACKS + '/pie/'):
            # snacks/pie throw_impact(): splats in a face, a smudge where it lands.
            comps += ['  - type: VgPie']
        if path == SNACKS + '/explosive_pie':
            comps += ['  - type: VgPie', '    explosive: true']
        if path == SNACKS + '/icecream' or path.startswith(SNACKS + '/icecream/'):
            comps += ['  - type: VgIcecream']
        if path == SNACKS + '/chococoin':
            # vending.dm accepted_coins: a coin slot takes a Choco-Coin, wrapped or not.
            comps += ['  - type: VgCoinSlotToken']
        if path in EGGS:
            # vg13 egg boxes hold 12: tiny, and tagged for SS14's egg carton.
            comps += ['  - type: VgEgg', '  - type: Tag', '    tags:', '    - Egg', '    - Meat']
            if any(c == '  - type: Item' for c in comps):
                comps.insert(comps.index('  - type: Item') + 1, '    size: Tiny')
            else:
                comps += ['  - type: Item', '    size: Tiny']
        if (path == SNACKS + '/donut' or path.startswith(SNACKS + '/donut/') or path == SNACKS + '/donutiron'
                or path == SNACKS + '/customizable/candy/donut' or path == SNACKS + '/riceball'):
            # vg13 donut_box can_only_hold.
            comps += ['  - type: Tag', '    tags:', '    - Donut']
        if path in POISON_SACS:
            comps += ['  - type: VgPoisonSacs', f'    gland: {food_id(POISON_SACS[path])}']
        flags = set(re.findall(r'FOOD_\w+', f.food_flags))
        if flags:
            comps += ['  - type: VgFood', '    flags: [' + ', '.join(sorted(''.join(w.capitalize() for w in x[len('FOOD_'):].split('_')) for x in flags)) + ']']
        if f.filling_color and f.filling_color != '#FFFFFF':
            if not comps or 'VgFood' not in '\n'.join(comps):
                comps += ['  - type: VgFood']
            comps.append(f'    fillingColor: "{f.filling_color}"')
        lines.append('  components:')
        lines += comps
        out += lines + ['']

    os.makedirs(OUT_DIR, exist_ok=True)
    open(os.path.join(OUT_DIR, 'food.yml'), 'w', encoding='utf-8').write('\n'.join(out))

    # Trash the food leaves.
    tout = ['# Generated by Tools/_VG/kitchen/gen_food.py from vg13 /obj/item/trash; do not edit by hand.', '']
    for path in sorted(trash_used):
        t = trash_types.get(path)
        def tv(key, p=path):
            while p and p.startswith(TRASH):
                tt = trash_types.get(p)
                if tt and key in tt.vars:
                    return vg_food.strip(tt.vars[key])
                p = p.rsplit('/', 1)[0]
            return None
        icon = tv('icon') or 'icons/obj/trash.dmi'
        state = tv('icon_state') or path.rsplit('/', 1)[-1]
        rsi = rsi_for(icon)
        rsi_states.setdefault(rsi, set()).add(state)
        tout += ['- type: entity', '  parent: VgTrashBase', f'  id: {trash_id(path)}',
                 f'  name: {yaml_str(vg_food.clean_name(tv("name") or "trash"))}']
        if tv('desc'):
            tout.append(f'  description: {yaml_str(tv("desc"))}')
        tout += ['  components:', '  - type: Sprite', f'    sprite: _VG/{rsi}', f'    state: {yaml_str(state)}']
        if path in TRASH_STARTERS:
            tout += ['  - type: VgCustomizableStarter', f'    result: {food_id(TRASH_STARTERS[path])}']
        if path == TRASH + '/plate':
            # vg13 plates stack, get cleaned with soap and smash when thrown (VgPlateSystem).
            tout += ['  - type: VgPlate', '  - type: ContainerContainer', '    containers:', '      vg_plates: !type:Container']
        tout.append('')
        if path == TRASH + '/plate':
            tout += ['- type: entity', f'  parent: {trash_id(path)}', f'  id: {trash_id(path)}Clean',
                     '  description: Clean enough to eat on, probably.', '  components:', '  - type: Sprite',
                     f'    sprite: _VG/{rsi}', '    state: cleanplate', '  - type: VgPlate', '    clean: true', '',
                     '- type: entity', f'  parent: {trash_id(path)}Clean', f'  id: {trash_id(path)}CleanStack',
                     '  name: plates', '  components:', '  - type: VgPlate', '    clean: true', '    newStack: 9', '']
    open(os.path.join(OUT_DIR, 'trash.yml'), 'w', encoding='utf-8').write('\n'.join(tout))

    # Sprites.
    for rsi, states in sorted(rsi_states.items()):
        add_states(os.path.join(vg_dir, 'icons', rsi[:-len('.rsi')] + '.dmi'), os.path.join(TEX, rsi), states)
    add_inhands(vg_dir, rsi_states.get('obj/food.rsi', set()), inhand_left)

    print(f'{len(paths)} foods, {len(trash_used)} trash')
    for vg, users in sorted(missing.items(), key=lambda kv: -len(kv[1])):
        print(f'  missing reagent {vg}: {len(users)} ({", ".join(users[:4])})')


def add_states(dmi, dst, states, rename=lambda n: n):
    """Converts the DMI states an RSI doesn't have yet and adds them (as rename(state)), leaving the ones it has alone:
    other prototypes may use RSIs the port converted or edited earlier."""
    import json
    import shutil
    import tempfile
    import dmi2rsi
    meta_path = os.path.join(dst, 'meta.json')
    meta = json.load(open(meta_path)) if os.path.exists(meta_path) else None
    have = {s['name'] for s in meta['states']} if meta else set()
    want = sorted(s for s in states if rename(s) not in have)
    if not want:
        return
    tmp = tempfile.mkdtemp()
    try:
        dmi2rsi.convert(dmi, os.path.join(tmp, 'x.rsi'), only_states=want, quiet=True)
        tmeta = json.load(open(os.path.join(tmp, 'x.rsi', 'meta.json')))
        if meta is None:
            os.makedirs(dst, exist_ok=True)
            meta = dict(tmeta, states=[])
        elif tmeta['size'] != meta['size']:
            print(f'  {dst}: size {tmeta["size"]} differs from {meta["size"]}, skipped {want}')
            return
        for st in tmeta['states']:
            name = rename(st['name'])
            shutil.copy(os.path.join(tmp, 'x.rsi', st['name'] + '.png'), os.path.join(dst, name + '.png'))
            meta['states'].append(dict(st, name=name))
        meta['states'].sort(key=lambda x: x['name'])
        json.dump(meta, open(meta_path, 'w', encoding='utf-8'), indent=2)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


def add_inhands(vg_dir, states, inhand_left):
    """vg13's in-hand food sprites as <state>-inhand-left/right states of food.rsi (the Item's heldPrefix)."""
    want = sorted(s for s in states if s in inhand_left)
    for side in ('left', 'right'):
        add_states(os.path.join(vg_dir, 'icons', 'mob', 'in-hand', side, 'food.dmi'), os.path.join(TEX, 'obj', 'food.rsi'),
                   want, rename=lambda n, side=side: f'{n}-inhand-{side}')


if __name__ == '__main__':
    main()
