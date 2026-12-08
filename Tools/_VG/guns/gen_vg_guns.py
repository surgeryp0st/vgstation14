#!/usr/bin/env python3
"""vg13's guns, magazines, ammo and projectiles as items, on SS14's gun components.

    python Tools/_VG/guns/gen_vg_guns.py ../vgstation13

Reads vg13's types (code/modules/projectiles) and writes:

    Resources/Prototypes/_VG/Entities/Objects/Weapons/Guns/{projectiles,ammo,guns}.yml
    Resources/Prototypes/_VG/Weapons/vg_guns.yml          vgProjectile / vgGun rows for the new entities
    Resources/Prototypes/_VG/tags_guns.yml                calibre and magazine tags
    Resources/Textures/_VG/obj/{gun,biggun,gun_experimental,gun_temperature,ammo,projectiles}.rsi
    Resources/Textures/_VG/mob/in-hand/guns.rsi
    Resources/Audio/_VG/weapons/guns/                     fire sounds

Which guns are ported, their ids and their icon rules are the tables in guns_table.py; ammo and projectiles follow
from what the guns and magazines use. Names, descriptions, damage, capacities, calibres and sounds come from the DM.
"""
import json
import math
import os
import re
import shutil
import subprocess
import sys

import yaml
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..'))
sys.path.insert(0, os.path.join(HERE, '..'))
sys.path.insert(0, os.path.join(HERE, '..', 'items'))
sys.path.insert(0, HERE)
import dm_types  # noqa: E402
import dmi2rsi  # noqa: E402
import guns_table as table  # noqa: E402

VG = sys.argv[1].replace('\\', '/').rstrip('/')
RES = os.path.join(ROOT, 'Resources')
TEX = os.path.join(RES, 'Textures', '_VG')
PROTO = os.path.join(RES, 'Prototypes', '_VG')
AUDIO = os.path.join(RES, 'Audio', '_VG', 'weapons', 'guns')
COMMIT = subprocess.run(['git', '-C', VG, 'rev-parse', 'HEAD'], capture_output=True, text=True).stdout.strip()

GUN = '/obj/item/weapon/gun'
CASING = '/obj/item/ammo_casing'
STORAGE = '/obj/item/ammo_storage'
PROJ = '/obj/item/projectile'
CELL = '/obj/item/weapon/cell'
PART = '/obj/item/gun_part'
T = {p: dm_types.read_types(VG + '/code', p) for p in (GUN, CASING, STORAGE, PROJ, CELL, PART)}
for rel in table.PROC_ONLY_PROJECTILES:
    T[PROJ].setdefault(f'{PROJ}/{rel}', {})


def var(prefix, path, key, default=None):
    v = dm_types.var(T[prefix], path, key, stop='/obj/item')
    return default if v is None else v


def num(value, default=0.0):
    """A DM number; "2 SECONDS" is deciseconds."""
    if value is None:
        return default
    m = re.match(r'^\s*(-?[\d.]+)\s*(SECONDS)?', str(value))
    if not m:
        return default
    return float(m.group(1)) * (10 if m.group(2) else 1)


def camel(s):
    return ''.join(p[:1].upper() + p[1:] for p in re.split(r'[/_\-. ]', s) if p)


def clean(text):
    text = re.sub(r'\\(improper|proper|the|a|an)\s*', '', text or '')
    text = text.replace('\\"', '"').replace("\\'", "'").replace('\\n', ' ')
    return re.sub(r'\s+', ' ', text).strip()


def path_of(value):
    """A type path var, written as a path or as a string."""
    if not value or value == 'null':
        return None
    return value.strip('"\' ')


# ---------------------------------------------------------------------------------------------------------------------
# Sprites

class Sheet:
    cache = {}

    def __init__(self, rel):
        self.rel = rel
        im = Image.open(f'{VG}/{rel}')
        self.w, self.h, states = dmi2rsi.parse_description(im.info['Description'])
        self.im = im.convert('RGBA')
        self.cols = self.im.width // self.w
        self.states = {}
        i = 0
        for s in states:
            self.states.setdefault(s.name, (i, s))
            i += s.dirs * s.frames

    @classmethod
    def get(cls, rel):
        if rel not in cls.cache:
            cls.cache[rel] = Sheet(rel)
        return cls.cache[rel]

    def has(self, name):
        return name in self.states

    def frame(self, name, d=0, f=0):
        i, s = self.states[name]
        k = i + f * s.dirs + d
        x, y = (k % self.cols) * self.w, (k // self.cols) * self.h
        return self.im.crop((x, y, x + self.w, y + self.h))

    def info(self, name):
        return self.states[name][1]


class Rsi:
    """An RSI written state by state; states already in it (from a whole-sheet conversion) are kept."""
    all = {}

    def __init__(self, rel, size=(32, 32)):
        self.dir = os.path.join(TEX, rel)
        self.rel = '_VG/' + rel
        self.size = size
        self.states = {}
        self.sources = set()
        Rsi.all[rel] = self

    def convert(self, sheet_rel):
        """The whole vg13 sheet, under its own state names."""
        if os.path.isdir(self.dir):
            shutil.rmtree(self.dir)
        dmi2rsi.convert(f'{VG}/{sheet_rel}', self.dir, quiet=True)
        meta = json.load(open(os.path.join(self.dir, 'meta.json'), encoding='utf-8'))
        self.size = (meta['size']['x'], meta['size']['y'])
        self.states = {s['name']: s for s in meta['states']}
        self.sources.add(sheet_rel)

    def has(self, name):
        return name in self.states

    def add(self, name, images, delays=None, source=None):
        """images: one list of frames per direction."""
        flat = [img for d in images for img in d]
        cols = math.ceil(math.sqrt(len(flat)))
        rows = math.ceil(len(flat) / cols)
        w, h = self.size
        out = Image.new('RGBA', (cols * w, rows * h))
        for i, img in enumerate(flat):
            out.paste(img, ((i % cols) * w, (i // cols) * h))
        os.makedirs(self.dir, exist_ok=True)
        out.save(os.path.join(self.dir, name + '.png'), optimize=True)
        meta = {'name': name}
        if len(images) != 1:
            meta['directions'] = len(images)
        if len(images[0]) > 1:
            delays = delays or [1.0] * len(images[0])
            meta['delays'] = [[round(d / 10, 3) for d in delays] for _ in images]
        self.states[name] = meta
        if source:
            self.sources.add(source)

    def copy(self, name, sheet, state, dirs=None):
        """A vg13 state under another name; dirs: only its first `dirs` directions."""
        s = sheet.info(state)
        n = dirs or s.dirs
        frames = [[sheet.frame(state, d, f) for f in range(s.frames)] for d in range(n)]
        delays = s.delays if s.frames > 1 else None
        self.add(name, frames, delays, sheet.rel)

    def write(self):
        sources = '; '.join(f'Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/blob/{COMMIT}/{s}'
                            for s in sorted(self.sources))
        meta = {'version': 1, 'license': 'CC-BY-SA-3.0', 'copyright': sources,
                'size': {'x': self.size[0], 'y': self.size[1]}, 'states': list(self.states.values())}
        with open(os.path.join(self.dir, 'meta.json'), 'w', newline='\n') as f:
            json.dump(meta, f, indent=2)
            f.write('\n')


gun_rsi = {}


def gun_sheet(sheet_rel):
    """The RSI of a vg13 gun sheet (icons/obj/x.dmi -> _VG/obj/x.rsi), converted whole on first use."""
    if sheet_rel not in gun_rsi:
        gun_rsi[sheet_rel] = Rsi(sheet_rel[len('icons/'):-len('.dmi')] + '.rsi')
        gun_rsi[sheet_rel].convert(sheet_rel)
    return gun_rsi[sheet_rel]


ammo_rsi = Rsi('obj/ammo.rsi')
ammo_rsi.convert('icons/obj/ammo.dmi')
AMMO = Sheet.get('icons/obj/ammo.dmi')

# vg13's gun parts, mounted silencers and the magazines MAG_OVERLAYS guns show.
part_rsi = Rsi('obj/gun_part.rsi')
part_rsi.convert('icons/obj/gun_part.dmi')
PARTS = Sheet.get('icons/obj/gun_part.dmi')

# vg13's heat ray, drawn from the firer to where it stops.
ray_rsi = Rsi('obj/lightning.rsi')
if os.path.isdir(ray_rsi.dir):
    shutil.rmtree(ray_rsi.dir)
for ray_state in ('heatray', 'heatraystart', 'heatrayend'):
    ray_rsi.copy(ray_state, Sheet.get('icons/obj/lightning.dmi'), ray_state)

proj_rsi = Rsi('obj/projectiles.rsi')
if os.path.isdir(proj_rsi.dir):
    shutil.rmtree(proj_rsi.dir)
held_rsi = Rsi('mob/in-hand/guns.rsi')
if os.path.isdir(held_rsi.dir):
    shutil.rmtree(held_rsi.dir)

# vg13's 64x64 in-hands (the wielded Hecate).
held64_rsi = Rsi('mob/in-hand/guns64.rsi', size=(64, 64))
if os.path.isdir(held64_rsi.dir):
    shutil.rmtree(held64_rsi.dir)

HELD_SHEETS = ['guninhands_left.dmi:guninhands_right.dmi', 'guns.dmi:guns.dmi', 'guns_experimental.dmi:guns_experimental.dmi',
               'temperature_gun.dmi:temperature_gun.dmi', 'items_lefthand.dmi:items_righthand.dmi']


def held(path, candidates):
    """The in-hand prefix for a gun: the first of the candidate states one of vg13's in-hand sheets has."""
    sheets = list(HELD_SHEETS)
    own = var(GUN, path, 'inhand_states')
    m = re.search(r"in-hand/left/([\w.]+)'.*in-hand/right/([\w.]+)'", own or '')
    if m:
        sheets.insert(0, f'{m.group(1)}:{m.group(2)}')
    for state in candidates:
        if not state:
            continue
        for pair in sheets:
            left, right = pair.split(':')
            ls, rs = Sheet.get(f'icons/mob/in-hand/left/{left}'), Sheet.get(f'icons/mob/in-hand/right/{right}')
            if ls.has(state) and rs.has(state):
                prefix = re.sub(r'[^\w\-]', '_', state)
                if not held_rsi.has(f'{prefix}-inhand-left'):
                    held_rsi.copy(f'{prefix}-inhand-left', ls, state)
                    held_rsi.copy(f'{prefix}-inhand-right', rs, state)
                return prefix
    return None


# ---------------------------------------------------------------------------------------------------------------------
# YAML

class Tagged:
    def __init__(self, tag, value=None):
        self.tag, self.value = tag, value or {}


class Flow(list):
    pass


yaml.SafeDumper.ignore_aliases = lambda self, data: True
yaml.SafeDumper.add_representer(Tagged, lambda d, t: d.represent_mapping(t.tag, t.value))
yaml.SafeDumper.add_representer(Flow, lambda d, l: d.represent_sequence('tag:yaml.org,2002:seq', l, flow_style=True))


def dump(entities, header):
    out = header.rstrip('\n') + '\n'
    for e in entities:
        comment = e.pop('#', None)
        out += '\n'
        if comment:
            out += f'# {comment}\n'
        out += yaml.safe_dump([e], sort_keys=False, width=10000, default_flow_style=False, allow_unicode=True)
    return out


def write(rel, text):
    path = os.path.join(PROTO, rel)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    open(path, 'w', encoding='utf-8', newline='\n').write(text)


def comp(kind, **fields):
    return {'type': kind, **fields}


SIZES = {'W_CLASS_TINY': 'Tiny', 'W_CLASS_SMALL': 'Small', 'W_CLASS_MEDIUM': 'Normal', 'W_CLASS_LARGE': 'Large',
         'W_CLASS_HUGE': 'Huge', 'W_CLASS_GIANT': 'Ginormous', '5': 'Huge'}

# ---------------------------------------------------------------------------------------------------------------------
# Sounds

# The defaults VgFirearmComponent names.
sounds = {'sound/weapons/magdrop_1.ogg', 'sound/weapons/shotgunpump.ogg'}


def sound(value, volume=None):
    """A vg13 sound path as an SS14 sound specifier, copying the file."""
    rel = path_of(value)
    if not rel:
        return None
    name = os.path.basename(rel)
    sounds.add(rel)
    spec = {'path': f'/Audio/_VG/weapons/guns/{name}'}
    if volume is not None:
        spec['params'] = {'volume': volume}
    return spec


# ---------------------------------------------------------------------------------------------------------------------
# Projectiles

DAMAGE_TYPES = {'BRUTE': ('Brute', 'Piercing'), 'BURN': ('Burn', 'Heat'), 'TOX': ('Toxin', 'Poison'),
                'OXY': ('Oxygen', 'Asphyxiation'), 'CLONE': ('Clone', 'Cellular')}
ARMOR = {'bullet': 'Bullet', 'laser': 'Laser', 'energy': 'Energy', 'bomb': 'Bomb', 'bio': 'Bio', 'rad': 'Rad', 'melee': 'Melee'}
EFFECTS = ['stun', 'weaken', 'paralyze', 'agony', 'stutter', 'eyeblur', 'jittery']
PROJ_SHEETS = ['icons/obj/projectiles.dmi', 'icons/obj/projectiles_experimental.dmi']

projectiles = {}   # vg path -> entity id
proj_entities = []
vg_rows = []


def proj_sprite(state):
    """vg13's projectile art, facing south as SS14's bullets do: the directional state's first direction, or the
    "_pixel" picture (drawn pointing north-west) turned."""
    if not state or state == 'null':
        return None
    name = re.sub(r'[^\w\-]', '_', state)
    if proj_rsi.has(name):
        return name
    for rel in PROJ_SHEETS:
        sheet = Sheet.get(rel)
        if sheet.has(state):
            proj_rsi.copy(name, sheet, state, dirs=1)
            return name
        if sheet.has(state + '_pixel'):
            s = sheet.info(state + '_pixel')
            frames = [sheet.frame(state + '_pixel', 0, f).rotate(135, resample=Image.NEAREST) for f in range(s.frames)]
            proj_rsi.add(name, [frames], s.delays if s.frames > 1 else None, rel)
            return name
    return None


def proj_id(path):
    return 'VgProjectile' + camel(path[len(PROJ) + 1:] or 'projectile')


def projectile(path):
    """The entity for a vg13 projectile, made on first use."""
    path = path_of(path)
    if path is None:
        return None
    if path in projectiles:
        return projectiles[path]
    if path not in T[PROJ]:
        print('no such projectile:', path)
        return None
    pid = projectiles[path] = proj_id(path)
    v = lambda k, d=None: var(PROJ, path, k, d)
    opts = table.PROJECTILES.get(path[len(PROJ) + 1:], {})
    nodamage = v('nodamage') in ('1', 'TRUE')
    damage = 0 if nodamage else num(v('damage'))
    vg_type, ss14_type = DAMAGE_TYPES.get(v('damage_type', 'BRUTE'), DAMAGE_TYPES['BRUTE'])
    flag = ARMOR.get(str(v('flag', 'bullet')).strip('"'), 'Bullet')
    beam = path.startswith(PROJ + '/beam')

    row = {'type': 'vgProjectile', 'id': pid}
    if damage:
        row['damage'] = damage
        row['damageType'] = vg_type
    row['armor'] = flag
    if path.startswith((PROJ + '/bullet', PROJ + '/rocket')) and v('embed', '1') == '1' and damage and vg_type == 'Brute':
        row['embed'] = True
    for effect in EFFECTS:
        n = num(v(effect))
        if n:
            row[effect] = n
    # on_hit(): what the DM's procs do.
    if num(v('irradiate')):
        row['irradiate'] = num(v('irradiate'))
    if path.startswith(PROJ + '/energy/plasma'):
        row['contaminate'] = True
        if num(v('knockdown_chance')):
            row['knockdownChance'] = num(v('knockdown_chance'))
    for key in ('radScramble', 'scramblerRay', 'humanDamage'):
        if key in opts:
            row[key] = opts[key]
    vg_rows.append((path, row))

    name = clean(v('name', 'projectile'))
    if beam:
        e = {'#': path, 'type': 'entity', 'parent': opts.get('parent', 'RedLaser'), 'id': pid, 'name': name,
             'categories': Flow(['HideSpawnMenu']),
             'components': [comp('HitscanBasicDamage', damage={'types': {ss14_type: damage}})] + opts.get('components', [])}
        proj_entities.append(e)
        return pid

    state = proj_sprite(opts.get('state', v('icon_state')))
    comps = []
    if state:
        layer = {'state': state}
        if flag != 'Bullet' or opts.get('unshaded'):
            layer['shader'] = 'unshaded'
        comps.append(comp('Sprite', sprite=proj_rsi.rel, layers=[layer]))
    else:
        comps.append(comp('Sprite', visible=False))
    projectile_comp = comp('Projectile', damage={'types': {ss14_type: damage}})
    if flag != 'Bullet':
        projectile_comp['impactEffect'] = 'BulletImpactEffectOrangeDisabler' if flag == 'Energy' else 'BulletImpactEffect'
    comps.append(projectile_comp)
    # vg13 kill_count / travel_range: tiles before it dies, at its speed.
    speed = 10 / max(num(v('projectile_speed'), 1), 0.1)
    reach = num(v('travel_range')) or (0 if v('kill_count', 'INFINITY') == 'INFINITY' else num(v('kill_count')))
    if reach:
        comps.append(comp('TimedDespawn', lifetime=round(max(reach / speed, 0.05), 3)))
    spread = opts.get('spread')
    if spread:
        comps.append(comp('ProjectileSpread', proto=projectile(PROJ + '/' + spread['proto']), count=spread['count'],
                          spread=spread['angle']))
    comps += opts.get('components', [])
    e = {'#': path, 'type': 'entity', 'parent': opts.get('parent', 'VgBaseProjectile'), 'id': pid, 'name': name,
         'categories': Flow(['HideSpawnMenu']), 'components': comps}
    proj_entities.append(e)
    return pid


def proj_speed(path):
    """Tiles a second for a vg13 projectile (its projectile_speed is the delay between tiles, in deciseconds)."""
    path = path_of(path)
    if path is None or path not in T[PROJ]:
        return 20
    return round(10 / max(num(var(PROJ, path, 'projectile_speed'), 1), 0.1), 2)


# ---------------------------------------------------------------------------------------------------------------------
# Casings

tags = set()
casings = {}       # vg path -> entity id
ammo_entities = []


def caliber_tag(caliber):
    tag = 'VgCaliber' + camel(caliber.lower())
    tags.add(tag)
    return tag


def casing(path):
    path = path_of(path)
    if path is None:
        return None
    if path in casings:
        return casings[path]
    rel = path[len(CASING) + 1:]
    if path not in T[CASING] or not path.startswith(CASING + '/') or rel in table.SKIP_CASINGS or             not var(CASING, path, 'caliber'):
        return None
    cid = casings[path] = 'VgCasing' + camel(rel)
    v = lambda k, d=None: var(CASING, path, k, d)
    opts = table.CASINGS.get(rel, {})
    icon = v('icon_state')
    # Live and spent pictures: "x-live" and "x" for bullets, an overlay for shells, nothing for rockets.
    live = icon
    if AMMO.has(icon + '-live'):
        live, spent = icon + '-live', icon
    elif AMMO.has(icon.replace('-live', '')) and icon.endswith('-live'):
        spent = icon.replace('-live', '')
    elif path.startswith(CASING + '/shotgun'):
        spent = None
        base = AMMO.frame(icon).copy()
        base.alpha_composite(AMMO.frame('flareshell-empty' if icon == 'flareshell' else 'emptyshell'))
        ammo_rsi.add(f'{icon}-spent', [[base]], source=AMMO.rel)
    else:
        spent = icon
    if spent is not None and not ammo_rsi.has(f'{live}-spent'):
        ammo_rsi.copy(f'{live}-spent', AMMO, spent)

    proj = projectile(v('projectile_type'))
    cartridge = comp('CartridgeAmmo', proto=proj)
    if opts.get('deleteOnSpawn'):
        cartridge['deleteOnSpawn'] = True
    comps = [
        # SS14's shell boxes (vg13's boxes of shells are re-skins of them) take what carries SS14's tag.
        comp('Tag', tags=['Cartridge', caliber_tag(v('caliber'))] + (['ShellShotgun'] if v('caliber') == 'GAUGE12' else [])),
        cartridge,
        comp('Sprite', sprite=ammo_rsi.rel, layers=[{'state': live, 'map': ['enum.AmmoVisualLayers.Base']}]),
        comp('SpentAmmoVisuals', state=live),
    ]
    if opts.get('size'):
        comps.append(comp('Item', size=opts['size']))
    e = {'#': path, 'type': 'entity', 'parent': 'VgBaseCasing', 'id': cid, 'name': clean(v('name')),
         'description': clean(v('desc')), 'components': comps}
    ammo_entities.append(e)
    return cid


def casing_caliber(path):
    return var(CASING, path_of(path), 'caliber')


# ---------------------------------------------------------------------------------------------------------------------
# Boxes, magazines, speed loaders

storages = {}      # vg path -> entity id


def magazine_tag(path):
    tag = 'VgMagazine' + camel(path[len(STORAGE + '/magazine') + 1:])
    tags.add(tag)
    return tag


def storage(path):
    path = path_of(path)
    if path is None:
        return None
    if path in storages:
        return storages[path]
    rel = path[len(STORAGE) + 1:]
    if path not in T[STORAGE] or not path.startswith(STORAGE + '/') or rel in table.SKIP_STORAGE or rel in ('box', 'magazine', 'speedloader'):
        return None
    v = lambda k, d=None: var(STORAGE, path, k, d)
    empty = rel.endswith('/empty')
    full_path = path[:-len('/empty')] if empty else path
    ammo_type = path_of(v('ammo_type'))
    opts = table.STORAGE.get(rel, {})
    caliber = opts.get('caliber') or (casing_caliber(ammo_type) if ammo_type in T[CASING] else None)
    round_id = None if opts.get('empty') else casing(ammo_type)
    if caliber is None or (round_id is None and not opts.get('empty')):
        return None
    sid = storages[path] = 'VgAmmo' + camel(rel)
    capacity = int(num(v('max_ammo'), 7))
    icon = v('icon_state')
    kind = rel.split('/')[0]

    provider = comp('BallisticAmmoProvider', mayTransfer=True, whitelist={'tags': [caliber_tag(caliber)]}, capacity=capacity)
    if not empty and round_id:
        provider['proto'] = round_id
    provider['soundInsert'] = sound('sound/items/Deconstruct.ogg')
    item_tags = []
    if kind == 'magazine':
        # A gun takes its magazine type and that type's subtypes.
        p = full_path
        while p != STORAGE + '/magazine':
            item_tags.append(magazine_tag(p))
            p = p.rsplit('/', 1)[0]
    comps = []
    if item_tags:
        comps.append(comp('Tag', tags=item_tags))
    comps.append(provider)
    if kind == 'speedloader':
        comps.append(comp('SpeedLoader'))

    # vg13 update_icon(): "[icon_state]-[rounds, rounded down to sprite_modulo]", never 0 while any are left.
    modulo = int(num(v('sprite_modulo'), 1)) or capacity
    # A magazine drawn on another sheet than ammo.dmi (the Beretta's) is copied into the ammo RSI from there.
    own = path_of(v('icon')) if v('icon') else None
    AMMO = Sheet.get(own) if own and own != 'icons/obj/ammo.dmi' else globals()['AMMO']
    if not ammo_rsi.has(icon) and AMMO.has(icon):
        ammo_rsi.copy(icon, AMMO, icon)
    if v('multiple_sprites') in ('1', 'TRUE') and AMMO.has(f'{icon}-0'):
        steps = []
        for count in range(0, capacity + 1):
            shown = count - count % modulo
            if shown == 0 and count:
                shown = modulo
            while not AMMO.has(f'{icon}-{shown}') and shown > 0:
                shown -= modulo
            steps.append(shown)
        # One state per count, so SS14's magazine visuals (count out of capacity, in steps) land on vg13's picture.
        for count, shown in enumerate(steps):
            name = f'{icon}_n-{count}'
            if not ammo_rsi.has(name):
                ammo_rsi.copy(name, AMMO, f'{icon}-{shown}')
        comps.append(comp('Sprite', sprite=ammo_rsi.rel,
                          layers=[{'state': f'{icon}_n-{0 if empty else capacity}', 'map': ['enum.GunVisualLayers.Mag']}]))
        comps.append(comp('MagazineVisuals', magState=f'{icon}_n', steps=capacity + 1, zeroVisible=True))
        comps.append(comp('Appearance'))
    else:
        comps.append(comp('Sprite', sprite=ammo_rsi.rel, state=icon))
    comps.append(comp('Item', size=opts.get('size', 'Small' if kind == 'box' else 'Tiny')))
    # vg13 mag_overlay(): the magazine's own state out of gun_part.dmi, moved by its magoffsetx/y.
    if v('magoffsetx') is not None and PARTS.has(icon):
        comps.append(comp('VgGunMagOverlay', state=icon,
                          offset=f"{int(num(v('magoffsetx')))},{int(num(v('magoffsety')))}"))
    e = {'#': path, 'type': 'entity', 'parent': 'VgBaseAmmoStorage', 'id': sid, 'name': clean(v('name')),
         'description': clean(v('desc')), 'components': comps}
    if empty:
        e['suffix'] = 'Empty'
    ammo_entities.append(e)
    return sid


# ---------------------------------------------------------------------------------------------------------------------
# Guns

gun_entities = []
gun_ids = {}


def calibers(path):
    """The calibres a gun takes: list(POINT357 = 1, POINT38 = 0) keeps the ones set to 1."""
    value = var(GUN, path, 'caliber') or ''
    found = re.findall(r'(\w+)\s*=\s*(\d)', value)
    if found:
        return [c for c, on in found if on == '1']
    return [value] if re.fullmatch(r'\w+', value) and value != 'null' else []


def firearm(icon, **more):
    fields = {}
    if icon:
        for key in ('state', 'magStates', 'noMag', 'empty', 'emptyMag', 'ammoStep'):
            if key in icon:
                fields[key] = icon[key]
    fields.update({k: v for k, v in more.items() if v not in (None, False)})
    return comp('VgFirearm', **fields)


def gun_common(path, gid, row):
    v = lambda k, d=None: var(GUN, path, k, d)
    sheet_rel = path_of(v('icon'))
    rsi = gun_sheet(sheet_rel)
    icon = dict(row.get('icon') or {})
    base = icon.get('state') or v('icon_state')
    state = row.get('sprite') or v('icon_state')
    if row.get('charged') and rsi.has(row['charged']):
        state = row['charged']
    if not rsi.has(state):
        print(f'{path}: no state {state} in {sheet_rel}')
    if icon:
        icon['state'] = base
    prefix = held(path, [row.get('held'), v('item_state'), state, base, 'gun'])
    item = comp('Item', size=SIZES.get(v('w_class'), 'Normal'))
    if prefix:
        item['sprite'] = held_rsi.rel
        item['heldPrefix'] = prefix
    silenced = v('silenced') in ('1', 'TRUE')
    # vg13 fire_volume, out of the 50 a gunshot is played at otherwise.
    volume = num(v('fire_volume'), 50)
    fire = sound(row.get('sound') or v('fire_sound'), round(20 * math.log10(volume / 50), 1) if volume not in (0, 50) else None)
    # One shot a click for every gun (VgMapInit), and vg13 has no delay drawing one.
    # vg13 delayNextAttack(delay_user): 4 deciseconds between pulls unless the gun says otherwise.
    gun = comp('Gun', fireRate=round(10 / num(v('delay_user'), 4), 2), selectedMode='SemiAuto', availableModes=['SemiAuto'],
               resetOnHandSelected=False)
    if fire:
        gun['soundGunshot'] = fire
    gun['soundEmpty'] = sound(v('empty_sound', 'sound/weapons/empty.ogg'))
    comps = [comp('Sprite', sprite=rsi.rel, state=state), item, gun]
    if silenced:
        # vg13 silenced = 1: nobody is told it fired.
        comps.append(comp('VgGunParts', silenced=True))
    slots = v('slot_flags', 'SLOT_BELT')
    if 'SLOT_BACK' in slots or 'SLOT_BELT' in slots:
        comps.append(comp('Clothing', quickEquip=False,
                          slots=['Back' if 'SLOT_BACK' in slots else 'Belt', 'suitStorage']))
    wield = row.get('wield')
    if wield is not None:
        # vg13 wield(): TWOHANDABLE guns, and the Hecate, which wields itself.
        wielded = held(path, [wield.get('held')]) if wield.get('held') else prefix
        vg_wield = comp('VgWield', requiredToFire=True)
        if wield.get('held64'):
            for side in ('left', 'right'):
                sheet = Sheet.get(f'icons/mob/in-hand/{side}/guns_64x64.dmi')
                held64_rsi.copy(f'{wield["held64"]}-wielded-inhand-{side}', sheet, wield['held64'])
            wielded = wield['held64'] + '-wielded'
            vg_wield['wieldedSprite'] = held64_rsi.rel
        if wield.get('zoom'):
            vg_wield['zoom'] = wield['zoom']
            if wield.get('scope'):
                vg_wield['zoomNeedsScope'] = True
        wieldable = comp('Wieldable', wieldSound=None, unwieldSound=None, useDelayOnWield=False,
                         wieldedInhandPrefix=wielded)
        if wield.get('keepOnUse'):
            wieldable['unwieldOnUse'] = False
        comps += [wieldable, vg_wield]
        if wield.get('slowdown'):
            slow = comp('VgHeldSlowdown', slowdown=wield['slowdown'][0], wielded=wield['slowdown'][1])
            if wield.get('keepWhenDropped'):
                slow['keepWhenDropped'] = True
            comps.append(slow)
    if row.get('burst'):
        burst = dict(row['burst'])
        for key in ('endSound', 'altGunshot', 'altEndSound'):
            if burst.get(key):
                burst[key] = sound(burst[key])
        comps.append(comp('VgBurstFire', **burst))
    # vg13 directional_recoil(): 4 pixels of kick a point; SS14 kicks half a tile at a scalar of 1.
    gun['cameraRecoilScalar'] = num(v('recoil'), 0) / 4
    delay = num(v('fire_delay'), 2)
    vg_gun = dict(row.get('vgGun') or {})
    if delay > 4:
        vg_gun['fireDelay'] = delay / 10
    if vg_gun:
        vg_rows.append((path, {'type': 'vgGun', 'id': gid, **vg_gun}))
    e = {'#': path, 'type': 'entity', 'parent': 'VgBaseGun', 'id': gid, 'name': clean(row.get('name') or v('name')),
         'description': clean(row.get('desc') or v('desc')), 'components': comps}
    return e, comps, gun, icon


roulette_firearms = []

# vg13 type paths to the ids they have here (Tools/_VG/items/items.yml), for what a gun starts with.
ITEM_IDS = {}
for line in open(os.path.join(HERE, '..', 'items', 'items.yml'), encoding='utf-8'):
    m = re.match(r'(/obj/[\w/]+): (\w+)', line)
    if m:
        ITEM_IDS[m.group(1)] = m.group(2)


def ballistic_gun(rel, gid, row):
    path = f'{GUN}/{rel}'
    v = lambda k, d=None: var(GUN, path, k, d)
    e, comps, gun, icon = gun_common(path, gid, row)
    flags = v('gun_flags', 'EMPTYCASINGS')
    ammo_type = path_of(v('ammo_type'))
    cals = [caliber_tag(c) for c in calibers(path)]
    capacity = int(num(v('max_shells'), 7))
    mag_type = path_of(v('mag_type'))
    magazine = v('load_method') in ('2', 'MAGAZINE') and mag_type
    gun['projectileSpeed'] = proj_speed(var(CASING, ammo_type, 'projectile_type')) if ammo_type in T[CASING] else 20
    reload_sound = sound(v('reloadsound', 'sound/items/Deconstruct.ogg'))

    if row.get('roulette'):
        # vg13's Roulette Revolver: six shots that come back one at a time, each a projectile picked at random.
        capacity = 6
        comps.append(comp('BasicEntityAmmoProvider', proto='VgProjectileBullet', capacity=capacity, count=capacity))
        # vg13 process(): a shot back every eighth tick.
        comps.append(comp('RechargeBasicEntityAmmo', rechargeCooldown=16, rechargeSound=None, showExamineText=False))
        fields = firearm(icon)
        fields['roulette'] = []
        roulette_firearms.append(fields)
        comps.append(fields)
    elif row.get('revolver'):
        # vg13's Russian revolver: a cylinder with this many rounds in it, spun by use in hand.
        loaded = row['revolver']
        round_id = casing(ammo_type)
        comps.append(comp('RevolverAmmoProvider', whitelist={'tags': cals}, proto=round_id, capacity=capacity,
                          chambers=Flow([True] * capacity), ammoSlots=Flow([None] * capacity),
                          soundInsert=reload_sound, soundSpin=sound('sound/weapons/revolver_spin.ogg'),
                          soundEject=sound(v('casingsound', 'sound/weapons/casing_drop.ogg'))))
        comps.append(comp('ContainerContainer', containers={'revolver-ammo': Tagged('!type:Container')}))
        comps.append(firearm(icon, spinOnUse=True, startRounds=loaded))
    elif row.get('basic'):
        # No reloading: the gun makes its own projectiles (the gatling gun).
        gun['projectileSpeed'] = proj_speed(PROJ + '/' + row['basic'])
        comps.append(comp('BasicEntityAmmoProvider', proto=projectile(PROJ + '/' + row['basic']), capacity=capacity,
                          count=capacity))
        comps.append(firearm(icon, percentStep=row.get('percentStep')))
        comps.append(comp('Appearance'))
    elif magazine:
        start = storage(mag_type)
        if start is None:
            raise SystemExit(f'{path}: magazine {mag_type} not ported')
        slot = {'name': 'Magazine', 'startingItem': start, 'priority': 2, 'insertSound': reload_sound,
                'ejectSound': sound('sound/weapons/magdrop_1.ogg'), 'whitelist': {'tags': [magazine_tag(mag_type)]}}
        restricted = re.findall(r'/obj/item/ammo_storage/magazine/[\w/]+', v('mag_type_restricted', ''))
        if restricted:
            slot['blacklist'] = {'tags': [magazine_tag(r) for r in restricted]}
        if row.get('noMagazine'):
            del slot['startingItem']
        comps.append(comp('ChamberMagazineAmmoProvider', boltClosed=None))
        comps.append(comp('ItemSlots', slots={
            'gun_magazine': slot,
            'gun_chamber': {'name': 'Chamber', 'priority': 1, 'insertSound': reload_sound, 'whitelist': {'tags': cals}},
        }))
        comps.append(comp('ContainerContainer', containers={'gun_magazine': Tagged('!type:ContainerSlot'),
                                                            'gun_chamber': Tagged('!type:ContainerSlot')}))
        drop = 'AUTOMAGDROP' in flags
        # vg13 automagdrop_delay_time, in deciseconds (half a second unless the gun says otherwise).
        delay = num(v('automagdrop_delay_time'), 5) / 10
        comps.append(firearm(icon, autoMagDrop=drop, autoMagDropDelay=str(delay) if drop and delay != 0.5 else None,
                             magDropSound=sound(v('mag_drop_sound')) if drop and path_of(v('mag_drop_sound')) else None,
                             cover=row.get('cover') is not None, coverOpenState=row.get('cover')))
        comps.append(comp('Appearance'))
    elif 'CHAMBERSPENT' in flags:
        # Spent casings stay in the cylinder until it's emptied.
        round_id = casing(ammo_type)
        comps.append(comp('RevolverAmmoProvider', whitelist={'tags': cals}, proto=round_id, capacity=capacity,
                          chambers=Flow([True] * capacity), ammoSlots=Flow([None] * capacity), soundInsert=reload_sound,
                          soundEject=sound(v('casingsound', 'sound/weapons/casing_drop.ogg'))))
        comps.append(comp('ContainerContainer', containers={'revolver-ammo': Tagged('!type:Container')}))
        comps.append(firearm(icon))
    else:
        provider = comp('BallisticAmmoProvider', whitelist={'tags': cals}, capacity=capacity, soundInsert=reload_sound)
        round_id = casing(ammo_type)
        if round_id and not row.get('unloaded'):
            provider['proto'] = round_id
        comps.append(provider)
        comps.append(comp('ContainerContainer', containers={'ballistic-ammo': Tagged('!type:Container')}))
        pump = row.get('pump')
        comps.append(firearm(icon, pump=bool(pump), pumpSound=sound(pump) if pump else None))
    gun_parts(path, row, comps, flags, restricted=bool(magazine and re.findall(
        r'/obj/item/ammo_storage/magazine/[\w/]+', v('mag_type_restricted', ''))))
    comps += row.get('components', [])
    gun_entities.append(e)
    gun_ids[path] = gid


def gun_parts(path, row, comps, flags, restricted):
    """vg13 attackby(): what can be put on the gun (SILENCECOMP, SCOPED, a restricted magwell) and MAG_OVERLAYS."""
    v = lambda k, d=None: var(GUN, path, k, d)
    parts = next((c for c in comps if c['type'] == 'VgGunParts'), None) or {}
    rsi = gun_sheet(path_of(v('icon')))
    if 'SILENCECOMP' in flags:
        parts['silencerFits'] = True
        offset = re.findall(r'\d+', v('silencer_offset') or '')
        if len(offset) == 2:
            parts['silencerOffset'] = ','.join(offset)
        suffix = row.get('silencer')
        if suffix:
            base = (row.get('icon') or {}).get('state') or v('icon_state')
            if not rsi.has(base + suffix):
                print(f'{path}: no state {base + suffix}')
            parts['silencerSuffix'] = suffix
        # NT22 update_icon(): item_state "[icon_state]-silencer"
        prefix = held(path, [v('icon_state') + '-silencer']) if row.get('silencerHeld') else None
        if prefix:
            parts['silencerHeldPrefix'] = prefix
    if 'SCOPED' in flags:
        parts['scopeFits'] = True
        parts['scopeOverlay'] = row['scope']
        if not rsi.has(row['scope']):
            print(f'{path}: no state {row["scope"]}')
    if 'toggle_wielding' in (v('actions_types') or ''):
        parts['wieldAction'] = True
    if 'MAG_OVERLAYS' in flags:
        parts['magOverlays'] = True
    if not parts and not restricted:
        return
    if 'type' not in parts:
        comps.append(comp('VgGunParts', sprite=part_rsi.rel, **parts))
    else:
        parts['sprite'] = part_rsi.rel
    if not any(c['type'] == 'Appearance' for c in comps):
        comps.append(comp('Appearance'))


for rel, gid, row in table.BALLISTIC:
    ballistic_gun(rel, gid, row)


# ---------------------------------------------------------------------------------------------------------------------
# Energy guns

# vg13 processes objects every two seconds.
PROCESS = 2.0


def nuclear_states(rsi, sheet):
    """The nuclear gun's charge and mode are overlays on one picture: composite them into states of their own."""
    for kind in ('stun', 'kill'):
        for charge in range(6):
            img = sheet.frame('nucgun').copy()
            img.alpha_composite(sheet.frame(f'nucgun-{kind}{charge}'))
            img.alpha_composite(sheet.frame('nucgun-clean'))
            rsi.add(f'nucgun{kind}{charge}', [[img]], source=sheet.rel)


def energy_gun(rel, gid, row):
    path = f'{GUN}/{rel}'
    v = lambda k, d=None: var(GUN, path, k, d)
    sheet_rel = path_of(v('icon'))
    rsi = gun_sheet(sheet_rel)
    modes = row.get('modes')
    quarters = row.get('quarters')
    if quarters and not rsi.has('nucgunstun5'):
        nuclear_states(rsi, Sheet.get(sheet_rel))
    # vg13 update_icon(): "[modifystate or initial(icon_state)][charge]", where the sheet has those.
    prefix = modes[0]['state'] if modes and modes[0]['state'] else path_of(v('modifystate')) or v('icon_state')
    full = f'{prefix}5' if quarters else f'{prefix}100'
    charged = rsi.has(full) and v('charge_states', '1') in ('1', 'TRUE')
    row = dict(row)
    if charged:
        row['charged'] = full
        row.setdefault('held', full)
    e, comps, gun, _ = gun_common(path, gid, row)

    cell = path_of(v('cell_type')) or CELL
    capacity = num(var(CELL, cell, 'maxcharge'), 1000)
    if not modes:
        modes = [{'name': None, 'proj': path_of(v('projectile_type'))[len(PROJ) + 1:], 'cost': num(v('charge_cost'), 100),
                  'sound': None, 'state': None, 'switch': None}]
    protos = [projectile(f"{PROJ}/{m['proj']}".rstrip('/')) for m in modes]
    shots = [p for m, p in zip(modes, protos) if not f"{PROJ}/{m['proj']}".startswith(PROJ + '/beam')]
    gun['projectileSpeed'] = proj_speed(f"{PROJ}/{[m for m in modes if not m['proj'].startswith('beam')][0]['proj']}") if shots else 20

    # vg13's Righteous Bison starts flat and is pumped up by hand.
    detachable = v('detachable_cell') in ('1', 'TRUE')
    if detachable:
        # vg13 detachable_cell: the cell is an item in a slot. Cells here hold 0.72 J a vg13 unit.
        slot = {'name': 'power-cell-slot-component-slot-name-default', 'startingItem': ITEM_IDS[cell],
                'whitelist': {'components': ['PowerCell']}, 'disableEject': True}
        if path_of(v('reload_sound')):
            slot['insertSound'] = sound(v('reload_sound'))
        if path_of(v('unload_sound')):
            slot['ejectSound'] = sound(v('unload_sound'))
        comps.append(comp('PowerCellSlot', cellSlotId='cell_slot', fitsInCharger=False))
        comps.append(comp('ItemSlots', slots={'cell_slot': slot}))
        comps.append(comp('ContainerContainer', containers={'cell_slot': Tagged('!type:ContainerSlot')}))
        comps.append(comp('BatteryAmmoProvider', proto=protos[0], fireCost=round(modes[0]['cost'] * 0.72, 2)))
    else:
        comps.append(comp('Battery', maxCharge=capacity, startingCharge=0 if row.get('handPump') else capacity))
        comps.append(comp('BatteryAmmoProvider', proto=protos[0], fireCost=modes[0]['cost']))
    if v('rechargeable') in ('0', 'FALSE'):
        reason = v('non_rechargeable_reason', '')
        comps.append(comp('VgNoRecharge', reason='vg-gun-no-recharge-reactor' if 'reactor' in reason else
                          'vg-gun-no-recharge-magic' if 'magical' in reason else 'vg-gun-no-recharge-port'))
    if len(modes) > 1:
        comps.append(comp('BatteryWeaponFireModes', fireModes=[{'proto': p, 'fireCost': m['cost']} for m, p in zip(modes, protos)]))
    # vg13 recharge_time: a shot's worth of charge (times recharge_mult) every that many process ticks; the infinite
    # cell never runs down.
    recharge = num(v('recharge_time'))
    if cell.endswith('/infinite'):
        comps.append(comp('BatterySelfRecharger', autoRechargeRate=capacity))
    elif recharge:
        rate = num(v('charge_cost'), 100) * num(v('recharge_mult'), 1) / (recharge * PROCESS)
        comps.append(comp('BatterySelfRecharger', autoRechargeRate=round(rate, 2)))

    firearm_fields = {'showRounds': False}
    if row.get('handPump'):
        firearm_fields.update(handPump=row['handPump'], handPumpSound=sound('sound/weapons/bison_reload.ogg'),
                              handPumpFullSound=sound('sound/machines/click.ogg'))
    if row.get('pump'):
        firearm_fields.update(pump=True, pumpSound=sound(row['pump']))
    if row.get('modeAlt'):
        firearm_fields['modeAltClick'] = True
    if row.get('pumpedOverlay'):
        firearm_fields['pumpedOverlay'] = row['pumpedOverlay']
    if row.get('powerMeter'):
        firearm_fields['powerMeter'] = True
    if detachable:
        firearm_fields['detachableCell'] = True
    if charged:
        firearm_fields.update(state=prefix, chargeStep=row.get('chargeStep') or int(num(v('icon_charge_multiple'), 25)))
        if quarters:
            firearm_fields['chargeQuarters'] = True
    if len(modes) > 1:
        by_proto = {}
        for m, p in zip(modes, protos):
            fields = {'name': m['name']}
            if m['state'] and charged:
                fields['state'] = m['state']
            if m['sound']:
                fields['sound'] = sound(m['sound'])
            if m['switch']:
                fields['switchSound'] = sound(m['switch'])
                if m.get('switchPitch'):
                    fields['switchSound']['params'] = {'pitch': m['switchPitch'], 'volume': -6}
            by_proto[p] = fields
        firearm_fields['modes'] = by_proto
        if any(m['switch'] for m in modes):
            firearm_fields['modeEmptySound'] = sound('sound/weapons/egun_toggle_noammo.ogg')
    comps.append(comp('VgFirearm', **firearm_fields))
    comps.append(comp('Appearance'))
    comps += row.get('components', [])
    gun_entities.append(e)
    gun_ids[path] = gid


for rel, gid, row in table.ENERGY:
    energy_gun(rel, gid, row)

# Ammo nothing above asked for: every other box, magazine, speed loader and round vg13 has.
for path in sorted(T[STORAGE]):
    storage(path)
for path in sorted(T[CASING]):
    if path != CASING:
        casing(path)

# ---------------------------------------------------------------------------------------------------------------------
# Output

BASES = [
    {'type': 'entity', 'abstract': True, 'parent': 'BaseBullet', 'id': 'VgBaseProjectile', 'components': [
        comp('Projectile', impactEffect='BulletImpactEffect', damage={'types': {'Piercing': 0}},
             soundHit={'path': '/Audio/Weapons/Guns/Hits/bullet_hit.ogg'}),
    ]},
]
# The Roulette Revolver fires any projectile ported so far that flies (vg13: any projectile type but a few).
for fields in roulette_firearms:
    fields['roulette'] = sorted(e['id'] for e in proj_entities
                                if not any(c.get('type') == 'HitscanBasicDamage' for c in e['components']))

write('Entities/Objects/Weapons/Guns/projectiles.yml', dump(BASES + proj_entities, f'''\
# Generated by Tools/_VG/guns/gen_vg_guns.py from vgstation13's projectiles (code/modules/projectiles/projectile). Do not edit.
# What a shot does to a vg13 body is its vgProjectile row (Resources/Prototypes/_VG/Weapons/vg_guns.yml); the damage
# here is for everything else.'''))

ammo_entities.append({'#': '/obj/item/ammo_casing_gatling', 'type': 'entity', 'parent': 'BaseItem', 'id': 'VgCasingGatling',
                      'name': 'large bullet casing', 'description': 'An oversized bullet casing.', 'components': [
                          comp('Sprite', sprite=ammo_rsi.rel, state='gatling-casing'),
                          comp('Item', size='Tiny')]})

AMMO_BASES = [
    {'type': 'entity', 'abstract': True, 'parent': 'BaseCartridge', 'id': 'VgBaseCasing', 'components': [
        comp('CartridgeAmmo', soundEject=sound('sound/weapons/casing_drop.ogg')),
        comp('Appearance'),
    ]},
    {'type': 'entity', 'abstract': True, 'parent': 'BaseItem', 'id': 'VgBaseAmmoStorage', 'components': [
        comp('ContainerContainer', containers={'ballistic-ammo': Tagged('!type:Container')}),
    ]},
]
write('Entities/Objects/Weapons/Guns/ammo.yml', dump(AMMO_BASES + ammo_entities, '''\
# Generated by Tools/_VG/guns/gen_vg_guns.py from vgstation13's ammunition (code/modules/projectiles/ammunition). Do not edit.'''))

GUN_BASES = [
    {'type': 'entity', 'abstract': True, 'parent': 'BaseItem', 'id': 'VgBaseGun', 'components': [
        comp('AmmoCounter'),
        comp('StaticPrice', price=500),
    ]},
]
part_ids = {}
for rel, pid, fields in table.PARTS:
    path = f'{PART}/{rel}'
    v = lambda k, d=None: var(PART, path, k, d)
    state = v('icon_state')
    part = {'type': 'VgGunPart', **fields}
    if fields['kind'] == 'Silencer':
        part['volumeMult'] = num(v('volume_mult'), 5)
        part['mountedState'] = state + '_mounted'
    gun_entities.append({'#': path, 'type': 'entity', 'parent': 'BaseItem', 'id': pid, 'name': clean(v('name')),
                         'description': clean(v('desc')), 'components': [
                             comp('Sprite', sprite=part_rsi.rel, state=state),
                             comp('Item', size=SIZES.get(v('w_class'), 'Small')), part]})
    part_ids[path] = pid

write('Entities/Objects/Weapons/Guns/guns.yml', dump(GUN_BASES + gun_entities, '''\
# Generated by Tools/_VG/guns/gen_vg_guns.py from vgstation13's guns (code/modules/projectiles/guns). Do not edit.'''))

lines = ['# Generated by Tools/_VG/guns/gen_vg_guns.py: vg13 stats for the guns and projectiles ported from it. Do not edit.', '']
for path, row in vg_rows:
    lines.append(f'# {path}')
    lines += yaml.safe_dump([row], sort_keys=False, default_flow_style=False).rstrip('\n').split('\n')
    lines.append('')
write('Weapons/vg_guns.yml', '\n'.join(lines))

lines = ['# Generated by Tools/_VG/guns/gen_vg_guns.py: vg13 calibres and magazine types. Do not edit.', '']
for tag in sorted(tags):
    lines += ['- type: Tag', f'  id: {tag}', '']
write('tags_guns.yml', '\n'.join(lines))

for rsi in Rsi.all.values():
    rsi.write()

os.makedirs(AUDIO, exist_ok=True)
by_dir = {}
def channels(path):
    out = subprocess.run(['ffprobe', '-v', 'error', '-show_entries', 'stream=channels', '-of', 'csv=p=0', path],
                         capture_output=True, text=True).stdout.strip()
    return int(out or 1)


def copy_sound(src, dst):
    """Sounds played in the world must be mono (SS14 can't place stereo): vg13's stereo ones are mixed down with
    ffmpeg. One already mixed down is left alone, as encoding it again gives different bytes every time."""
    if channels(src) == 1:
        shutil.copyfile(src, dst)
    elif not os.path.exists(dst) or channels(dst) != 1:
        subprocess.run(['ffmpeg', '-v', 'error', '-y', '-i', src, '-ac', '1', '-c:a', 'libvorbis', '-q:a', '5', dst], check=True)


for rel in sorted(sounds):
    src = f'{VG}/{rel}'
    if not os.path.exists(src):
        print('no such sound:', rel)
        continue
    copy_sound(src, os.path.join(AUDIO, os.path.basename(rel)))
    by_dir.setdefault(os.path.dirname(rel), []).append(os.path.basename(rel))
with open(os.path.join(AUDIO, 'attributions.yml'), 'w', encoding='utf-8', newline='\n') as f:
    for d in sorted(by_dir):
        f.write(f'- files: {json.dumps(by_dir[d])}\n  license: "CC-BY-SA-3.0"\n  copyright: "Taken from vgstation13"\n'
                f'  source: "https://github.com/vgstation-coders/vgstation13/tree/{COMMIT}/{d}"\n\n')

# The vg13 item table the map, locker and outfit tools read (Tools/_VG/items): every type ported here, and the
# subtypes that only differ in ways the port doesn't have (table.SAME_AS).
ported = {**gun_ids, **storages, **casings, **part_ids, **table.ITEMS}
for rel, same in table.SAME_AS.items():
    ported[f'/obj/item/{rel}'] = ported[f'/obj/item/{same}']
ITEMS = os.path.join(HERE, '..', 'items')
HEADER = '# Guns and ammo: written by Tools/_VG/guns/gen_vg_guns.py, do not edit below.'
NL = chr(10)
hand = open(os.path.join(ITEMS, 'hand.yml'), encoding='utf-8').read().split(HEADER)[0].rstrip(NL)
hand = NL.join(l for l in hand.split(NL) if l.split(':')[0] not in ported)
open(os.path.join(ITEMS, 'hand.yml'), 'w', encoding='utf-8', newline=NL).write(
    hand + NL + NL + HEADER + NL + ''.join(f'{p}: {ported[p]}{NL}' for p in sorted(ported)))
lines = open(os.path.join(ITEMS, 'items.yml'), encoding='utf-8').read().rstrip(NL).split(NL)
head, rows = lines[:2], dict(l.split(': ', 1) for l in lines[2:])
rows.update(ported)
open(os.path.join(ITEMS, 'items.yml'), 'w', encoding='utf-8', newline=NL).write(
    NL.join(head + [f'{p}: {rows[p]}' for p in sorted(rows)]) + NL)

print(f'{len(gun_entities)} guns, {len(storages)} boxes and magazines, {len(casings)} rounds, {len(projectiles)} projectiles,'
      f' {len(sounds)} sounds')
