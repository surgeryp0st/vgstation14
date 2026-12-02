"""Lists SS14's projectile and gun entity prototypes (resolving parents): projectiles with their damage, guns with their
fire rate, modes and what they shoot. Run from the repo root:

    python3 Tools/_VG/guns/ss14_guns.py <out.json>
"""
import glob
import json
import sys

import yaml


class L(yaml.SafeLoader):
    pass


L.add_multi_constructor('!', lambda l, s, n: l.construct_mapping(n) if isinstance(n, yaml.MappingNode) else None)

protos = {}
for f in glob.glob('Resources/Prototypes/**/*.yml', recursive=True):
    f = f.replace('\\', '/')
    if '/_VG/' in f:
        continue
    try:
        docs = yaml.load(open(f, encoding='utf-8'), Loader=L)
    except Exception:
        continue
    for e in docs or []:
        if isinstance(e, dict) and e.get('type') == 'entity' and isinstance(e.get('id'), str):
            e['_file'] = f
            protos[e['id']] = e


def parents(e):
    p = e.get('parent')
    return [] if p is None else ([p] if isinstance(p, str) else p)


def comp(e, name, seen=None):
    seen = seen or set()
    if e['id'] in seen:
        return None
    seen.add(e['id'])
    for c in e.get('components') or []:
        if isinstance(c, dict) and c.get('type') == name:
            return c
    for p in parents(e):
        if p in protos:
            r = comp(protos[p], name, seen)
            if r is not None:
                return r
    return None


def chain(e, seen=None):
    seen = seen or set()
    out = [e['id']]
    for p in parents(e):
        if p in protos and p not in seen:
            seen.add(p)
            out += chain(protos[p], seen)
    return out


out = {'projectiles': {}, 'guns': {}, 'cartridges': {}}
for i, e in protos.items():
    if e.get('abstract'):
        continue
    proj = comp(e, 'Projectile')
    if proj is not None:
        out['projectiles'][i] = {'damage': (proj.get('damage') or {}).get('types'), 'parents': chain(e)[1:],
                                 'file': e['_file']}
    cart = comp(e, 'CartridgeAmmo')
    if cart is not None:
        out['cartridges'][i] = {'proto': cart.get('proto'), 'count': cart.get('count'), 'parents': chain(e)[1:]}
    gun = comp(e, 'Gun')
    if gun is not None:
        battery = comp(e, 'ProjectileBatteryAmmoProvider') or comp(e, 'HitscanBatteryAmmoProvider')
        out['guns'][i] = {'fireRate': gun.get('fireRate'), 'modes': gun.get('availableModes'),
                          'battery': battery and (battery.get('proto') or battery.get('hitscanEntityProto')),
                          'parents': chain(e)[1:], 'file': e['_file']}

json.dump(out, open(sys.argv[1], 'w', encoding='utf-8'), indent=1)
print({k: len(v) for k, v in out.items()})
