#!/usr/bin/env python3
"""vg13's boxes, first-aid kits and toolboxes as prototypes on SS14's storage items, with vg13's names, descriptions,
sprites and contents (items_to_spawn). Contents are looked up in items.yml and dmm2map's mapping.yml.

    python Tools/_VG/items/gen_storage.py ../vgstation13 [--report]
"""
import os
import re
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, HERE)
sys.path.insert(0, os.path.join(HERE, '..'))
sys.path.insert(0, os.path.join(HERE, '..', 'clothing'))
import dm_types  # noqa: E402

VG = sys.argv[1]
P = '/obj/item/weapon/storage/'

# vg13 type (under /obj/item/weapon/storage/), prototype id, SS14 parent.
ITEMS = [
    ('box', 'VgBox', 'SS14BoxCardboard'),
    ('box/beakers', 'VgBoxBeakers', 'VgBox'),
    ('box/bodybags', 'VgBoxBodybags', 'VgBox'),
    ('box/donkpockets', 'VgBoxDonkpockets', 'VgBox'),
    ('box/flashbangs', 'VgBoxFlashbangs', 'VgBox'),
    ('box/gloves', 'VgBoxGloves', 'VgBox'),
    ('box/handcuffs', 'VgBoxHandcuffs', 'VgBox'),
    ('box/ids', 'VgBoxIds', 'VgBox'),
    ('box/inflatables', 'VgBoxInflatables', 'VgBox'),
    ('box/lights', 'VgBoxLights', 'VgBox'),
    ('box/lights/tubes', 'VgBoxLightsTubes', 'VgBoxLights'),
    ('box/lights/mixed', 'VgBoxLightsMixed', 'VgBoxLights'),
    ('box/lights/he', 'VgBoxLightsHe', 'VgBoxLights'),
    ('box/lights/empty', 'VgBoxLightsEmpty', 'VgBoxLights'),
    ('box/masks', 'VgBoxMasks', 'VgBox'),
    ('box/monkeycubes', 'VgBoxMonkeycubes', 'VgBox'),
    ('box/mousetraps', 'VgBoxMousetraps', 'VgBox'),
    ('box/pillbottles', 'VgBoxPillbottles', 'VgBox'),
    ('box/syringes', 'VgBoxSyringes', 'VgBox'),
    ('firstaid/regular/empty', 'VgFirstAidEmpty', 'SS14Medkit'),
    ('firstaid/regular', 'VgFirstAid', 'VgFirstAidEmpty'),
    ('firstaid/fire', 'VgFirstAidFire', 'VgFirstAidEmpty'),
    ('firstaid/toxin', 'VgFirstAidToxin', 'VgFirstAidEmpty'),
    ('firstaid/o2', 'VgFirstAidO2', 'VgFirstAidEmpty'),
    ('firstaid/internalbleed', 'VgFirstAidInternalBleed', 'VgFirstAidEmpty'),
    ('toolbox', 'VgToolbox', 'ToolboxBase'),
    ('toolbox/emergency', 'VgToolboxEmergency', 'VgToolbox'),
    ('toolbox/mechanical', 'VgToolboxMechanical', 'VgToolbox'),
    ('toolbox/electrical', 'VgToolboxElectrical', 'VgToolbox'),
]


def spawn_list(code_dir):
    """items_to_spawn of every storage type: path -> [(item path, amount)]."""
    out = {}
    for root, _, files in os.walk(code_dir):
        for f in files:
            if not f.endswith('.dm'):
                continue
            text = open(os.path.join(root, f), encoding='utf-8', errors='replace').read()
            for m in re.finditer('(?m)^(/obj/item/weapon/storage/[A-Za-z0-9_/]+)[ \t]*(?://.*)?$', text):
                body = text[m.end():]
                end = re.search('(?m)^[^\t\n ]', body)
                body = body[:end.start()] if end else body
                s = re.search('(?m)^\titems_to_spawn = list[(]', body)
                if not s:
                    continue
                depth, i = 1, s.end()
                while depth and i < len(body):
                    depth += {'(': 1, ')': -1}.get(body[i], 0)
                    i += 1
                inner = re.sub('//.*', '', body[s.end():i - 1])
                items = []
                for part in re.split(',(?![^(]*[)])', inner):
                    part = part.strip()
                    if not part:
                        continue
                    pm = re.match('(/obj/[A-Za-z0-9_/]+)(?: *= *([A-Za-z0-9_]+))?$', part)
                    if not pm:
                        items.append((part, 1))
                        continue
                    amount = pm.group(2) or '1'
                    items.append((pm.group(1), 7 if amount == 'BOX_SPACE' else int(amount)))
                out[m.group(1)] = items
    return out


# Contents the tables don't name, or name too loosely (exact vg13 type -> prototype; None: not ported, left out).
CONTENTS = {
    '/obj/item/weapon/grenade/flashbang': 'GrenadeFlashBang',
    '/obj/item/weapon/card/id': 'PassengerIDCard',
    '/obj/item/inflatable/door': 'InflatableDoorStack1',
    '/obj/item/inflatable/wall': 'InflatableWallStack1',
    '/obj/item/device/assembly/mousetrap': 'Mousetrap',
    '/obj/item/weapon/storage/pill_bottle': 'PillCanister',
    '/obj/item/clothing/suit/spaceblanket': None,
    '/obj/item/weapon/reagent_containers/pill/kelotane': 'PillKelotane',
    '/obj/item/weapon/reagent_containers/pill/dexalin': 'PillDexalin',
    '/obj/item/weapon/reagent_containers/pill/antitox': 'VgPillAntitox',
    '/obj/item/weapon/reagent_containers/hypospray/autoinjector': 'VgAutoinjector',
    '/obj/item/weapon/reagent_containers/hypospray/autoinjector/biofoam_injector': 'VgBiofoamInjector',
    '/obj/item/weapon/reagent_containers/syringe/antiviral': 'VgSyringeSpaceacillin',
    '/obj/item/weapon/reagent_containers/syringe/antitoxin': 'VgSyringeAntiToxin',
    '/obj/item/weapon/reagent_containers/syringe/inaprovaline': 'SyringeInaprovaline',
    '/obj/item/tool/crowbar/red': 'CrowbarRed',
    '/obj/item/stack/cable_coil/random/etoolbox': 'VgCableCoilRandomToolbox',
    '/obj/item/weapon/extinguisher/mini': 'FireExtinguisherMini',
    '/obj/item/weapon/light/tube': 'VgLightTube',
    '/obj/item/weapon/light/tube/he': 'VgLightTubeHighEfficiency',
    '/obj/item/weapon/light/bulb': 'VgLightBulb',
    '/obj/item/weapon/light/bulb/he': 'VgLightBulbHighEfficiency',
}

# Contents vg13 makes in New() instead of items_to_spawn.
EXTRA = {
    'box/bodybags': [('BodyBagFolded', 6)],
    'box/donkpockets': [('VgFoodDonkpocket', 6)],
    # vg13 picks a flashlight (20), a box of flares (30) or a flare (50), and adds a radio.
    'toolbox/emergency': [('Flare', 1), ('RadioHandheld', 1)],
}

# Components vg13 sets that SS14's box doesn't have (YAML lines, under `components:`).
COMPONENTS = {
    # vg13 can_only_hold tubes and bulbs; the tag is what the light replacer takes as a supply or waste box.
    'box/lights': ['  - type: Storage', '    whitelist:', '      components:', '      - LightBulb',
                   '  - type: Tag', '    tags:', '    - BoxCardboard', '    - VgLightBox'],
    # vg13 toolboxes have no open sprite; SS14's ToolboxBase swaps to icon-open when opened.
    'toolbox': ['  - type: GenericVisualizer', '    visuals:', '      enum.StorageVisuals.Open:', '        base:',
                '          True: { state: icon }', '          False: { state: icon }'],
}

DESC = {
    'box/flashbangs': 'WARNING: Do not use without reading these precautions! These devices are extremely dangerous and '
                      'can cause blindness or deafness if used incorrectly. EXERCISE CAUTION REGARDLESS OF CIRCUMSTANCES',
}


def lookup(tables, path):
    if path in CONTENTS:
        return CONTENTS[path]
    return tables.get(path)


def clean(text):
    if text is None:
        return None
    text = re.sub('<[^>]*>', '', text)
    text = re.sub(chr(92) * 2 + '(improper|proper) ?', '', text)
    return text.strip()


def main():
    import subprocess
    types = dm_types.read_types(os.path.join(VG, 'code'), '/obj/item/weapon/storage')
    spawns = spawn_list(os.path.join(VG, 'code'))
    tables = {}
    for name in ('items.yml', 'hand.yml'):
        tables.update({k: v for k, v in yaml.safe_load(open(os.path.join(HERE, name), encoding='utf-8')).items() if v})

    out = ["# Generated by Tools/_VG/items/gen_storage.py from vgstation13; edit the generator, not this.",
           "# vg13's boxes, first-aid kits and toolboxes: names, descriptions, sprites and contents (items_to_spawn), on",
           "# SS14's storage items. What fits is vg13's (VgStorageSystem)."]
    missing = []
    for sub, pid, parent in ITEMS:
        path = P + sub
        v = lambda key: dm_types.var(types, path, key)
        icon, state = v('icon'), v('icon_state')
        held = v('item_state') or state
        hands = v('inhand_states') or ''
        left = re.search('"left_hand" = \'([^\']+)\'', hands)
        right = re.search('"right_hand" = \'([^\']+)\'', hands)
        rsi = os.path.join(ROOT, 'Resources', 'Textures', '_VG', 'obj', 'storage', 'items', pid[2:].lower() + '.rsi')
        args = [sys.executable, os.path.join(HERE, '..', 'clothing', 'vg_clothing_rsi.py'), VG, rsi, f'icon={icon}:{state}']
        has_hands = False
        if left and right:
            from PIL import Image
            names = re.findall('state = "([^"]*)"', Image.open(os.path.join(VG, left.group(1))).info['Description'])
            if held in names:
                args += [f'inhand-left={left.group(1)}:{held}', f'inhand-right={right.group(1)}:{held}']
                has_hands = True
        subprocess.run(args, check=True)

        items = None
        p = path
        while p != '/obj/item/weapon' and items is None:
            items = spawns.get(p)
            p = p.rsplit('/', 1)[0]
        fill = []
        for item, amount in items or []:
            proto = lookup(tables, item)
            if proto is None:
                missing.append(f'{pid}: {item}')
                continue
            fill.append((proto, amount))
        fill += EXTRA.get(sub, [])

        sprite = '_VG/obj/storage/items/' + pid[2:].lower() + '.rsi'
        out += ['', f'# vg13 {path}', '- type: entity', f'  parent: {parent}', f'  id: {pid}',
                f'  name: {yaml.safe_dump(clean(v("name")), default_style=chr(34), width=10000).strip()}',
                f'  description: {yaml.safe_dump(DESC.get(sub) or clean(v("desc")), default_style=chr(34), width=10000).strip()}',
                '  components:', '  - type: Sprite', f'    sprite: {sprite}', '    layers:', '    - state: icon'] + (
                ['      map: [ base ]'] if sub.startswith('toolbox') else []) + [
                '  - type: Item', f'    sprite: {sprite}', '    heldPrefix: null']
        out += COMPONENTS.get(sub, [])
        if items == [] and parent != 'SS14BoxCardboard' and not fill:
            # vg13 items_to_spawn = list(): none of its parent's contents.
            out += ['  - type: EntityTableContainerFill', '    containers:', '      storagebase: !type:AllSelector',
                    '        children: []']
        if fill:
            out += ['  - type: EntityTableContainerFill', '    containers:', '      storagebase: !type:AllSelector',
                    '        children:']
            for proto, amount in fill:
                out.append(f'        - id: {proto}')
                if amount != 1:
                    out.append(f'          amount: {amount}')
    dest = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Entities', 'Objects', 'Storage', 'storage_items.yml')
    os.makedirs(os.path.dirname(dest), exist_ok=True)
    open(dest, 'w', encoding='utf-8', newline=chr(10)).write(chr(10).join(out) + chr(10))
    print(f'{len(ITEMS)} items; contents not ported:')
    for m in missing:
        print('  ' + m)


if __name__ == '__main__':
    main()
