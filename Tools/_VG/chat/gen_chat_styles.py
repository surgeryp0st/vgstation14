#!/usr/bin/env python3
"""
Generates Content.Client/_VG/Chat/VgChatStyles.Generated.cs: vg13's chat classes (goonchat's
goon/browserassets/css/browserOutput.css, with browserOutput_dark.css on top for the dark theme) as colour, bold,
italic, size and font face, for the `vgspan` markup tag.

Plain class rules are read (".warning", ".a, .b"): those are what game text uses. Heading rules ("h1",
"h2.alert") are read too, as the pseudo-classes "h1" and "h2.alert" that VgHtml gives headings. Layout rules, ids,
other element selectors and descendant selectors are skipped.

    gen_chat_styles.py ../vgstation13
"""
import os
import re
import sys

vg13 = sys.argv[1] if len(sys.argv) > 1 else "../vgstation13"
repo = os.path.dirname(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))))
css_dir = os.path.join(vg13, "goon/browserassets/css")
out_path = os.path.join(repo, "Content.Client/_VG/Chat/VgChatStyles.Generated.cs")

NAMED = {"red": "#ff0000", "blue": "#0000ff", "green": "#008000", "black": "#000000", "white": "#ffffff",
         "purple": "#800080", "grey": "#808080", "gray": "#808080", "yellow": "#ffff00", "orange": "#ffa500",
         "maroon": "#800000", "navy": "#000080", "teal": "#008080", "olive": "#808000", "pink": "#ffc0cb",
         "silver": "#c0c0c0", "lime": "#00ff00", "aqua": "#00ffff", "fuchsia": "#ff00ff"}


def strip_comments(css):
    return re.sub(r"/\*.*?\*/", "", css, flags=re.S)


def colour(value):
    value = value.strip().lower()
    if value in NAMED:
        return NAMED[value]
    m = re.fullmatch(r"#([0-9a-f]{3}|[0-9a-f]{6})", value)
    if not m:
        return None
    h = m.group(1)
    if len(h) == 3:
        h = "".join(c * 2 for c in h)
    return "#" + h


def scale(value):
    value = value.strip().lower()
    if m := re.fullmatch(r"([\d.]+)%", value):
        return float(m.group(1)) / 100
    if m := re.fullmatch(r"([\d.]+)em", value):
        return float(m.group(1))
    if m := re.fullmatch(r"([\d.]+)pt", value):
        return float(m.group(1)) / 9  # goonchat's body text is 9pt
    if m := re.fullmatch(r"([\d.]+)px", value):
        return float(m.group(1)) / 12  # 9pt is 12px
    return None


def face(family):
    """The chat font face for a font-family list, by its first family (as VgHtml.Face does)."""
    first = family.split(",")[0].strip().strip("'\"").lower()
    if first in ("georgia", "times", "times new roman", "serif"):
        return "serif"
    if first in ("courier", "courier new", "monospace", "consolas", "lucida console"):
        return "mono"
    if first in ("comic sans", "comic sans ms", "cursive"):
        return "comic"
    if first in ("trebuchet", "trebuchet ms"):
        return "rough"
    return None


def parse(path):
    """class -> {color, bold, italic, scale, face}, and the body's text and background colours."""
    css = strip_comments(open(path, encoding="utf-8", errors="replace").read())
    classes = {}
    body = {}
    for m in re.finditer(r"([^{}]+)\{([^}]*)\}", css):
        selectors = [s.strip() for s in m.group(1).split(",")]
        props = {}
        for decl in m.group(2).split(";"):
            if ":" not in decl:
                continue
            k, v = decl.split(":", 1)
            props[k.strip().lower()] = v.strip()
        for sel in selectors:
            if sel in ("html", "body"):
                if "color" in props and colour(props["color"]):
                    body["text"] = colour(props["color"])
                bg = props.get("background") or props.get("background-color")
                if bg and colour(bg.split()[0]):
                    body["background"] = colour(bg.split()[0])
                continue
            if re.fullmatch(r"\.[\w-]+", sel):
                key = sel[1:]
            elif re.fullmatch(r"h[1-6](\.[\w-]+)?", sel):
                key = sel
            else:
                continue
            style = classes.setdefault(key, {})
            if "color" in props and colour(props["color"]):
                style["color"] = colour(props["color"])
            if props.get("font-weight", "").lower() in ("bold", "bolder", "700", "800", "900"):
                style["bold"] = True
            elif props.get("font-weight", "").lower() in ("normal", "400"):
                style["bold"] = False
            if props.get("font-style", "").lower() == "italic":
                style["italic"] = True
            elif props.get("font-style", "").lower() == "normal":
                style["italic"] = False
            if "font-family" in props:
                style["face"] = face(props["font-family"])
            if "font-size" in props and scale(props["font-size"]):
                style["scale"] = scale(props["font-size"])
    return classes, body


light, light_body = parse(os.path.join(css_dir, "browserOutput.css"))
dark_over, dark_body = parse(os.path.join(css_dir, "browserOutput_dark.css"))
dark = {k: dict(v) for k, v in light.items()}
for k, v in dark_over.items():
    dark.setdefault(k, {}).update(v)
dark_body = {**light_body, **dark_body}


def cs_style(style):
    c = f'Color.FromHex("{style["color"]}")' if "color" in style else "null"
    f = f'"{style["face"]}"' if style.get("face") else "null"
    return f'new({c}, {str(style.get("bold", False)).lower()}, {str(style.get("italic", False)).lower()}, {style.get("scale", 1.0)}f, {f})'


def cs_table(name, classes):
    lines = [f"    public static readonly Dictionary<string, VgChatStyle> {name} = new()", "    {"]
    for k in sorted(classes):
        lines.append(f'        ["{k}"] = {cs_style(classes[k])},')
    lines.append("    };")
    return lines


out = [
    "// <auto-generated> by Tools/_VG/chat/gen_chat_styles.py from vg13's goonchat CSS; do not edit by hand.",
    "using Robust.Shared.Maths;",
    "",
    "namespace Content.Client._VG.Chat;",
    "",
    "public static partial class VgChatStyles",
    "{",
    f'    public static readonly Color LightText = Color.FromHex("{light_body.get("text", "#000000")}");',
    f'    public static readonly Color LightBackground = Color.FromHex("{light_body.get("background", "#ffffff")}");',
    f'    public static readonly Color DarkText = Color.FromHex("{dark_body.get("text", "#a4bad6")}");',
    f'    public static readonly Color DarkBackground = Color.FromHex("{dark_body.get("background", "#171717")}");',
    "",
    *cs_table("Light", light),
    "",
    *cs_table("Dark", dark),
    "}",
    "",
]
os.makedirs(os.path.dirname(out_path), exist_ok=True)
open(out_path, "w", encoding="utf-8", newline="\n").write("\n".join(out))
print(f"{len(light)} light classes, {len(dark)} dark classes -> {out_path}")
