#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Converts vg13's condiment sprites (condiment.dm): food_condiment.dmi with its drinkingglass in-hands, the
condiment_overlays.dmi drawn on food, and the used packets in trash.dmi. Additive, like gen_food.py.

    python Tools/_VG/kitchen/gen_condiment_sprites.py ../vgstation13
"""
import os
import sys

sys.path.insert(0, os.path.dirname(__file__))
from gen_food import add_states, dmi_states, TEX  # noqa: E402


def main(vg_dir):
    icons = os.path.join(vg_dir, 'icons')
    condiment = os.path.join(icons, 'obj', 'food_condiment.dmi')
    states = dmi_states(condiment)
    add_states(condiment, os.path.join(TEX, 'obj', 'food_condiment.rsi'), states)
    for side in ('left', 'right'):
        dmi = os.path.join(icons, 'mob', 'in-hand', side, 'drinkingglass.dmi')
        held = (states | {'whippedcream'}) & dmi_states(dmi)
        add_states(dmi, os.path.join(TEX, 'obj', 'food_condiment.rsi'), held, rename=lambda n, s=side: f'{n}-inhand-{s}')
    overlays = os.path.join(icons, 'obj', 'condiment_overlays.dmi')
    add_states(overlays, os.path.join(TEX, 'obj', 'condiment_overlays.rsi'), dmi_states(overlays))
    trash = os.path.join(icons, 'obj', 'trash.dmi')
    add_states(trash, os.path.join(TEX, 'obj', 'trash.rsi'), {s for s in dmi_states(trash) if s.endswith('_small')})


if __name__ == '__main__':
    main(sys.argv[1])
