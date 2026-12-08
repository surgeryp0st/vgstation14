#!/usr/bin/env python3
"""vg13's lighters, matches, matchboxes and pipes (code/game/objects/items/weapons/cigs_lighters.dm, storage/fancy.dm).

    python3 Tools/_VG/smokables/gen_lighters.py [../vgstation13]

Builds Resources/Textures/_VG/obj/lighters/*.rsi out of vg13's items.dmi, cigarettes.dmi and the cigs_lighters
in-hand sheets, in the layout VgLighterSystem's visuals want: lighters.rsi holds every lighter as a variant (`<v>`/`<v>-on` for the
item unlit and lit, `<v>-inhand-*`/`<v>-on-inhand-*` held) and the additive flame glows (`light`, `zippo-light`);
match.rsi and matchbox.rsi hold the match's states and the box's fill levels; clothing/cigs/pipe.rsi and cobpipe.rsi
are the pipes in the cigarettes' layout (gen_cigs.py), their burnt states the unlit ones (a pipe goes out, it isn't used
up). The prototypes (Resources/Prototypes/_VG/Entities/Objects/
Tools/lighters.yml) are written by hand.
"""
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import gen_cigs  # noqa: E402

TEX = os.path.join(gen_cigs.TEX, 'lighters')
ITEMS, CIGS = 'icons/obj/items.dmi', 'icons/obj/cigarettes.dmi'
LEFT, RIGHT = gen_cigs.LEFT, gen_cigs.RIGHT

# (variant, vg13 icon state, vg13 in-hand state). The lit ones are these + "-on"; the shoal lighter has no in-hand
# sprite in vg13 (nothing shows), so it gets the plain lighter's, lit or not.
LIGHTERS = [
    ('g', 'lighter-g', 'lighter-g'), ('r', 'lighter-r', 'lighter-r'), ('y', 'lighter-y', 'lighter-y'),
    ('c', 'lighter-c', 'lighter-c'), ('nt', 'lighter-nt', 'lighter-nt'), ('vox', 'lighter-vox', 'lighter'),
    ('zippo', 'zippo', 'zippo'),
]


def main():
    parts = [(ITEMS, 'lighter-light', 'light'), (ITEMS, 'zippo-light', 'zippo-light')]
    for variant, icon, held in LIGHTERS:
        lit = held if held == 'lighter' else held + '-on'
        parts += [
            (ITEMS, icon, variant), (ITEMS, icon + '-on', variant + '-on'),
            (LEFT, held, variant + '-inhand-left'), (RIGHT, held, variant + '-inhand-right'),
            (LEFT, lit, variant + '-on-inhand-left'), (RIGHT, lit, variant + '-on-inhand-right'),
        ]
    gen_cigs.assemble(os.path.join(TEX, 'lighters.rsi'), parts)
    gen_cigs.assemble(os.path.join(TEX, 'match.rsi'), [
        (CIGS, 'match_unlit', 'unlit'), (CIGS, 'match_lit', 'lit'), (CIGS, 'match_burnt', 'burnt'),
        (CIGS, 'match-light', 'light'),
        (LEFT, 'match_unlit', 'unlit-inhand-left'), (RIGHT, 'match_unlit', 'unlit-inhand-right'),
        (LEFT, 'match_lit', 'lit-inhand-left'), (RIGHT, 'match_lit', 'lit-inhand-right'),
        (LEFT, 'match_burnt', 'burnt-inhand-left'), (RIGHT, 'match_burnt', 'burnt-inhand-right'),
    ])
    gen_cigs.assemble(os.path.join(TEX, 'matchbox.rsi'), [
        (CIGS, 'matchbox', 'matchbox'), (CIGS, 'matchbox_almostfull', 'matchbox_almostfull'),
        (CIGS, 'matchbox_almostempty', 'matchbox_almostempty'), (CIGS, 'matchbox_e', 'matchbox_e'),
        (LEFT, 'matchbox', 'inhand-left'), (RIGHT, 'matchbox', 'inhand-right'),
    ])
    for rsi in ('pipe', 'cobpipe'):
        gen_cigs.assemble(os.path.join(gen_cigs.TEX, 'clothing', 'cigs', rsi + '.rsi'), [
            (gen_cigs.ICON, rsi + 'off', 'unlit-icon'), (gen_cigs.ICON, rsi + 'on', 'lit-icon'),
            (gen_cigs.ICON, rsi + 'off', 'burnt-icon'),
            (gen_cigs.WORN, rsi + 'off', 'unlit-equipped-MASK'), (gen_cigs.WORN, rsi + 'on', 'lit-equipped-MASK'),
            (gen_cigs.WORN, rsi + 'off', 'burnt-equipped-MASK'),
            (LEFT, rsi + 'off', 'unlit-inhand-left'), (LEFT, rsi + 'on', 'lit-inhand-left'),
            (RIGHT, rsi + 'off', 'unlit-inhand-right'), (RIGHT, rsi + 'on', 'lit-inhand-right'),
            (LEFT, rsi + 'off', 'burnt-inhand-left'), (RIGHT, rsi + 'off', 'burnt-inhand-right'),
        ])


if __name__ == '__main__':
    main()
