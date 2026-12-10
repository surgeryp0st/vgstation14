#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""
Converts vg13's NanoUI images into vgstation14 textures:

- nano/images/uiIcons16.png -> Resources/Textures/_VG/nano/icons16.rsi, one state per
  ".icon-<name> { background-position: x y }" rule in nano/css/icons.css (jQuery UI's icon set)
- nano/images/uiIcons24.png -> Resources/Textures/_VG/nano/status.rsi (good, average, bad)
- uiBackground.png, uiTitleFluff.png, uiNoticeBackground.jpg -> Resources/Textures/_VG/nano/*.png

Usage: python3 Tools/_VG/vgui/gen_nano_assets.py [../vgstation13]
"""
import json
import re
import subprocess
import sys
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / "Resources/Textures/_VG/nano"


def vg13_commit(vg: Path) -> str:
    try:
        return subprocess.check_output(["git", "-C", str(vg), "rev-parse", "HEAD"], text=True).strip()
    except Exception:
        return "master"


def meta(states, size, commit, source):
    return {
        "version": 1,
        "license": "CC-BY-SA-3.0",
        "copyright": f"Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/blob/{commit}/{source}",
        "size": {"x": size, "y": size},
        "states": [{"name": s} for s in states],
    }


def icons16(vg: Path, commit: str):
    css = (vg / "nano/css/icons.css").read_text(encoding="utf-8")
    sheet = Image.open(vg / "nano/images/uiIcons16.png").convert("RGBA")
    rsi = OUT / "icons16.rsi"
    rsi.mkdir(parents=True, exist_ok=True)
    states = []
    rule = re.compile(r"\.uiIcon16\.icon-([a-z0-9-]+)\s*\{\s*background-position:\s*(-?\d+)(?:px)?\s+(-?\d+)(?:px)?")
    for name, x, y in rule.findall(css):
        x, y = -int(x), -int(y)
        if x < 0 or y < 0 or x + 16 > sheet.width or y + 16 > sheet.height or name in states:
            continue  # icon-blank points off the sheet
        sheet.crop((x, y, x + 16, y + 16)).save(rsi / f"{name}.png")
        states.append(name)
    (rsi / "meta.json").write_text(json.dumps(meta(states, 16, commit, "nano/images/uiIcons16.png"), indent=2) + "\n")
    print(f"icons16.rsi: {len(states)} icons")


def status(vg: Path, commit: str):
    sheet = Image.open(vg / "nano/images/uiIcons24.png").convert("RGBA")
    rsi = OUT / "status.rsi"
    rsi.mkdir(parents=True, exist_ok=True)
    states = ["good", "average", "bad"]
    for i, name in enumerate(states):
        sheet.crop((0, i * 24, 24, i * 24 + 24)).save(rsi / f"{name}.png")
    (rsi / "meta.json").write_text(json.dumps(meta(states, 24, commit, "nano/images/uiIcons24.png"), indent=2) + "\n")


def images(vg: Path, commit: str):
    attributions = []
    for src, dst in [
        ("uiBackground.png", "background.png"),
        ("uiTitleFluff.png", "title_fluff.png"),
        ("uiNoticeBackground.jpg", "notice.png"),
    ]:
        Image.open(vg / "nano/images" / src).convert("RGBA").save(OUT / dst)
        attributions.append(
            f"- files: [\"{dst}\"]\n"
            f"  license: \"CC-BY-SA-3.0\"\n"
            f"  copyright: \"Taken from vgstation13 at https://github.com/vgstation-coders/vgstation13/blob/{commit}/nano/images/{src}\"\n"
            f"  source: \"https://github.com/vgstation-coders/vgstation13/blob/{commit}/nano/images/{src}\"\n")
    (OUT / "attributions.yml").write_text("".join(attributions))


def main():
    vg = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT.parent / "vgstation13"
    if not (vg / "nano").is_dir():
        # Worktrees live deeper; fall back to the main checkout's sibling.
        vg = Path.home() / "Documents/GitHub/vgstation13"
    commit = vg13_commit(vg)
    OUT.mkdir(parents=True, exist_ok=True)
    icons16(vg, commit)
    status(vg, commit)
    images(vg, commit)


if __name__ == "__main__":
    main()
