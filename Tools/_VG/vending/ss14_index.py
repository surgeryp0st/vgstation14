"""Index of SS14 entity prototypes: id -> name, description, parents, abstract, suffix (names inherited)."""
import os, re

ID_RE = re.compile(r'^  id: *(\S+)')


def load(root='Resources/Prototypes'):
    ents = {}
    for dp, _, files in os.walk(root):
        for fn in files:
            if not fn.endswith('.yml'):
                continue
            path = os.path.join(dp, fn)
            text = open(path, encoding='utf-8', errors='replace').read()
            for block in re.split(r'^- ', text, flags=re.M):
                if not block.startswith('type: entity'):
                    continue
                e = {'file': path.replace(os.sep, '/')}
                for line in block.split('\n'):
                    if line.startswith('  id:'):
                        e['id'] = line.split(':', 1)[1].strip()
                    elif line.startswith('  name:'):
                        e['name'] = line.split(':', 1)[1].strip().strip('"\'')
                    elif line.startswith('  description:'):
                        e['desc'] = line.split(':', 1)[1].strip().strip('"\'')
                    elif line.startswith('  suffix:'):
                        e['suffix'] = line.split(':', 1)[1].strip().strip('"\'')
                    elif line.startswith('  abstract:'):
                        e['abstract'] = 'true' in line
                    elif line.startswith('  parent:'):
                        v = line.split(':', 1)[1].strip()
                        e['parents'] = [p.strip() for p in v.strip('[]').split(',') if p.strip()]
                    elif line.startswith('  categories:') and 'HideSpawnMenu' in line:
                        e['hidden'] = True
                if 'id' in e:
                    ents[e['id']] = e

    def name(i, seen=()):
        e = ents.get(i)
        if not e or i in seen:
            return None
        if 'name' in e:
            return e['name']
        for p in e.get('parents', []):
            n = name(p, seen + (i,))
            if n:
                return n
        return None

    for i, e in ents.items():
        e['fullname'] = name(i)
    return ents
