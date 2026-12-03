"""Reads vg13's closet and crate types (/obj/structure/closet/...) from its DM code: their vars (icons, name, desc,
lock) resolved through inheritance, and what atoms_to_spawn() returns.

atoms_to_spawn() is read when it is one `return list(...)` (entries `/path`, `/path = N`, or `pick(/a, /b)`); a proc
with any other logic (pickweight, prob, loops) is read as `None` and reported.
"""
import os
import re

TYPE_RE = re.compile(r'^(/obj/structure/closet[\w/]*)\s*(?://.*)?$')
PROC_RE = re.compile(r'^(/obj/structure/closet[\w/]*)/atoms_to_spawn\(\)')
VAR_RE = re.compile(r'^\t(?:var/)?(\w+)\s*=\s*(.+?)\s*(?://.*)?$')

DEFAULTS = {'icon': "'icons/obj/closet.dmi'", 'icon_state': '"closed"', 'icon_closed': '"closed"',
            'icon_opened': '"open"', 'name': '"closet"', 'desc': '"It\'s a basic storage unit."'}


def strip(v):
    v = v.strip()
    if len(v) >= 2 and v[0] in '"\'' and v[-1] == v[0]:
        return v[1:-1]
    return v


def read(code_dir):
    types = {}
    procs = {}
    for root, _, files in os.walk(code_dir):
        for f in files:
            if not f.endswith('.dm'):
                continue
            lines = open(os.path.join(root, f), encoding='utf-8', errors='replace').read().splitlines()
            i = 0
            while i < len(lines):
                line = lines[i]
                m = TYPE_RE.match(line)
                if m:
                    path = m.group(1).rstrip('/')
                    vars_ = types.setdefault(path, {})
                    i += 1
                    while i < len(lines) and (lines[i].startswith('\t') or not lines[i].strip()):
                        v = VAR_RE.match(lines[i])
                        if v:
                            vars_[v.group(1)] = v.group(2)
                        i += 1
                    continue
                m = PROC_RE.match(line)
                if m:
                    body = []
                    i += 1
                    while i < len(lines) and (lines[i].startswith('\t') or not lines[i].strip()):
                        body.append(lines[i])
                        i += 1
                    procs[m.group(1).rstrip('/')] = parse_spawn('\n'.join(body))
                    continue
                i += 1
    return types, procs


def parse_spawn(body):
    """vg13 atoms_to_spawn() as a fill tree, or None when it has logic this reader doesn't know.

    A fill is a list of nodes: ('ent', [paths], amount, prob) (several paths: pick() one of them), ('group',
    [(weight, fill), ...]) (one of the fills, by weight) or ('super',) (the parent type's fill).
    Read: `return list(...)`, `. = list(...)`, `. += list(...)`, `. += /path`, `return ..() + /path`, `if(prob(N))` over
    `. += /path` lines, `switch(pick("a", ...))` with `if ("a")` blocks, and pickweight() over static lists.
    """
    lines = [l for l in (re.sub(r'//.*', '', l).rstrip() for l in body.splitlines()) if l.strip()]
    # Join lines inside open parentheses.
    joined, buf, depth = [], '', 0
    for l in lines:
        if depth == 0:
            buf = l
        else:
            buf += ' ' + l.strip()
        depth += l.count('(') - l.count(')')
        if depth <= 0:
            joined.append(buf)
            depth = 0
    statics, choices = {}, []
    fill = []
    i = 0

    def indent(l):
        return len(l) - len(l.lstrip('	'))

    while i < len(joined):
        l = joined[i].strip()
        ind = indent(joined[i])
        m = re.fullmatch(r'var/static/list/(\w+)\s*=\s*list\((.*)\)', l)
        if m:
            entries = list_entries(m.group(2))
            if entries is None:
                return None
            statics[m.group(1)] = entries
            i += 1
            continue
        m = re.fullmatch(r'var/list/choices\s*=\s*list\(\)', l)
        if m:
            i += 1
            continue
        m = re.fullmatch(r'choices\[(\w+)\]\s*=\s*(\d+)', l)
        if m and m.group(1) in statics:
            choices.append((int(m.group(2)), statics[m.group(1)]))
            i += 1
            continue
        if l == 'return pickweight(choices)' and choices:
            fill.append(('group', choices))
            i += 1
            continue
        m = re.fullmatch(r'(?:return|\.\s*\+?=)\s*list\((.*)\)', l)
        if m:
            entries = list_entries(m.group(1))
            if entries is None:
                return None
            fill += entries
            i += 1
            continue
        m = re.fullmatch(r'(?:\.\s*\+=|return\s+\.\.\(\)\s*\+)\s*(/[\w/]+)', l)
        if m:
            if l.startswith('return'):
                fill.append(('super',))
            fill.append(('ent', [m.group(1)], 1, 1.0))
            i += 1
            continue
        if l in ('. = list()', '. = ..()', 'return .'):
            if l == '. = ..()':
                fill.append(('super',))
            i += 1
            continue
        m = re.fullmatch(r'if\s*\(\s*prob\((\d+)\)\s*\)', l)
        if m:
            p = int(m.group(1)) / 100
            i += 1
            while i < len(joined) and indent(joined[i]) > ind:
                mm = re.fullmatch(r'\.\s*\+=\s*(/[\w/]+)', joined[i].strip())
                if not mm:
                    return None
                fill.append(('ent', [mm.group(1)], 1, p))
                i += 1
            continue
        m = re.fullmatch(r'switch\s*\(\s*pick\((.*)\)\s*\)', l)
        if m:
            options = []
            i += 1
            while i < len(joined) and indent(joined[i]) > ind:
                if not re.fullmatch(r'if\s*\(.*\)', joined[i].strip()):
                    return None
                case_ind = indent(joined[i])
                i += 1
                case = []
                while i < len(joined) and indent(joined[i]) > case_ind:
                    mm = re.fullmatch(r'\.\s*\+=\s*(/[\w/]+)', joined[i].strip())
                    if not mm:
                        return None
                    case.append(('ent', [mm.group(1)], 1, 1.0))
                    i += 1
                options.append((1, case))
            fill.append(('group', options))
            continue
        return None
    return fill


def list_entries(inner):
    entries = []
    for part in split_top(inner):
        part = part.strip()
        if not part:
            continue
        mp = re.fullmatch(r'pick\((.*)\)', part, re.S)
        if mp:
            paths = [p.strip() for p in split_top(mp.group(1)) if p.strip()]
            if not all(re.fullmatch(r'/[\w/]+', p) for p in paths):
                return None
            entries.append(('ent', paths, 1, 1.0))
            continue
        ma = re.fullmatch(r'(/[\w/]+)\s*(?:=\s*(\d+))?', part)
        if not ma:
            return None
        entries.append(('ent', [ma.group(1)], int(ma.group(2) or 1), 1.0))
    return entries


def split_top(s):
    depth, cur, out = 0, '', []
    for ch in s:
        if ch == '(':
            depth += 1
        elif ch == ')':
            depth -= 1
        if ch == ',' and depth == 0:
            out.append(cur)
            cur = ''
        else:
            cur += ch
    out.append(cur)
    return out


def resolve(types, procs, path):
    """The type's vars, inherited, and its contents (from the nearest atoms_to_spawn up the tree)."""
    chain = []
    p = path
    while p.startswith('/obj/structure/closet'):
        chain.append(p)
        p = p.rsplit('/', 1)[0]
    vars_ = {k: v for k, v in DEFAULTS.items()}
    for p in reversed(chain):
        vars_.update(types.get(p, {}))
    return {k: strip(v) for k, v in vars_.items()}, fill_of(procs, chain)


def fill_of(procs, chain):
    """The fill of the first type in chain with an atoms_to_spawn(), its ..() expanded; [] if none; None if unread."""
    for n, p in enumerate(chain):
        if p in procs:
            fill = procs[p]
            if fill is None:
                return None
            out = []
            for node in fill:
                if node[0] == 'super':
                    parent = fill_of(procs, chain[n + 1:])
                    if parent is None:
                        return None
                    out += parent
                else:
                    out.append(node)
            return out
    return []
