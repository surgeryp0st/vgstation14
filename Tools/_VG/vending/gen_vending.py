#!/usr/bin/env python3
"""Generates vg13's vending machines (code/game/machinery/vending.dm) for the SS14 machines they stand in for:
the stock (an SS14 vendingMachineInventory), prices, premium stock, ads and slogans (a vgVending prototype, applied by
VgVendingSystem), and the stock items the port didn't have yet (vg13's cups and cans, with vg13's sprites and
reagents).

    python3 Tools/_VG/vending/gen_vending.py [../vgstation13]

Writes Resources/Prototypes/_VG/Catalog/vending.yml, Resources/Prototypes/_VG/Entities/Objects/Consumable/
drinks_vending.yml and Resources/Locale/en-US/_VG/vending/vending_vg.ftl, and converts the drink sprites. The SS14
machine's `pack:` has to point at the generated inventory (a `# VG` line in vending_machines.yml). Stock items with no
port entity yet are listed at the end and left out.
"""
import json
import os
import re
import subprocess
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, os.path.join(HERE, '..', 'kitchen'))
sys.path.insert(0, os.path.join(HERE, '..'))

import vg_food  # noqa: E402
from gen_food import camel, reagent_mapper, rsi_for, yaml_str  # noqa: E402

VG = sys.argv[1] if len(sys.argv) > 1 else os.path.join(ROOT, '..', 'vgstation13')
FOOD = '/obj/item/weapon/reagent_containers/food'
SNACKS = FOOD + '/snacks'
DRINKS = FOOD + '/drinks'
CONTAINERS = '/obj/item/weapon/reagent_containers'
FANCY = '/obj/item/weapon/storage/fancy'

# vg13 machine -> (SS14 machine it stands in for, generated inventory id).
MACHINES = {
    'snack': ('VendingMachineSnack', 'VgGetmoreChocolateCorpInventory'),
    'coffee': ('VendingMachineCoffee', 'VgHotDrinksInventory'),
    'cola': ('VendingMachineCola', 'VgRobustSoftdrinksInventory'),
    'discount': ('VendingMachineDiscount', 'VgDiscountDansInventory'),
    'dinnerware': ('VendingMachineDinnerware', 'VgDinnerwareInventory'),
    'cigarette': ('VendingMachineCigs', 'VgCigaretteMachineInventory'),
    'wallmed1': ('VendingMachineWallMedical', 'VgNanoMedWallInventory'),
    'wallmed2': ('VgVendingMachineWallMedical2', 'VgNanoMedWall2Inventory'),
    'medical': ('VendingMachineMedical', 'VgNanoMedPlusInventory'),
    'boozeomat': ('VendingMachineBooze', 'VgBoozeOMatInventory'),
    'hydronutrients': ('VendingMachineNutri', 'VgNutriMaxInventory'),
    'tool': ('VendingMachineYouTool', 'VgYouToolInventory'),
    'assist': ('VendingMachineVendomat', 'VgStockProInventory'),
    'robotics': ('VendingMachineRobotics', 'VgRobotechDeluxeInventory'),
    'security': ('VendingMachineSec', 'VgSecTechInventory'),
    'engivend': ('VendingMachineEngivend', 'VgEngiVendInventory'),
}

# Stock items the name match got wrong or couldn't decide.
HAND = {
    SNACKS + '/grown/potato': 'VgProducePotato',
    DRINKS + '/soda_cans/space_up': 'DrinkSpaceUpCan',
    '/obj/item/weapon/tray': 'VgServingTray',
    FOOD + '/condiment/vinegar': 'VgCondimentVinegar',
    '/obj/item/weapon/kitchen/utensil/fork': 'VgFork',
    '/obj/item/weapon/kitchen/utensil/knife': 'VgKnifeSmall',
    '/obj/item/weapon/kitchen/utensil/knife/large': 'VgKitchenKnife',
    '/obj/item/weapon/kitchen/utensil/knife/large/butch': 'VgButchersCleaver',
    '/obj/item/weapon/kitchen/rollingpin': 'VgRollingPin',
    '/obj/item/weapon/kitchen/utensil/spoon': 'VgSpoon',
    '/obj/item/weapon/kitchen/utensil/spork': 'VgSpork',
    FOOD + '/condiment/discount': 'VgTrashPacketDiscount',
    FOOD + '/condiment/small/discount': 'VgTrashPacketDiscount',
    # Cigarette machine (packets: Smokeables/cig_packs.yml).
    FANCY + '/cigarettes': 'VgCigPack',
    FANCY + '/cigarettes/goldencarp': 'VgCigPackGoldenCarp',
    FANCY + '/cigarettes/starlights': 'VgCigPackStarlights',
    FANCY + '/cigarettes/ntstandard': 'VgCigPackNtStandard',
    FANCY + '/cigarettes/luckystrike': 'VgCigPackLuckyStrike',
    FANCY + '/cigarettes/spaceports': 'VgCigPackSpaceports',
    FANCY + '/cigarettes/shoalsticks': 'VgCigPackShoalSticks',
    FANCY + '/cigarettes/redsuits': 'VgCigPackRedSuits',
    FANCY + '/cigarettes/luckystrikedeluxe': 'VgCigPackLuckyStrikeDeluxe',
    '/obj/item/weapon/lighter/zippo': 'FlippoLighter',
    '/obj/item/clothing/mask/cigarette/cigar/havana': 'CigarGold',
    # NanoMeds (Chemistry/medicine.yml).
    CONTAINERS + '/syringe/inaprovaline': 'SyringeInaprovaline',
    CONTAINERS + '/syringe/antitoxin': 'VgSyringeAntiToxin',
    CONTAINERS + '/syringe/antiviral': 'VgSyringeSpaceacillin',
    CONTAINERS + '/pill/tox': 'VgPillTox',
    CONTAINERS + '/pill/stox': 'VgPillStox',
    CONTAINERS + '/pill/antitox': 'VgPillAntitox',
    CONTAINERS + '/glass/bottle/stoxin': 'VgBottleStoxin',
    CONTAINERS + '/glass/bottle/toxin': 'VgBottleToxin',
    CONTAINERS + '/glass/bottle/charcoal': 'VgBottleCharcoal',
    CONTAINERS + '/glass/beaker/vial': 'ChemistryEmptyVial',
    '/obj/item/weapon/storage/pill_bottle': 'PillCanister',
    '/obj/item/device/antibody_scanner': 'VgImmunityScanner',
    '/obj/item/stack/medical/splint': 'VgSplint',
    '/obj/item/weapon/thermometer': 'VgThermometer',
    # Booze-O-Mat: the bottles SS14 has under the same labels.
    DRINKS + '/bottle/gin': 'DrinkGinBottleFull',
    DRINKS + '/bottle/whiskey': 'DrinkWhiskeyBottleFull',
    DRINKS + '/bottle/tequila': 'DrinkTequilaBottleFull',
    DRINKS + '/bottle/vodka': 'DrinkVodkaBottleFull',
    DRINKS + '/bottle/vermouth': 'DrinkVermouthBottleFull',
    DRINKS + '/bottle/rum': 'DrinkRumBottleFull',
    DRINKS + '/bottle/wine': 'DrinkWineBottleFull',
    DRINKS + '/bottle/cognac': 'DrinkCognacBottleFull',
    DRINKS + '/bottle/kahlua': 'DrinkCoffeeLiqueurBottleFull',
    DRINKS + '/bottle/sake': 'DrinkSakeBottleFull',
    DRINKS + '/bottle/bluecuracao': 'DrinkBlueCuracaoBottleFull',
    DRINKS + '/bottle/champagne': 'DrinkChampagneBottleFull',
    DRINKS + '/ale': 'DrinkAleBottleFull',
    DRINKS + '/bottle/orangejuice': 'DrinkJuiceOrangeCarton',
    DRINKS + '/bottle/tomatojuice': 'DrinkJuiceTomatoCarton',
    DRINKS + '/bottle/limejuice': 'DrinkJuiceLimeCarton',
    DRINKS + '/bottle/cream': 'DrinkCreamCarton',
    DRINKS + '/soda_cans/tonic': 'DrinkTonicWaterCan',
    DRINKS + '/soda_cans/sodawater': 'DrinkSodaWaterCan',
    # NutriMax (Chemistry/botany_bottles.yml).
    CONTAINERS + '/glass/bottle/eznutrient': 'VgBottleEZNutrient',
    CONTAINERS + '/glass/bottle/left4zed': 'VgBottleLeft4Zed',
    CONTAINERS + '/glass/bottle/robustharvest': 'VgBottleRobustHarvest',
    CONTAINERS + '/glass/bottle/insecticide': 'VgBottleInsecticide',
    CONTAINERS + '/glass/bottle/ammonia': 'VgBottleAmmonia',
    CONTAINERS + '/glass/bottle/diethylamine': 'VgBottleDiethylamine',
    # YouTool, StockPro, Robotech Deluxe.
    '/obj/item/tool/weldingtool/hugetank': 'WelderIndustrial',
    '/obj/item/device/assembly/prox_sensor': 'VgProxSensor',
    '/obj/item/device/assembly/igniter': 'VgAssemblyIgniter',
    '/obj/item/device/assembly/signaler': 'VgSignaler',
    '/obj/item/device/assembly/infra': 'VgInfraredEmitter',
    '/obj/item/device/assembly/timer': 'VgAssemblyTimer',
    '/obj/item/weapon/stock_parts/manipulator': 'VgManipulator',
    '/obj/item/weapon/stock_parts/micro_laser': 'VgMicroLaser',
    '/obj/item/weapon/stock_parts/matter_bin': 'VgMatterBin',
    '/obj/item/weapon/stock_parts/scanning_module': 'VgScanningModule',
    '/obj/item/weapon/stock_parts/capacitor': 'VgCapacitor',
    '/obj/item/weapon/stock_parts/console_screen': 'VgConsoleScreen',
    # SecTech.
    '/obj/item/weapon/grenade/flashbang': 'GrenadeFlashBang',
    '/obj/item/weapon/grenade/chem_grenade/teargas': 'TearGasGrenade',
    '/obj/item/weapon/legcuffs/bolas': 'Bola',
    '/obj/item/taperoll/police': 'VgTapeRollPolice',
    '/obj/item/clothing/glasses/sunglasses/security': 'ClothingEyesGlassesSecurity',
    # Engi-Vend.
    '/obj/item/weapon/circuitboard/air_alarm': 'AirAlarmElectronics',
    '/obj/item/weapon/circuitboard/fire_alarm': 'FireAlarmElectronics',
    '/obj/item/weapon/intercom_electronics': 'IntercomElectronics',
    '/obj/item/taperoll/engineering': 'VgTapeRollEngineering',
    '/obj/item/taperoll/atmos': 'VgTapeRollAtmos',
    '/obj/item/weapon/cell/potato': 'PowerCellPotato',
    '/obj/item/weapon/grenade/chem_grenade/metalfoam': 'MetalFoamGrenade',
    CONTAINERS + '/glass/bottle/sacid': 'VgBottleSulphuricAcid',
}

# Stock that isn't ported yet and must not be matched by name or generated as a plain drink: bottles whose reagents
# the port lacks, and the O- blood bag (SS14's blood pack is a healing item).
LEFT_OUT = {
    CONTAINERS + '/blood/OMinus',
    DRINKS + '/bottle/triplesec', DRINKS + '/bottle/bitters', DRINKS + '/bottle/schnapps',
    DRINKS + '/bottle/fireballwhisky', DRINKS + '/bottle/pwine',
}

CAN = DRINKS + '/soda_cans'

# Drinks whose New() picks at random: the first pick, as (name, desc, {vg13 reagent: units}).
FIXED = {
    DRINKS + '/tea': ('Duke Purple Tea', 'An insult to Duke Purple is an insult to the Space Queen! Any proper '
                      'gentleman will fight you, if you sully this tea.', {'TEA': 30}),
}
OUT_PROTO = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Catalog', 'vending.yml')
OUT_DRINKS = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Entities', 'Objects', 'Consumable', 'drinks_vending.yml')
OUT_FTL = os.path.join(ROOT, 'Resources', 'Locale', 'en-US', '_VG', 'vending', 'vending_vg.ftl')
HEADER = '# Generated by Tools/_VG/vending/gen_vending.py from vgstation13; edit the generator, not this.\n'


def proto_ids():
    ids = set()
    for root, _, files in os.walk(os.path.join(ROOT, 'Resources', 'Prototypes')):
        for f in files:
            if f.endswith('.yml') and os.path.join(root, f) != OUT_DRINKS:
                text = open(os.path.join(root, f), encoding='utf-8', errors='replace').read()
                ids.update(re.findall(r'^  id: (\S+)', text, re.M))
    return ids


def ftl_text(s):
    s = re.sub(r'\\(improper|proper|the|a|an)\s*', '', s).replace('\\', '')
    return s.replace('{', '{"{"}').replace('}', '{"}"}').strip()


def main():
    tmp = os.path.join(ROOT, 'Tools', '_VG', 'vending', '.vg_vending.json')
    subprocess.run([sys.executable, os.path.join(HERE, 'vg_parse.py'), VG, tmp], check=True, capture_output=True)
    machines = json.load(open(tmp))['machines']
    os.remove(tmp)

    items = yaml.safe_load(open(os.path.join(HERE, '..', 'items', 'items.yml'), encoding='utf-8')) or {}
    ids = proto_ids()
    _, types = vg_food.load(VG)
    defines = vg_food.defines(VG)
    reagent = reagent_mapper()

    drinks = {}  # vg13 path -> generated entity id
    missing = []

    def resolve(path):
        if path in HAND:
            return HAND[path]
        if path in LEFT_OUT:
            missing.append(path)
            return None
        if items.get(path):
            return items[path]
        for prefix, base in ((SNACKS, 'VgFood'), ('/obj/item/trash', 'VgTrash')):
            if path.startswith(prefix + '/') and base + camel(path[len(prefix):]) in ids:
                return base + camel(path[len(prefix):])
        if path.startswith(DRINKS + '/') and path in types:
            drinks.setdefault(path, 'VgDrink' + camel(path[len(DRINKS):]))
            return drinks[path]
        missing.append(path)
        return None

    protos, ftl = [HEADER], [HEADER]
    for vg_id, (machine, inventory) in MACHINES.items():
        m = machines['/obj/machinery/vending/' + vg_id]
        key = vg_id.replace('_', '-')

        def stock(section):
            out = {}
            for path, amount in m[section].items():
                ent = resolve(path)
                if ent:
                    out[ent] = out.get(ent, 0) + int(amount)
            return out

        products, contraband, premium = stock('products'), stock('contraband'), stock('premium')
        prices = {}
        for path, price in m.get('prices', {}).items():
            ent = resolve(path)
            if ent and int(price):
                prices[ent] = int(price)

        protos.append(f'\n# vg13 /obj/machinery/vending/{vg_id} ({m["name"]}), on {machine}.\n')
        protos.append(f'- type: vendingMachineInventory\n  id: {inventory}\n  categories:\n'
                      f'  - name: vg-vend-category-products\n    icon: {{ entity: {next(iter(products))} }}\n'
                      '    startingInventory:\n')
        protos += [f'      {e}: {n}\n' for e, n in products.items()]
        if contraband:
            protos.append('    contrabandInventory:\n')
            protos += [f'      {e}: {n}\n' for e, n in contraband.items()]

        protos.append(f'\n- type: vgVending\n  id: {machine}\n')
        if prices:
            protos.append('  prices:\n')
            protos += [f'    {e}: {p}\n' for e, p in prices.items()]
        if premium:
            protos.append('  premium:\n')
            protos += [f'    {e}: {n}\n' for e, n in premium.items()]
        ads = m.get('product_ads') or []
        if ads:
            protos.append('  ads:\n')
            for i, ad in enumerate(ads, 1):
                protos.append(f'  - vg-vend-{key}-ad-{i}\n')
                ftl.append(f'vg-vend-{key}-ad-{i} = {ftl_text(ad)}\n')
        slogans = list(m.get('product_slogans') or [])
        if slogans:
            protos.append(f'  slogans: VgVend{camel(vg_id)}Slogans\n')
            protos.append(f'\n- type: localizedDataset\n  id: VgVend{camel(vg_id)}Slogans\n  values:\n'
                          f'    prefix: vg-vend-{key}-slogan-\n    count: {len(slogans)}\n')
            for i, s in enumerate(slogans, 1):
                ftl.append(f'vg-vend-{key}-slogan-{i} = {ftl_text(s)}\n')

    # vg13's drinks the stock needs: cups, and cans that open with a pop tab.
    out, sprites = [HEADER], {}
    out.append('''
- type: entity
  abstract: true
  parent: DrinkBaseCup
  id: VgDrinkVendingCup
  components:
  - type: Solution
    solution:
      maxVol: 50

- type: entity
  abstract: true
  parent: [ SolutionSmall, DrinkBase, DrinkBaseOpenable ]
  id: VgDrinkVendingCan
  components:
  - type: Item
    size: Small
  - type: Solution
    solution:
      maxVol: 50
  - type: FitsInDispenser
    solution: drink
  - type: SpaceGarbage
  - type: TrashOnSolutionEmpty
    solution: drink
  - type: Tag
    tags:
    - DrinkCan
''')
    for path, ent in sorted(drinks.items(), key=lambda x: x[1]):
        d = vg_food.Food(types, path, defines)
        if path in FIXED:
            d.name, d.desc, d.reagents = FIXED[path]
            d.reagents = {defines.get(r, r): n for r, n in d.reagents.items()}
        rsi = '_VG/' + rsi_for(d.icon or 'icons/obj/drinks.dmi')
        sprites.setdefault(d.icon or 'icons/obj/drinks.dmi', set()).add(d.icon_state)
        reagents = []
        for r, n in d.reagents.items():
            rid = reagent(r)
            if rid:
                reagents.append((rid, n))
            else:
                print(f'{ent}: no port reagent for {r}')
        try:
            vol = int(float(d.volume)) if d.volume else 50
        except ValueError:
            vol = 50
        out.append(f'\n# vg13 {path}\n- type: entity\n  parent: {"VgDrinkVendingCan" if path.startswith(CAN) else "VgDrinkVendingCup"}\n'
                   f'  id: {ent}\n  name: {yaml_str(d.name)}\n')
        if d.desc:
            out.append(f'  description: {yaml_str(d.desc)}\n')
        out.append(f'  components:\n  - type: Sprite\n    sprite: {rsi}\n    state: {yaml_str(d.icon_state)}\n')
        out.append(f'  - type: Solution\n    solution:\n      maxVol: {max(vol, int(sum(n for _, n in reagents)))}\n')
        if reagents:
            out.append('      reagents:\n')
            for rid, n in reagents:
                out.append(f'      - ReagentId: {rid}\n        Quantity: {n:g}\n')

    open(OUT_PROTO, 'w', encoding='utf-8', newline='\n').write(''.join(protos))
    open(OUT_DRINKS, 'w', encoding='utf-8', newline='\n').write(''.join(out))
    os.makedirs(os.path.dirname(OUT_FTL), exist_ok=True)
    ftl.insert(1, 'vg-vend-category-products = Products\n')
    open(OUT_FTL, 'w', encoding='utf-8', newline='\n').write(''.join(ftl))

    # Sprites: add the states to the RSI the rest of the port converted from the same .dmi.
    for icon, states in sprites.items():
        rsi = os.path.join(ROOT, 'Resources', 'Textures', '_VG', rsi_for(icon))
        have = set()
        if os.path.exists(os.path.join(rsi, 'meta.json')):
            have = {s['name'] for s in json.load(open(os.path.join(rsi, 'meta.json')))['states']}
        subprocess.run([sys.executable, os.path.join(HERE, '..', 'dmi2rsi.py'), os.path.join(VG, icon), rsi,
                        '--states', *sorted(have | states)], check=True)

    if missing:
        print('Stock with no port entity yet (left out):')
        for p in sorted(set(missing)):
            print('  ' + p)


if __name__ == '__main__':
    main()
