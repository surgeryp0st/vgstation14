#!/usr/bin/env python3
"""Converts vg13's clay pot in-hands, clay fragments and sandstone sheet sprites (soil.dm, hydro_tools.dm).

    python3 Tools/_VG/botany/gen_claypot_sprites.py [../vgstation13]
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, '..', 'kitchen'))
from gen_food import add_states, TEX  # noqa: E402


def main():
    vg = sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, '..', '..', '..', '..', 'vgstation13')
    if not os.path.isdir(vg):
        vg = os.path.abspath(os.path.join(HERE, '..', '..', '..', '..', '..', '..', '..', 'vgstation13'))
    tools = os.path.join(TEX, 'obj', 'hydroponics', 'hydro_tools.rsi')
    for side in ('left', 'right'):
        add_states(os.path.join(vg, 'icons', 'mob', 'in-hand', side, 'misc_tools.dmi'), tools,
                   ['claypot'],
                   rename=lambda n, s=side: f'{n}-inhand-{s}')
    add_states(os.path.join(vg, 'icons', 'effects', 'tomatodecal.dmi'), os.path.join(TEX, 'effects', 'clay.rsi'),
               ['clay_fragments'])
    sheets = os.path.join(TEX, 'obj', 'sandstone.rsi')
    add_states(os.path.join(vg, 'icons', 'obj', 'stacks_sheets.dmi'), sheets, ['sheet-sandstone'])
    for side in ('left', 'right'):
        add_states(os.path.join(vg, 'icons', 'mob', 'in-hand', side, 'sheets_n_ores.dmi'), sheets, ['sheet-sandstone'],
                   rename=lambda n, s=side: f'inhand-{s}')


if __name__ == '__main__':
    main()
