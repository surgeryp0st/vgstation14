#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""
Converts a vg13 NanoUI template (nano/templates/*.tmpl: HTML plus JsRender) into a vgstation14
NanoUI template (Resources/_VG/NanoUI/*.nano: the tags in docs/_VG/nanoui.md).

What it rewrites:
- item / itemLabel / itemContent divs, and line / statusLabel / statusValue  -> <row label="...">
- statusDisplay -> <panel>, notice -> <notice>, h1-h4 kept, hr -> <divider/>, tables -> <columns>
- good / average / bad / highlight spans -> <good> ... ; other divs -> <vbox>, floats unwrapped
- helper.link(text, icon, {params}, status, class) -> <button act="first param" arg-<param>="...">
  (the arguments are vg13's href_list, so Topic() ports one to one)
- helper.displayBar(value, min, max, class, text) -> <bar>
- {{:data.x}} -> {{x}}, helper.precisionRound -> round, {{for list :v:i}} -> {{for v, i in list}},
  {{else expr}} -> {{else if expr}}, ternaries that print HTML -> {{if}} blocks

Anything it can't convert is kept in a <!-- TODO --> comment with the original.

Usage:
  convert_tmpl.py in.tmpl [out.nano]          one template (stdout without out)
  convert_tmpl.py --batch <templates dir> <out dir>   every template, with a report
"""
import html
import re
import sys
from pathlib import Path

VOID = {"br", "hr", "img", "input", "meta", "link"}


# --- expression helpers ---------------------------------------------------------------------

def scan(s):
    """Yields (index, char, depth, in_string) for s, tracking quotes and bracket depth."""
    depth = 0
    quote = None
    i = 0
    while i < len(s):
        c = s[i]
        if quote:
            if c == "\\":
                yield i, c, depth, True
                i += 1
                if i < len(s):
                    yield i, s[i], depth, True
                i += 1
                continue
            if c == quote:
                quote = None
            yield i, c, depth, True
        else:
            if c in "'\"":
                quote = c
                yield i, c, depth, True
            elif c in "([{":
                yield i, c, depth, False
                depth += 1
            elif c in ")]}":
                depth -= 1
                yield i, c, depth, False
            else:
                yield i, c, depth, False
        i += 1


def split_top(s, sep=","):
    parts, start = [], 0
    for i, c, depth, in_str in scan(s):
        if not in_str and depth == 0 and c == sep:
            parts.append(s[start:i])
            start = i + 1
    parts.append(s[start:])
    return [p.strip() for p in parts]


def split_ternary(s):
    """'c ? a : b' at the top level -> (c, a, b), else None."""
    q = None
    nest = 0
    for i, c, depth, in_str in scan(s):
        if in_str or depth != 0:
            continue
        if c == "?":
            if q is None:
                q = i
            else:
                nest += 1
        elif c == ":" and q is not None:
            if nest == 0:
                return s[:q].strip(), s[q + 1:i].strip(), s[i + 1:].strip()
            nest -= 1
    return None


def strip_parens(s):
    s = s.strip()
    while s.startswith("(") and s.endswith(")"):
        depth_ok = True
        for i, c, depth, in_str in scan(s):
            if not in_str and depth == 0 and i < len(s) - 1 and c == ")":
                depth_ok = False
                break
        if not depth_ok:
            break
        s = s[1:-1].strip()
    return s


def literal(s):
    """A JS literal's Python value: str, number, None, bool; or raises ValueError."""
    s = strip_parens(s)
    if s in ("null", "undefined", ""):
        return None
    if s in ("true", "false"):
        return s == "true"
    if len(s) >= 2 and s[0] == s[-1] and s[0] in "'\"":
        body = s[1:-1]
        if s[0] in body.replace("\\" + s[0], ""):
            raise ValueError(s)
        return body.replace("\\" + s[0], s[0])
    if re.fullmatch(r"-?\d+(\.\d+)?", s):
        return float(s) if "." in s else int(s)
    raise ValueError(s)


def is_literal(s):
    try:
        literal(s)
        return True
    except ValueError:
        return False


def call(s, name):
    """'helper.name(args)' (the whole of s) -> list of args, else None."""
    s = strip_parens(s)
    m = re.match(r"(?:helper\.)?" + re.escape(name) + r"\s*\(", s)
    if not m or not s.endswith(")"):
        return None
    inner = s[m.end():-1]
    # The closing paren must match the opening one.
    for i, c, depth, in_str in scan(inner):
        if not in_str and depth < 0:
            return None
    return [a for a in split_top(inner)] if inner.strip() else []


HELPER_RENAMES = {"precisionRound": "round"}


def expr(s):
    """Rewrites a JS expression for vgstation14's templates."""
    out = []
    last = 0
    s = s.strip()
    tokens = []
    for i, c, depth, in_str in scan(s):
        tokens.append((i, c, in_str))
    # Work outside strings only: rebuild with replacements in code segments.
    segs = []
    cur = []
    cur_str = None
    for i, c, in_str in tokens:
        if cur_str is None:
            cur_str = in_str
        if in_str != cur_str:
            segs.append(("".join(cur), cur_str))
            cur = []
            cur_str = in_str
        cur.append(c)
    if cur:
        segs.append(("".join(cur), cur_str))
    for text, in_str in segs:
        if in_str:
            # Double-quoted strings become single-quoted so they sit inside attributes.
            if text.startswith('"') and text.endswith('"') and len(text) >= 2 and "'" not in text:
                text = "'" + text[1:-1] + "'"
            out.append(text)
            continue
        text = re.sub(r"\bdata\.", "", text)
        text = re.sub(r"~root\.", "", text)
        text = re.sub(r"\bMath\.(round|floor|ceil|abs|min|max)\b", r"\1", text)
        text = re.sub(r"#index\b", "index", text)
        text = re.sub(r"#data\b", "value", text)
        text = re.sub(r"\bhelper\.(\w+)", lambda m: HELPER_RENAMES.get(m.group(1), m.group(1)), text)
        out.append(text)
    return "".join(out).strip()


def bind(s):
    """An attribute value for expression s: plain text for literals, {{expr}} otherwise."""
    try:
        v = literal(s)
        if v is None:
            return None
        if isinstance(v, bool):
            return "true" if v else "false"
        return html.escape(str(v), quote=True)
    except ValueError:
        return "{{" + expr(s) + "}}"


def equals_expr(s, targets):
    """An expression that's true when JS expression s evaluates to one of targets."""
    s = strip_parens(s)
    if is_literal(s):
        return "true" if literal(s) in targets else "false"
    t = split_ternary(s)
    if t is None:
        code = "".join(c for i, c, depth, in_str in scan(s) if not in_str and depth == 0)
        if code.startswith("!") or re.search(r"==|!=|<|>|&&|\|\|", code):
            return "false"  # a boolean is never one of vg13's status strings
    if t and is_literal(t[1]) and is_literal(t[2]):
        a, b = literal(t[1]) in targets, literal(t[2]) in targets
        if a and b:
            return "true"
        if not a and not b:
            return "false"
        cond = expr(t[0])
        cond = strip_parens(cond)
        return cond if a else negate(cond)
    return " || ".join(f"({expr(s)}) == '{x}'" for x in targets)


def negate(e):
    """!e, without double negation or extra parens."""
    e = strip_parens(e)
    if e.startswith("!") and not e.startswith("!="):
        inner = e[1:].strip()
        if strip_parens(inner) != inner or re.fullmatch(r"[\w.\[\]']+", inner):
            return strip_parens(inner)
    if re.fullmatch(r"[\w.\[\]']+", e):
        return "!" + e
    return f"!({e})"


def attr_expr(e):
    if e in ("true", "false"):
        return e
    return "{{" + e + "}}"


# --- helpers that print HTML -----------------------------------------------------------------

def link_to_button(args, todo):
    text = args[0] if len(args) > 0 else "''"
    icon = args[1] if len(args) > 1 else "null"
    params = args[2] if len(args) > 2 else "{}"
    status = args[3] if len(args) > 3 else "null"
    klass = args[4] if len(args) > 4 else "null"

    attrs = []
    p = strip_parens(params)
    if p in ("null", "undefined", ""):
        pairs = []  # a link that does nothing: vg13 draws these as labels in a button's frame
    elif not (p.startswith("{") and p.endswith("}")):
        # The server builds the href_list: its map is the arguments, its first key the action.
        attrs.append(f'args="{{{{{expr(p)}}}}}"')
        pairs = []
    else:
        pairs = [x for x in split_top(p[1:-1]) if x]
    first = True
    for pair in pairs:
        kv = split_top(pair, ":")
        if len(kv) < 2:
            continue
        key = kv[0].strip().strip("'\"")
        value = ":".join(kv[1:])
        if first:
            attrs.append(f'act="{key}"')
            first = False
        b = bind(value)
        attrs.append(f'arg-{key}="{b if b is not None else ""}"')

    ic = bind(icon)
    if ic:
        attrs.append(f'icon="{ic}"')

    disabled = equals_expr(status, {"disabled", "linkOff"}) if status.strip() not in ("null", "") else "false"
    selected = []
    if status.strip() not in ("null", ""):
        selected.append(equals_expr(status, {"selected", "linkOn"}))
    if klass.strip() not in ("null", "", "''"):
        selected.append(equals_expr(klass, {"selected", "linkOn"}))
        try:
            k = literal(klass) or ""
            if any(x in k for x in ("linkDanger", "redButton")):
                attrs.append('color="bad"')
            elif "yellowButton" in k:
                attrs.append('color="yellow"')
        except ValueError:
            pass
    if disabled != "false":
        attrs.append(f'enabled="{attr_expr("false" if disabled == "true" else negate(disabled))}"')
    selected = [x for x in selected if x != "false"]
    if selected:
        sel = "true" if "true" in selected else " || ".join(selected)
        attrs.append(f'selected="{attr_expr(sel)}"')
    return f"<button {' '.join(attrs)}>{text_content(text)}</button>"


def text_content(s):
    """A link's or label's text: literal text as is (tags stripped), expressions as {{expr}}."""
    try:
        v = literal(s)
        if v is None:
            return ""
        return re.sub(r"<[^>]+>", "", str(v))
    except ValueError:
        built = html_from_strings(s)
        if built is not None:
            return re.sub(r"<(?:[^>{]|\{\{.*?\}\})*>", "", built)
        return "{{" + expr(s) + "}}"


def display_bar(args):
    names = ["value", "min", "max"]
    attrs = []
    for n, a in zip(names, args):
        b = bind(a)
        if b is not None:
            attrs.append(f'{n}="{b}"')
    if len(args) > 3:
        b = bind(args[3])
        if b:
            attrs.append(f'color="{b}"')
    text = text_content(args[4]) if len(args) > 4 else ""
    return f"<bar {' '.join(attrs)}>{text}</bar>" if text else f"<bar {' '.join(attrs)}/>"


SPANS = {
    "dangerToSpan": ["Good", "Minor Alert", "Major Alert"],
    "statusToSpan": ["Active", "Deactivated", "No Response"],
}


def balance(body):
    """Drops closing parens with no opening one (vg13 has a few; JsRender let them through)."""
    depth = 0
    out = []
    for i, c, d, in_str in scan(body):
        if not in_str and c == ")" and depth == 0:
            continue
        if not in_str and c in "([{":
            depth += 1
        elif not in_str and c in ")]}":
            depth -= 1
        out.append(c)
    return "".join(out)


def convert_output(body, todo):
    """A {{:...}} that prints: tags for helpers and HTML, {{expr}} otherwise."""
    body = body.strip()
    if body.startswith((":", ">")):
        body = body[1:].strip()
    body = balance(body)

    args = call(body, "link")
    if args is not None:
        return link_to_button(args, todo)
    args = call(body, "displayBar")
    if args is not None:
        return display_bar(args)
    for name, words in SPANS.items():
        args = call(body, name)
        if args is not None:
            v = expr(args[0])
            return (f"{{{{if {v} == 0}}}}<good>{words[0]}</good>{{{{else if {v} == 1}}}}"
                    f"<average>{words[1]}</average>{{{{else}}}}<bad>{words[2]}</bad>{{{{/if}}}}")
    if call(body, "syndicateMode") is not None:
        todo.append("syndicateMode")
        return "<!-- TODO: helper.syndicateMode(): the syndicate window theme isn't a template option yet -->"

    t = split_ternary(strip_parens(body))
    if t and ("helper." in t[1] or "helper." in t[2] or "<" in t[1] or "<" in t[2]):
        return (f"{{{{if {expr(t[0])}}}}}{convert_branch(t[1], todo)}"
                f"{{{{else}}}}{convert_branch(t[2], todo)}{{{{/if}}}}")

    built = html_from_strings(body)
    if built is not None:
        return convert_html(built, todo)

    if is_literal(body):
        v = literal(body)
        if isinstance(v, str) and "<" in v:
            return convert_html(v, todo)
        return "" if v is None else html.escape(str(v), quote=False)

    if re.search(r"helper\.(submitButton|generate\w+|displayDNABlocks|combine|dump)", body):
        todo.append(body[:60])
        return f"<!-- TODO: {{{{{html.escape(body)}}}}} -->"

    return "{{" + expr(body) + "}}"


def html_from_strings(body):
    """HTML text with {{expr}} holes for an expression that builds markup from strings, else None."""
    body = strip_parens(body)
    for name in ("string", "format"):
        args = call(body, name)
        if args and is_literal(args[0]) and isinstance(literal(args[0]), str) and "<" in literal(args[0]):
            def hole(m):
                i = int(m.group(1)) + 1
                return "{{" + expr(args[i]) + "}}" if i < len(args) else ""
            return re.sub(r"\{(\d+)\}", hole, literal(args[0]))
    pieces = split_top(body, "+")
    if len(pieces) > 1 and any(is_literal(x) and isinstance(literal(x), str) and "<" in literal(x) for x in pieces):
        out = []
        for x in pieces:
            if is_literal(x):
                v = literal(x)
                out.append("" if v is None else str(v))
            else:
                out.append("{{" + expr(x) + "}}")
        return "".join(out)
    return None


def convert_branch(s, todo):
    s = strip_parens(s)
    if is_literal(s):
        v = literal(s)
        if v is None:
            return ""
        return convert_html(str(v), todo) if "<" in str(v) else html.escape(str(v), quote=False)
    return convert_output(s, todo)


# --- HTML ------------------------------------------------------------------------------------

class Node:
    def __init__(self, kind, name="", attrs=None, text=""):
        self.kind = kind  # tag, text, mustache, comment, if, for, raw
        self.name = name
        self.attrs = attrs or {}
        self.text = text
        self.children = []
        self.branches = []  # for if: [(cond, children)]
        self.empty = []

    def classes(self):
        return self.attrs.get("class", "").split()


TOKEN = re.compile(r"(<!--.*?-->|<script\b.*?</script>|\{\{.*?\}\}|</?[a-zA-Z][^>]*>)", re.S)


def tokenize(src):
    pos = 0
    for m in TOKEN.finditer(src):
        if m.start() > pos:
            yield ("text", src[pos:m.start()])
        tok = m.group(0)
        if tok.startswith("<!--"):
            yield ("comment", tok)
        elif tok.lower().startswith("<script"):
            yield ("script", tok)
        elif tok.startswith("{{"):
            yield ("mustache", tok[2:-2])
        elif tok.startswith("</"):
            yield ("close", tok[2:-1].strip().lower())
        else:
            m2 = re.match(r"<([a-zA-Z][\w-]*)(.*?)(/?)>$", tok, re.S)
            name = m2.group(1).lower()
            attrs = {}
            for am in re.finditer(r"([\w:-]+)\s*(?:=\s*(\"[^\"]*\"|'[^']*'|[^\s>]+))?", m2.group(2)):
                v = am.group(2) or ""
                if v[:1] in "'\"":
                    v = v[1:-1]
                attrs[am.group(1).lower()] = v
            yield ("open", (name, attrs, m2.group(3) == "/" or name in VOID))
        pos = m.end()
    if pos < len(src):
        yield ("text", src[pos:])


def parse(src, todo=None):
    root = Node("tag", "#root")
    stack = [root]
    todo = todo if todo is not None else []

    def close_open_tags():
        # vg13 often opens a tag in one {{if}} branch and closes it after {{/if}}: close it at the branch end.
        while len(stack) > 1 and stack[-1].kind not in ("if", "for"):
            todo.append(f"<{stack[-1].name}> opened in a block and closed after it")
            stack.pop()

    def target():
        top = stack[-1]
        if top.kind == "if":
            return top.branches[-1][1]
        if top.kind == "for":
            return top.empty if getattr(top, "in_empty", False) else top.children
        return top.children

    for kind, value in tokenize(src):
        if kind == "text":
            target().append(Node("text", text=value))
        elif kind in ("comment", "script"):
            target().append(Node("raw", text=value, name=kind))
        elif kind == "open":
            name, attrs, void = value
            n = Node("tag", name, attrs)
            target().append(n)
            if not void:
                stack.append(n)
        elif kind == "close":
            for j in range(len(stack) - 1, 0, -1):
                if stack[j].kind in ("if", "for"):
                    break
                if stack[j].name == value:
                    del stack[j:]
                    break
        else:
            body = value.strip()
            m_if = re.match(r"if\s+(.*)$", body, re.S)
            m_else = re.match(r"else(?:\s+(.*))?$", body, re.S)
            m_for = re.match(r"for\s+(.*)$", body, re.S)
            if m_if:
                n = Node("if")
                n.branches.append((m_if.group(1), []))
                target().append(n)
                stack.append(n)
            elif body == "/if" or body == "/for":
                close_open_tags()
                if len(stack) > 1:
                    stack.pop()
            elif (m_else or body == "empty") and any(f.kind in ("if", "for") for f in stack[1:]):
                close_open_tags()
                if stack[-1].kind == "if" and m_else:
                    stack[-1].branches.append((m_else.group(1), []))
                else:
                    stack[-1].in_empty = True
            elif m_for:
                n = Node("for", text=m_for.group(1))
                target().append(n)
                stack.append(n)
            else:
                target().append(Node("mustache", text=body))
    return root


def for_header(text):
    """'data.list', 'data.list : name' or 'data.list :value:index' -> new {{for}} header body."""
    parts = split_top(text, ":")
    lst = expr(parts[0])
    if len(parts) == 1:
        return lst
    names = [p for p in parts[1:] if p]
    if len(names) == 1:
        return f"{names[0]} in {lst}"
    return f"{names[0]}, {names[1]} in {lst}"


ROW_LABELS = {"itemLabel": "30%", "itemLabelNarrow": "20%", "itemLabelWide": "45%",
              "statusLabel": "138", "statusLabelWide": "170"}
ROW_CONTENT = {"itemContent", "itemContentWide", "itemContentSmall", "itemContentMedium", "itemContents",
               "statusValue"}
TEXT_CLASSES = {"good": "good", "average": "average", "bad": "bad", "highlight": "highlight", "white": "b"}


class Converter:
    def __init__(self):
        self.todo = []

    def children(self, nodes, ind):
        return "".join(self.node(n, ind) for n in nodes)

    def node(self, n, ind):
        pad = "\n" + "  " * ind
        if n.kind == "text":
            text = re.sub(r"</?[a-zA-Z][\w-]*\s*$", "", n.text)  # a tag cut off at the end of the file
            return re.sub(r"\s+", " ", text).replace("<", "&lt;").replace(">", "&gt;")
        if n.kind == "raw":
            if n.name == "script":
                self.todo.append("script")
                body = n.text.replace("--", "- -")
                return f"{pad}<!-- TODO: a script; port it as tags or a <control>:\n{body}\n-->"
            return pad + n.text
        if n.kind == "mustache":
            return convert_output(n.text, self.todo)
        if n.kind == "if":
            out = ""
            for i, (cond, body) in enumerate(n.branches):
                if i == 0:
                    out += f"{pad}{{{{if {expr(cond)}}}}}"
                elif cond:
                    out += f"{pad}{{{{else if {expr(cond)}}}}}"
                else:
                    out += f"{pad}{{{{else}}}}"
                out += self.children(body, ind + 1)
            return out + f"{pad}{{{{/if}}}}"
        if n.kind == "for":
            out = f"{pad}{{{{for {for_header(n.text)}}}}}" + self.children(n.children, ind + 1)
            if n.empty:
                out += f"{pad}{{{{empty}}}}" + self.children(n.empty, ind + 1)
            return out + f"{pad}{{{{/for}}}}"
        return self.tag(n, ind)

    def label_text(self, n):
        """A label's content as attribute text, or None if it has tags or blocks."""
        parts = []
        for c in n.children:
            if c.kind == "text":
                parts.append(re.sub(r"\s+", " ", c.text))
            elif c.kind == "mustache":
                out = convert_output(c.text, [])
                if "<" in out:
                    return None
                parts.append(out)
            elif c.kind == "tag" and c.name in ("b", "i", "span"):
                inner = self.label_text(c)
                if inner is None:
                    return None
                parts.append(inner)
            else:
                return None
        return "".join(parts).strip().replace('"', "&quot;")

    def row(self, n, ind, label_node, content_nodes):
        pad = "\n" + "  " * ind
        width = next((ROW_LABELS[c] for c in label_node.classes() if c in ROW_LABELS), "30%") if label_node else None
        content = "".join(self.children(c.children, ind + 1) if c.kind == "tag" and set(c.classes()) & ROW_CONTENT
                          else self.node(c, ind + 1) for c in content_nodes)
        if label_node is None:
            return f"{pad}<row wide>{content.rstrip()}{pad}</row>"
        label = self.label_text(label_node)
        lw = "" if width == "30%" else f' labelwidth="{width}"'
        if label is None:
            # The label has tags: lay it out by hand.
            return (f"{pad}<hbox>{pad}  <vbox width=\"{width if width.endswith('%') else width}\">"
                    f"{self.children(label_node.children, ind + 2)}{pad}  </vbox>{pad}  <vbox>{content}{pad}  </vbox>{pad}</hbox>")
        return f"{pad}<row label=\"{label}\"{lw}>{content.rstrip()}{pad}</row>"

    def tag(self, n, ind):
        pad = "\n" + "  " * ind
        name = n.name
        classes = n.classes()
        style = n.attrs.get("style", "")

        if name == "#root":
            return self.children(n.children, ind)

        class_expr = re.search(r"\{\{.*?\}\}", n.attrs.get("class", ""))
        if class_expr and name in ("span", "div", "font"):
            inner = self.children(n.children, ind).strip()
            return f"<color value=\"{class_expr.group(0)}\">{inner}</color>"
        if name == "div" and ("item" in classes or "line" in classes):
            elems = [c for c in n.children if not (c.kind == "text" and not c.text.strip())]
            label = next((c for c in elems if c.kind == "tag" and set(c.classes()) & set(ROW_LABELS)), None)
            rest = [c for c in elems if c is not label]
            return self.row(n, ind, label, rest)

        if name == "div" and set(classes) & set(ROW_LABELS):
            # A label outside an item: draw it in the label colour.
            return f"<label>{self.children(n.children, ind)}</label> "

        if name == "div" and set(classes) & ROW_CONTENT:
            return self.children(n.children, ind)

        if name in ("h1", "h2", "h3", "h4", "h5", "h6"):
            h = name if name in ("h1", "h2", "h3", "h4") else "h4"
            return f"{pad}<{h}>{self.children(n.children, ind + 1).strip()}</{h}>"

        if name == "hr":
            return f"{pad}<divider/>"
        if name == "br":
            return "<br/>"

        if name in ("b", "strong"):
            return f"<b>{self.children(n.children, ind)}</b>"
        if name in ("i", "em"):
            return f"<i>{self.children(n.children, ind)}</i>"
        if name in ("u",):
            return self.children(n.children, ind)

        text_class = next((TEXT_CLASSES[c] for c in classes if c in TEXT_CLASSES), None)
        if name in ("span", "font") or (name == "div" and text_class and not n.children_has_blocks()
                                         if hasattr(n, "children_has_blocks") else False):
            inner = self.children(n.children, ind)
            color = n.attrs.get("color")
            m = re.search(r"color:\s*(\{\{.*?\}\}|[#\w]+)", style)
            if text_class:
                return f"<{text_class}>{inner}</{text_class}>"
            if color or m:
                return f"<color value=\"{color or m.group(1)}\">{inner}</color>"
            return inner

        if name == "div" and "statusDisplay" in classes or "statusDisplayRecords" in classes:
            return f"{pad}<panel>{self.children(n.children, ind + 1)}{pad}</panel>"
        if name == "div" and "notice" in classes:
            return f"{pad}<notice>{self.children(n.children, ind + 1).strip()}</notice>"
        if name == "div" and "itemGroup" in classes or "block" in classes:
            return f"{pad}<panel>{self.children(n.children, ind + 1)}{pad}</panel>"

        if name == "table":
            return self.table(n, ind)

        if name in ("ul", "ol"):
            return f"{pad}<vbox>{self.children(n.children, ind + 1)}{pad}</vbox>"
        if name == "li":
            return f"{pad}<flow>{self.children(n.children, ind + 1).strip()}</flow>"

        if name == "style":
            return ""  # vg13's CSS: the tags have their own look
        if name in ("sup", "sub", "small", "big", "nobr", "label", "abbr") or (name == "center" and not n.attrs):
            return self.children(n.children, ind)
        if name in ("td", "th"):
            inner = self.children(n.children, ind + 1).strip()
            return f"{pad}<flow>{'<b>' + inner + '</b>' if name == 'th' else inner}</flow>"
        if name in ("tr", "thead", "tbody", "tfoot"):
            return self.children(n.children, ind)

        if name == "a":
            return self.children(n.children, ind)

        if name == "img":
            self.todo.append("img")
            return f"<!-- TODO: image {html.escape(n.attrs.get('src', ''))} -->"

        if name in ("div", "p", "center", "section"):
            if re.search(r"float\s*:", style):
                # A float sits beside what follows: unwrap it into the flow.
                w = re.search(r"width\s*:\s*(\d+)px", style)
                inner = self.children(n.children, ind)
                return f"{inner.strip()} " if not w else f"<flow width=\"{w.group(1)}\">{inner.strip()}</flow>"
            if "hidden" in classes:
                return ""
            if text_class:
                return f"{pad}<flow><{text_class}>{self.children(n.children, ind + 1).strip()}</{text_class}></flow>"
            inner = self.children(n.children, ind + 1)
            if not inner.strip():
                return f"{pad}<br/>" if "clear" in style or "clearBoth" in classes else ""
            return f"{pad}<vbox>{inner}{pad}</vbox>"

        self.todo.append(f"<{name}>")
        return f"<!-- TODO: <{name}> -->{self.children(n.children, ind)}"

    def table(self, n, ind):
        pad = "\n" + "  " * ind
        rows = []

        def collect(node):
            for c in node.children:
                if c.kind == "tag" and c.name == "tr":
                    rows.append(c)
                elif c.kind == "tag" and c.name in ("thead", "tbody", "tfoot"):
                    collect(c)
                elif c.kind in ("if", "for"):
                    rows.append(c)
        collect(n)
        cells = [len([c for c in r.children if c.kind == "tag" and c.name in ("td", "th")]) for r in rows if r.kind == "tag"]
        count = max(cells) if cells else 1
        out = f"{pad}<columns count=\"{count}\">"
        for r in rows:
            out += self.table_row(r, ind + 1)
        return out + f"{pad}</columns>"

    def table_row(self, r, ind):
        pad = "\n" + "  " * ind
        if r.kind != "tag":
            # A block around rows: convert its rows as cells.
            sub = Node(r.kind, r.name, r.attrs, r.text)
            sub.branches = [(c, [x for x in b]) for c, b in r.branches]
            sub.children = r.children
            sub.empty = r.empty
            saved = self.node

            def cell_node(n2, i2, saved=saved):
                if n2.kind == "tag" and n2.name == "tr":
                    return self.table_row(n2, i2)
                return saved(n2, i2)
            self.node = cell_node
            try:
                return saved(sub, ind)
            finally:
                self.node = saved
        out = ""
        for c in r.children:
            if c.kind == "tag" and c.name in ("td", "th"):
                inner = self.children(c.children, ind + 1).strip()
                if c.name == "th":
                    inner = f"<b>{inner}</b>"
                out += f"{pad}<flow>{inner}</flow>"
            elif c.kind in ("if", "for", "mustache"):
                out += self.node(c, ind)
        return out


def convert_html(fragment, todo):
    """An HTML string from a JS literal (a ternary branch, say), converted inline."""
    conv = Converter()
    out = conv.node(parse(fragment), 0)
    todo.extend(conv.todo)
    return re.sub(r"\s*\n\s*", " ", out).strip()


def tidy(text):
    lines = [l.rstrip() for l in text.split("\n")]
    out = []
    for l in lines:
        if not l.strip() and (not out or not out[-1].strip()):
            continue
        out.append(l)
    return "\n".join(out).strip() + "\n"


def convert(src, name=""):
    conv = Converter()
    tree = parse(src, conv.todo)
    body = tidy(conv.node(tree, 0))
    header = f"<!-- Converted from vg13's nano/templates/{name} by Tools/_VG/nano/convert_tmpl.py. -->\n" if name else ""
    return header + body, conv.todo


def main():
    if len(sys.argv) >= 2 and sys.argv[1] == "--batch":
        src_dir, out_dir = Path(sys.argv[2]), Path(sys.argv[3])
        out_dir.mkdir(parents=True, exist_ok=True)
        total_links = 0
        report = []
        for f in sorted(src_dir.glob("*.tmpl")):
            src = f.read_text(encoding="utf-8", errors="replace")
            out, todo = convert(src, f.name)
            (out_dir / (f.stem + ".nano")).write_text(out, encoding="utf-8")
            links = len(re.findall(r"helper\.link", src))
            total_links += links
            report.append((f.name, links, len(todo), todo))
        clean = sum(1 for r in report if r[2] == 0)
        print(f"{len(report)} templates, {clean} with nothing left to do, {total_links} links converted")
        for name, links, n, todo in report:
            if n:
                summary = ", ".join(sorted(set(t if len(t) < 40 else t[:40] + "..." for t in todo)))
                print(f"  {name}: {n} TODO ({summary})")
        return
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    src = Path(sys.argv[1])
    out, todo = convert(src.read_text(encoding="utf-8", errors="replace"), src.name)
    if len(sys.argv) > 2:
        Path(sys.argv[2]).write_text(out, encoding="utf-8")
        print(f"{sys.argv[2]}: {len(todo)} TODO")
    else:
        sys.stdout.write(out)


if __name__ == "__main__":
    main()
