"""Reads vg13 food types: each type's own vars and the unconditional statements of its New() (reagents added, bitesize
set), resolved through the path tree. Used by gen_food.py and gen_recipes.py.

    import vg_food
    foods = vg_food.load('../vgstation13')   # path -> Food
"""
import os
import re

SNACKS = '/obj/item/weapon/reagent_containers/food/snacks'
HEADER_RE = re.compile(r'^(/[\w/]+?)(/New\(.*\)|/(?:proc|verb)/\w+\(.*\)|/\w+\(.*\))?\s*(?://.*)?$')
VAR_RE = re.compile(r'^\t(?:var/(?:[\w/]+/)?)?(\w+)\s*=\s*(.+?)\s*(?://.*)?$')
ADD_RE = re.compile(r'^\t(?:src\.)?reagents\.add_reagent\(\s*(\w+|"[^"]+")\s*,\s*([\d.]+)\s*(?:,.*)?\)\s*(?://.*)?$')
BITE_RE = re.compile(r'^\t(?:src\.)?bitesize\s*=\s*([\d.]+)\s*(?://.*)?$')


class Type:
    def __init__(self, path):
        self.path = path
        self.vars = {}
        self.new_reagents = []      # [(reagent define or "id", amount)]
        self.new_bitesize = None
        self.new_calls_parent = True  # vg13 New() without ..() drops the parent's reagents
        self.has_new = False
        self.file = None


def defines(vg_dir):
    """vg13 reagent defines: NUTRIMENT -> "nutriment"."""
    out = {}
    for line in open(os.path.join(vg_dir, '__DEFINES', 'reagents.dm'), encoding='utf-8', errors='replace'):
        m = re.match(r'#define\s+(\w+)\s+"([^"]+)"', line)
        if m:
            out[m.group(1)] = m.group(2)
    return out


def read(vg_dir, prefix='/obj/item/weapon/reagent_containers/food'):
    types = {}
    for root, _, files in os.walk(os.path.join(vg_dir, 'code')):
        for f in files:
            if not f.endswith('.dm'):
                continue
            path_f = os.path.join(root, f)
            text = open(path_f, encoding='utf-8', errors='replace').read()
            # Block comments at column 0 would end a proc body early; blank them, keeping the line count.
            text = re.sub(r'/\*.*?\*/', lambda c: '\n' * c.group(0).count('\n'), text, flags=re.S)
            lines = text.splitlines()
            i = 0
            while i < len(lines):
                m = HEADER_RE.match(lines[i])
                if not m or not m.group(1).startswith(prefix):
                    i += 1
                    continue
                path, proc = m.group(1).rstrip('/'), m.group(2)
                body = []
                i += 1
                while i < len(lines) and (lines[i].startswith('\t') or not lines[i].strip()):
                    body.append(lines[i])
                    i += 1
                if proc and proc != '/New()' and not proc.startswith('/New('):
                    continue
                t = types.setdefault(path, Type(path))
                t.file = t.file or os.path.relpath(path_f, vg_dir)
                if not proc:
                    for b in body:
                        v = VAR_RE.match(b)
                        if v and not b.startswith('\t\t'):
                            t.vars[v.group(1)] = v.group(2)
                    continue
                t.has_new = True
                t.new_calls_parent = any(re.match(r'^\t\.\.\(', b) for b in body)
                for b in body:
                    a = ADD_RE.match(b)
                    if a:
                        t.new_reagents.append((a.group(1).strip('"'), float(a.group(2))))
                        continue
                    s = BITE_RE.match(b)
                    if s:
                        t.new_bitesize = float(s.group(1))
    return types


def strip(v):
    v = (v or '').strip()
    if len(v) >= 2 and v[0] in '"\'' and v[-1] == v[0]:
        return v[1:-1]
    return v


class Food:
    """A vg13 snack with everything inherited resolved."""

    def __init__(self, types, path, reagent_defines):
        self.path = path
        self.types = types
        self.var = lambda key: self._var(key)
        self.name = clean_name(strip(self._var('name')))
        self.desc = strip(self._var('desc'))
        self.icon = strip(self._var('icon')) or 'icons/obj/food.dmi'
        self.icon_state = strip(self._var('icon_state'))
        self.trash = self._var('trash')
        self.slice_path = self._var('slice_path')
        self.slices_num = self._var('slices_num')
        self.food_flags = self._var('food_flags') or ''
        self.filling_color = strip(self._var('filling_color'))
        self.volume = self._var('volume')
        self.reagents, bite = self._reagents(reagent_defines)
        b = bite if bite is not None else self._var('bitesize')
        try:
            self.bitesize = float(b) if b is not None else 1.0
        except ValueError:
            self.bitesize = 1.0

    def _var(self, key):
        p = self.path
        while p and p.startswith('/obj'):
            t = self.types.get(p)
            if t and key in t.vars:
                return t.vars[key]
            p = p.rsplit('/', 1)[0]
        return None

    def _reagents(self, reagent_defines):
        chain = []
        p = self.path
        while p and p.startswith('/obj'):
            t = self.types.get(p)
            if t and t.has_new:
                chain.append(t)
                if not t.new_calls_parent:
                    break
            p = p.rsplit('/', 1)[0]
        reagents = {}
        bite = None
        for t in reversed(chain):
            for r, amount in t.new_reagents:
                rid = reagent_defines.get(r, r)
                reagents[rid] = reagents.get(rid, 0) + amount
            if t.new_bitesize is not None:
                bite = t.new_bitesize
        return reagents, bite


def clean_name(name):
    return re.sub(r'\\(improper|proper|the|a|an)\s*', '', name).strip()


def load(vg_dir):
    types = read(vg_dir)
    reagent_defines = defines(vg_dir)
    return {p: Food(types, p, reagent_defines) for p in types if p.startswith(SNACKS)}, types
