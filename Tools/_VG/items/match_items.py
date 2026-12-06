"""Suggests SS14 entities for vg13 item paths by name: the vg13 name (inherited) against SS14 entity names, narrowed by
the kind of item (vg13 clothing slot -> SS14 id prefix) and, for storage, the filled variant. Writes candidates for
review; items.yml holds the reviewed table.

    python3 Tools/_VG/items/match_items.py ../vgstation13 OUT.yml PATH... (or @FILE with one path a line)
"""
import re
import sys

import dm_types
import ss14_entities

KIND = [
    ('/obj/item/clothing/shoes', 'ClothingShoes'), ('/obj/item/clothing/under', 'ClothingUniform'),
    ('/obj/item/clothing/suit', 'ClothingOuter'), ('/obj/item/clothing/head', 'ClothingHead'),
    ('/obj/item/clothing/gloves', 'ClothingHands'), ('/obj/item/clothing/mask', 'ClothingMask'),
    ('/obj/item/clothing/glasses', 'ClothingEyes'), ('/obj/item/device/radio/headset', 'ClothingHeadset'),
    ('/obj/item/weapon/storage/backpack', 'ClothingBackpack'), ('/obj/item/weapon/storage/belt', 'ClothingBelt'),
    ('/obj/item/clothing/accessory', 'Clothing'),
]


def norm(name):
    name = (name or '').replace(r'\improper', '').replace(r'\the', '').lower()
    return re.sub(r'[^a-z0-9]+', ' ', name).strip()


def main():
    vg_dir, out = sys.argv[1], sys.argv[2]
    paths = [l.strip() for a in sys.argv[3:] for l in (open(a[1:]) if a.startswith('@') else [a]) if l.strip()]
    types = dm_types.read_types(vg_dir + '/code', '/obj/item')
    ents = ss14_entities.load()
    by_name = {}
    for pid, e in ents.items():
        if e['abstract'] or e['hidden'] or not e['name'] or pid.startswith(('Poster', 'Vending', 'Crate', 'Locker')):
            continue
        by_name.setdefault(norm(e['name']), []).append(pid)

    lines = []
    for path in paths:
        name = dm_types.var(types, path, 'name')
        cands = by_name.get(norm(name), [])
        kind = next((k for p, k in KIND if path.startswith(p)), None)
        if kind:
            cands = [c for c in cands if c.startswith(kind)] or cands
        # vg13 fills containers in New(): prefer SS14's filled variant; never the syndicate chameleon copies.
        cands = sorted(cands, key=lambda c: ('Chameleon' in c, 'Filled' not in c and 'Fill' not in c,
                                             bool(ents[c]['suffix']) and 'Fill' not in c, len(c)))
        pick = cands[0] if cands else None
        if not pick:
            # Suggestions by shared words, within the same kind when it has one.
            words = set(norm(name).split()) | set(re.split(r'[/_]', path.rsplit('/', 1)[-1]))
            pool = [pid for pid in ents if not ents[pid]['abstract'] and not ents[pid]['hidden']
                    and ents[pid]['name'] and (not kind or pid.startswith(kind)) and 'Chameleon' not in pid]
            scored = sorted(pool, key=lambda pid: -len(words & set(norm(ents[pid]['name']).split())))
            cands = [f'{pid}={ents[pid]["name"]}' for pid in scored[:5]
                     if words & set(norm(ents[pid]['name']).split())]
        lines.append(f'{path}: {pick}  # "{name}" {cands[:6]}')
    open(out, 'w', encoding='utf-8').write('\n'.join(lines) + '\n')


if __name__ == '__main__':
    main()
