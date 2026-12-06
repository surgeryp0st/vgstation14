#!/usr/bin/env python3
"""Turn SS14 ingredients into aliases of vg13's (the user's decision, 2026-12-05: no SS14 ingredients beside vg13's).

For each SS14 id below, the SS14 entity is kept dormant as SS14<id> (hidden from the spawn menu), every upstream
`parent:` that named it is pointed at the dormant one, and <id> becomes a child of the vg13 item, so maps, butchering,
spawners and fills that name it give vg13's food. Safe to run again: ids already aliased are skipped.
"""
import os
import re
import sys

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', '..', 'Resources', 'Prototypes'))
FOOD = 'Entities/Objects/Consumable/Food'

ALIASES = {
    f'{FOOD}/ingredients.yml': {
        'ReagentContainerSalt': 'VgCondimentSaltshaker',
        'ReagentContainerPepper': 'VgCondimentPeppermill',
        'FoodDough': 'VgFoodDough',
        'FoodDoughSlice': 'VgFoodDoughslice',
        'FoodDoughFlat': 'VgFoodSliceableFlatdough',
        'FoodButter': 'VgFoodButter',
        'FoodButterSlice': 'VgFoodButter',
        'FoodCheese': 'VgFoodSliceableCheesewheel',
        'FoodCheeseSlice': 'VgFoodCheesewedge',
        'FoodTofu': 'VgFoodTofu',
        'FoodTofuSlice': 'VgFoodTofu',
    },
    f'{FOOD}/meat.yml': {
        'FoodMeat': 'VgFoodMeat',
        'FoodMeatHuman': 'VgFoodMeatHuman',
        'FoodMeatFish': 'VgFoodMeatCarpmeat',
        'FoodMeatBacon': 'VgFoodBacon',
        'FoodMeatBear': 'VgFoodMeatBearmeat',
        'FoodMeatPenguin': 'VgFoodMeatAnimal',
        'FoodMeatChicken': 'VgFoodMeatRawchicken',
        'FoodMeatDuck': 'VgFoodMeatRawchicken',
        'FoodMeatCorgi': 'VgFoodMeatAnimalCorgi',
        'FoodMeatCrab': 'VgFoodMeatCrabmeat',
        'FoodMeatGoliath': 'VgFoodMeatAnimal',
        'FoodMeatDragon': 'VgFoodMeatAnimal',
        'FoodMeatRat': 'VgFoodMeatAnimal',
        'FoodMeatLizard': 'VgFoodMeatAnimalLizard',
        'FoodMeatPlant': 'VgFoodMeatDiona',
        'FoodMeatSpider': 'VgFoodMeatSpidermeat',
        'FoodMeatSpiderLeg': 'VgFoodMeatSpiderleg',
        'FoodMeatSnake': 'VgFoodMeatAnimal',
        'FoodMeatXeno': 'VgFoodMeatXenomeat',
        'FoodMeatRouny': 'VgFoodMeatXenomeat',
        'FoodMeatTomato': 'VgFoodMeatTomatomeat',
        'FoodMeatClown': 'VgFoodMeatClownleg',
        'FoodMeatMeatball': 'VgFoodFaggot',
        'FoodMeatSlime': 'VgFoodMeatSlime',
        'FoodMeatCooked': 'VgFoodMeatsteak',
    },
    f'{FOOD}/Baked/bread.yml': {
        'FoodBreadPlain': 'VgFoodSliceableBread',
        'FoodBreadPlainSlice': 'VgFoodBreadslice',
        'FoodBreadBanana': 'VgFoodSliceableBananabread',
        'FoodBreadBananaSlice': 'VgFoodBananabreadslice',
        'FoodBreadCreamcheese': 'VgFoodSliceableCreamcheesebread',
        'FoodBreadCreamcheeseSlice': 'VgFoodCreamcheesebreadslice',
        'FoodBreadMeat': 'VgFoodSliceableMeatbread',
        'FoodBreadMeatSlice': 'VgFoodMeatbreadslice',
        'FoodBreadTofu': 'VgFoodSliceableTofubread',
        'FoodBreadTofuSlice': 'VgFoodTofubreadslice',
        'FoodBreadGarlicSlice': 'VgFoodGarlicbread',
    },
    f'{FOOD}/burger.yml': {
        'FoodBreadBun': 'VgFoodBun',
    },
}


def main():
    renamed = {}
    for rel, aliases in ALIASES.items():
        path = os.path.join(ROOT, rel)
        text = open(path, encoding='utf-8').read()
        blocks = re.split(r'(?m)^(?=- type: )', text)
        out = []
        added = []
        for block in blocks:
            m = re.search(r'(?m)^  id: (\w+)(.*)$', block)
            if (m and m.group(1) in aliases and block.startswith('- type: entity')
                    and not re.search(r'(?m)^  parent: ' + aliases[m.group(1)] + r'\s*$', block)):
                ss14 = m.group(1)
                vg = aliases[ss14]
                block = block[:m.start()] + f'  id: SS14{ss14} # VG: dormant; {ss14} is vg13\'s {vg}' + block[m.end():]
                if not re.search(r'(?m)^  categories:', block):
                    block = re.sub(r'(?m)^(  id: .*\n)', r'\1  categories: [ HideSpawnMenu ] # VG\n', block, count=1)
                renamed[ss14] = f'SS14{ss14}'
                added.append((ss14, vg))
            out.append(block)
        text = ''.join(out)
        if added:
            if not text.endswith('\n'):
                text += '\n'
            text += '\n# VG: vg13\'s ingredients stand in for SS14\'s (Tools/_VG/kitchen/alias_ss14_food.py).\n'
            for ss14, vg in added:
                text += f'- type: entity\n  parent: {vg}\n  id: {ss14}\n  categories: [ HideSpawnMenu ]\n\n'
            text = text.rstrip('\n') + '\n'
        open(path, 'w', encoding='utf-8', newline='\n').write(text)

    print(f'aliased {len(renamed)}: ' + ' '.join(sorted(renamed)))

    # Upstream entities that inherited from a renamed one keep SS14's version (the alias blocks' parents are Vg ids).
    renamed = {ss14: f'SS14{ss14}' for aliases in ALIASES.values() for ss14 in aliases}
    names = '|'.join(sorted(renamed, key=len, reverse=True))
    pattern = re.compile(r'\b(' + names + r')\b')
    for dirpath, _, files in os.walk(ROOT):
        if '_VG' in os.path.relpath(dirpath, ROOT).split(os.sep):
            continue
        for f in files:
            if not f.endswith('.yml'):
                continue
            path = os.path.join(dirpath, f)
            text = open(path, encoding='utf-8').read()
            lines = text.split('\n')
            changed = False
            for i, line in enumerate(lines):
                if re.match(r'^  parent: ', line) and pattern.search(line):
                    lines[i] = pattern.sub(lambda m: renamed[m.group(1)], line)
                    changed = True
            if changed:
                open(path, 'w', encoding='utf-8', newline='\n').write('\n'.join(lines))
                print(f"repointed parents in {os.path.relpath(path, ROOT)}")


if __name__ == '__main__':
    sys.exit(main())
