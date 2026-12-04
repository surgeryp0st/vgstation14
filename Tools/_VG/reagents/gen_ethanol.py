"""Generates Resources/Prototypes/_VG/Reagents/ethanol.yml: vg13 drunkenness for SS14's alcoholic reagents.

SS14 alcohols (children of BaseAlcohol, and Ethanol itself) are matched to vg13's /datum/reagent/ethanol subtypes by
name, or through MAP. A match gets vg13's numbers (drunkenness thresholds, metabolism, nutriment); SS14-only alcohols
get plain vg13 ethanol's.

    python3 Tools/_VG/reagents/vg_ethanol.py /tmp/vg_ethanol.json
    python3 Tools/_VG/reagents/gen_ethanol.py /tmp/vg_ethanol.json Resources/Prototypes/_VG/Reagents/ethanol.yml
"""
import glob, json, re, sys
import yaml

class L(yaml.SafeLoader): pass
L.add_multi_constructor('!', lambda l, s, n: None)

protos = {}
for f in glob.glob('Resources/Prototypes/Reagents/**/*.yml', recursive=True):
    for e in yaml.load(open(f), Loader=L) or []:
        if isinstance(e, dict) and e.get('type') == 'reagent':
            protos[e['id']] = e

names = {}
for f in glob.glob('Resources/Locale/en-US/reagents/meta/**/*.ftl', recursive=True):
    for line in open(f):
        m = re.match(r'^(reagent-name-[\w-]+)\s*=\s*(.+)$', line.strip())
        if m:
            names[m.group(1)] = m.group(2)

def parents(e):
    p = e.get('parent')
    return [] if p is None else ([p] if isinstance(p, str) else p)

def is_alcohol(e, seen=()):
    if e['id'] == 'Ethanol':
        return True
    for p in parents(e):
        if p == 'BaseAlcohol' or (p in protos and p not in seen and is_alcohol(protos[p], seen + (p,))):
            return True
    return False

def norm(s):
    return re.sub(r'[^a-z0-9]', '', (s or '').lower())

vg = json.load(open(sys.argv[1]))
by_name = {}
for x in vg:
    by_name.setdefault(norm(x['name']), x)
by_path = {x['path'].removeprefix('/datum/reagent/ethanol').strip('/') or 'ethanol': x for x in vg}

# SS14 id -> vg13 path under /datum/reagent/ethanol, where the names differ. None: SS14-only.
MAP = {
    'Ethanol': 'ethanol',
    'NTCahors': 'drink/wine',
    'Gildlager': 'drink/goldschlager',
    'ScrewdriverCocktail': 'drink/screwdrivercocktail',
    'IrishCream': 'drink/irish_cream',
    'IrishCarBomb': 'drink/irishcarbomb',
    'IrishCoffee': 'drink/irishcoffee',
    'ManlyDorf': 'drink/manly_dorf',
    'VodkaTonic': 'drink/vodkatonic',
}

# SS14 alcohols that vg13 has as soft drinks (or a drug): no drunkenness.
NOT_ALCOHOL = {'BananaHonk', 'Silencer', 'CoffeeLiqueur', 'HippiesDelight', 'ArnoldPalmer'}

DEFAULTS = {k: by_path['ethanol'][k] for k in ['dizzy_adj', 'slurr_adj', 'confused_adj', 'slur_start', 'confused_start',
                                              'blur_start', 'pass_out']}
FIELDS = {'dizzy_adj': 'dizzy', 'slurr_adj': 'slur', 'confused_adj': 'confused', 'slur_start': 'slurStart',
          'confused_start': 'confusedStart', 'blur_start': 'blurStart', 'pass_out': 'passOut'}

# vg13 /datum/reagent/ethanol/drink on_mob_life: dizziness += 5 a tick, on top of the ethanol's own.
DRINK = ["  - !type:VgStatusEffect  # /datum/reagent/ethanol/drink: dizziness += 5", "    kind: Dizzy", "    ticks: 5",
         "    add: true"]

# Drinks with their own on_mob_life, by vg13 path: extra effect lines.
SPECIAL = {
    '/datum/reagent/ethanol/absinthe': ["  - !type:VgStatusEffect", "    kind: Hallucination", "    ticks: 5"],
    '/datum/reagent/ethanol/drink/sbiten': ["  - !type:VgMoveBodyTemperature", "    target: 360  # BODYTEMP_DEFAULT + 50, only warming",
                                            "    rate: 50", "    warmOnly: true"],
    '/datum/reagent/ethanol/drink/amasec': ["  - !type:VgStatusEffect", "    kind: Stun", "    ticks: 4", "    add: true"],
    '/datum/reagent/ethanol/drink/neurotoxin': ["  - !type:VgAdjustDamage", "    type: Oxygen", "    amount: 1", "    flat: true",
                                                "  - !type:VgStatusEffect", "    kind: Knockdown", "    ticks: 15",
                                                "  - !type:VgStatusEffect", "    kind: Stun", "    ticks: 15",
                                                "  - !type:VgStatusEffect", "    kind: Mute", "    ticks: 15"],
    '/datum/reagent/ethanol/drink/changelingsting': ["  - !type:VgStatusEffect  # its own on_mob_life: dizziness += 5 more",
                                                     "    kind: Dizzy", "    ticks: 5", "    add: true"],
    '/datum/reagent/ethanol/drink/minty/caipirinha': ["  - !type:VgAddReagent  # /datum/reagent/ethanol/drink/minty: M.reagents.add_reagent(MINTESSENCE, 0.1)",
                                                      "    reagent: mintessence", "    amount: 0.1"],
    '/datum/reagent/ethanol/drink/irishcarbomb': ["  - !type:VgStatusEffect", "    kind: Dizzy", "    ticks: 5", "    add: true"],
    '/datum/reagent/ethanol/drink/driestmartini': ["  - !type:VgStatusEffect", "    kind: Dizzy", "    ticks: 10", "    add: true",
                                                   "  - !type:VgStatusEffect", "    minTick: 55", "    maxTick: 114",
                                                   "    kind: Stutter", "    ticks: 10",
                                                   "  - !type:VgStatusEffect", "    minTick: 115", "    chance: 33",
                                                   "    kind: Confused", "    ticks: 15", "    add: true"],
}

lines = ['# vg13 drunkenness (reagents_ethanol.dm) for SS14\'s alcoholic reagents. Generated by',
         '# Tools/_VG/reagents/gen_ethanol.py: alcohol both games have uses vg13\'s numbers, SS14-only alcohol plain ethanol\'s.',
         '# vg13\'s /datum/reagent/ethanol/drink adds 5 dizziness a tick on top, and some drinks have their own on_mob_life.', '']
unmatched = []
for id_ in sorted(i for i, e in protos.items() if not e.get('abstract') and is_alcohol(e) and i not in NOT_ALCOHOL):
    e = protos[id_]
    x = None
    if id_ in MAP:
        x = by_path.get(MAP[id_]) if MAP[id_] else None
    else:
        x = by_name.get(norm(names.get(e.get('name', ''), ''))) or by_name.get(norm(id_))
    if x is None:
        unmatched.append(id_)
    lines.append('- type: vgReagent')
    lines.append(f'  id: {id_}')
    lines.append(f'  # {x["path"]}' if x else '  # SS14-only: plain vg13 ethanol')
    metabolism = x['custom_metabolism'] if x else by_path['ethanol']['custom_metabolism']
    lines.append(f'  metabolism: {metabolism:g}')
    if x and x['nutriment_factor']:
        lines.append(f'  nutrimentFactor: {x["nutriment_factor"]:g}')
    lines.append('  effects:')
    lines.append('  - !type:VgEthanol')
    for var, field in FIELDS.items():
        value = x[var] if x else DEFAULTS[var]
        if value != DEFAULTS[var]:
            lines.append(f'    {field}: {value:g}')
    if x and x['path'].startswith('/datum/reagent/ethanol/drink'):
        lines.extend(DRINK)
    if x and x['path'] in SPECIAL:
        lines.extend(SPECIAL[x['path']])
    lines.append('')

open(sys.argv[2], 'w').write('\n'.join(lines))
print('entries:', sum(1 for l in lines if l.startswith('- type')), 'SS14-only:', len(unmatched), unmatched)
