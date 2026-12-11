"""Cuts vg13's pipe pieces into single-direction RSI states for VgPipeVisualizerSystem.

vg13 draws a pipe from directional states plus an underlay per side (pipe_intact if something is connected
there, pipe_exposed if not). SS14 picks a directional state from the entity's rotation, so every piece is
cut into one state per vg13 dir ("intact_se", "con_n", ...) and the client chooses them itself.

    python3 Tools/_VG/atmos/gen_pipe_sprites.py ../vgstation13
"""
import json
import os
import sys

from PIL import Image


COMMIT = '8283d8295a928d6319a6c785733881876e389ecb'
OUT = 'Resources/Textures/_VG/obj/atmospherics/pipes.rsi'
# RSI direction order, named as vg13 dirs.
DIRS = ['s', 'n', 'e', 'w', 'se', 'sw', 'ne', 'nw']
# (dmi, state, name in the output)
PIECES = [
    ('icons/obj/pipes.dmi', 'intact', 'intact'),
    ('icons/obj/pipes.dmi', 'exposed', 'exposed'),
    ('icons/obj/pipes.dmi', 'pipe_intact', 'con'),
    ('icons/obj/pipes.dmi', 'pipe_exposed', 'ex'),
    ('icons/obj/pipes.dmi', 'manifold_centre', 'manifold_centre'),
    ('icons/obj/pipes.dmi', 'manifold4w_centre', 'manifold4w_centre'),
    ('icons/obj/pipes.dmi', 'cap', 'cap'),
    ('icons/obj/pipes.dmi', 'he_cap', 'he_cap'),
    ('icons/obj/atmospherics/pipe_manifold.dmi', 'manifold', 'manifold'),
    ('icons/obj/atmospherics/pipe_manifold.dmi', 'manifold4w', 'manifold4w'),
]


def main(vg13):
    os.makedirs(OUT, exist_ok=True)
    for f in os.listdir(OUT):
        os.remove(os.path.join(OUT, f))
    states = []
    for dmi, state, name in PIECES:
        im, info = read_state(os.path.join(vg13, dmi), state)
        for i in range(info['dirs']):
            sname = name if info['dirs'] == 1 else f'{name}_{DIRS[i]}'
            save_state(im[i][:1], info, OUT, sname, states)
    fittings(vg13)
    for name in DEVICES:
        device(vg13, name)
    meta = {
        'version': 1,
        'license': 'CC-BY-SA-3.0',
        'copyright': f'Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/blob/{COMMIT}/icons/obj/pipes.dmi and icons/obj/atmospherics/pipe_manifold.dmi, cut into one state per direction',
        'size': {'x': 32, 'y': 32},
        'states': states,
    }
    with open(os.path.join(OUT, 'meta.json'), 'w', newline='\n') as f:
        json.dump(meta, f, indent=2)
        f.write('\n')


FITTINGS = 'Resources/Textures/_VG/obj/atmospherics/pipe_fittings.rsi'


def fittings(vg13):
    """vg13 /obj/item/pipe (pipe-item.dmi): every state cut by direction, and the buildpipe in-hands."""
    os.makedirs(FITTINGS, exist_ok=True)
    for f in os.listdir(FITTINGS):
        os.remove(os.path.join(FITTINGS, f))
    path = os.path.join(vg13, 'icons/obj/pipe-item.dmi')
    states = []
    for state in state_names(path):
        frames, info = read_state(path, state)
        clean = state.replace(' ', '_').replace('-', '_')
        for i in range(info['dirs']):
            sname = clean if info['dirs'] == 1 else f'{clean}_{DIRS[i]}'
            save_state(frames[i][:1], info, FITTINGS, sname, states)
    for side, dmi in (('left', 'icons/mob/in-hand/left/items_lefthand.dmi'),
                      ('right', 'icons/mob/in-hand/right/items_righthand.dmi')):
        frames, info = read_state(os.path.join(vg13, dmi), 'buildpipe')
        sheet = Image.new('RGBA', (64, 64))
        for i in range(4):
            sheet.paste(frames[i][0], ((i % 2) * 32, (i // 2) * 32))
        sheet.save(os.path.join(FITTINGS, f'inhand-{side}.png'))
        states.append({'name': f'inhand-{side}', 'directions': 4})
    meta = {
        'version': 1,
        'license': 'CC-BY-SA-3.0',
        'copyright': f'Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/blob/{COMMIT}/icons/obj/pipe-item.dmi (cut into one state per direction), icons/mob/in-hand/left/items_lefthand.dmi and right/items_righthand.dmi (buildpipe in-hands)',
        'size': {'x': 32, 'y': 32},
        'states': states,
    }
    with open(os.path.join(FITTINGS, 'meta.json'), 'w', newline='\n') as f:
        json.dump(meta, f, indent=2)
        f.write('\n')


# vg13 icons/obj/atmospherics/*.dmi cut whole, for VgAtmosComponent.IconState ("<state>_<dir>").
DEVICES = ['vent_pump', 'vent_scrubber', 'outlet_injector', 'portables_connector', 'pump', 'volume_pump',
           'passive_gate', 'valve', 'digital_valve', 'filter', 'mixer', 'dp_vent_pump', 'pipe_vent', 'heat_exchanger',
           'cold_sink', 'pressure_valve', 'relief_valve', 'pipe_adapter', 'heat_pump', 'msgs', 'pipe_manifold',
           'pipes/heat', 'pipes/junction',
           # The freezer and heater (Freezer.dm), cut from the cryogenics icons.
           ('Cryogenic2', 'thermal_machine', ['freezer', 'freezer_0', 'freezer_1', 'heater', 'heater_0', 'heater_1'])]


def device(vg13, name):
    # 'pipes/heat' is icons/obj/pipes/heat.dmi, written to heat.rsi; (dmi, rsi name, states) takes only those states.
    only = None
    if isinstance(name, tuple):
        dmi, name, only = name
    else:
        dmi = name if '/' in name else f'atmospherics/{name}'
        name = name.split('/')[-1]
    out = f'Resources/Textures/_VG/obj/atmospherics/{name}.rsi'
    os.makedirs(out, exist_ok=True)
    for f in os.listdir(out):
        os.remove(os.path.join(out, f))
    path = os.path.join(vg13, f'icons/obj/{dmi}.dmi')
    states = []
    seen = set()
    for state in state_names(path):
        if state in seen or only is not None and state not in only:
            continue
        seen.add(state)
        frames, info = read_state(path, state)
        clean = (state or 'blank').replace(' ', '_')
        for i in range(info['dirs']):
            sname = clean if info['dirs'] == 1 else f'{clean}_{DIRS[i]}'
            save_state(frames[i], info, out, sname, states)
    meta = {
        'version': 1,
        'license': 'CC-BY-SA-3.0',
        'copyright': f'Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/blob/{COMMIT}/icons/obj/{dmi}.dmi, cut into one state per direction',
        'size': {'x': 32, 'y': 32},
        'states': states,
    }
    with open(os.path.join(out, 'meta.json'), 'w', newline='\n') as f:
        json.dump(meta, f, indent=2)
        f.write('\n')


def state_names(path):
    return [line.split('"')[1] for line in Image.open(path).info['Description'].splitlines()
            if line.startswith('state =')]


def read_state(path, state):
    """The frames of each direction of a dmi state: (frames[dir][frame], info with dirs, frames and delays)."""
    im = Image.open(path)
    desc = im.info['Description']
    w = h = 32
    for line in desc.splitlines():
        if line.startswith('\twidth'):
            w = int(line.split('=')[1])
        if line.startswith('\theight'):
            h = int(line.split('=')[1])
    cols = im.width // w
    index = 0
    found = None
    cur = None
    for line in desc.splitlines() + ['state = "\u0000end"']:
        line = line.strip()
        if line.startswith('state ='):
            if cur:
                if cur['name'] == state and found is None:
                    found = (index, cur)
                index += cur['dirs'] * cur['frames']
            cur = {'name': line.split('"')[1], 'dirs': 1, 'frames': 1, 'delays': None}
        elif line.startswith('dirs =') and cur:
            cur['dirs'] = int(line.split('=')[1])
        elif line.startswith('frames =') and cur:
            cur['frames'] = int(line.split('=')[1])
        elif line.startswith('delay =') and cur:
            cur['delays'] = [float(x) for x in line.split('=')[1].split(',')]
    start, info = found
    rgba = im.convert('RGBA')
    frames = []
    for d in range(info['dirs']):
        row = []
        for f in range(info['frames']):
            # BYOND stores each frame's directions together.
            i = start + f * info['dirs'] + d
            x, y = (i % cols) * w, (i // cols) * h
            row.append(rgba.crop((x, y, x + w, y + h)))
        frames.append(row)
    return frames, info


def save_state(frames, info, folder, name, states):
    """One direction's frames as an RSI state (a strip with vg13's delays, in seconds)."""
    if len(frames) == 1:
        frames[0].save(os.path.join(folder, name + '.png'))
        states.append({'name': name})
        return
    sheet = Image.new('RGBA', (32 * len(frames), 32))
    for i, frame in enumerate(frames):
        sheet.paste(frame, (32 * i, 0))
    sheet.save(os.path.join(folder, name + '.png'))
    delays = info['delays'] or [1] * len(frames)
    states.append({'name': name, 'delays': [[round(d / 10, 3) for d in delays[:len(frames)]]]})


if __name__ == '__main__':
    main(sys.argv[1])
