"""Builds the PDA sprites: build_pda_rsi.py <vgstation13 checkout>

Resources/Textures/_VG/obj/pda.rsi holds vg13's pda.dmi PDA states under their own names and under the state names
SS14's PDA prototypes ask for (pda-cook is vg13's pda-chef), so SS14's PDA ids are drawn as vg13's PDAs without
editing each prototype. SS14 PDAs with no vg13 counterpart keep SS14's sprite. vg13 draws no light or ID overlay on a
PDA, so those states are blank. vg13's 16px PDA icons join the NanoUI icon set as pda_<name>.
"""
import json
import os
import shutil
import subprocess
import sys
import tempfile

from PIL import Image

VG = sys.argv[1]
OUT = 'Resources/Textures/_VG/obj/pda.rsi'
CARTS = 'Resources/Textures/_VG/obj/pda_cartridge.rsi'
SS14 = 'Resources/Textures/Objects/Devices/pda.rsi'
ICONS = 'Resources/Textures/_VG/nano/icons16.rsi'

# SS14 state -> vg13 state.
ALIASES = {
    'pda-atmos': 'pda-atmo', 'pda-bartender': 'pda-bar', 'pda-captain': 'pda-c', 'pda-chaplain': 'pda-holy',
    'pda-chemistry': 'pda-chem', 'pda-clear': 'pda-transp', 'pda-cook': 'pda-chef', 'pda-detective': 'pda-det',
    'pda-engineer': 'pda-e', 'pda-genetics': 'pda-gene', 'pda-janitor': 'pda-j', 'pda-library': 'pda-libb',
    'pda-medical': 'pda-m', 'pda-qm': 'pda-q', 'pda-roboticist': 'pda-robot', 'pda-science': 'pda-tox',
    'pda-security': 'pda-s', 'pda-syndi': 'pda-syn', 'pda-virology': 'pda-v',
}
BLANK = ['id_overlay', 'id_overlay_wide', 'light_overlay', 'light_overlay_wide', 'insert_overlay']


def convert(dmi, states=None):
    out = os.path.join(tempfile.mkdtemp(), 'x.rsi')
    subprocess.check_call([sys.executable, 'Tools/_VG/dmi2rsi.py', os.path.join(VG, dmi), out, '--quiet']
                          + (['--states'] + states if states else []))
    return out, json.load(open(os.path.join(out, 'meta.json')))


def main():
    src, meta = convert('icons/obj/pda.dmi')
    ss14 = json.load(open(os.path.join(SS14, 'meta.json')))
    if os.path.exists(OUT):
        shutil.rmtree(OUT)
    os.makedirs(OUT)

    states = []
    for s in meta['states']:
        if s['name'].startswith('pda') and not s['name'].startswith('pdapainter'):
            states.append(s)
            shutil.copy(os.path.join(src, s['name'] + '.png'), os.path.join(OUT, s['name'] + '.png'))
    have = {s['name']: s for s in states}

    for s in ss14['states']:
        name = s['name']
        if name in have or name.startswith('inhand'):
            continue
        if name in BLANK:
            Image.new('RGBA', (32, 32), (0, 0, 0, 0)).save(os.path.join(OUT, name + '.png'))
            states.append({'name': name})
        elif name in ALIASES:
            shutil.copy(os.path.join(OUT, ALIASES[name] + '.png'), os.path.join(OUT, name + '.png'))
            states.append(dict(have[ALIASES[name]], name=name))
        else:
            shutil.copy(os.path.join(SS14, name + '.png'), os.path.join(OUT, name + '.png'))
            states.append(s)

    # vg13 item_state "electronic".
    for side in ('left', 'right'):
        hand, _ = convert(f'icons/mob/in-hand/{side}/items_{side}hand.dmi', ['electronic'])
        shutil.copy(os.path.join(hand, 'electronic.png'), os.path.join(OUT, f'inhand-{side}.png'))
        states.append({'name': f'inhand-{side}', 'directions': 4})

    meta['states'] = states
    meta['copyright'] = (meta['copyright'] + ' (icons/obj/pda.dmi; in-hands from icons/mob/in-hand). States vg13 has no PDA for are SS14\'s: '
                         + ss14['copyright'])
    json.dump(meta, open(os.path.join(OUT, 'meta.json'), 'w', newline='\n'), indent=2)

    # vg13's cartridges (the cart* states), with the same in-hands.
    if os.path.exists(CARTS):
        shutil.rmtree(CARTS)
    os.makedirs(CARTS)
    carts = [s for s in json.load(open(os.path.join(src, 'meta.json')))['states'] if s['name'].startswith('cart')]
    for s in carts:
        shutil.copy(os.path.join(src, s['name'] + '.png'), os.path.join(CARTS, s['name'] + '.png'))
    for side in ('left', 'right'):
        shutil.copy(os.path.join(OUT, f'inhand-{side}.png'), os.path.join(CARTS, f'inhand-{side}.png'))
        carts.append({'name': f'inhand-{side}', 'directions': 4})
    cart_meta = dict(meta, states=carts)
    cart_meta['copyright'] = meta['copyright'].split(' States vg13 has no PDA for')[0]
    json.dump(cart_meta, open(os.path.join(CARTS, 'meta.json'), 'w', newline='\n'), indent=2)

    # The PDA's own icons (icons/pda_icons/pda_*.png, 16x16), beside vg13's NanoUI icons.
    icons = json.load(open(os.path.join(ICONS, 'meta.json')))
    names = {s['name'] for s in icons['states']}
    folder = os.path.join(VG, 'icons/pda_icons')
    for f in sorted(os.listdir(folder)):
        base, ext = os.path.splitext(f)
        if not base.startswith('pda_') or 'minimap' in base or ext.lower() != '.png':
            continue
        Image.open(os.path.join(folder, f)).convert('RGBA').save(os.path.join(ICONS, base + '.png'))
        if base not in names:
            icons['states'].append({'name': base})
    if 'pda_icons' not in icons['copyright']:
        icons['copyright'] += ' and icons/pda_icons (pda_*)'
    json.dump(icons, open(os.path.join(ICONS, 'meta.json'), 'w', newline='\n'), indent=2)
    print(len(states), 'PDA states')


main()
