using System.Globalization;
using System.Linq;
using System.Text;

namespace Content.Shared._VG.NanoUI.Templates;

/// <summary>
/// An evaluated template: tags with their attribute values worked out and blocks expanded, ready to
/// draw. Text nodes have <see cref="Tag"/> <c>#text</c>.
/// </summary>
public sealed class NanoNode
{
    public const string TextTag = "#text";

    public string Tag = TextTag;
    public string Text = string.Empty;
    public Dictionary<string, VgNanoValue> Attrs = new();
    public List<NanoNode> Children = new();
    public int Line;

    public bool IsText => Tag == TextTag;

    public VgNanoValue Attr(string name) => Attrs.TryGetValue(name, out var v) ? v : VgNanoValue.Null;

    public bool Has(string name) => Attrs.ContainsKey(name);

    public string AttrText(string name, string fallback = "") =>
        Attrs.TryGetValue(name, out var v) && !v.IsNull ? v.AsText() : fallback;

    public double AttrNumber(string name, double fallback) =>
        Attrs.TryGetValue(name, out var v) && !v.IsNull && !double.IsNaN(v.AsNumber()) ? v.AsNumber() : fallback;

    /// <summary>A flag attribute: present without a value, or a true value.</summary>
    public bool AttrFlag(string name, bool fallback = false)
    {
        return Attrs.TryGetValue(name, out var v) ? Flag(v) : fallback;
    }

    /// <summary>Attribute text "false", "0" or "no" is false, other text (even empty) true; other values by truthiness.</summary>
    public static bool Flag(VgNanoValue v)
    {
        if (v.Kind == VgNanoKind.Text)
            return v.Text is not ("false" or "0" or "no");
        return v.Truthy;
    }

    /// <summary>All text inside, without tags.</summary>
    public string InnerText()
    {
        if (IsText)
            return Text;
        var sb = new StringBuilder();
        foreach (var c in Children)
        {
            sb.Append(c.InnerText());
        }
        return sb.ToString();
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        Write(sb);
        return sb.ToString();
    }

    private void Write(StringBuilder sb)
    {
        if (IsText)
        {
            sb.Append(Text);
            return;
        }
        sb.Append('<').Append(Tag);
        foreach (var (k, v) in Attrs.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            sb.Append(' ').Append(k).Append("=\"").Append(v.AsText()).Append('"');
        }
        if (Children.Count == 0)
        {
            sb.Append("/>");
            return;
        }
        sb.Append('>');
        foreach (var c in Children)
        {
            c.Write(sb);
        }
        sb.Append("</").Append(Tag).Append('>');
    }
}

/// <summary>A parsed template file. Parse once, evaluate with each data update.</summary>
public sealed class NanoTemplate
{
    /// <summary>Tags that never have children, so need no closing tag.</summary>
    public static readonly HashSet<string> VoidTags = new()
    {
        "br", "hr", "divider", "space", "icon", "sprite", "include", "children", "input", "number", "toggle",
        "select", "img",
    };

    public readonly string Name;
    internal readonly List<TNode> Nodes;
    internal readonly Dictionary<string, DefineNode> Defines;

    private NanoTemplate(string name, List<TNode> nodes, Dictionary<string, DefineNode> defines)
    {
        Name = name;
        Nodes = nodes;
        Defines = defines;
    }

    public static NanoTemplate Parse(string text, string name = "")
    {
        return new MarkupParser(text, name).Parse();
    }

    /// <summary>Evaluates the template into tags to draw.</summary>
    public List<NanoNode> Evaluate(VgNanoValue data, NanoContext context)
    {
        var eval = new Evaluator(context);
        eval.AddDefines(this);
        var scope = new NanoScope(data, context);
        var result = new List<NanoNode>();
        eval.EvalNodes(Nodes, scope, result, 0);
        return result;
    }

    // --- Template tree ---

    internal abstract class TNode
    {
        public int Line;
    }

    internal sealed class TText : TNode
    {
        public string Text = string.Empty;
    }

    internal sealed class TExpr : TNode
    {
        public NanoExpr Expr = default!;
    }

    internal sealed class TElement : TNode
    {
        public string Tag = string.Empty;
        public List<(string Name, AttrValue Value)> Attrs = new();
        public List<TNode> Children = new();
    }

    internal sealed class TIf : TNode
    {
        public List<(NanoExpr? Cond, List<TNode> Body)> Branches = new();
    }

    internal sealed class TFor : TNode
    {
        public string Var = "value";
        public string IndexVar = "index";
        public NanoExpr List = default!;
        public List<TNode> Body = new();
        public List<TNode> Empty = new();
        public bool InEmpty;
    }

    internal sealed class DefineNode
    {
        public string Name = string.Empty;
        public string[] Params = Array.Empty<string>();
        public List<TNode> Body = new();
    }

    /// <summary>An attribute value: text with <c>{{expr}}</c> parts, or one expression (keeps its type).</summary>
    internal sealed class AttrValue
    {
        public readonly List<object> Parts = new(); // string or NanoExpr

        public VgNanoValue Eval(NanoScope scope)
        {
            if (Parts.Count == 0)
                return VgNanoValue.EmptyText;
            if (Parts.Count == 1)
                return Parts[0] is NanoExpr e ? e.Eval(scope) : VgNanoValue.Of((string) Parts[0]);
            var sb = new StringBuilder();
            foreach (var p in Parts)
            {
                sb.Append(p is NanoExpr e ? e.Eval(scope).AsText() : (string) p);
            }
            return VgNanoValue.Of(sb.ToString());
        }

        public string Literal => string.Concat(Parts.OfType<string>());
    }

    // --- Parsing ---

    private sealed class MarkupParser(string src, string name)
    {
        private int _pos;
        private int _line = 1;
        private readonly Dictionary<string, DefineNode> _defines = new();

        private sealed class Frame
        {
            public TNode? Node; // null for the root
            public List<TNode> Children = new();
        }

        private readonly Stack<Frame> _stack = new();

        public NanoTemplate Parse()
        {
            _stack.Push(new Frame());

            var text = new StringBuilder();
            var textLine = 1;
            while (_pos < src.Length)
            {
                if (At("{{"))
                {
                    FlushText(text, textLine);
                    ParseMustache();
                    textLine = _line;
                    continue;
                }
                if (At("<!--"))
                {
                    FlushText(text, textLine);
                    var end = src.IndexOf("-->", _pos + 4, StringComparison.Ordinal);
                    var stop = end < 0 ? src.Length : end + 3;
                    Advance(stop - _pos);
                    textLine = _line;
                    continue;
                }
                if (src[_pos] == '<' && _pos + 1 < src.Length && (char.IsLetter(src[_pos + 1]) || src[_pos + 1] == '/'))
                {
                    FlushText(text, textLine);
                    ParseTag();
                    textLine = _line;
                    continue;
                }
                if (src[_pos] == '&' && TryEntity(out var entity, out var len))
                {
                    text.Append(entity);
                    Advance(len);
                    continue;
                }
                text.Append(src[_pos]);
                Advance(1);
            }
            FlushText(text, textLine);

            if (_stack.Count > 1)
            {
                var open = _stack.Peek().Node!;
                throw new NanoTemplateException($"{Describe(open)} is never closed", open.Line);
            }

            return new NanoTemplate(name, _stack.Pop().Children, _defines);
        }

        private static string Describe(TNode node) => node switch
        {
            TElement e => $"<{e.Tag}>",
            TIf => "{{if}}",
            TFor => "{{for}}",
            _ => "a block",
        };

        private bool At(string s) => string.CompareOrdinal(src, _pos, s, 0, s.Length) == 0;

        private void Advance(int n)
        {
            for (var i = 0; i < n && _pos < src.Length; i++)
            {
                if (src[_pos] == '\n')
                    _line++;
                _pos++;
            }
        }

        private void FlushText(StringBuilder text, int line)
        {
            if (text.Length == 0)
                return;
            var collapsed = CollapseWhitespace(text.ToString());
            text.Clear();
            if (collapsed.Length == 0)
                return;
            Add(new TText { Text = collapsed, Line = line });
        }

        private void Add(TNode node)
        {
            var top = _stack.Peek();
            switch (top.Node)
            {
                case TIf iff:
                    iff.Branches[^1].Body.Add(node);
                    break;
                case TFor tfor:
                    (tfor.InEmpty ? tfor.Empty : tfor.Body).Add(node);
                    break;
                case TElement element:
                    element.Children.Add(node);
                    break;
                default:
                    top.Children.Add(node);
                    break;
            }
        }

        private bool TryEntity(out string value, out int length)
        {
            value = string.Empty;
            length = 0;
            var end = src.IndexOf(';', _pos);
            if (end < 0 || end - _pos > 10)
                return false;
            var body = src.Substring(_pos + 1, end - _pos - 1);
            length = end - _pos + 1;
            switch (body)
            {
                case "nbsp":
                    value = " ";
                    return true;
                case "amp":
                    value = "&";
                    return true;
                case "lt":
                    value = "<";
                    return true;
                case "gt":
                    value = ">";
                    return true;
                case "quot":
                    value = "\"";
                    return true;
                case "apos":
                    value = "'";
                    return true;
            }
            if (body.StartsWith('#'))
            {
                var hex = body.StartsWith("#x", StringComparison.OrdinalIgnoreCase);
                if (int.TryParse(hex ? body[2..] : body[1..], hex ? NumberStyles.HexNumber : NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out var code) && code is > 0 and < 0x110000)
                {
                    value = char.ConvertFromUtf32(code);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Reads from after <c>{{</c> to the matching <c>}}</c>, minding strings and braces.</summary>
        private string ReadMustacheBody()
        {
            var startLine = _line;
            Advance(2);
            var sb = new StringBuilder();
            var depth = 0;
            char quote = '\0';
            while (true)
            {
                if (_pos >= src.Length)
                    throw new NanoTemplateException("'{{' is never closed with '}}'", startLine);
                var c = src[_pos];
                if (quote != '\0')
                {
                    if (c == '\\' && _pos + 1 < src.Length)
                    {
                        sb.Append(c).Append(src[_pos + 1]);
                        Advance(2);
                        continue;
                    }
                    if (c == quote)
                        quote = '\0';
                }
                else if (c is '\'' or '"')
                {
                    quote = c;
                }
                else if (c == '{')
                {
                    depth++;
                }
                else if (c == '}')
                {
                    if (depth > 0)
                    {
                        depth--;
                    }
                    else if (At("}}"))
                    {
                        Advance(2);
                        return sb.ToString().Trim();
                    }
                }
                sb.Append(c);
                Advance(1);
            }
        }

        private void ParseMustache()
        {
            var line = _line;
            var body = ReadMustacheBody();

            if (body.StartsWith("if ") || body.StartsWith("if("))
            {
                var node = new TIf { Line = line };
                node.Branches.Add((NanoExpr.Parse(body[2..], line), new List<TNode>()));
                Add(node);
                _stack.Push(new Frame { Node = node });
                return;
            }

            if (body.StartsWith("else if ") || body.StartsWith("else if("))
            {
                if (_stack.Peek().Node is not TIf iff)
                    throw new NanoTemplateException("{{else if}} outside an {{if}}", line);
                iff.Branches.Add((NanoExpr.Parse(body[7..], line), new List<TNode>()));
                return;
            }

            if (body == "else")
            {
                switch (_stack.Peek().Node)
                {
                    case TIf iff:
                        iff.Branches.Add((null, new List<TNode>()));
                        return;
                    case TFor tfor:
                        tfor.InEmpty = true;
                        return;
                    default:
                        throw new NanoTemplateException("{{else}} outside an {{if}}", line);
                }
            }

            if (body == "/if")
            {
                if (_stack.Peek().Node is not TIf)
                    throw new NanoTemplateException($"{{{{/if}}}} doesn't close {Open()}", line);
                _stack.Pop();
                return;
            }

            if (body.StartsWith("for ") || body.StartsWith("for("))
            {
                var node = new TFor { Line = line };
                if (TrySplitForIn(body, out var var, out var indexVar, out var listText))
                {
                    node.Var = var;
                    node.IndexVar = indexVar ?? "index";
                    node.List = NanoExpr.Parse(listText, line);
                }
                else
                {
                    node.List = NanoExpr.Parse(body[3..], line);
                }
                Add(node);
                _stack.Push(new Frame { Node = node });
                return;
            }

            if (body == "empty")
            {
                if (_stack.Peek().Node is not TFor tfor)
                    throw new NanoTemplateException("{{empty}} outside a {{for}}", line);
                tfor.InEmpty = true;
                return;
            }

            if (body == "/for")
            {
                if (_stack.Peek().Node is not TFor)
                    throw new NanoTemplateException($"{{{{/for}}}} doesn't close {Open()}", line);
                _stack.Pop();
                return;
            }

            // vg13's {{:expr}} and {{>expr}} both just print here.
            if (body.StartsWith(':') || body.StartsWith('>'))
                body = body[1..];

            Add(new TExpr { Expr = NanoExpr.Parse(body, line), Line = line });
        }

        /// <summary>Splits <c>for name in expr</c> or <c>for name, index in expr</c>.</summary>
        private static bool TrySplitForIn(string body, out string var, out string? indexVar, out string list)
        {
            var = list = string.Empty;
            indexVar = null;
            var rest = body[3..].TrimStart();
            if (!TryIdent(ref rest, out var))
                return false;
            if (rest.StartsWith(','))
            {
                rest = rest[1..].TrimStart();
                if (!TryIdent(ref rest, out var idx))
                    return false;
                indexVar = idx;
            }
            if (!rest.StartsWith("in") || rest.Length < 3 || !char.IsWhiteSpace(rest[2]))
                return false;
            list = rest[2..];
            return true;
        }

        private static bool TryIdent(ref string rest, out string ident)
        {
            ident = string.Empty;
            var i = 0;
            while (i < rest.Length && (char.IsLetterOrDigit(rest[i]) || rest[i] is '_' or '$'))
            {
                i++;
            }
            if (i == 0 || char.IsDigit(rest[0]) || i == rest.Length || !(char.IsWhiteSpace(rest[i]) || rest[i] == ','))
                return false;
            ident = rest[..i];
            rest = rest[i..].TrimStart();
            return true;
        }

        private static string CollapseWhitespace(string text)
        {
            var sb = new StringBuilder(text.Length);
            var space = false;
            foreach (var c in text)
            {
                // A non-breaking space stays as it is.
                if (char.IsWhiteSpace(c) && c != ' ')
                {
                    if (!space)
                        sb.Append(' ');
                    space = true;
                    continue;
                }
                space = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        private string Open()
        {
            var node = _stack.Peek().Node;
            return node == null ? "anything" : $"{Describe(node)} from line {node.Line}";
        }

        private void SkipSpace()
        {
            while (_pos < src.Length && char.IsWhiteSpace(src[_pos]))
            {
                Advance(1);
            }
        }

        private string ReadName()
        {
            var start = _pos;
            while (_pos < src.Length && (char.IsLetterOrDigit(src[_pos]) || src[_pos] is '-' or '_' or ':' or '.'))
            {
                Advance(1);
            }
            return src[start.._pos];
        }

        private void ParseTag()
        {
            var line = _line;
            Advance(1); // <
            if (src[_pos] == '/')
            {
                Advance(1);
                var closeName = ReadName().ToLowerInvariant();
                SkipSpace();
                if (_pos < src.Length && src[_pos] == '>')
                    Advance(1);
                Close(closeName, line);
                return;
            }

            var tag = ReadName().ToLowerInvariant();
            var element = new TElement { Tag = tag, Line = line };
            var selfClosing = false;
            while (true)
            {
                SkipSpace();
                if (_pos >= src.Length)
                    throw new NanoTemplateException($"<{tag}> is never finished with '>'", line);
                if (src[_pos] == '>')
                {
                    Advance(1);
                    break;
                }
                if (At("/>"))
                {
                    Advance(2);
                    selfClosing = true;
                    break;
                }

                var attrName = ReadName().ToLowerInvariant();
                if (attrName.Length == 0)
                    throw new NanoTemplateException($"unexpected '{src[_pos]}' in <{tag}>", _line);
                SkipSpace();
                var value = new AttrValue();
                if (_pos < src.Length && src[_pos] == '=')
                {
                    Advance(1);
                    SkipSpace();
                    value = ReadAttrValue(tag);
                }
                element.Attrs.Add((attrName, value));
            }

            if (tag == "define")
            {
                if (selfClosing)
                    throw new NanoTemplateException("<define> needs a body", line);
                _stack.Push(new Frame { Node = element });
                return;
            }

            Add(element);
            if (!selfClosing && !VoidTags.Contains(tag))
                _stack.Push(new Frame { Node = element });
        }

        private AttrValue ReadAttrValue(string tag)
        {
            var value = new AttrValue();
            var literal = new StringBuilder();
            char quote = '\0';
            if (src[_pos] is '"' or '\'')
            {
                quote = src[_pos];
                Advance(1);
            }

            while (true)
            {
                if (_pos >= src.Length)
                    throw new NanoTemplateException($"an attribute of <{tag}> is never closed", _line);
                var c = src[_pos];
                if (quote != '\0' ? c == quote : char.IsWhiteSpace(c) || c == '>' || At("/>"))
                {
                    if (quote != '\0')
                        Advance(1);
                    break;
                }
                if (At("{{"))
                {
                    if (literal.Length > 0)
                    {
                        value.Parts.Add(literal.ToString());
                        literal.Clear();
                    }
                    var line = _line;
                    value.Parts.Add(NanoExpr.Parse(StripVgPrefix(ReadMustacheBody()), line));
                    continue;
                }
                if (c == '&' && TryEntity(out var entity, out var len))
                {
                    literal.Append(entity);
                    Advance(len);
                    continue;
                }
                literal.Append(c);
                Advance(1);
            }

            if (literal.Length > 0 || value.Parts.Count == 0)
                value.Parts.Add(literal.ToString());
            return value;
        }

        private static string StripVgPrefix(string body) =>
            body.StartsWith(':') || body.StartsWith('>') ? body[1..] : body;

        private void Close(string tag, int line)
        {
            var top = _stack.Peek();
            if (top.Node is not TElement element || element.Tag != tag)
                throw new NanoTemplateException($"</{tag}> doesn't close {Open()}", line);

            _stack.Pop();
            if (tag != "define")
                return;

            var defName = element.Attrs.FirstOrDefault(a => a.Name == "name").Value?.Literal.ToLowerInvariant();
            if (string.IsNullOrEmpty(defName))
                throw new NanoTemplateException("<define> needs a name", element.Line);
            var paramText = element.Attrs.FirstOrDefault(a => a.Name == "params").Value?.Literal ?? string.Empty;
            _defines[defName] = new DefineNode
            {
                Name = defName,
                Params = paramText.Split(' ', StringSplitOptions.RemoveEmptyEntries),
                Body = element.Children,
            };
        }
    }

    // --- Evaluation ---

    private sealed class Evaluator(NanoContext context)
    {
        private const int MaxDepth = 32;
        private readonly Dictionary<string, DefineNode> _defines = new();
        private readonly HashSet<string> _included = new();

        public void AddDefines(NanoTemplate template)
        {
            foreach (var (k, v) in template.Defines)
            {
                _defines.TryAdd(k, v);
            }
        }

        public void EvalNodes(List<TNode> nodes, NanoScope scope, List<NanoNode> output, int depth)
        {
            if (depth > MaxDepth)
            {
                context.Error("templates nest too deeply (an include or define calls itself?)");
                return;
            }

            foreach (var node in nodes)
            {
                switch (node)
                {
                    case TText text:
                        AddText(output, text.Text, text.Line);
                        break;
                    case TExpr expr:
                        AddText(output, expr.Expr.Eval(scope).AsText(), expr.Line);
                        break;
                    case TIf iff:
                        foreach (var (cond, body) in iff.Branches)
                        {
                            if (cond != null && !cond.Eval(scope).Truthy)
                                continue;
                            EvalNodes(body, scope, output, depth + 1);
                            break;
                        }
                        break;
                    case TFor tfor:
                        EvalFor(tfor, scope, output, depth);
                        break;
                    case TElement element:
                        EvalElement(element, scope, output, depth);
                        break;
                }
            }
        }

        private static void AddText(List<NanoNode> output, string text, int line)
        {
            if (text.Length == 0)
                return;
            if (output.Count > 0 && output[^1].IsText)
            {
                output[^1].Text += text;
                return;
            }
            output.Add(new NanoNode { Text = text, Line = line });
        }

        private void EvalFor(TFor tfor, NanoScope scope, List<NanoNode> output, int depth)
        {
            var list = tfor.List.Eval(scope);
            var any = false;
            if (list.Kind == VgNanoKind.List)
            {
                for (var i = 0; i < list.Items!.Count; i++)
                {
                    any = true;
                    var vars = new Dictionary<string, VgNanoValue>
                    {
                        [tfor.IndexVar] = VgNanoValue.Of(i),
                        [tfor.Var] = list.Items[i],
                    };
                    EvalNodes(tfor.Body, scope.With(vars), output, depth + 1);
                }
            }
            else if (list.Kind == VgNanoKind.Map)
            {
                var i = 0;
                foreach (var (key, value) in list.Fields!)
                {
                    any = true;
                    var vars = new Dictionary<string, VgNanoValue>
                    {
                        [tfor.Var] = value,
                        ["key"] = VgNanoValue.Of(key),
                        [tfor.IndexVar] = VgNanoValue.Of(i++),
                    };
                    EvalNodes(tfor.Body, scope.With(vars), output, depth + 1);
                }
            }

            if (!any)
                EvalNodes(tfor.Empty, scope, output, depth + 1);
        }

        private void EvalElement(TElement element, NanoScope scope, List<NanoNode> output, int depth)
        {
            var attrs = new Dictionary<string, VgNanoValue>();
            foreach (var (name, value) in element.Attrs)
            {
                attrs[name] = value.Eval(scope);
            }

            if (attrs.TryGetValue("visible", out var visible) && !NanoNode.Flag(visible))
                return;

            switch (element.Tag)
            {
                case "include":
                    EvalInclude(attrs, element.Line, scope, output, depth);
                    return;
                case "children":
                    if (scope.Lookup("$children") is { Kind: VgNanoKind.Number } handle
                        && _callerChildren.TryGetValue((int) handle.Number, out var caller))
                    {
                        output.AddRange(caller);
                    }
                    return;
            }

            if (_defines.TryGetValue(element.Tag, out var define))
            {
                EvalDefine(define, element, attrs, scope, output, depth);
                return;
            }

            var node = new NanoNode { Tag = element.Tag, Attrs = attrs, Line = element.Line };
            EvalNodes(element.Children, scope, node.Children, depth + 1);
            output.Add(node);
        }

        private readonly Dictionary<int, List<NanoNode>> _callerChildren = new();

        private void EvalDefine(DefineNode define, TElement call, Dictionary<string, VgNanoValue> attrs, NanoScope scope,
            List<NanoNode> output, int depth)
        {
            var children = new List<NanoNode>();
            EvalNodes(call.Children, scope, children, depth + 1);
            var handle = _callerChildren.Count;
            _callerChildren[handle] = children;

            var vars = new Dictionary<string, VgNanoValue>(attrs);
            foreach (var p in define.Params)
            {
                vars.TryAdd(p, VgNanoValue.Null);
            }
            vars["$children"] = VgNanoValue.Of(handle);
            EvalNodes(define.Body, scope.With(vars), output, depth + 1);
        }

        private void EvalInclude(Dictionary<string, VgNanoValue> attrs, int line, NanoScope scope, List<NanoNode> output, int depth)
        {
            var name = attrs.TryGetValue("template", out var t) ? t.AsText() : string.Empty;
            var template = context.Resolve?.Invoke(name);
            if (template == null)
            {
                context.Error($"line {line}: no template '{name}' to include");
                return;
            }
            if (_included.Add(name))
                AddDefines(template);
            EvalNodes(template.Nodes, scope, output, depth + 1);
        }
    }
}
