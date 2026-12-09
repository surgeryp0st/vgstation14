import os
"""Reads vg13's vending machines (code/game/machinery/vending.dm) and the names of the items they stock.

Writes vg_vending.json: machines (with list vars inherited from parent types) and item names by path.
Usage: python3 vg_parse.py <vgstation13 checkout> <out.json>
"""
import json, os, re, sys

VG = sys.argv[1]
OUT = sys.argv[2]

TYPE_RE = re.compile(r'^(/[A-Za-z0-9_/]+)\s*$')
VAR_RE = re.compile(r'^\t(?:var/)?([a-z_]+)\s*=\s*(.*)$')


def strip_comment(line):
    out, q = [], None
    i = 0
    while i < len(line):
        c = line[i]
        if q:
            out.append(c)
            if c == '\\' and i + 1 < len(line):
                out.append(line[i + 1]); i += 2; continue
            if c == q:
                q = None
        elif c in '"\'':
            q = c; out.append(c)
        elif line.startswith('//', i):
            break
        else:
            out.append(c)
        i += 1
    return ''.join(out).rstrip()


def dm_string(v):
    v = v.strip()
    m = re.match(r'^"((?:[^"\\]|\\.)*)"', v)
    if not m:
        return None
    s = m.group(1)
    s = re.sub(r'\\(improper|proper|the|a|an|The|A|An)\s*', '', s)
    s = s.replace('\\"', '"').replace("\\'", "'").replace('\\n', ' ')
    s = re.sub(r'\[[^\]]*\]', '', s)  # embedded expressions
    return s.strip()


def blocks(path):
    """Yields (type, [(var, value)]) for top-level type blocks; list values are joined across lines."""
    with open(path, encoding='utf-8', errors='replace') as f:
        lines = [strip_comment(l.rstrip('\n')) for l in f]
    cur, vars_ = None, []
    i = 0
    while i < len(lines):
        line = lines[i]
        m = TYPE_RE.match(line)
        if m and '(' not in line:
            if cur:
                yield cur, vars_
            cur, vars_ = m.group(1).rstrip('/'), []
            i += 1; continue
        if line and not line.startswith('\t') and not line.startswith(' '):
            if cur:
                yield cur, vars_
            cur, vars_ = None, []
            i += 1; continue
        if cur:
            vm = VAR_RE.match(line)
            if vm:
                name, val = vm.group(1), re.sub(r'^list\s+\(', 'list(', vm.group(2))  # vg13 writes `list (` too
                if val.strip().startswith('list(') and val.count('(') > val.count(')'):
                    depth = val.count('(') - val.count(')')
                    while depth > 0 and i + 1 < len(lines):
                        i += 1
                        val += ' ' + lines[i].strip()
                        depth += lines[i].count('(') - lines[i].count(')')
                vars_.append((name, val))
        i += 1
    if cur:
        yield cur, vars_


def parse_list(val):
    """list(a = 1, "b", /path = 2) -> list of (key, value)."""
    inner = val.strip()
    if not inner.startswith('list('):
        return []
    inner = inner[5:inner.rfind(')')]
    items, depth, cur, q = [], 0, '', None
    for c in inner:
        if q:
            cur += c
            if c == q:
                q = None
            continue
        if c in '"\'':
            q = c
        if c == '(':
            depth += 1
        elif c == ')':
            depth -= 1
        if c == ',' and depth == 0:
            items.append(cur); cur = ''
        else:
            cur += c
    if cur.strip():
        items.append(cur)
    out = []
    for it in items:
        it = it.strip()
        if not it:
            continue
        if '=' in it and not it.startswith('"'):
            k, v = it.split('=', 1)
            out.append((k.strip().rstrip('/'), v.strip()))
        elif '=' in it and it.startswith('"'):
            m = re.match(r'^("(?:[^"\\]|\\.)*")\s*=\s*(.*)$', it)
            out.append((m.group(1), m.group(2)) if m else (it, None))
        else:
            out.append((it.rstrip('/'), None))
    return out


# --- every type's vars, across the codebase (for item names) ---
types = {}
for root, _, files in os.walk(os.path.join(VG, 'code')):
    for fn in files:
        if fn.endswith('.dm'):
            for t, vs in blocks(os.path.join(root, fn)):
                d = types.setdefault(t, {})
                for k, v in vs:
                    d[k] = v


STOCK_DEFINES = dict(re.findall(r'^#define\s+(\w+)\s+(\d+)\s*$',
                                open(os.path.join(VG, 'code/game/machinery/vending.dm'), encoding='utf-8', errors='replace').read(), re.M))


def inherited(t, var):
    while t:
        if t in types and var in types[t]:
            return types[t][var]
        t = t.rsplit('/', 1)[0] if t.count('/') > 1 else None
    return None


LISTS = ['products', 'contraband', 'premium', 'prices']
SCALARS = ['name', 'desc', 'icon_state', 'icon_vend', 'icon_deny', 'vend_delay', 'vend_reply', 'req_access', 'req_one_access', 'pack']

machines = {}
for t in sorted(types):
    if not t.startswith('/obj/machinery/vending/') and t != '/obj/machinery/vending':
        continue
    m = {}
    for var in SCALARS:
        v = inherited(t, var)
        if v is not None:
            m[var] = dm_string(v) if v.strip().startswith('"') else v.strip()
    for var in LISTS:
        v = types[t].get(var)
        if v is None:
            # list vars set on a parent are inherited
            v = inherited(t, var)
        pairs = parse_list(v) if v else []
        # Amounts may be a #define of vending.dm (AUTO_DROBE_DEFAULT_STOCK).
        m[var] = {k: (int(re.sub(r'[^0-9-]', '', STOCK_DEFINES.get(val.strip(), val)) or 0) if val else 1)
                  for k, val in pairs if k.startswith('/')}
    for var in ['product_slogans', 'product_ads']:
        v = inherited(t, var)
        m[var] = [dm_string(k) for k, _ in parse_list(v)] if v else []
        m[var] = [s for s in m[var] if s]
    machines[t] = m

paths = set()
for m in machines.values():
    for var in ['products', 'contraband', 'premium']:
        paths.update(m[var])
items = {}
for p in sorted(paths):
    n = inherited(p, 'name')
    items[p] = {'name': dm_string(n) if n else None, 'desc': dm_string(inherited(p, 'desc') or '""')}

json.dump({'machines': machines, 'items': items}, open(OUT, 'w'), indent=1)
print(len(machines), 'machines,', len(items), 'items,', sum(1 for i in items.values() if not i['name']), 'without a name')
