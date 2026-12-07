#!/usr/bin/env python3
"""Turn SS14 items into aliases of vg13's (aliases.yml; the user's decision, 2026-12-07).

For each SS14 id in aliases.yml, the SS14 entity is kept dormant as SS14<id> (hidden from the spawn menu), every
upstream `parent:` that named it is pointed at the dormant one, and <id> becomes a hidden child of the vg13 item, so
maps, spawners, fills and recipes that name it give vg13's. Safe to run again: ids already aliased are skipped.
"""
import os
import re
import sys

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, '..', '..', '..', 'Resources', 'Prototypes'))
SPLIT = re.compile('(?m)^(?=- type: )')
ID = re.compile('(?m)^  id: ([A-Za-z0-9_]+)(.*)$')


def upstream_files():
    for dirpath, _, files in os.walk(ROOT):
        if '_VG' in os.path.relpath(dirpath, ROOT).split(os.sep):
            continue
        for f in files:
            if f.endswith('.yml'):
                yield os.path.join(dirpath, f)


def main():
    aliases = yaml.safe_load(open(os.path.join(HERE, 'aliases.yml'), encoding='utf-8'))
    done = []
    for path in upstream_files():
        text = open(path, encoding='utf-8').read()
        if not any(f'id: {ss14}' in text for ss14 in aliases):
            continue
        out, added = [], []
        for block in SPLIT.split(text):
            m = ID.search(block)
            if m and m.group(1) in aliases and block.startswith('- type: entity'):
                ss14, vg = m.group(1), aliases[m.group(1)]
                if re.search('(?m)^  parent: ' + vg + '[ ]*$', block):
                    done.append(ss14)
                else:
                    block = block[:m.start()] + f"  id: SS14{ss14} # VG: dormant; {ss14} is vg13's {vg}" + block[m.end():]
                    if not re.search('(?m)^  categories:', block):
                        block = re.sub('(?m)^(  id: .*' + chr(10) + ')', lambda x: x.group(1) + '  categories: [ HideSpawnMenu ] # VG' + chr(10), block, count=1)
                    added.append((ss14, vg))
            out.append(block)
        if not added:
            continue
        text = ''.join(out).rstrip(chr(10)) + chr(10)
        text += chr(10) + "# VG: vg13's items stand in for SS14's (Tools/_VG/items/alias_ss14.py)." + chr(10)
        for ss14, vg in added:
            text += f'- type: entity{chr(10)}  parent: {vg}{chr(10)}  id: {ss14}{chr(10)}  categories: [ HideSpawnMenu ]{chr(10)}{chr(10)}'
        open(path, 'w', encoding='utf-8', newline=chr(10)).write(text.rstrip(chr(10)) + chr(10))
        done += [a for a, _ in added]
        print(f'{os.path.relpath(path, ROOT)}: ' + ' '.join(a for a, _ in added))

    missing = sorted(set(aliases) - set(done))
    if missing:
        print('not found upstream: ' + ' '.join(missing))

    # Upstream entities that inherited from a renamed one keep SS14's version. Under a re-skin (reskin.yml: the vg13
    # item is the SS14 one with vg13's look) those that name no sprite sheet of their own, such as filled ones
    # and single sheets of a stack, take vg13's (gen_reskin.py keeps the states they name).
    follow = {r['ss14'] for r in yaml.safe_load(open(os.path.join(HERE, 'reskin.yml'), encoding='utf-8')) if 'ss14' in r}
    own_look = re.compile('(?m)^ +sprite: ')
    names = '|'.join(sorted(aliases, key=len, reverse=True))
    pattern = re.compile('(?<![A-Za-z0-9_])(' + names + ')(?![A-Za-z0-9_])')
    for path in upstream_files():
        blocks = SPLIT.split(open(path, encoding='utf-8').read())
        changed = False
        for b, block in enumerate(blocks):
            # Only entities: other prototypes (lathe recipes) have parents of their own kind with the same ids.
            if not block.startswith('- type: entity'):
                continue
            lines = block.split(chr(10))
            for i, line in enumerate(lines):
                if line.startswith('  parent: ') and pattern.search(line) and not line.strip().startswith('parent: Vg'):
                    keep = not own_look.search(block)
                    new = pattern.sub(lambda m: m.group(1) if keep and m.group(1) in follow else 'SS14' + m.group(1), line)
                    changed = changed or new != line
                    lines[i] = new
            blocks[b] = chr(10).join(lines)
        if changed:
            open(path, 'w', encoding='utf-8', newline=chr(10)).write(''.join(blocks))
            print(f'repointed parents in {os.path.relpath(path, ROOT)}')
    return 1 if missing else 0


if __name__ == '__main__':
    sys.exit(main())
