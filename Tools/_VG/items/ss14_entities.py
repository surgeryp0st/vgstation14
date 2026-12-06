"""SS14 entity prototypes: id -> (name, suffix, abstract, parents), names resolved through parents."""
import glob
import os

import yaml

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', '..'))


class _Loader(yaml.SafeLoader):
    pass


_CLoader = None
if hasattr(yaml, 'CSafeLoader'):
    class _CLoader(yaml.CSafeLoader):
        pass

    _CLoader.add_multi_constructor('!', lambda loader, suffix, node: (
        loader.construct_mapping(node) if isinstance(node, yaml.MappingNode)
        else loader.construct_sequence(node) if isinstance(node, yaml.SequenceNode) else loader.construct_scalar(node)))

_Loader.add_multi_constructor('!', lambda loader, suffix, node: (
    loader.construct_mapping(node) if isinstance(node, yaml.MappingNode)
    else loader.construct_sequence(node) if isinstance(node, yaml.SequenceNode) else loader.construct_scalar(node)))


def load():
    """Cached in the system temp dir by the prototype files' newest mtime."""
    import pickle
    import tempfile
    files = glob.glob(os.path.join(ROOT, 'Resources', 'Prototypes', '**', '*.yml'), recursive=True)
    stamp = (len(files), max(os.path.getmtime(f) for f in files))
    cache = os.path.join(tempfile.gettempdir(), 'vg_ss14_entities.pickle')
    try:
        with open(cache, 'rb') as fh:
            cached_stamp, data = pickle.load(fh)
        if cached_stamp == stamp:
            return data
    except (OSError, pickle.PickleError, EOFError, ValueError):
        pass
    data = _load(files)
    with open(cache, 'wb') as fh:
        pickle.dump((stamp, data), fh)
    return data


def _load(files):
    protos = {}
    for f in files:
        try:
            data = yaml.load(open(f, encoding='utf-8'), Loader=getattr(yaml, 'CSafeLoader', None) and _CLoader or _Loader)
        except yaml.YAMLError:
            continue
        for p in data or []:
            if isinstance(p, dict) and p.get('type') == 'entity' and isinstance(p.get('id'), str):
                p['_file'] = os.path.relpath(f, ROOT)
                protos[p['id']] = p

    def parents(p):
        par = p.get('parent')
        return [] if par is None else par if isinstance(par, list) else [par]

    def field(pid, key, seen=()):
        p = protos.get(pid)
        if p is None or pid in seen:
            return None
        if key in p:
            return p[key]
        for par in parents(p):
            v = field(par, key, seen + (pid,))
            if v is not None:
                return v
        return None

    out = {}
    for pid, p in protos.items():
        out[pid] = {
            'name': field(pid, 'name'),
            'suffix': p.get('suffix'),
            'abstract': bool(p.get('abstract')),
            'hidden': 'HideSpawnMenu' in (p.get('categories') or []),
            'file': p['_file'],
            'parents': parents(p),
        }
    return out
