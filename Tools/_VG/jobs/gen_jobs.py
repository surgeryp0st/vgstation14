# SPDX-License-Identifier: AGPL-3.0-or-later
"""vg13's jobs and outfits as vgJob prototypes (Resources/Prototypes/_VG/Roles/vg_jobs.yml) and their alternative
titles' names (Resources/Locale/en-US/_VG/jobs/titles.ftl). Run from the repo root:

    python Tools/_VG/jobs/gen_jobs.py ../vgstation13

jobs.yml here says which job of the port each vg13 job is; outfit items are looked up in items.yml here, then in
Tools/_VG/items/items.yml. What has no entity is reported and left out. The per-species lists of an outfit are not
read: plasmamen get theirs from Tools/_VG/plasmaman_gear.py.
"""
import os
import re
import sys

import yaml

import vg_outfits

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kitchen"))
from gen_food import camel  # noqa: E402
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "access"))
import vg_access  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
ROOT = os.path.abspath(os.path.join(ROOT, ".."))
OUT = os.path.join(ROOT, "Resources", "Prototypes", "_VG", "Roles", "vg_jobs.yml")
FTL = os.path.join(ROOT, "Resources", "Locale", "en-US", "_VG", "jobs", "titles.ftl")
# The order SS14 equips in matters little; this one is for reading.
ORDER = ["jumpsuit", "outerClothing", "suitstorage", "head", "mask", "eyes", "ears", "gloves", "shoes", "belt",
         "pocket1", "pocket2", "neck", "back"]


def key(title):
    return re.sub(r"[^a-z0-9]+", "-", title.lower()).strip("-")


class Items:
    def __init__(self):
        self.table = yaml.safe_load(open(os.path.join(HERE, "..", "items", "items.yml"), encoding="utf-8"))
        # Re-skinned items (Tools/_VG/items/reskin.yml): the SS14 id carries vg13's item.
        for row in yaml.safe_load(open(os.path.join(HERE, "..", "items", "reskin.yml"), encoding="utf-8")):
            # The row is vg13's item, so it wins over a null or an older guess in items.yml.
            self.table[row["vg"]] = row.get("ss14") or row["id"]
        # vg13-only clothing made by gen_clothing.py, under the id it gives it.
        for line in open(os.path.join(HERE, "clothing.txt"), encoding="utf-8"):
            path = line.strip()
            if path and not path.startswith("#"):
                kind, rest = path[len("/obj/item/clothing/"):].split("/", 1)
                self.table[path] = "VgClothing" + camel(kind) + camel("/" + rest)
        self.hand = yaml.safe_load(open(os.path.join(HERE, "items.yml"), encoding="utf-8")) or {}
        self.table.update(self.hand)
        self.known = set()
        for dirpath, _, files in os.walk(os.path.join(ROOT, "Resources", "Prototypes")):
            for name in files:
                if name.endswith(".yml"):
                    self.known.update(re.findall(r"(?m)^  id: (\S+)", open(os.path.join(dirpath, name), encoding="utf-8").read()))
        self.missing = {}
        self.unknown = set()

    def get(self, path, job):
        path = path.rstrip("/")
        entity = self.table.get(path)
        if entity is None:
            if path not in self.hand:  # a null in items.yml here is "not ported", said once in the docs
                self.missing.setdefault(path, set()).add(job)
        elif entity not in self.known:
            self.unknown.add((path, entity))
            return None
        return entity


def special_implants(job_id):
    """Implants SS14's job prototype already gives (its AddImplantSpecial), so the outfit doesn't give a second."""
    for dirpath, _, files in os.walk(os.path.join(ROOT, "Resources", "Prototypes", "Roles", "Jobs")):
        for name in files:
            text = open(os.path.join(dirpath, name), encoding="utf-8").read()
            m = re.search(r"(?ms)^- type: job\n  id: %s\n(.*?)(?=^- type:|\Z)" % re.escape(job_id), text)
            if m:
                return set(re.findall(r"\b(\w+Implant)\b", m.group(1)))
    return set()


def outfit_of(title, base_title, outfit, row, items, name, has):
    """The whole outfit of one title, as a dict ready for YAML."""
    default = dict(outfit.get("items_to_spawn") or []).get("Default") or []
    equipment = {}
    for slot, value in default:
        if isinstance(value, list):  # title -> item; a title that isn't listed wears nothing there
            value = dict(value).get(title)
        entity = value and items.get(value, name)
        if entity and slot in vg_outfits.SLOTS:
            equipment[vg_outfits.SLOTS[slot]] = entity

    bags = dict(outfit.get("backpack_types") or [])
    back = bags.get("BACKPACK_STRING")
    if back and items.get(back, name):
        equipment["back"] = items.get(back, name)

    bag = []
    survival = outfit.get("equip_survival_gear")
    special = [v for _, v in survival if isinstance(v, str)] if isinstance(survival, list) else []
    box = items.get(special[0] if special else "/obj/item/weapon/storage/box/survival", name)
    if box:
        bag.append(box)
    collect = [k or v for k, v in outfit.get("items_to_collect") or []]
    collect += [k or v for k, v in dict(outfit.get("alt_title_items_to_collect") or []).get(title) or []]
    bag += [e for e in (items.get(p, name) for p in collect) if e]

    hands = list(row.get("hands") or []) + list((row.get("titleHands") or {}).get(title) or [])
    for titles, things in (row.get("exceptHands") or {}).items():
        if title not in [t.strip() for t in titles.split(",")]:
            hands += things
    hands = [e for e in (items.get(p, name) for p in hands) if e]

    implants = [v for _, v in outfit.get("implant_types") or []] + list((row.get("titleImplants") or {}).get(title) or [])
    implants = [e for e in (items.get(p, name) for p in implants) if e and e not in has]

    out = {"equipment": {s: equipment[s] for s in sorted(equipment, key=lambda s: ORDER.index(s) if s in ORDER else 99)}}
    if bag:
        out["bag"] = bag
    if hands:
        out["hands"] = hands
    if implants:
        out["implants"] = implants
    # vg13 id_type: the department's card, in place of the one in SS14's PDA.
    if outfit.get("id_type") and items.get(outfit["id_type"], name):
        out["id"] = items.get(outfit["id_type"], name)
    out["pda"] = row["pda"]
    slot = vg_outfits.SLOTS.get(outfit.get("pda_slot"), "belt")
    if slot in equipment:
        # Something else is worn there (the librarian's book bag): vg13 then tries the pockets.
        slot = next((s for s in ("pocket1", "pocket2") if s not in equipment), slot)
    if slot != "belt":
        out["pdaSlot"] = slot
    return out


def dump(value, indent):
    pad = "  " * indent
    lines = []
    for k, v in value.items():
        if isinstance(v, dict):
            lines.append("%s%s:" % (pad, k))
            lines += dump(v, indent + 1)
        elif isinstance(v, list):
            lines.append("%s%s: [ %s ]" % (pad, k, ", ".join(v)))
        else:
            lines.append("%s%s: %s" % (pad, k, v))
    return lines


def main():
    vg13 = sys.argv[1]
    jobs, outfits, _ = vg_outfits.load(vg13)
    table = yaml.safe_load(open(os.path.join(HERE, "jobs.yml"), encoding="utf-8"))
    items = Items()
    levels = vg_access.load(vg13)
    lines = ["# Generated by Tools/_VG/jobs/gen_jobs.py from vgstation13's jobs and outfit datums; edit the generator or",
             "# its tables (Tools/_VG/jobs/jobs.yml, items.yml), not this.", ""]
    titles = {}
    for name, row in table.items():
        job = jobs["/datum/job/" + name]
        outfit = outfits[job["outfit_datum"]]
        base = job["title"]
        alts = [v for _, v in job.get("alt_titles") or []]
        has = special_implants(row["job"])
        own = outfit_of(base, base, outfit, row, items, name, has)
        proto = {"type": "vgJob", "id": row["job"]}
        if alts:
            proto["altTitles"] = [key(t) for t in alts]
            titles.update({key(t): t for t in alts})
        # access and minimal_access; the Captain's get_access() is get_all_accesses().
        if name == "captain":
            proto["access"] = proto["minimalAccess"] = list(levels.station)
        else:
            for field, var in (("access", "access"), ("minimalAccess", "minimal_access")):
                wanted = levels.ids(v for _, v in job.get(var) or [])
                if wanted:
                    proto[field] = wanted
        proto["outfit"] = own
        # What the job's post_equip() does that the tables say (jobs.yml): mob_rename_self(), a name from a list, add_spell().
        for field in ("namePick", "randomName", "spells"):
            if field in row:
                proto[field] = row[field]
        different = {}
        for title in alts:
            theirs = outfit_of(title, base, outfit, row, items, name, has)
            if theirs != own:
                different[key(title)] = theirs
        if different:
            proto["titleOutfits"] = different
        lines.append("# %s (/datum/job/%s, %s)" % (base, name, job["outfit_datum"]))
        body = dump(proto, 1)
        lines += ["- " + body[0].strip()] + body[1:] + [""]

    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    open(OUT, "w", encoding="utf-8", newline="\n").write("\n".join(lines))
    os.makedirs(os.path.dirname(FTL), exist_ok=True)
    ftl = ["# vg13's alternative job titles (alt_titles in code/modules/jobs/job/*.dm). Generated by Tools/_VG/jobs/gen_jobs.py."]
    ftl += ["vg-job-title-%s = %s" % (k, titles[k]) for k in sorted(titles)]
    open(FTL, "w", encoding="utf-8", newline="\n").write("\n".join(ftl) + "\n")

    for path, entity in sorted(items.unknown):
        print("no such entity:", entity, "for", path)
    for path in sorted(items.missing):
        print("no entity:", path, "(%s)" % ", ".join(sorted(items.missing[path])))
    print(len(table), "jobs,", len(titles), "alternative titles,", len(items.missing), "items without an entity")


if __name__ == "__main__":
    main()
