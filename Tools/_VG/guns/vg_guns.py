"""Reads vgstation13's guns, projectiles and ammo casings (code/modules/projectiles) into JSON, with inherited vars
resolved. Run from the repo root with ../vgstation13 checked out next to it:

    python3 Tools/_VG/guns/vg_guns.py <out.json>
"""
import glob
import json
import re
import sys

VG = '../vgstation13'
FILES = glob.glob(f'{VG}/code/modules/projectiles/**/*.dm', recursive=True)
VARS = ['damage', 'damage_type', 'nodamage', 'flag', 'stun', 'weaken', 'paralyze', 'agony', 'stutter', 'eyeblur',
        'jittery', 'penetration', 'armor_penetration', 'projectile_speed', 'fire_delay', 'recoil', 'delay_user',
        'projectile_type', 'caliber', 'charge_cost', 'max_shells', 'name', 'clumsy_check', 'hulk_check', 'automatic',
        'kill_count', 'bullet_type_override', 'throwforce', 'force']

types = {}


def define(path):
    return types.setdefault(path, {'path': path, 'vars': {}})


for f in FILES:
    path = None
    for raw in open(f, encoding='utf-8', errors='ignore'):
        line = raw.split('//')[0].rstrip()
        if not line.strip():
            continue
        m = re.match(r'^(/[\w/]+)\s*$', line)
        if m and '(' not in line:
            path = m.group(1)
            define(path)
            continue
        if re.match(r'^/', line):
            # A proc or a one-line definition: not a type block.
            path = None if '(' in line else line.split()[0]
            if path:
                define(path)
            continue
        if path is None:
            continue
        m = re.match(r'^\t(?:var/)?(\w+)\s*=\s*(.+?)\s*$', line)
        if m and m.group(1) in VARS and raw.startswith('\t') and not raw.startswith('\t\t'):
            define(path)['vars'][m.group(1)] = m.group(2).strip()


def resolved(path):
    out = {}
    parts = path.split('/')
    for i in range(2, len(parts) + 1):
        p = '/'.join(parts[:i])
        if p in types:
            out.update(types[p]['vars'])
    return out


result = {p: resolved(p) for p in sorted(types) if p.startswith(('/obj/item/projectile', '/obj/item/weapon/gun', '/obj/item/ammo_casing'))}
json.dump(result, open(sys.argv[1], 'w', encoding='utf-8'), indent=1)
print(len(result), 'types')
