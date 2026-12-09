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

sys.path.insert(0, os.path.join(HERE, '..', 'clothing'))
import vg_food  # noqa: E402
from gen_clothing import Clothing  # noqa: E402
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
    'sovietsoda': ('VendingMachineSovietSoda', 'VgBodaInventory'),
    'groans': ('VgVendingMachineGroans', 'VgGroansSodaInventory'),
    'nuka': ('VgVendingMachineNuka', 'VgNukaColaInventory'),
    'zamsnax': ('VgVendingMachineZamSnax', 'VgZamSnaxInventory'),
    'offlicence': ('VgVendingMachineOffLicence', 'VgOffLicenceInventory'),
    'autodrobe': ('VendingMachineTheater', 'VgAutoDrobeInventory'),
    'chapel': ('VendingMachineChapel', 'VgPietyVendInventory'),
    'magivend': ('VendingMachineMagivend', 'VgMagiVendInventory'),
    'hatdispenser': ('VgVendingMachineHatlord', 'VgHatlordInventory'),
    'shoedispenser': ('VgVendingMachineShoelord', 'VgShoelordInventory'),
    'suitdispenser': ('VgVendingMachineSuitlord', 'VgSuitlordInventory'),
    'barber': ('VgVendingMachineBarber', 'VgBarberVendInventory'),
    'snowgear': ('VgVendingMachineSnow', 'VgSnowMansLandInventory'),
    'sovietvend': ('VgVendingMachineSoviet', 'VgKomradeVendtinkInventory'),
    'syndicatesuits': ('VgVendingMachineSyndicateSuits', 'VgSyndicateSuitsInventory'),
    'team_security': ('VgVendingMachineTeamSecurity', 'VgTeamSecurityInventory'),
    'art': ('VgVendingMachineArt', 'VgArtVendInventory'),
    'makeup': ('VgVendingMachineMakeup', 'VgSapphireCosmeticsInventory'),
    'circus': ('VgVendingMachineCircus', 'VgCircusOfValuesInventory'),
    'telecomms': ('VgVendingMachineTelecomms', 'VgTelecommsPartsInventory'),
    'lotto': ('VgVendingMachineLotto', 'VgLottoTicketsInventory'),
    'meat': ('VgVendingMachineMeat', 'VgMeatFridgeInventory'),
    'building': ('VgVendingMachineHabitat', 'VgHabitatDepotInventory'),
    'nazivend': ('VgVendingMachineNazi', 'VgNazivendInventory'),
}

# vg13 machines with no SS14 machine to stand on: a new entity with vg13's sprite.
# vg13 id -> (icon_state in icons/obj/vending.dmi, light colour)
NEW_MACHINES = {
    'groans': ('groans', '#7fbf3f'),
    'nuka': ('nuka', '#b53c3c'),
    'zamsnax': ('ZamSnax', '#6abf4b'),
    'offlicence': ('offlicence', '#b58a3c'),
    'hatdispenser': ('hats', '#c8a45a'),
    'shoedispenser': ('shoes', '#c8a45a'),
    'suitdispenser': ('suits', '#c8a45a'),
    'barber': ('barber', '#d9d9d9'),
    'snowgear': ('snow', '#9fd3e6'),
    'sovietvend': ('soviet', '#b53c3c'),
    'syndicatesuits': ('syndicatesuits', '#b53c3c'),
    'team_security': ('teamsec', '#b53c3c'),
    'art': ('art', '#c8a45a'),
    'makeup': ('makeup', '#d97fbf'),
    'circus': ('circus', '#d9d93f'),
    'telecomms': ('telecomms', '#3f7fd9'),
    'lotto': ('Lotto', '#d9b03f'),
    'meat': ('meat', '#d94f4f'),
    'building': ('building', '#c8a45a'),
    'nazivend': ('nazi', '#b53c3c'),
}

# Stock items the name match got wrong or couldn't decide.
HAND = {
    '/obj/item/sushimat': 'VgSushiMat',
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
    FOOD + '/condiment/small/zamspicytoxin': 'VgCondimentPacketZamspicytoxin',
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

# Stock that isn't ported yet and must not be matched by name: the O- blood bag (SS14's blood pack is a healing item).
LEFT_OUT = {
    CONTAINERS + '/blood/OMinus',
}

# Drinks generated from vg13 (its label, sprite and contents) even where items.yml names an SS14 drink: the Booze-O-Mat's.
VG_DRINKS = {DRINKS + '/beer', DRINKS + '/ale', DRINKS + '/soda_cans/tonic', DRINKS + '/soda_cans/sodawater'}

# vg13's juice and cream "bottles" are cartons.
CARTONS = {DRINKS + '/bottle/' + j for j in ('orangejuice', 'cream', 'tomatojuice', 'limejuice')}
# Cans that aren't under soda_cans.
CANS = {DRINKS + '/beer'}

CAN = DRINKS + '/soda_cans'

OUT_PROTO = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Catalog', 'vending.yml')
OUT_DRINKS = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Entities', 'Objects', 'Consumable', 'drinks_vending.yml')
OUT_MACHINES = os.path.join(ROOT, 'Resources', 'Prototypes', '_VG', 'Entities', 'Structures', 'Machines', 'vending_generated.yml')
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


_drinks_dm = None


def flavors_of(path, defines):
    """vg13 New() with switch(pick(...)): ([{name, description, state, reagents}], reagents every flavour gets), or None."""
    global _drinks_dm
    if _drinks_dm is None:
        _drinks_dm = open(os.path.join(VG, 'code/modules/reagents/reagent_containers/food/drinks.dm'),
                          encoding='utf-8', errors='replace').read().split('\n')
    try:
        start = _drinks_dm.index(path + '/New()')
    except ValueError:
        return None
    body = []
    for line in _drinks_dm[start + 1:]:
        if line and not line[0].isspace():
            break
        body.append(line)
    if not any('switch(pick(' in line for line in body):
        return None

    def reagents_in(line, into):
        m = re.search(r'add_reagent\((\w+|"[^"]+"),\s*([\d.]+)', line)
        if m:
            rid = m.group(1).strip('"')
            rid = defines.get(rid, rid)
            into[rid] = into.get(rid, 0) + float(m.group(2))

    flavors, base, current = [], {}, None
    for line in body:
        depth = len(line) - len(line.lstrip('\t'))
        text = line.strip()
        if re.match(r'if\(\d+\)', text):
            current = {'name': None, 'description': None, 'state': '', 'reagents': {}}
            flavors.append(current)
        elif depth >= 3 and current is not None:
            m = re.match(r'(name|desc) = "(.*)"$', text)
            if m:
                current['name' if m.group(1) == 'name' else 'description'] = m.group(2).replace('\\"', '"')
            m = re.match(r'icon_state \+= "(.*)"', text)
            if m:
                current['state'] = m.group(1)
            reagents_in(text, current['reagents'])
        elif depth == 1:
            reagents_in(text, base)
    return flavors, base


def write_machines(machines):
    """The vg13 machines that are new entities: their sprites (off, lit, broken, panel) and prototypes."""
    sys.path.insert(0, os.path.join(HERE, '..', 'smokables'))
    from gen_cigs import assemble

    out = [HEADER, '\n# vg13 vending machines SS14 has no machine for (code/game/machinery/vending.dm), with vg13\'s sprites.\n']
    for vg_id, (state, colour) in NEW_MACHINES.items():
        m = machines['/obj/machinery/vending/' + vg_id]
        machine, inventory = MACHINES[vg_id]
        rsi = os.path.join(ROOT, 'Resources', 'Textures', '_VG', 'obj', 'vending', vg_id + '.rsi')
        from gen_food import dmi_states
        panel = state + '-panel' in dmi_states(os.path.join(VG, 'icons/obj/vending.dmi'))
        parts = [('icons/obj/vending.dmi', state, 'normal-unshaded'), ('icons/obj/vending.dmi', state + '-off', 'off'),
                 ('icons/obj/vending.dmi', state + '-broken', 'broken')]
        if panel:
            parts.append(('icons/obj/vending.dmi', state + '-panel', 'panel'))
        assemble(rsi, parts)
        panel_layer = '    - state: panel\n' if panel else '    - texture: Structures/Machines/VendingMachines/maintenance_panel.png\n'
        out.append(f"""
# vg13 /obj/machinery/vending/{vg_id}
- type: entity
  parent: VendingMachine
  id: {machine}
  name: {yaml_str(m['name'])}
  description: {yaml_str(m.get('desc') or '')}
  components:
  - type: VendingMachine
    pack: {inventory}
    initialStockQuality: 1
  - type: Sprite
    sprite: _VG/obj/vending/{vg_id}.rsi
    layers:
    - state: "off"
      map: ["enum.VendingMachineVisualLayers.Base"]
    - state: "off"
      map: ["enum.VendingMachineVisualLayers.BaseUnshaded"]
      shader: unshaded
{panel_layer}      map: ["enum.WiresVisualLayers.MaintenancePanel"]
  - type: PointLight
    radius: 1.5
    energy: 3.0
    color: "{colour}"
""")
    open(OUT_MACHINES, 'w', encoding='utf-8', newline='\n').write(''.join(out))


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

    clothing = Clothing(VG)
    drinks = {}  # vg13 path -> generated entity id
    missing = []

    def resolve(path):
        if path in HAND:
            return HAND[path]
        if path in LEFT_OUT:
            missing.append(path)
            return None
        if items.get(path) and path not in VG_DRINKS and not path.startswith(DRINKS + '/bottle/'):
            # items.yml also names the clothing this generator makes: keep making it.
            if items[path].startswith('VgClothing'):
                clothing.want(path) or clothing.want_box(path, quiet)
            return items[path]
        for prefix, base in ((SNACKS, 'VgFood'), ('/obj/item/trash', 'VgTrash')):
            if path.startswith(prefix + '/') and base + camel(path[len(prefix):]) in ids:
                return base + camel(path[len(prefix):])
        if path.startswith(DRINKS + '/') and path in types:
            drinks.setdefault(path, 'VgDrink' + camel(path[len(DRINKS):]))
            return drinks[path]
        # Clothing SS14 has no counterpart for: vg13's, with its sprites (Tools/_VG/clothing/gen_clothing.py).
        worn = clothing.want(path) or clothing.want_box(path, quiet)
        if worn:
            return worn
        missing.append(path)
        return None

    def quiet(path):
        """resolve() for what's inside a clothing box: a miss is the box's to report, not unported stock."""
        n = len(missing)
        ent = resolve(path)
        del missing[n:]
        return ent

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
                      f'  - name: vg-vend-category-products\n    icon: {{ entity: {next(iter(products or premium or contraband or {machine: 0}))} }}\n'
                      '    startingInventory:' + ('\n' if products else ' {}\n'))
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
    out.append('''
# vg13's glass bottles: they smash as SS14's do.
- type: entity
  abstract: true
  parent: DrinkBottleGlassBase
  id: VgDrinkVendingBottle
  components:
  - type: FitsInDispenser
    solution: drink

- type: entity
  abstract: true
  parent: [ DrinkBaseMaterialCardboard, SolutionSmall, DrinkBase, DrinkBaseOpenable, DrinkBaseEmptyTrash ]
  id: VgDrinkVendingCarton
  components:
  - type: Item
    size: Small
  - type: FitsInDispenser
    solution: drink
  - type: Tag
    tags:
    - Trash
''')
    for path, ent in sorted(drinks.items(), key=lambda x: x[1]):
        d = vg_food.Food(types, path, defines)
        rolled = flavors_of(path, defines)
        if rolled:
            flavors, d.reagents = rolled
        rsi = '_VG/' + rsi_for(d.icon or 'icons/obj/drinks.dmi')
        sprites.setdefault(d.icon or 'icons/obj/drinks.dmi', set()).add(d.icon_state)
        reagents = []
        for r, n in d.reagents.items():
            rid = reagent(r)
            if rid:
                reagents.append((rid, n))
            else:
                print(f'{ent}: no port reagent for {r}')
        if path in CARTONS or path.startswith(DRINKS + '/plastic/'):
            parent = 'VgDrinkVendingCarton'
        elif path.startswith(DRINKS + '/bottle/') or path == DRINKS + '/ale':
            parent = 'VgDrinkVendingBottle'
        elif path.startswith(CAN) or path in CANS:
            parent = 'VgDrinkVendingCan'
        else:
            parent = 'VgDrinkVendingCup'
        try:
            vol = int(float(d.volume)) if d.volume else 50
        except ValueError:
            vol = 50
        out.append(f'\n# vg13 {path}\n- type: entity\n  parent: {parent}\n'
                   f'  id: {ent}\n  name: {yaml_str(d.name)}\n')
        if d.desc:
            out.append(f'  description: {yaml_str(d.desc)}\n')
        if rolled and any(f['state'] for f in flavors):
            # The icon follows the flavour (vg13 icon_state += "_hot"), through the GenericVisualizer below.
            out.append(f'  components:\n  - type: Sprite\n    sprite: {rsi}\n    layers:\n'
                       f'    - state: {yaml_str(d.icon_state)}\n      map: ["flavor"]\n')
        else:
            out.append(f'  components:\n  - type: Sprite\n    sprite: {rsi}\n    state: {yaml_str(d.icon_state)}\n')
        out.append(f'  - type: Solution\n    solution:\n      maxVol: {max(vol, int(sum(n for _, n in reagents)))}\n')
        if reagents:
            out.append('      reagents:\n')
            for rid, n in reagents:
                out.append(f'      - ReagentId: {rid}\n        Quantity: {n:g}\n')

        if rolled:
            suffixes = [f['state'] for f in flavors]
            if any(suffixes):
                sprites[d.icon or 'icons/obj/drinks.dmi'].update(d.icon_state + x for x in suffixes if x)
                out.append('  - type: Appearance\n  - type: GenericVisualizer\n    visuals:\n'
                           '      enum.VgFlavorVisuals.Flavor:\n        flavor:\n')
                for n, x in enumerate(suffixes):
                    out.append(f'          {n}: {{ state: {yaml_str(d.icon_state + x)} }}\n')
            out.append('  - type: VgRandomFlavor\n    flavors:\n')
            for f in flavors:
                first = '    - '
                for key in ('name', 'description'):
                    if f[key]:
                        out.append(f'{first}{key}: {yaml_str(f[key])}\n')
                        first = '      '
                mapped = [(reagent(r), n) for r, n in f['reagents'].items()]
                for (rid, _), r in zip(mapped, f['reagents']):
                    if not rid:
                        print(f'{ent}: no port reagent for {r}')
                out.append(f'{first}reagents: {{ ' + ', '.join(f'{rid}: {n:g}' for rid, n in mapped if rid) + ' }\n')

    open(OUT_PROTO, 'w', encoding='utf-8', newline='\n').write(''.join(protos))
    write_machines(machines)
    # vg13 clothing the job outfits want as well (Tools/_VG/jobs/gen_jobs.py reads the same list).
    for line in open(os.path.join(HERE, '..', 'jobs', 'clothing.txt'), encoding='utf-8'):
        path = line.strip()
        if path and not path.startswith('#') and not clothing.want(path):
            print('job clothing: no vg13 sprites found for', path)
    clothing.write()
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
