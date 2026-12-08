#!/usr/bin/env python3
"""Take SS14-only guns and ammo off the station (the user, 2026-12-07): out of lathes and research, vending machines,
locker fills, the uplink and cargo. The prototypes stay, dormant; what's taken out is left as `# VG:` comments.

    python Tools/_VG/guns/disable_ss14_guns.py

SS14-only means: an entity under Entities/Objects/Weapons/Guns that isn't an alias of a vg13 gun
(Tools/_VG/items/aliases.yml) and isn't in KEEP below. Safe to run again.
"""
import os
import re

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
PROTO = os.path.normpath(os.path.join(HERE, '..', '..', '..', 'Resources', 'Prototypes'))
GUNS = os.path.join(PROTO, 'Entities', 'Objects', 'Weapons', 'Guns')
MARK = '# VG: SS14-only gun, off the station:'

# Not firearms, toys, or things vg13 has that are ported apart from the guns.
KEEP = re.compile(r'^(SS14.*|WeaponProtoKineticAccelerator|WeaponTemperatureGun|WeaponSprayNozzle|WeaponWater.*|LauncherSyringe'
                  r'|LauncherCreamPie|BorgLauncherCreamPie|WeaponStaff.*|WeaponWand.*|WeaponGrapplingGun|WeaponTetherGun.*'
                  r'|WeaponForceGun.*|WeaponTileGun.*|WeaponNaniteGun|WeaponOilGun|CartridgeNanite|CartridgeCap|BoxCartridgeCap'
                  r'|SpeedLoaderCap|BoxDonkSoftBox|MagazineFoamBox|WeaponImprovisedPneumaticCannon.*|BowImprovised'
                  r'|CannonBall.*|WeaponLauncherPirateCannon|WeaponLauncherAdmeme.*|.*Xenoborg|WeaponTurret.*|WeaponEnergyTurret.*'
                  r'|WeaponPistolCHIMP.*|WeaponParticleDecelerator|Grenade.*|MagazineGrenade.*|WeaponLauncherChinaLake|WeaponLauncherHydra.*|WeaponBehonkerLaser)$')


class Loader(yaml.SafeLoader):
    pass


Loader.add_multi_constructor('!', lambda l, s, n: None)


def ss14_only():
    aliases = yaml.safe_load(open(os.path.join(HERE, '..', 'items', 'aliases.yml'), encoding='utf-8'))
    ids = set()
    for dirpath, _, files in os.walk(GUNS):
        if 'Projectiles' in dirpath or 'Turrets' in dirpath:
            continue
        for f in files:
            for e in yaml.load(open(os.path.join(dirpath, f), encoding='utf-8'), Loader) or []:
                if e.get('type') == 'entity' and not e.get('abstract'):
                    ids.add(e['id'])
    return {i for i in ids if i not in aliases and not KEEP.match(i)}


def indent(line):
    return len(line) - len(line.lstrip(' '))


def comment(line):
    return ' ' * indent(line) + MARK + ' ' + line.strip()


def strip_entries(path, ids):
    """Comment out list entries ("- Id", "- id: Id" with what hangs under it) and "Id: n" map entries."""
    lines = open(path, encoding='utf-8').read().split('\n')
    out, changed, i = [], 0, 0
    while i < len(lines):
        line = lines[i]
        m = re.match(r'^\s*(?:- (?:id: )?|)([A-Za-z0-9_]+)(?::\s*\d+)?\s*(#.*)?$', line)
        if m and m.group(1) in ids and not line.lstrip().startswith('#') and not re.match(r'^\s*id:', line):
            out.append(comment(line))
            changed += 1
            i += 1
            # What belongs to a "- id:" entry: the more-indented lines after it.
            if re.match(r'^\s*- id: ', line):
                while i < len(lines) and lines[i].strip() and indent(lines[i]) > indent(line):
                    out.append(comment(lines[i]))
                    i += 1
            continue
        out.append(line)
        i += 1
    if not changed:
        return 0
    # A list left with nothing in it.
    fixed = []
    for j, line in enumerate(out):
        m = re.match(r'^(\s*)(recipes|recipeUnlocks|children|contents):\s*$', line)
        if m:
            k = j + 1
            while k < len(out) and (out[k].strip().startswith('#') or not out[k].strip()):
                k += 1
            if k >= len(out) or indent(out[k]) < indent(line) or (indent(out[k]) == indent(line) and not out[k].lstrip().startswith('- ')):
                line = f'{m.group(1)}{m.group(2)}: [] # VG'
                # A technology with nothing left to unlock isn't offered.
                if m.group(2) == 'recipeUnlocks':
                    line += f'\n{m.group(1)}hidden: true # VG: nothing left to unlock'
        fixed.append(line)
    open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(fixed))
    return changed


def strip_blocks(path, wanted, gone=None):
    """Comment out whole prototypes for which wanted(block) is true; their ids are added to gone."""
    text = open(path, encoding='utf-8').read()
    blocks = re.split(r'(?m)^(?=- type: )', text)
    changed = 0
    for n, block in enumerate(blocks):
        if block.startswith('- type: ') and wanted(block):
            if gone is not None:
                gone.add(re.search(r'(?m)^  id: (\w+)', block).group(1))
            body = block.rstrip('\n')
            blocks[n] = '\n'.join((MARK + ' ' + l) if l.strip() else l for l in body.split('\n')) + block[len(body):]
            changed += 1
    if changed:
        open(path, 'w', encoding='utf-8', newline='\n').write(''.join(blocks))
    return changed


def files(*rel):
    root = os.path.join(PROTO, *rel)
    for dirpath, _, names in os.walk(root):
        for f in sorted(names):
            if f.endswith('.yml'):
                yield os.path.join(dirpath, f)


def main():
    ids = ss14_only()
    print(f'{len(ids)} SS14-only guns and ammo')
    word = re.compile(r'(?<![A-Za-z0-9_])(' + '|'.join(sorted(ids, key=len, reverse=True)) + r')(?![A-Za-z0-9_])')
    total = 0
    for group in (('Recipes', 'Lathes', 'Packs'), ('Research',), ('Catalog', 'VendingMachines', 'Inventories'),
                  ('Catalog', 'Fills', 'Lockers')):
        for path in files(*group):
            n = strip_entries(path, ids)
            if n:
                print(f'{os.path.relpath(path, PROTO)}: {n} entries')
                total += n

    # Uplink listings that sell one.
    for path in files('Catalog', 'UplinkCatalog'):
        n = strip_blocks(path, lambda b: any(m.group(1) in ids for m in re.finditer(r'(?m)^  productEntity: (\w+)', b)))
        if n:
            print(f'{os.path.relpath(path, PROTO)}: {n} listings')
            total += n

    # Cargo products whose crate holds one.
    crates = {}
    for path in files('Catalog', 'Fills', 'Crates'):
        for block in re.split(r'(?m)^(?=- type: )', open(path, encoding='utf-8').read()):
            m = re.search(r'(?m)^  id: (\w+)', block)
            if m and word.search('\n'.join(l for l in block.split('\n') if not l.lstrip().startswith('#'))):
                crates[m.group(1)] = True
    products = {m.group(1) for path in files('Catalog', 'Cargo')
                for m in re.finditer(MARK + r'   id: (\w+)', open(path, encoding='utf-8').read())}
    for path in files('Catalog', 'Cargo'):
        n = strip_blocks(path, lambda b: b.startswith('- type: cargoProduct') and
                         any(m.group(1) in crates or m.group(1) in ids for m in re.finditer(r'(?m)^  product: (\w+)', b)),
                         products)
        if n:
            print(f'{os.path.relpath(path, PROTO)}: {n} products')
            total += n
    # Cargo gift events that sent one of those products.
    total += strip_entries(os.path.join(PROTO, 'GameRules', 'cargo_gifts.yml'), products)
    print(f'{total} taken out')


if __name__ == '__main__':
    main()
