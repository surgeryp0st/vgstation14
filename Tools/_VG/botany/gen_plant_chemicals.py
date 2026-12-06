# Gives SS14's plants (Resources/Prototypes/Hydroponics/plants.yml) the chemicals of their vg13 counterparts
# (vgstation13 code/modules/hydroponics/seeds.dm `chems`). Run from the repo root, with ../vgstation13 checked out:
#
#   python Tools/_VG/botany/gen_plant_chemicals.py [path to vgstation13]
#
# vg13 grows min + round(potency / divisor) of each chemical (grown.dm); SS14 grows min + potency / divisor, clamped to
# max, so max is min + 100 / divisor (SS14's potency tops out at 100). Each rewritten block is marked "# VG:"; plants
# with no vg13 counterpart, or whose vg13 chemicals aren't ported, keep SS14's. Running it again rewrites the same blocks.
import os
import re
import sys

VG = sys.argv[1] if len(sys.argv) > 1 else '../vgstation13'
PLANTS = 'Resources/Prototypes/Hydroponics/plants.yml'

# SS14 plant prototype -> vg13 seed datum.
COUNTERPARTS = {
    'WheatPlants': 'wheat',
    'BananaPlants': 'banana',
    'CarrotPlants': 'carrots',
    'LemonPlants': 'lemon',
    'LimePlants': 'lime',
    'OrangePlants': 'orange',
    'PotatoPlants': 'potato',
    'SugarcanePlants': 'sugarcane',
    'TowercapPlants': 'mushroom/towercap',
    'TomatoPlants': 'tomato',
    'BlueTomatoPlants': 'tomato/blue',
    'BloodTomatoPlants': 'tomato/blood',
    'KillerTomatoPlants': 'tomato/killer',
    'EggplantPlants': 'eggplant',
    'CabbagePlants': 'cabbage',
    'GarlicPlants': 'garlic',
    'ApplePlants': 'apple',
    'GoldenApplePlants': 'apple/gold',
    'CornPlants': 'corn',
    'ChanterellePlants': 'mushroom',
    'NettlePlants': 'nettle',
    'DeathNettlePlants': 'nettle/death',
    'ChiliPlants': 'chili',
    'ChillyPlants': 'chili/ice',
    'PoppyPlants': 'flower/poppy',
    'AmbrosiaVulgarisPlants': 'ambrosia',
    'AmbrosiaDeusPlants': 'ambrosia/deus',
    'FlyAmanitaPlants': 'mushroom/poison',
    'RicePlants': 'rice',
    'SoybeanPlants': 'soybean',
    'KoibeanPlants': 'koiseed',
    'GrapePlants': 'grapes',
    'WatermelonPlants': 'watermelon',
    'CocoaPlants': 'cocoa',
    'BerryPlants': 'berry',
    'PumpkinPlants': 'pumpkin',
    'CherryPlants': 'cherries',
}

# vg13 reagent id -> ours, where the reagent prototype isn't simply vg13's id (or SS14's id with another case).
REAGENTS = {
    'capsaicin': 'CapsaicinOil',
    'lube': 'SpaceLube',
    'banana': 'JuiceBanana',
    'coco': 'CocoaPowder',
}


def vg_chems():
    defines = {}
    for line in open(os.path.join(VG, '__DEFINES/reagents.dm'), encoding='latin-1'):
        m = re.match(r'#define\s+(\w+)\s+"([^"]+)"', line)
        if m:
            defines[m.group(1)] = m.group(2)
    seeds = {}
    text = open(os.path.join(VG, 'code/modules/hydroponics/seeds.dm'), encoding='latin-1').read()
    for block in re.split(r'\n(?=/datum/seed/)', text):
        m = re.match(r'/datum/seed/([\w/]+)\s*\n', block)
        c = re.search(r'^\s*chems = list\((.*)\)\s*$', block, re.M)
        if not m or not c:
            continue
        chems = []
        for rid, args in re.findall(r'(\w+)\s*=\s*list\(([^)]*)\)', c.group(1)):
            nums = [float(x) for x in args.split(',') if x.strip()]
            chems.append((defines.get(rid, rid), nums[0], nums[1] if len(nums) > 1 else 0))
        seeds[m.group(1)] = chems
    return seeds


def reagent_ids():
    ids = set()
    for root, _, files in os.walk('Resources/Prototypes'):
        for f in files:
            if f.endswith('.yml'):
                text = open(os.path.join(root, f), encoding='utf-8').read()
                ids.update(re.findall(r'- type: reagent\n(?:  .*\n)*?  id: (\S+)', text))
    return ids


def num(x):
    return f'{x:g}'


def main():
    seeds = vg_chems()
    ids = reagent_ids()
    lower = {i.lower(): i for i in ids}
    missing = set()

    def ours(rid):
        if rid in REAGENTS:
            return REAGENTS[rid]
        if rid in ids:
            return rid
        return lower.get(rid.lower()) or lower.get(rid.lower().replace('_', ''))

    text = open(PLANTS, encoding='utf-8').read()
    blocks = re.split(r'\n(?=- type: )', text)
    for i, block in enumerate(blocks):
        m = re.search(r'^  id: (\w+)\s*$', block, re.M)
        if not m or m.group(1) not in COUNTERPARTS:
            continue
        seed = COUNTERPARTS[m.group(1)]
        lines = []
        for rid, low, div in seeds.get(seed, []):
            reagent = ours(rid)
            if reagent is None:
                missing.add(rid)
                continue
            lines.append(f'      {reagent}:')
            lines.append(f'        min: {num(low)}')
            if div:
                lines.append(f'        max: {num(round(low + 100 / div, 2))}')
                lines.append(f'        potencyDivisor: {num(div)}')
            else:
                lines.append(f'        max: {num(low)}')
        if not lines:
            continue
        new = (f"  # VG: vg13's chemicals (/datum/seed/{seed}), by Tools/_VG/botany/gen_plant_chemicals.py\n"
               '  - type: PlantChemicals\n    chemicals:\n' + '\n'.join(lines) + '\n')
        block = re.sub(r"  # VG: vg13's chemicals [^\n]*\n", '', block)
        chem = re.search(r'  - type: PlantChemicals\n    chemicals:\n(?:      .*\n?)*', block)
        if chem:
            block = block[:chem.start()] + new + block[chem.end():]
        else:
            block = block.rstrip('\n') + '\n' + new
        blocks[i] = block.rstrip('\n') + ('\n' if i < len(blocks) - 1 else '\n')

    out = '\n'.join(b.rstrip('\n') + '\n' for b in blocks)
    open(PLANTS, 'w', encoding='utf-8', newline='\n').write(out)
    if missing:
        print('vg13 chemicals not ported, left out:', ', '.join(sorted(missing)))


main()
