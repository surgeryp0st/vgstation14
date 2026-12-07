"""Copies the PDA games' pictures: copy_game_icons.py <vgstation13 checkout>

vg13 sends icons/pda_icons/<game>_icons (and its sub-folders) to the browser as loose PNGs named by file name;
Resources/Textures/_VG/pda_icons/<game>/ holds them the same way for the NanoUI canvas tag.
"""
import os
import shutil
import subprocess
import sys

VG = sys.argv[1]
OUT = 'Resources/Textures/_VG/pda_icons'
commit = subprocess.check_output(['git', '-C', VG, 'rev-parse', 'HEAD'], text=True).strip()

for game in ('minesweeper', 'snake', 'spesspets'):
    src = os.path.join(VG, 'icons/pda_icons', game + '_icons')
    dst = os.path.join(OUT, game)
    if os.path.exists(dst):
        shutil.rmtree(dst)
    os.makedirs(dst)
    names = []
    for folder, _, files in os.walk(src):
        for f in sorted(files):
            if f.lower().endswith('.png'):
                shutil.copy(os.path.join(folder, f), os.path.join(dst, f))
                names.append(f)
    with open(os.path.join(dst, 'attributions.yml'), 'w', newline='\n') as out:
        out.write('- files: [' + ', '.join(f'"{n}"' for n in sorted(names)) + ']\n'
                  '  license: "CC-BY-SA-3.0"\n'
                  f'  copyright: "Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/tree/{commit}/icons/pda_icons/{game}_icons"\n'
                  '  source: "https://github.com/vgstation-coders/vgstation13"\n')
    print(game, len(names))
