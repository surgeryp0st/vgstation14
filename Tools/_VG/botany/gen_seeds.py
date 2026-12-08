#!/usr/bin/env python3
"""Generates vg13's hydroponics plant lines, produce and seed packets.

    python3 Tools/_VG/botany/gen_seeds.py [../vgstation13]

Reads every /datum/seed (seeds.dm, prehistoric_plants.dm, ...), the grown produce (snacks/grown, grown_inedible.dm) and
the seed packets (/obj/item/seeds/...), and writes:
  Resources/Prototypes/_VG/Botany/seeds.yml                                    vgSeed prototypes
  Resources/Prototypes/_VG/Entities/Objects/Specific/Hydroponics/produce.yml   VgProduce* / VgGrown* entities
  Resources/Prototypes/_VG/Entities/Objects/Specific/Hydroponics/seeds.yml     VgSeeds* packets
  Resources/Textures/_VG/obj/hydroponics/*.rsi                                 the plant icons
Prints what it had to leave out (unported reagents, products with no port entity).
"""
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, os.path.join(HERE, '..', 'kitchen'))
sys.path.insert(0, os.path.join(HERE, '..'))

import vg_food  # noqa: E402
import vg_recipes  # noqa: E402
from gen_food import camel, reagent_mapper, fmt_num, yaml_str, food_id, add_states, rsi_for  # noqa: E402

SNACKS = vg_food.SNACKS
GROWN = SNACKS + '/grown'
WGROWN = '/obj/item/weapon/grown'
SEEDS = '/obj/item/seeds'
SEED_HEADER = re.compile(r'^(/datum/seed(?:/\w+)*)\s*(?://.*)?$')
PROTO = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG')
ENT_DIR = os.path.join(PROTO, 'Entities', 'Objects', 'Specific', 'Hydroponics')
TEX = os.path.join(ROOT, 'Resources', 'Textures', '_VG')

GASES = {'GAS_OXYGEN': 'Oxygen', 'GAS_NITROGEN': 'Nitrogen', 'GAS_CARBON': 'CarbonDioxide', 'GAS_PLASMA': 'Plasma',
         'GAS_SLEEPING': 'NitrousOxide'}

# DM var -> (yaml field, kind)
FIELDS = {
    'seed_name': ('seedName', 'str'), 'seed_noun': ('seedNoun', 'str'), 'display_name': ('displayName', 'str'),
    'plural': ('plural', 'bool'), 'nutrient_consumption': ('nutrientConsumption', 'num'),
    'fluid_consumption': ('fluidConsumption', 'num'), 'ideal_heat': ('idealHeat', 'num'),
    'heat_tolerance': ('heatTolerance', 'num'), 'ideal_light': ('idealLight', 'num'),
    'light_tolerance': ('lightTolerance', 'num'), 'toxin_affinity': ('toxinAffinity', 'num'),
    'lowkpa_tolerance': ('lowKpaTolerance', 'num'), 'highkpa_tolerance': ('highKpaTolerance', 'num'),
    'pest_tolerance': ('pestTolerance', 'num'), 'weed_tolerance': ('weedTolerance', 'num'),
    'endurance': ('endurance', 'num'), 'yield': ('yield', 'num'), 'lifespan': ('lifespan', 'num'),
    'maturation': ('maturation', 'num'), 'maturation_max': ('maturationMax', 'int'),
    'production': ('production', 'num'), 'growth_stages': ('growthStages', 'int'),
    'harvest_repeat': ('harvestRepeat', 'int'), 'potency': ('potency', 'num'), 'spread': ('spread', 'int'),
    'immutable': ('immutable', 'int'), 'alter_temp': ('alterTemp', 'num'), 'voracious': ('voracious', 'int'),
    'hematophage': ('hematophage', 'bool'), 'thorny': ('thorny', 'bool'), 'stinging': ('stinging', 'bool'),
    'ligneous': ('ligneous', 'bool'), 'teleporting': ('teleporting', 'bool'), 'juicy': ('juicy', 'int'),
    'noreact': ('noReact', 'bool'), 'gas_absorb': ('gasAbsorb', 'bool'), 'plant_icon_state': ('produceState', 'str'),
    'biolum': ('biolum', 'bool'), 'visible_roots_in_hydro_tray': ('visibleRoots', 'bool'), 'large': ('large', 'bool'),
    'constrained': ('constrained', 'bool'), 'product_requires_player': ('productRequiresPlayer', 'bool'),
    'product_kill_inactive': ('productKillInactive', 'bool'),
}

# vg13 seed_mobs.dm: the mobs some lines harvest into (VgSeedMobSystem).
MOBS = {'/mob/living/carbon/monkey/diona': 'VgMobDionaNymph',
        '/mob/living/simple_animal/hostile/retaliate/clown': 'VgMobClown',
        '/mob/living/carbon/monkey/mushroom': 'VgMobMoshrum'}
# Produce no seed harvests, made from other produce (vg13 avocado halves, VgAvocadoCutSystem).
EXTRA_PRODUCE = [GROWN + '/avocado/cut', GROWN + '/avocado/cut/pitted']
# Hand-ported behaviour added to generated produce and packets.
EXTRA_COMPONENTS = {
    GROWN + '/avocado': ['  - type: VgAvocado'],
    GROWN + '/avocado/cut': ['  - type: VgAvocado', '    cut: true', '  - type: Sprite', '    state: cut'],
    GROWN + '/avocado/cut/pitted': ['  - type: VgAvocado', '    pit: false', '  - type: Sprite', '    state: pitted'],
}
# More VgGrown fields: the blunt vg13's rolling paper makes of it (VgBluntSystem).
GROWN_FIELDS = {
    GROWN + '/ambrosiavulgaris/deus': ['    blunt: VgBluntDeus'],
}
# vg13 clovers pick 0 to 7 leaves (VgCloverSystem), each with its own look.
CLOVER_LOOK = ['    layers:', '    - state: clover3', '      map: [ "enum.VgCloverVisuals.Leaves" ]',
               '  - type: VgClover', '  - type: Appearance', '  - type: GenericVisualizer', '    visuals:',
               '      enum.VgCloverVisuals.Leaves:', '        enum.VgCloverVisuals.Leaves:'] +               [f'          "{i}": {{ state: clover{i} }}' for i in range(8)]
SPRITE_OVERRIDE = {GROWN + '/clover': CLOVER_LOOK}
# Packets with their own name and look: (extra VgSeedPacket fields, extra components).
EXTRA_PACKET = {
    SEEDS + '/avocadoseed/whole': (['    state: pit', '    keepName: true'],
                                   ['  - type: Sprite', '    sprite: _VG/obj/hydroponics/avocado.rsi', '    state: pit']),
}
# vg13 splat_type -> the mess (Resources/Prototypes/_VG/Entities/Effects/floor.yml); fruit_smudge is the default.
SPLATS = {'/obj/effect/decal/cleanable/tomato_smudge': 'VgTomatoSmudge',
          '/obj/effect/decal/cleanable/blood/splatter': 'VgBloodSplatter',
          '/obj/effect/decal/cleanable/blood/oil': 'VgOil'}
DEFAULTS = {'seed_noun': '"seeds"', 'large': '1', 'plant_dmi': "'icons/obj/hydroponics/apple.dmi'"}


def read_seeds(vg_dir):
    seeds = {}
    for root, _, files in os.walk(os.path.join(vg_dir, 'code')):
        for f in files:
            if not f.endswith('.dm'):
                continue
            lines = open(os.path.join(root, f), encoding='utf-8', errors='replace').read().splitlines()
            i = 0
            while i < len(lines):
                m = SEED_HEADER.match(lines[i])
                if not m:
                    i += 1
                    continue
                body = []
                i += 1
                while i < len(lines) and (lines[i].startswith('\t') or not lines[i].strip()):
                    body.append(lines[i])
                    i += 1
                vars_ = seeds.setdefault(m.group(1), {})
                for v in vg_recipes._join_lists(body):
                    vm = re.match(r'^(?:var/(?:[\w/]+/)?)?(\w+)\s*=\s*(.+)$', v)
                    if vm:
                        vars_[vm.group(1)] = vm.group(2).strip()
    return seeds


def resolve(seeds, path, key):
    p = path
    while p.startswith('/datum/seed'):
        if key in seeds.get(p, {}):
            return seeds[p][key]
        if p == '/datum/seed':
            break
        p = p.rsplit('/', 1)[0]
    return DEFAULTS.get(key)


def unq(v):
    v = (v or '').strip()
    if len(v) >= 2 and v[0] == v[-1] and v[0] in '"\'':
        return v[1:-1]
    return v


def seed_id(name):
    return 'VgSeed' + camel(name.replace('(?)', ' fake'))


def produce_id(path):
    if path.startswith(GROWN + '/'):
        return 'VgProduce' + camel(path[len(GROWN):])
    if path.startswith(WGROWN + '/'):
        return 'VgGrown' + camel(path[len(WGROWN):])
    return None


def plant_rsi(dmi):
    return 'obj/hydroponics/' + os.path.basename(dmi)[:-len('.dmi')] + '.rsi'


def main():
    vg_dir = sys.argv[1] if len(sys.argv) > 1 else os.path.abspath(os.path.join(ROOT, '..', '..', '..', '..', 'vgstation13'))
    if not os.path.isdir(vg_dir):
        vg_dir = os.path.join(ROOT, '..', 'vgstation13')
    defs = vg_food.defines(vg_dir)
    map_id = reagent_mapper()
    import yaml
    items = yaml.safe_load(open(os.path.join(HERE, '..', 'items', 'items.yml'), encoding='utf-8')) or {}

    def item_id(p):
        while p.count('/') > 2:
            if items.get(p):
                return items[p]
            p = p.rsplit('/', 1)[0]
        return None
    seeds = read_seeds(vg_dir)
    foods = vg_food.read(vg_dir, GROWN)
    wgrown = vg_food.read(vg_dir, WGROWN)
    food_all, _ = vg_food.load(vg_dir)
    packets = vg_food.read(vg_dir, SEEDS)

    def grown_var(types, base, path, key):
        p = path
        while p.startswith(base):
            t = types.get(p)
            if t and key in t.vars:
                return t.vars[key]
            if p == base:
                break
            p = p.rsplit('/', 1)[0]
        return None

    missing_reagents, missing_products = {}, {}
    by_name = {}
    for path in seeds:
        name = unq(resolve(seeds, path, 'name'))
        if path == '/datum/seed' or not name:
            continue
        by_name[name] = path

    product_paths = set()
    out = ['# Generated by Tools/_VG/botany/gen_seeds.py from vg13 /datum/seed; do not edit by hand.', '']
    rsi_states = {}
    seed_dmi = {}
    for name, path in sorted(by_name.items()):
        dmi = unq(resolve(seeds, path, 'plant_dmi'))
        seed_dmi[name] = dmi
        lines = ['- type: vgSeed', f'  id: {seed_id(name)}', f'  name: {yaml_str(name)}',
                 f'  plantRsi: /Textures/_VG/{plant_rsi(dmi)}']
        rsi_states.setdefault(plant_rsi(dmi), dmi)
        for dm, (field, kind) in FIELDS.items():
            v = resolve(seeds, path, dm)
            if v is None or v == 'null':
                continue
            if kind == 'str':
                lines.append(f'  {field}: {yaml_str(unq(v))}')
            elif kind == 'bool':
                if dm == 'product_kill_inactive' and v not in ('0', 'FALSE'):
                    continue  # VgSeedData's default
                lines.append(f'  {field}: {"true" if v not in ("0", "FALSE") else "false"}')
            else:
                try:
                    n = float(eval(re.sub(r'TRUE', '1', re.sub(r'FALSE', '0', v)).replace('T20C', '293.15').replace('T0C', '273.15'), {}))
                except Exception:
                    print(f'  {name}: {dm} = {v} unparsed')
                    continue
                lines.append(f'  {field}: {int(n) if kind == "int" else fmt_num(n)}')
        colour = unq(resolve(seeds, path, 'biolum_colour') or '')
        if re.match(r'^#[0-9A-Fa-f]{6}$', colour):
            lines.append(f'  biolumColour: "{colour}"')
        splat = (resolve(seeds, path, 'splat_type') or '').rstrip('/')
        if splat and splat != '/obj/effect/decal/cleanable/fruit_smudge':
            if splat not in SPLATS:
                print(f'  {name}: splat_type {splat} unmapped')
            else:
                lines.append(f'  splatType: {SPLATS[splat]}')

        prods = []
        for p, _ in vg_recipes.parse_list(resolve(seeds, path, 'products') or ''):
            pid = MOBS.get(p) or produce_id(p) or (food_id(p) if p.startswith(SNACKS) and p in food_all else None) or (item_id(p) if p.startswith('/obj') else None)
            if pid is None:
                missing_products.setdefault(p, []).append(name)
                continue
            if p.startswith((GROWN, WGROWN)):
                product_paths.add(p)
            prods.append(pid)
        if prods:
            lines.append('  products:')
            lines += [f'  - {p}' for p in prods]
        drop = resolve(seeds, path, 'mob_drop')
        if drop and drop.startswith(SEEDS + '/'):
            lines.append(f'  mobDrop: VgSeeds{camel(drop[len(SEEDS):])}')
        levels = resolve(seeds, path, 'products_per_maturation_level')
        if levels and levels.startswith('list('):
            lvl_out = []
            for sub, _ in vg_recipes.parse_list(levels):
                ids = [produce_id(p) for p, _ in vg_recipes.parse_list(sub) if produce_id(p)]
                for p, _ in vg_recipes.parse_list(sub):
                    if produce_id(p):
                        product_paths.add(p)
                lvl_out.append(ids)
            if lvl_out:
                lines.append('  productsPerMaturationLevel:')
                for ids in lvl_out:
                    lines.append('  - [' + ', '.join(ids) + ']')
        mutants = [unq(k) for k, _ in vg_recipes.parse_list(resolve(seeds, path, 'mutants') or '')]
        mutants = [seed_id(m) for m in mutants if m in by_name]
        if mutants:
            lines.append('  mutants: [' + ', '.join(mutants) + ']')
        chems = []
        for key, val in vg_recipes.parse_list(resolve(seeds, path, 'chems') or ''):
            rid = defs.get(key, unq(key))
            pid = map_id(rid)
            if pid is None:
                missing_reagents.setdefault(rid, []).append(name)
                continue
            nums = [float(x) for x in re.findall(r'[\d.]+', val or '')]
            chem = [f'  - reagent: {pid}', f'    amount: {fmt_num(nums[0]) if nums else 1}']
            if len(nums) > 1 and nums[1]:
                chem.append(f'    divisor: {fmt_num(nums[1])}')
            chems.append(chem)
        if chems:
            lines.append('  chems:')
            for c in chems:
                lines += c
        for dm, field in (('consume_gasses', 'consumeGasses'), ('exude_gasses', 'exudeGasses')):
            gl = vg_recipes.parse_list(resolve(seeds, path, dm) or '')
            gl = [(GASES.get(k), v) for k, v in gl if GASES.get(k) and v]
            if gl:
                lines.append(f'  {field}:')
                lines += [f'    {g}: {v}' for g, v in gl]
        out += lines + ['']
    os.makedirs(os.path.join(PROTO, 'Botany'), exist_ok=True)
    open(os.path.join(PROTO, 'Botany', 'seeds.yml'), 'w', encoding='utf-8').write('\n'.join(out))

    # Produce: every grown type a seed names, plus their parents.
    pout = ['# Generated by Tools/_VG/botany/gen_seeds.py from vg13 snacks/grown and grown_inedible.dm; do not edit by hand.', '']
    all_paths = set(product_paths) | set(EXTRA_PRODUCE)
    for p in list(product_paths):
        q = p.rsplit('/', 1)[0]
        while q not in (GROWN, WGROWN) and (q.startswith(GROWN + '/') or q.startswith(WGROWN + '/')):
            all_paths.add(q)
            q = q.rsplit('/', 1)[0]
    for path in sorted(all_paths):
        edible = path.startswith(GROWN)
        types, base = (foods, GROWN) if edible else (wgrown, WGROWN)
        parent = path.rsplit('/', 1)[0]
        parent_id = produce_id(parent) if parent in all_paths else ('VgProduceBase' if edible else 'VgGrownBase')
        gv = lambda k: grown_var(types, base, path, k)  # noqa: E731
        plantname = unq(gv('plantname') or '')
        lines = ['- type: entity', f'  parent: {parent_id}', f'  id: {produce_id(path)}']
        own = types.get(path)
        if own and 'name' in own.vars:
            lines.append(f'  name: {yaml_str(vg_food.clean_name(unq(own.vars["name"])))}')
        if own and 'desc' in own.vars:
            lines.append(f'  description: {yaml_str(unq(own.vars["desc"]))}')
        comps = []
        if plantname in by_name and own and 'plantname' in own.vars:
            comps += ['  - type: VgGrown', f'    seed: {seed_id(plantname)}']
            comps += GROWN_FIELDS.get(path, [])
            frag = own.vars.get('fragrance')
            if frag:  # vg13 fragrance: the incense this blends into an incense oil container (VgIncenseSystem)
                comps.append(f'    fragrance: {unq(defs.get(frag, frag))}')
            dmi = seed_dmi[plantname]
            state = unq(resolve(seeds, by_name[plantname], 'plant_icon_state') or '"produce"')
            from gen_food import dmi_states
            have = dmi_states(os.path.join(vg_dir, dmi)) if os.path.exists(os.path.join(vg_dir, dmi)) else set()
            if state not in have:
                # clover picks clover0-7 at random in vg13; take the first.
                state = 'produce' if 'produce' in have else next((h for h in sorted(have) if re.fullmatch(re.escape(state) + r'\d+', h)), state)
            comps += ['  - type: Sprite', f'    sprite: _VG/{plant_rsi(dmi)}']
            comps += SPRITE_OVERRIDE.get(path, [f'    state: {yaml_str(state)}'])
        elif own and 'plantname' in own.vars and plantname not in by_name and path not in EXTRA_PRODUCE:
            print(f'  {path}: plantname {plantname} has no seed')
        if edible and own:
            fc = unq(own.vars.get('filling_color', ''))
            if fc and not fc.startswith('#'):
                fc = '#' + fc
            if fc and fc.upper() != '#FFFFFF':
                comps += ['  - type: VgFood', f'    fillingColor: "{fc}"']
            trash = (own.vars.get('trash') or '').strip()
            if trash.startswith('/obj/item/trash'):
                from gen_food import trash_id
                comps += ['  - type: Edible', '    trash:', f'    - {trash_id(trash)}']
        comps += EXTRA_COMPONENTS.get(path, [])
        if comps:
            lines += ['  components:'] + comps
        pout += lines + ['']
    os.makedirs(ENT_DIR, exist_ok=True)
    open(os.path.join(ENT_DIR, 'produce.yml'), 'w', encoding='utf-8').write('\n'.join(pout))

    # Seed packets.
    sout = ['# Generated by Tools/_VG/botany/gen_seeds.py from vg13 /obj/item/seeds; do not edit by hand.', '']
    for path in sorted(packets):
        if path == SEEDS:
            continue
        st = unq(grown_var(packets, SEEDS, path, 'seed_type') or '')
        if st not in by_name:
            continue
        own = packets.get(path)
        if path in EXTRA_PACKET and own and 'name' in own.vars:
            name = unq(own.vars['name'])
        else:
            name = "packet of " + unq(resolve(seeds, by_name[st], "seed_name") or st) + " " + unq(resolve(seeds, by_name[st], "seed_noun") or "seeds")
        sout += ['- type: entity', '  parent: VgSeedPacket', f'  id: VgSeeds{camel(path[len(SEEDS):])}', f'  name: {yaml_str(name)}']
        if own and 'desc' in own.vars and path in EXTRA_PACKET:
            sout.append(f'  description: {yaml_str(unq(own.vars["desc"]))}')
        fields, comps = EXTRA_PACKET.get(path, ([], []))
        sout += ['  components:', '  - type: VgSeedPacket', f'    seed: {seed_id(st)}'] + fields + comps + ['']
    open(os.path.join(ENT_DIR, 'seeds.yml'), 'w', encoding='utf-8').write('\n'.join(sout))

    # Plant icons: whole DMIs.
    from PIL import Image
    for rsi, dmi in sorted(rsi_states.items()):
        src = os.path.join(vg_dir, dmi)
        if not os.path.exists(src):
            print(f'  missing icon {dmi}')
            continue
        states = set(re.findall(r'state = "([^"]*)"', Image.open(src).info.get('Description', '')))
        add_states(src, os.path.join(TEX, rsi), states)

    print(f'{len(by_name)} seeds, {len(all_paths)} produce, {len(sout) // 7} packets')
    for r, users in sorted(missing_reagents.items(), key=lambda kv: -len(kv[1])):
        print(f'  missing reagent {r}: {", ".join(users)}')
    for p, users in sorted(missing_products.items()):
        print(f'  missing product {p}: {", ".join(users)}')


if __name__ == '__main__':
    main()
