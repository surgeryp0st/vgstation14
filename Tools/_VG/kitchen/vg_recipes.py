"""Reads vg13's cooking recipes (/datum/recipe, code/modules/food/recipes_microwave.dm) with their inheritance.

    import vg_recipes
    recipes = vg_recipes.load('../vgstation13')   # path -> Recipe
"""
import os
import re

HEADER_RE = re.compile(r'^(/datum/recipe(?:/[\w]+)*)\s*(?://.*)?$')


def _join_lists(body):
    """Joins vars whose list(...) spans several lines into one line each."""
    out = []
    buf = None
    depth = 0
    for line in body:
        code = re.sub(r'//.*', '', line)
        if buf is None:
            if not re.match(r'^\t\w', line):
                continue
            buf = code.strip()
        else:
            buf += ' ' + code.strip()
        depth += code.count('(') - code.count(')')
        if depth <= 0:
            out.append(buf)
            buf = None
            depth = 0
    return out


def parse_list(s):
    """'list(FLOUR = 5, /obj/a, list(SACID, FORMIC) = 5)' -> [(key, value or None)]."""
    s = s.strip()
    if not s.startswith('list('):
        return []
    inner = s[len('list('):-1]
    items, depth, cur = [], 0, ''
    for ch in inner:
        if ch == ',' and depth == 0:
            items.append(cur.strip())
            cur = ''
            continue
        depth += (ch == '(') - (ch == ')')
        cur += ch
    if cur.strip():
        items.append(cur.strip())
    out = []
    for it in items:
        m = re.match(r'^(list\(.*\)|[^=]+?)\s*=\s*(.+)$', it)
        if m:
            key, val = m.group(1).strip(), m.group(2).strip()
            if key.startswith('list('):
                key = tuple(k for k, _ in parse_list(key))
            out.append((key, val))
        else:
            out.append((it, None))
    return out


class Recipe:
    def __init__(self, path):
        self.path = path
        self.vars = {}


def read(vg_dir):
    recipes = {}
    for root, _, files in os.walk(os.path.join(vg_dir, 'code')):
        for f in files:
            if not f.endswith('.dm'):
                continue
            lines = open(os.path.join(root, f), encoding='utf-8', errors='replace').read().splitlines()
            i = 0
            while i < len(lines):
                m = HEADER_RE.match(lines[i])
                if not m:
                    i += 1
                    continue
                body = []
                i += 1
                while i < len(lines) and (lines[i].startswith('\t') or not lines[i].strip()):
                    body.append(lines[i])
                    i += 1
                r = recipes.setdefault(m.group(1), Recipe(m.group(1)))
                for v in _join_lists(body):
                    vm = re.match(r'^(?:var/)?(\w+)\s*=\s*(.+)$', v)
                    if vm:
                        r.vars[vm.group(1)] = vm.group(2).strip()
    return recipes


def get(recipes, path, key):
    p = path
    while p.startswith('/datum/recipe'):
        r = recipes.get(p)
        if r and key in r.vars:
            return r.vars[key]
        if p == '/datum/recipe':
            break
        p = p.rsplit('/', 1)[0]
    return None


def time_ds(v):
    """vg13 time in deciseconds: '10 SECONDS', '50', '5 MINUTES'."""
    if not v:
        return 100
    m = re.match(r'^([\d.]+)\s*(SECONDS|MINUTES)?', v)
    if not m:
        return 100
    n = float(m.group(1))
    return n * 10 if m.group(2) == 'SECONDS' else n * 600 if m.group(2) == 'MINUTES' else n


def load(vg_dir):
    recipes = read(vg_dir)
    out = {}
    for path in recipes:
        if path == '/datum/recipe':
            continue
        result = get(recipes, path, 'result')
        if not result or not result.startswith('/'):
            continue
        out[path] = {
            'result': result,
            'silver_slime_result': get(recipes, path, 'silver_slime_result'),
            'reagents': parse_list(get(recipes, path, 'reagents') or ''),
            'reagents_forbidden': [k for k, _ in parse_list(get(recipes, path, 'reagents_forbidden') or '')],
            'items': [k for k, _ in parse_list(get(recipes, path, 'items') or '')],
            'time': time_ds(get(recipes, path, 'time')),
            'priority': int(get(recipes, path, 'priority') or 0),
            'cookable_with': get(recipes, path, 'cookable_with') or 'COOKABLE_WITH_HEAT',
        }
    return out
