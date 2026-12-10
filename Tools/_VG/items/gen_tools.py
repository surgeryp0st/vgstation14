#!/usr/bin/env python3
"""vg13's numbers for its hand tools (code/game/objects/items/weapons/tools.dm and the multitool): force and the damage
type its sharpness gives, hitsound, w_class, toolsounds, and a welder's tank (max_fuel, start_fueled), weld_speed, lit
force and on/off sounds. Writes Tools/_VG/items/tool_stats.yml, which gen_reskin.py adds to the tools' rows, and the
sound collections in Resources/Prototypes/_VG/SoundCollections/tools.yml (don't edit either).

    python3 Tools/_VG/items/gen_tools.py ../vgstation13
    python3 Tools/_VG/items/gen_reskin.py ../vgstation13 --only VgWrench ...
"""
import os
import re
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, HERE)
import dm_types  # noqa: E402

OUT = os.path.join(HERE, 'tool_stats.yml')
SOUNDS_OUT = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'SoundCollections', 'tools.yml')
EMPTY_OUT = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Entities', 'Objects', 'Tools', 'welders_empty.yml')
ITEMS = os.path.join(HERE, 'items.yml')
SIZES = {'W_CLASS_TINY': 'Tiny', 'W_CLASS_SMALL': 'Small', 'W_CLASS_MEDIUM': 'Normal', 'W_CLASS_LARGE': 'Large',
         'W_CLASS_HUGE': 'Huge', 'W_CLASS_GIANT': 'Ginormous'}
# vg13 sound file -> ours (copied with attributions under Resources/Audio/_VG).
SOUNDS = {'sound/items/Ratchet.ogg': '/Audio/_VG/Items/ratchet.ogg',
          'sound/items/Screwdriver.ogg': '/Audio/_VG/Items/screwdriver.ogg',
          'sound/items/Screwdriver2.ogg': '/Audio/_VG/Items/screwdriver2.ogg',
          'sound/items/Wirecutter.ogg': '/Audio/_VG/Items/wirecutter.ogg',
          'sound/items/Crowbar.ogg': '/Audio/_VG/Items/crowbar.ogg',
          'sound/items/Welder.ogg': '/Audio/_VG/Items/welder.ogg',
          'sound/items/Welder2.ogg': '/Audio/_VG/Items/welder2.ogg',
          'sound/weapons/toolhit.ogg': '/Audio/_VG/weapons/toolhit.ogg',
          'sound/weapons/smash.ogg': '/Audio/_VG/weapons/smash.ogg',
          'sound/weapons/welderattack.ogg': '/Audio/_VG/weapons/welderattack.ogg'}
# vg13 welder: setWelding() lit force 15 "fire", off force 3; on with lighter1/2, off with zzzt.
WELDER_LIT_FORCE = 15
WELDER_OFF_FORCE = 3
# vg13 welder process(): a lit welder loses 1 unit with prob(5) each 2 s object tick; SS14's is per second.
WELDER_DRAIN = 0.025
# vg13 setWelding(TRUE): remove_fuel(1) to light it.
WELDER_LIT_COST = 1
# vg13 experimental process(): add_reagent(FUEL, 5) each 2 s object tick.
EXPERIMENTAL_REGEN = 5


def number(raw):
    try:
        return float(raw)
    except (TypeError, ValueError):
        return None


def num(v):
    return int(v) if v == int(v) else v


def sounds(raw):
    """toolsounds = list('a.ogg', 'b.ogg') or 'a.ogg' -> our paths."""
    return [SOUNDS[p] for p in re.findall(r"'([^']+)'", raw or '') if p in SOUNDS]


def main():
    vg = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, '..', 'vgstation13')
    types = dm_types.read_types(os.path.join(vg, 'code'), '/obj/item')
    rows = yaml.safe_load(open(os.path.join(HERE, 'reskin.yml'), encoding='utf-8'))
    tools = [r for r in rows if r['vg'].startswith('/obj/item/tool/') and '/clippers' not in r['vg']
             or r['vg'] == '/obj/item/device/multitool']

    def var(path, key):
        return dm_types.var(types, path, key, stop='/obj')

    stats, collections = {}, {}
    for row in tools:
        path, vid = row['vg'], row['id']
        welder = path.startswith('/obj/item/tool/weldingtool')
        comps, item = [], {}

        size = SIZES.get((var(path, 'w_class') or '').strip())
        if size:
            item['size'] = size

        force = WELDER_OFF_FORCE if welder else number(var(path, 'force')) or 0
        flags = var(path, 'sharpness_flags') or ''
        sharp = not welder and number(var(path, 'sharpness'))
        kind = 'Slash' if sharp and 'SHARP_BLADE' in flags else 'Piercing' if sharp and 'SHARP_TIP' in flags else 'Blunt'
        melee = {'type': 'MeleeWeapon', 'damage': {'types': {kind: num(force)}}}
        hit = sounds(f"'{(var(path, 'hitsound') or '').strip(chr(34)).strip(chr(39))}'")
        if hit:
            melee['soundHit'] = {'path': hit[0]}
        comps.append(melee)

        use = sounds(var(path, 'toolsounds'))
        tool = {'type': 'Tool'}
        if len(use) == 1:
            tool['useSound'] = {'path': use[0]}
        elif use:
            name = 'VgTool' + ''.join(p.capitalize() for p in os.path.splitext(os.path.basename(use[0]))[0].split('_'))
            collections[name] = use
            tool['useSound'] = {'collection': name}
        if welder:
            speed = number(var(path, 'weld_speed')) or 1
            if speed != 1:
                tool['speedModifier'] = num(speed)
        if len(tool) > 1:
            comps.append(tool)

        if welder:
            fuel = num(number(var(path, 'max_fuel')) or 20)
            fueled = (var(path, 'start_fueled') or 'FUEL').strip() != '0'
            comps.append({'type': 'Solution', 'solution': {
                'maxVol': fuel, 'reagents': [{'ReagentId': 'WeldingFuel', 'Quantity': fuel}] if fueled else []}})
            comps.append({'type': 'Welder', 'fuelReagent': 'WeldingFuel', 'fuelConsumption': WELDER_DRAIN,
                          'fuelLitCost': WELDER_LIT_COST})
            comps.append({'type': 'ItemToggleMeleeWeapon', 'activatedDamage': {'types': {'Heat': WELDER_LIT_FORCE}},
                          'activatedSoundOnHit': {'path': SOUNDS['sound/weapons/welderattack.ogg']}})
            comps.append({'type': 'ItemToggle', 'soundActivate': {'collection': 'VgLighter'},
                          'soundDeactivate': {'path': '/Audio/_VG/Effects/zzzt.ogg'}})
            # vg13 welders stay the same size lit.
            comps.append({'type': 'ItemToggleSize', 'activatedSize': size or 'Small'})
            if '/experimental' in path:
                comps.append({'type': 'SolutionRegeneration', 'duration': 2,
                              'generated': {'reagents': [{'ReagentId': 'WeldingFuel', 'Quantity': EXPERIMENTAL_REGEN}]}})

        stats[vid] = {'item': item, 'components': comps}

    with open(OUT, 'w', encoding='utf-8', newline='\n') as f:
        f.write('# Generated by Tools/_VG/items/gen_tools.py from vg13\'s tools; gen_reskin.py adds these to the rows. '
                'Do not edit.\n')
        yaml.safe_dump(stats, f, sort_keys=False, width=120)
    os.makedirs(os.path.dirname(SOUNDS_OUT), exist_ok=True)
    with open(SOUNDS_OUT, 'w', encoding='utf-8', newline='\n') as f:
        f.write('# Generated by Tools/_VG/items/gen_tools.py: vg13\'s tool sounds. Do not edit.\n')
        for name, files in sorted(collections.items()):
            f.write(f'\n- type: soundCollection\n  id: {name}\n  files:\n' + ''.join(f'  - {p}\n' for p in files))
    # vg13 .../empty welders (start_fueled = 0): the same welder with an empty tank.
    empty, mapped = [], {r['vg']: r['id'] for r in tools}
    for row in tools:
        path = row['vg'] + '/empty'
        if row['vg'].startswith('/obj/item/tool/weldingtool') and path in types:
            eid = row['id'] + 'Empty'
            mapped[path] = eid
            empty += [f'# vg13 {path}', '- type: entity', f'  parent: {row["id"]}', f'  id: {eid}',
                      '  suffix: Empty', '  components:', '  - type: Solution', '    solution:', '      reagents: []', '']
    with open(EMPTY_OUT, 'w', encoding='utf-8', newline='\n') as f:
        f.write('# Generated by Tools/_VG/items/gen_tools.py: vg13\'s empty welders. Do not edit.\n\n' + '\n'.join(empty))

    # The tools' vg13 paths, for the map, locker and outfit tools.
    text = open(ITEMS, encoding='utf-8').read()
    have = yaml.safe_load(text) or {}
    for path, vid in mapped.items():
        if path in have:
            text = re.sub('(?m)^' + re.escape(path) + ': .*$', f'{path}: {vid}', text)
        else:
            text = text.rstrip('\n') + f'\n{path}: {vid}\n'
    open(ITEMS, 'w', encoding='utf-8', newline='\n').write(text)
    print(f'{len(stats)} tools, {len(collections)} sound collections, {len(empty) // 10} empty welders')


if __name__ == '__main__':
    main()
