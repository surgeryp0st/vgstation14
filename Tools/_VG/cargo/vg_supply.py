"""Reads vg13's supply packs (code/datums/supplypacks.dm and code/datums/supply_packs/*.dm): each /datum/supply_packs
type with its vars resolved through the type tree, lists expanded (local `var/list/x = list(...)` names included)."""
import os
import re

LIST_SPACE = re.compile(r"\blist\s+\(")  # vg13 writes `list (` too
ROOT_TYPE = '/datum/supply_packs'
GROUPS = ["Supplies", "Clothing", "Security", "Hospitality", "Engineering", "Cargo", "Medical", "Science", "Hydroponics",
          "Vending Machine packs"]


def _strip_comments(text):
    out, i, in_str = [], 0, False
    while i < len(text):
        c = text[i]
        if in_str:
            out.append(c)
            if c == '\\' and i + 1 < len(text):
                out.append(text[i + 1])
                i += 2
                continue
            if c == '"':
                in_str = False
        elif c == '"':
            in_str = True
            out.append(c)
        elif text.startswith('//', i):
            while i < len(text) and text[i] != '\n':
                i += 1
            continue
        elif text.startswith('/*', i):
            j = text.find('*/', i + 2)
            i = len(text) if j < 0 else j + 2
            continue
        else:
            out.append(c)
        i += 1
    return ''.join(out)


def _join_continued(lines):
    """Joins a var whose list() runs over several lines."""
    out, cur, depth = [], None, 0
    for line in lines:
        if cur is None:
            cur = line
        else:
            cur += ' ' + line.strip()
        depth = cur.count('(') - cur.count(')')
        if depth <= 0:
            out.append(cur)
            cur = None
    if cur is not None:
        out.append(cur)
    return out


def split_top(s):
    out, depth, cur, in_str = [], 0, '', False
    for c in s:
        if in_str:
            cur += c
            if c == '"':
                in_str = False
            continue
        if c == '"':
            in_str = True
        elif c == '(':
            depth += 1
        elif c == ')':
            depth -= 1
        elif c == ',' and depth == 0:
            out.append(cur.strip())
            cur = ''
            continue
        cur += c
    if cur.strip():
        out.append(cur.strip())
    return out


def read(vg_dir):
    files = [os.path.join(vg_dir, 'code', 'datums', 'supplypacks.dm')]
    d = os.path.join(vg_dir, 'code', 'datums', 'supply_packs')
    files += [os.path.join(d, f) for f in sorted(os.listdir(d)) if f.endswith('.dm')]
    types = {}  # path -> {var: raw}
    order = []
    type_re = re.compile(r'^(/datum/supply_packs[\w/]*)\s*$')
    var_re = re.compile(r'^\t(?:var/(?:list/)?)?(\w+)\s*=\s*(.+?)\s*$')
    for f in files:
        lines = _strip_comments(open(f, encoding='utf-8', errors='replace').read()).splitlines()
        i = 0
        while i < len(lines):
            m = type_re.match(lines[i].rstrip())
            if not m:
                i += 1
                continue
            path = m.group(1).rstrip('/')
            if path not in types:
                order.append(path)
            vars_ = types.setdefault(path, {})
            body = []
            i += 1
            while i < len(lines) and (lines[i][:1] in (chr(9), " ") or not lines[i].strip()):
                if lines[i].strip():
                    body.append(LIST_SPACE.sub("list(", lines[i]))
                i += 1
            for line in _join_continued(body):
                v = var_re.match(line)
                if v:
                    vars_[v.group(1)] = v.group(2)
    return types, order


def _open(body):
    text = ' '.join(body)
    return text.count('(') > text.count(')')


def get(types, path, key):
    p = path
    while p.startswith(ROOT_TYPE):
        if key in types.get(p, {}):
            return types[p][key], p
        p = p.rsplit('/', 1)[0]
    return None, None


def parse_list(raw, types, owner):
    """list(a, b, c) -> raw items; a bare name refers to a list var of the owning type."""
    raw = raw.strip()
    if raw.startswith('list(') and raw.endswith(')'):
        return split_top(raw[5:-1])
    if raw in ('null', '0', ''):
        return []
    if re.fullmatch(r'\w+', raw):
        own, _ = get(types, owner, raw)
        if own is not None and own != raw:
            return parse_list(own, types, owner)
    return [raw]


def text(raw):
    if raw is None:
        return None
    raw = raw.strip()
    if raw.startswith('"') and raw.endswith('"'):
        return re.sub(r'\\(improper|proper|the|a|an)\s*', '', raw[1:-1]).replace('\\"', '"').replace('\\n', '\n')
    return raw


def packs(vg_dir):
    types, order = read(vg_dir)
    out = []
    for path in order:
        if path == ROOT_TYPE:
            continue
        name = text(get(types, path, 'name')[0])
        if not name or name == 'null':
            continue
        if path == ROOT_TYPE + '/randomised':
            pass
        raw_contains, owner = get(types, path, 'contains')
        contains = parse_list(raw_contains or 'list()', types, owner or path)
        raw_sel, owner_sel = get(types, path, 'selection_from')
        selection = [parse_list(x, types, owner_sel) for x in parse_list(raw_sel or 'list()', types, owner_sel or path)]
        p = {
            'path': path,
            'name': name,
            'contains': [c for c in contains if c.startswith('/')],
            'selection': [[c for c in s if c.startswith('/')] for s in selection],
            'randomised': path.startswith(ROOT_TYPE + '/randomised'),
            'num_contained': int((get(types, path, 'num_contained')[0] or '3').split()[0]),
            'amount': (get(types, path, 'amount')[0] or 'null'),
            'cost': get(types, path, 'cost')[0],
            'container': (get(types, path, 'containertype')[0] or '').strip(),
            'container_name': text(get(types, path, 'containername')[0]),
            'access': parse_list(get(types, path, 'access')[0] or 'null', types, path),
            'one_access': parse_list(get(types, path, 'one_access')[0] or 'null', types, path),
            'hidden': (get(types, path, 'hidden')[0] or '0').strip() not in ('0', 'FALSE', 'null'),
            'contraband': (get(types, path, 'contraband')[0] or '0').strip() not in ('0', 'FALSE', 'null'),
            'group': text(get(types, path, 'group')[0] or '"Supplies"'),
            'holiday': (get(types, path, 'require_holiday')[0] or 'null').strip(),
            'icon': (get(types, path, 'containsicon')[0] or 'null').strip(),
            'desc': text(get(types, path, 'containsdesc')[0] or '"No description of the contents is available."'),
        }
        out.append(p)
    return out


def item_names(vg_dir):
    """vg13 type path -> its name (inherited), for /obj and /mob types, for naming what isn't ported."""
    names = {}
    type_re = re.compile(r'^(/(?:obj|mob)[\w/]*)\s*$')
    name_re = re.compile(r'^\tname\s*=\s*"(.*)"')
    for root, _, files in os.walk(os.path.join(vg_dir, 'code')):
        for f in files:
            if not f.endswith('.dm'):
                continue
            cur = None
            for line in open(os.path.join(root, f), encoding='utf-8', errors='replace'):
                m = type_re.match(line.rstrip())
                if m:
                    cur = m.group(1)
                    continue
                if cur and not line.startswith('\t') and line.strip():
                    cur = None
                n = name_re.match(line)
                if cur and n and cur not in names:
                    names[cur] = text('"' + n.group(1) + '"')
    return names


if __name__ == '__main__':
    import sys, json
    ps = packs(sys.argv[1])
    print(len(ps))
    for p in ps[:3] + [x for x in ps if x['selection']][:2]:
        print(json.dumps(p, indent=1))
