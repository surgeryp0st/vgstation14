#!/usr/bin/env python3
"""Converts vg13's botany sprites the generated seeds don't cover: clay pot in-hands, clay fragments, sandstone
sheets (soil.dm, hydro_tools.dm), flora data disks and their box (seed_machines.dm), chickens, eggs and the egg
incubator (farm_animals.dm, egg.dm, eggincubator.dm), the seed mobs (seed_mobs.dm), beekeeping
(apiary_bees_etc.dmi) and vines (spacevines.dmi).

    python3 Tools/_VG/botany/gen_botany_sprites.py [../vgstation13]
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
    for side in ('left', 'right'):
        add_states(os.path.join(vg, 'icons', 'mob', 'in-hand', side, f'guninhands_{side}.dmi'), tools, ['floramut100'],
                   rename=lambda n, s=side: f'floramut-inhand-{s}')  # vg13's item_state "floramut" has no state
    disks = os.path.join(TEX, 'obj', 'datadisks.rsi')
    add_states(os.path.join(vg, 'icons', 'obj', 'datadisks.dmi'), disks, ['disk_botany'])
    add_states(os.path.join(vg, 'icons', 'obj', 'storage', 'smallboxes.dmi'), os.path.join(TEX, 'obj', 'storage', 'smallboxes.rsi'),
               ['botanydisk'])
    # Farm animals (farm_animals.dm, egg.dm, eggincubator.dm).
    add_states(os.path.join(vg, 'icons', 'mob', 'animal.dmi'), os.path.join(TEX, 'mob', 'animal.rsi'),
               ['chick', 'chick_dead', 'chicken_white', 'chicken_white_dead', 'chicken_brown', 'chicken_brown_dead',
                'chicken_black', 'chicken_black_dead', 'heart-ani2', 'clown', 'clown_dead', 'mushroom', 'mushroom_dead'])
    # Seed mobs (seed_mobs.dm): the diona nymph.
    add_states(os.path.join(vg, 'icons', 'mob', 'monkey.dmi'), os.path.join(TEX, 'mob', 'monkey.rsi'),
               ['nymph1', 'nymph1_dead', 'nymph1_sleep'])
    add_states(os.path.join(vg, 'icons', 'obj', 'trash.dmi'), os.path.join(TEX, 'obj', 'trash.rsi'), ['egg'])
    add_states(os.path.join(vg, 'icons', 'effects', 'tomatodecal.dmi'), os.path.join(TEX, 'effects', 'egg.rsi'),
               ['smashed_egg1', 'smashed_egg2', 'smashed_egg3', 'smashed_egg4'])
    add_states(os.path.join(vg, 'icons', 'obj', 'virology.dmi'), os.path.join(TEX, 'obj', 'virology.rsi'),
               ['incubator_old', 'incubator_old_on'])
    # Beekeeping (bees_apiary.dm, bees_mob.dm, bees_items.dm): every state but the blank one.
    from PIL import Image
    import re
    bees_dmi = os.path.join(vg, 'icons', 'obj', 'apiary_bees_etc.dmi')
    bee_states = [s for s in re.findall(r'state = "([^"]*)"', Image.open(bees_dmi).info.get('Description', '')) if s]
    add_states(bees_dmi, os.path.join(TEX, 'obj', 'apiary_bees_etc.rsi'), bee_states)
    for side in ('left', 'right'):
        add_states(os.path.join(vg, 'icons', 'mob', 'in-hand', side, 'beekeeping.dmi'),
                   os.path.join(TEX, 'obj', 'apiary_bees_etc.rsi'), ['bee_net', 'apiary'],
                   rename=lambda n, s=side: f'{n}-inhand-{s}')
    # Vines (hydroponics/spreading).
    add_states(os.path.join(vg, 'icons', 'effects', 'spacevines.dmi'), os.path.join(TEX, 'effects', 'spacevines.rsi'),
               [f'{lush}{n}' for lush in ('Light', 'Med', 'Hvy', 'Hvst') for n in (1, 2, 3)])


if __name__ == '__main__':
    main()
