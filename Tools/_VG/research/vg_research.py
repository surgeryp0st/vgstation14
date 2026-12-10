"""Reads vg13's research data from the DM: techs (code/modules/research/research.dm), designs
(code/modules/research/designs/**/*.dm) and every item's origin_tech and starting materials."""
import os
import re

DEFINE_RE = re.compile(r'^#define\s+(\w+)\s+"([^"]+)"', re.M)
TYPE_RE = re.compile(r'^(/[\w/]+)\s*(?://.*)?$')
VAR_RE = re.compile(r'^\t(?:var/)?(\w+)\s*=\s*(.+?)\s*$')

PROTOLATHE, IMPRINTER, AUTOLATHE, MECHFAB = 2, 1, 4, 16
FLAGS = {'IMPRINTER': 1, 'PROTOLATHE': 2, 'AUTOLATHE': 4, 'CRAFTLATHE': 8, 'MECHFAB': 16, 'PODFAB': 32,
         'FLATPACKER': 64, 'GENFAB': 128, 'AMMOLATHE': 256, 'MEDALPRINTER': 512}


def defines(vg):
    out = {}
    for root, _, files in os.walk(os.path.join(vg, '__DEFINES')):
        for f in files:
            if f.endswith('.dm'):
                out.update(DEFINE_RE.findall(open(os.path.join(root, f), encoding='utf-8', errors='replace').read()))
    for root, _, files in os.walk(os.path.join(vg, 'code', '__DEFINES')):
        for f in files:
            if f.endswith('.dm'):
                out.update(DEFINE_RE.findall(open(os.path.join(root, f), encoding='utf-8', errors='replace').read()))
    return out


def strip_comment(v):
    out, q = [], None
    i = 0
    while i < len(v):
        c = v[i]
        if q:
            if c == '\\':
                out.append(v[i:i + 2])
                i += 2
                continue
            if c == q:
                q = None
        elif c in '"\'':
            q = c
        elif v.startswith('//', i):
            break
        out.append(c)
        i += 1
    return ''.join(out).strip()


def read_blocks(path_dir, prefix):
    """{type path: {var: raw value}} for types under prefix, own vars only (one level of indentation)."""
    types = {}
    for root, _, files in os.walk(path_dir):
        for f in sorted(files):
            if not f.endswith('.dm'):
                continue
            lines = open(os.path.join(root, f), encoding='utf-8', errors='replace').read().splitlines()
            i = 0
            while i < len(lines):
                m = TYPE_RE.match(lines[i])
                if m and m.group(1).startswith(prefix) and '(' not in lines[i] and '/proc/' not in m.group(1) \
                        and '/verb/' not in m.group(1):
                    t = m.group(1).rstrip('/')
                    vars_ = types.setdefault(t, {})
                    i += 1
                    while i < len(lines) and (lines[i].startswith('\t') or not lines[i].strip()):
                        v = VAR_RE.match(lines[i])
                        if v:
                            val = strip_comment(v.group(2))
                            # list(...) spanning lines
                            while val.count('(') > val.count(')') and i + 1 < len(lines):
                                i += 1
                                val += ' ' + strip_comment(lines[i].strip())
                            vars_[v.group(1)] = val
                        i += 1
                    continue
                i += 1
    return types


def inherited(types, path, key):
    p = path
    while p:
        if key in types.get(p, {}):
            return types[p][key]
        p = p.rsplit('/', 1)[0] if p.count('/') > 1 else ''
    return None


def unquote(v):
    v = v.strip()
    if len(v) >= 2 and v[0] == '"' and v[-1] == '"':
        return v[1:-1]
    return v


def parse_list(v, defs):
    """list(A = 1, "b" = 2) -> {resolved key: number}"""
    v = (v or '').strip()
    m = re.match(r'^list\((.*)\)$', v, re.S)
    if not m:
        return {}
    out = {}
    for part in re.split(r',(?![^(]*\))', m.group(1)):
        if '=' not in part:
            continue
        k, val = part.split('=', 1)
        k = unquote(k.strip())
        k = defs.get(k, k)
        try:
            out[k] = float(eval(val.strip(), {'__builtins__': {}}, {}))
        except Exception:
            continue
        if out[k] == int(out[k]):
            out[k] = int(out[k])
    return out


def parse_origin_tech(v, defs):
    """Tc_MATERIALS + "=1;" + Tc_ENGINEERING + "=2" or "materials=1;engineering=2" -> {id: level}"""
    if not v:
        return {}
    s = ''
    for tok in re.split(r'\s*\+\s*', v.strip()):
        s += defs[tok] if tok in defs else unquote(tok)
    out = {}
    for pair in s.split(';'):
        if '=' in pair:
            k, n = pair.split('=', 1)
            try:
                out[k.strip()] = int(n.strip())
            except ValueError:
                pass
    return out


def build_flags(v):
    if not v:
        return 0
    n = 0
    for tok in re.split(r'\s*\|\s*', v.strip()):
        if tok in FLAGS:
            n |= FLAGS[tok]
        else:
            try:
                n |= int(tok)
            except ValueError:
                pass
    return n


def techs(vg):
    types = read_blocks(os.path.join(vg, 'code', 'modules', 'research'), '/datum/tech/')
    out = []
    for path, vars_ in types.items():
        if path.count('/') != 3 or 'id' not in vars_:
            continue
        out.append({'id': unquote(vars_['id']), 'name': unquote(vars_.get('name', '')),
                    'desc': unquote(vars_.get('desc', '')),
                    'max': int(vars_.get('max_level', 1)), 'goal': int(vars_.get('goal_level', vars_.get('max_level', 1))),
                    'path': path})
    return out


def designs(vg):
    defs = defines(vg)
    types = read_blocks(os.path.join(vg, 'code', 'modules', 'research', 'designs'), '/datum/design')
    out = []
    for path, vars_ in types.items():
        if path == '/datum/design':
            continue
        def get(k):
            return inherited(types, path, k)
        build = get('build_path')
        ident = get('id')
        if not build or not ident:
            continue
        out.append({
            'path': path,
            'id': unquote(ident),
            'name': unquote(get('name') or ''),
            'desc': unquote(get('desc') or ''),
            'req_tech': parse_list(get('req_tech'), defs),
            'build_type': build_flags(get('build_type')),
            'materials': parse_list(get('materials'), defs),
            'category': unquote(get('category') or 'Misc'),
            'build_path': build.strip(),
            'locked': (get('locked') or '0').strip() in ('1', 'TRUE'),
            'reliability_base': int(float(get('reliability_base') or 100)),
        })
    return out


def item_research(vg):
    """{obj path: {'origin_tech': {...}, 'materials': {...}}} for every /obj with either, inherited."""
    defs = defines(vg)
    types = read_blocks(os.path.join(vg, 'code'), '/obj')
    out = {}
    for path in types:
        ot = inherited(types, path, 'origin_tech')
        mats = inherited(types, path, 'starting_materials')
        tech = parse_origin_tech(ot, defs) if ot and ot.strip() not in ('null', '""') else {}
        m = parse_list(mats, defs) if mats else {}
        if tech or m:
            out[path] = {'origin_tech': tech, 'materials': m}
    return out
