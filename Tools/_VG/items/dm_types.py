"""Reads vg13 DM type definitions under a path prefix: each type's own vars (`name = "..."` and the like), resolved
through the path tree."""
import os
import re

VAR_RE = re.compile(r'^\t(?:var/)?(\w+)\s*=\s*(.+?)\s*(?://.*)?$')


def read_types(code_dir, prefix):
    type_re = re.compile(r'^(' + re.escape(prefix) + r'[\w/]*)\s*(?://.*)?$')
    types = {}
    for root, _, files in os.walk(code_dir):
        for f in files:
            if not f.endswith('.dm'):
                continue
            lines = open(os.path.join(root, f), encoding='utf-8', errors='replace').read().splitlines()
            i = 0
            while i < len(lines):
                m = type_re.match(lines[i])
                if m:
                    vars_ = types.setdefault(m.group(1).rstrip('/'), {})
                    i += 1
                    while i < len(lines) and (lines[i].startswith('\t') or not lines[i].strip()):
                        v = VAR_RE.match(lines[i])
                        if v and not lines[i].startswith('\t\t'):
                            vars_[v.group(1)] = v.group(2)
                        i += 1
                    continue
                i += 1
    return types


def strip(v):
    v = v.strip()
    if len(v) >= 2 and v[0] in '"\'' and v[-1] == v[0]:
        return v[1:-1]
    return v


def var(types, path, key, stop='/obj'):
    p = path
    while p and p != stop:
        if key in types.get(p, {}):
            return strip(types[p][key])
        p = p.rsplit('/', 1)[0]
    return None
