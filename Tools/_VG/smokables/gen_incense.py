#!/usr/bin/env python3
"""vg13's incense (code/game/objects/items/incense.dm): sticks, boxes, the incense oil container and the thurible.

    python3 Tools/_VG/smokables/gen_incense.py [../vgstation13]

Builds Resources/Textures/_VG/obj/incense.rsi from vg13's incense.dmi and its in-hand sheets: the stick's burn
lengths (`incensestick_<0-4>`, `_lit`), the box's fill levels, the oil container and the thurible, and `<state>-inhand-*`
for what is held. The prototypes (Resources/Prototypes/_VG/Entities/Objects/Specific/Chapel/incense.yml) are written by
hand.
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import gen_cigs  # noqa: E402

ICON = 'icons/obj/incense.dmi'
LEFT, RIGHT = 'icons/mob/in-hand/left/incense.dmi', 'icons/mob/in-hand/right/incense.dmi'


def main():
    parts = [(ICON, s, s) for s in ['incensebox_%d' % i for i in range(5)] + ['incenseoilbox', 'thurible', 'thurible_lit']]
    for i in range(5):
        parts += [(ICON, 'incensestick_%d' % i, 'incensestick_%d' % i), (ICON, 'incensestick_%d_lit' % i, 'incensestick_%d_lit' % i)]
    for held in ('incensebox', 'incenseoilbox', 'incensestick', 'incensestick_lit', 'thurible', 'thurible_lit'):
        parts += [(LEFT, held, held + '-inhand-left'), (RIGHT, held, held + '-inhand-right')]
    gen_cigs.assemble(os.path.join(gen_cigs.TEX, 'incense.rsi'), parts)


if __name__ == '__main__':
    main()
