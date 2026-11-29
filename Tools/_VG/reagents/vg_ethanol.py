"""Lists vg13's alcoholic reagents (/datum/reagent/ethanol and subtypes) with their drunkenness numbers, inherited."""
import glob, json, re, sys

VG = '../vgstation13'
defs = {}
for f in glob.glob(f'{VG}/code/modules/reagents/reagents/*.dm'):
    cur = None
    for line in open(f, errors='ignore'):
        m = re.match(r'^(/datum/reagent/[\w/]+)\s*$', line.rstrip())
        if m:
            cur = m.group(1)
            defs.setdefault(cur, {})
            continue
        if line.strip() and not line[0].isspace():
            cur = None
            continue
        if cur is None:
            continue
        m = re.match(r'^\t(?:var/)?(\w+)\s*=\s*(.+?)\s*(//.*)?$', line.rstrip('\n'))
        if m:
            defs[cur].setdefault(m.group(1), m.group(2))

NUMBERS = {}
for f in glob.glob(f'{VG}/__DEFINES/*.dm'):
    for line in open(f, errors='ignore'):
        m = re.match(r'#define\s+(\w+)\s+\(?(-?[\d.]+)\)?\s*(//.*)?$', line.strip())
        if m:
            NUMBERS[m.group(1)] = float(m.group(2))

def get(path, var):
    while path.startswith('/datum/reagent'):
        if var in defs.get(path, {}):
            return defs[path][var]
        path = path.rsplit('/', 1)[0]
    return None

def number(expr):
    if expr is None:
        return None
    expr = expr.strip()
    for name, value in sorted(NUMBERS.items(), key=lambda kv: -len(kv[0])):
        expr = re.sub(rf'\b{name}\b', repr(value), expr)
    try:
        return float(eval(expr, {'__builtins__': {}}))
    except Exception:
        return None

VARS = ['dizzy_adj', 'slurr_adj', 'confused_adj', 'slur_start', 'confused_start', 'blur_start', 'pass_out',
        'nutriment_factor', 'custom_metabolism']
out = []
for path in sorted(defs):
    if path != '/datum/reagent/ethanol' and not path.startswith('/datum/reagent/ethanol/'):
        continue
    name = get(path, 'name')
    out.append({'path': path, 'name': name.strip('"') if name else None, 'id': get(path, 'id'),
                **{v: number(get(path, v)) for v in VARS}})
json.dump(out, open(sys.argv[1], 'w'), indent=1)
print(len(out))
