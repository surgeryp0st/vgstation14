# SPDX-License-Identifier: AGPL-3.0-or-later
"""Reads vg13's jobs (code/modules/jobs/job/*.dm) and outfit datums (code/datums/outfit/*.dm)."""
import glob, os, re

SLOTS = {
    "slot_ears_str": "ears", "slot_w_uniform_str": "jumpsuit", "slot_shoes_str": "shoes", "slot_glasses_str": "eyes",
    "slot_wear_suit_str": "outerClothing", "slot_s_store_str": "suitstorage", "slot_head_str": "head",
    "slot_wear_mask_str": "mask", "slot_gloves_str": "gloves", "slot_belt_str": "belt", "slot_l_store_str": "pocket1",
    "slot_r_store_str": "pocket2", "slot_back_str": "back", "slot_wear_id_str": "id", "slot_in_backpack_str": "bag",
    "slot_belt": "belt", "slot_l_store": "pocket1", "slot_r_store": "pocket2", "slot_wear_id": "id",
}


def strip_comments(text):
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.S)
    return re.sub(r"(?m)//.*$", "", text)


def tokens(text):
    return re.findall(r'"[^"]*"|[\w/.]+|[(),=]', text)


def parse(toks, pos=0):
    """A DM value: a list(...) becomes a list of (key, value) pairs (key None when there is none)."""
    tok = toks[pos]
    if tok == "list" and pos + 1 < len(toks) and toks[pos + 1] == "(":
        pos += 2
        out = []
        while toks[pos] != ")":
            key, pos = parse(toks, pos)
            if toks[pos] == "=":
                value, pos = parse(toks, pos + 1)
                out.append((key, value))
            else:
                out.append((None, key))
            if toks[pos] == ",":
                pos += 1
        return out, pos + 1
    return tok.strip('"') if tok.startswith('"') else tok.rstrip("/") if tok.startswith("/") else tok, pos + 1


def blocks(text, prefix):
    """(path, body) of every definition under prefix; procs come as path 'x/proc_name()'."""
    for m in re.finditer(r"(?ms)^(%s[\w/]*)(\(.*?\))?[ \t]*\n(.*?)(?=^/|\Z)" % re.escape(prefix), text):
        yield m.group(1), bool(m.group(2)), m.group(3)


def variables(body):
    out = {}
    for m in re.finditer(r"(?ms)^\t(\w+)\s*=\s*(.*?)(?=^\t\w+\s*=|\Z)", body):
        text = m.group(2).strip()
        if not text:
            continue
        try:
            out[m.group(1)] = parse(tokens(text))[0]
        except IndexError:
            out[m.group(1)] = text
    return out


def load(vg13):
    jobs, outfits, procs = {}, {}, {}
    for f in sorted(glob.glob(os.path.join(vg13, "code/modules/jobs/job/*.dm"))):
        text = strip_comments(open(f, encoding="utf-8", errors="replace").read())
        for path, is_proc, body in blocks(text, "/datum/job/"):
            if is_proc:
                continue
            jobs.setdefault(path, {}).update(variables(body))
    for f in sorted(glob.glob(os.path.join(vg13, "code/datums/outfit/*.dm"))):
        text = strip_comments(open(f, encoding="utf-8", errors="replace").read())
        for path, is_proc, body in blocks(text, "/datum/outfit/"):
            if is_proc:
                procs[path] = body
            else:
                outfits.setdefault(path, {}).update(variables(body))
    return jobs, outfits, procs


if __name__ == "__main__":
    import json, sys
    jobs, outfits, procs = load(sys.argv[1])
    print(json.dumps({"jobs": jobs, "outfits": outfits, "procs": procs}, indent=1))
