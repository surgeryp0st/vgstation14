"""First pass: vg13 item -> SS14 entity by name. Prints the report; overrides go in items.yml."""
import json, re, sys
sys.path.insert(0, 'Tools/_VG/vending')
import ss14_index

d = json.load(open(sys.argv[1]))
ents = ss14_index.load()

def norm(s):
    s = (s or '').lower()
    s = re.sub(r"[^a-z0-9 ]", ' ', s)
    s = re.sub(r'\b(the|a|an|of|can|bottle|pack|packet|box)\b', ' ', s)
    return ' '.join(s.split())

by_name = {}
for i, e in ents.items():
    if e.get('abstract') or not e.get('fullname'):
        continue
    by_name.setdefault(norm(e['fullname']), []).append(i)

used = set()
for m in d['machines'].values():
    for var in ['products', 'contraband', 'premium']:
        used.update(m[var])

hit, multi, miss = {}, {}, []
for p in sorted(used):
    n = norm(d['items'][p]['name'])
    c = by_name.get(n, [])
    if len(c) == 1:
        hit[p] = c[0]
    elif c:
        multi[p] = c
    else:
        miss.append(p)
print('items', len(used), 'exact', len(hit), 'ambiguous', len(multi), 'missing', len(miss))
json.dump({'hit': hit, 'multi': multi, 'miss': miss}, open(sys.argv[2], 'w'), indent=1)
