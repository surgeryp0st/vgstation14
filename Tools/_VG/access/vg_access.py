#!/usr/bin/env python3
"""\nvg13's access constants (code/modules/jobs/access.dm) as SS14 access levels: SS14's own level where\naccess.yml names one, a new Vg<Name> level otherwise.\n\n    levels = vg_access.load("../vgstation13")\n    levels.by_number["39"].id        # VgVirology\n    levels.by_name["access_medical"].id   # Medical\n    levels.reader(req_access, req_one_access)   # an AccessReader's access lists\n"""
import os
import re

import yaml

HERE = os.path.dirname(os.path.abspath(__file__))


class Level:
    def __init__(self, const, number, level, desc, new):
        self.const, self.number, self.id, self.desc, self.new = const, number, level, desc, new


class Levels:
    def __init__(self, levels, station):
        self.all = levels
        self.by_number = {l.number: l for l in levels}
        self.by_name = {l.const: l for l in levels}
        self.station = station  # get_all_accesses(), as level ids
        self.regions = []  # (name, level ids), in vg13's order

    def ids(self, values):
        """Level ids for access numbers or constant names, unknown ones dropped, in order, without repeats."""
        out = []
        for v in values:
            v = str(v).strip().strip('"')
            level = self.by_number.get(v) or self.by_name.get(v)
            if level and level.id not in out:
                out.append(level.id)
        return out

    def reader(self, every, one):
        """vg13's req_access (all of them) and req_one_access (any of them) as SS14's lists (any list, all of it)."""
        every, one = self.ids(every), self.ids(one)
        if one:
            out = []
            for a in one:
                group = every + [a] if a not in every else list(every)
                if group not in out:
                    out.append(group)
            return out
        return [every] if every else []


def load(vg13):
    text = open(os.path.join(vg13, "code/modules/jobs/access.dm"), encoding="utf-8", errors="replace").read()
    same = yaml.safe_load(open(os.path.join(HERE, "access.yml"), encoding="utf-8"))
    descs = dict((m.group(1), m.group(2)) for m in
                 re.finditer(r'if\((access_\w+)\)\s*\n\s*return "([^"]*)"', text))
    levels = []
    for m in re.finditer(r"^\s*/var/const/(access_\w+)\s*=\s*(\d+)", text, re.M):
        const, number = m.group(1), m.group(2)
        if const in same:
            levels.append(Level(const, number, same[const], descs.get(const), False))
            continue
        rest = const[len("access_"):]
        name = "".join(p if p.isupper() else p.capitalize() for p in rest.split("_"))
        desc = descs.get(const) or " ".join(p if p.isupper() else p.capitalize() for p in rest.split("_"))
        levels.append(Level(const, number, "Vg" + name, desc, True))
    out = Levels(levels, [])
    station = re.search(r"/proc/get_all_accesses\(\)\s*\n\s*return list\((.*?)\)", text, re.S).group(1)
    out.station = out.ids(re.findall(r"access_\w+", station))
    # get_region_accesses(1..7) with get_region_accesses_name(): the ID computer's columns.
    lists = re.search(r"/proc/get_region_accesses\(var/code\)(.*?)\n/proc/", text, re.S).group(1)
    names = re.search(r"/proc/get_region_accesses_name\(var/code\)(.*?)\n/proc/", text, re.S).group(1)
    names = dict(re.findall(r'if\((\d)\)[^\n]*\n\s*return "([^"]*)"', names))
    for code, body in re.findall(r"if\(([1-9])\)[^\n]*\n\s*return list\((.*?)\)", lists, re.S):
        out.regions.append((names[code], out.ids(re.findall(r"access_\w+", body))))
    return out


if __name__ == "__main__":
    import sys
    for l in load(sys.argv[1]).all:
        print(l.number, l.const, l.id, "|", l.desc)
