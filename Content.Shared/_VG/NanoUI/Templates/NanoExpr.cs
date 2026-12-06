using System.Globalization;
using System.Linq;
using System.Text;

namespace Content.Shared._VG.NanoUI.Templates;

public sealed class NanoTemplateException(string message, int line) : Exception(line > 0 ? $"line {line}: {message}" : message)
{
    public int Line = line;
}

/// <summary>
/// Where names in a template expression are looked up: loop variables and tag parameters (innermost
/// first), then the data's fields.
/// </summary>
public sealed class NanoScope
{
    public readonly NanoScope? Parent;
    private readonly Dictionary<string, VgNanoValue>? _vars;

    /// <summary>The root data; <c>data.x</c> or plain <c>x</c>.</summary>
    public readonly VgNanoValue Data;

    public readonly NanoContext Context;

    public NanoScope(VgNanoValue data, NanoContext context)
    {
        Data = data;
        Context = context;
    }

    private NanoScope(NanoScope parent, Dictionary<string, VgNanoValue> vars)
    {
        Parent = parent;
        _vars = vars;
        Data = parent.Data;
        Context = parent.Context;
    }

    public NanoScope With(Dictionary<string, VgNanoValue> vars) => new(this, vars);

    public VgNanoValue Lookup(string name)
    {
        for (var s = this; s != null; s = s.Parent)
        {
            if (s._vars != null && s._vars.TryGetValue(name, out var v))
                return v;
        }

        switch (name)
        {
            case "data":
                return Data;
            case "ui":
                return Context.Ui;
            case "local":
                return VgNanoValue.Map(Context.Locals);
        }

        return Data.Get(name);
    }
}

/// <summary>What a template is evaluated with besides its data.</summary>
public sealed class NanoContext
{
    /// <summary><c>ui.status</c>, <c>ui.title</c>, <c>ui.user</c>.</summary>
    public VgNanoValue Ui = VgNanoValue.Map(new Dictionary<string, VgNanoValue>());

    /// <summary>Client-side state (<c>local.x</c>).</summary>
    public Dictionary<string, VgNanoValue> Locals = new();

    /// <summary>Loads another template for <c>&lt;include&gt;</c>; null if it doesn't exist.</summary>
    public Func<string, NanoTemplate?>? Resolve;

    /// <summary>Problems found while evaluating (unknown functions, missing includes).</summary>
    public readonly List<string> Errors = new();

    public void Error(string message)
    {
        if (Errors.Count < 20 && !Errors.Contains(message))
            Errors.Add(message);
    }
}

public abstract class NanoExpr
{
    public abstract VgNanoValue Eval(NanoScope scope);

    public static NanoExpr Parse(string text, int line = 0)
    {
        return new NanoExprParser(text, line).ParseAll();
    }
}

internal sealed class LiteralExpr(VgNanoValue value) : NanoExpr
{
    public readonly VgNanoValue Value = value;
    public override VgNanoValue Eval(NanoScope scope) => Value;
}

internal sealed class NameExpr(string name) : NanoExpr
{
    public readonly string Name = name;
    public override VgNanoValue Eval(NanoScope scope) => scope.Lookup(Name);
}

internal sealed class MemberExpr(NanoExpr target, string member) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope) => target.Eval(scope).Get(member);
}

internal sealed class IndexExpr(NanoExpr target, NanoExpr index) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope) => target.Eval(scope).Index(index.Eval(scope));
}

internal sealed class ListExpr(List<NanoExpr> items) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope) => VgNanoValue.List(items.Select(i => i.Eval(scope)));
}

internal sealed class MapExpr(List<(string Key, NanoExpr Value)> fields) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope)
    {
        var map = new Dictionary<string, VgNanoValue>();
        foreach (var (k, v) in fields)
        {
            map[k] = v.Eval(scope);
        }
        return VgNanoValue.Map(map);
    }
}

internal sealed class CallExpr(string name, List<NanoExpr> args, int line) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope)
    {
        if (!NanoFunctions.All.TryGetValue(name, out var fn))
        {
            scope.Context.Error($"line {line}: unknown function '{name}'");
            return VgNanoValue.Null;
        }

        var values = new VgNanoValue[args.Count];
        for (var i = 0; i < args.Count; i++)
        {
            values[i] = args[i].Eval(scope);
        }
        return fn(values);
    }
}

internal sealed class UnaryExpr(string op, NanoExpr operand) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope)
    {
        var v = operand.Eval(scope);
        return op switch
        {
            "!" => VgNanoValue.Of(!v.Truthy),
            "-" => VgNanoValue.Of(-v.AsNumber()),
            _ => VgNanoValue.Of(v.AsNumber()),
        };
    }
}

internal sealed class TernaryExpr(NanoExpr cond, NanoExpr a, NanoExpr b) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope) => cond.Eval(scope).Truthy ? a.Eval(scope) : b.Eval(scope);
}

internal sealed class BinaryExpr(string op, NanoExpr left, NanoExpr right) : NanoExpr
{
    public override VgNanoValue Eval(NanoScope scope)
    {
        var l = left.Eval(scope);
        switch (op)
        {
            case "&&":
                return l.Truthy ? right.Eval(scope) : l;
            case "||":
                return l.Truthy ? l : right.Eval(scope);
            case "??":
                return l.IsNull ? right.Eval(scope) : l;
        }

        var r = right.Eval(scope);
        return op switch
        {
            "+" => Add(l, r),
            "-" => VgNanoValue.Of(l.AsNumber() - r.AsNumber()),
            "*" => VgNanoValue.Of(l.AsNumber() * r.AsNumber()),
            "/" => VgNanoValue.Of(l.AsNumber() / r.AsNumber()),
            "%" => VgNanoValue.Of(l.AsNumber() % r.AsNumber()),
            "&" => VgNanoValue.Of((double) ((long) l.AsNumber() & (long) r.AsNumber())),
            "==" => VgNanoValue.Of(NanoOps.LooseEquals(l, r)),
            "!=" => VgNanoValue.Of(!NanoOps.LooseEquals(l, r)),
            "===" => VgNanoValue.Of(NanoOps.StrictEquals(l, r)),
            "!==" => VgNanoValue.Of(!NanoOps.StrictEquals(l, r)),
            "<" => VgNanoValue.Of(NanoOps.Compare(l, r) is { } c1 && c1 < 0),
            ">" => VgNanoValue.Of(NanoOps.Compare(l, r) is { } c2 && c2 > 0),
            "<=" => VgNanoValue.Of(NanoOps.Compare(l, r) is { } c3 && c3 <= 0),
            ">=" => VgNanoValue.Of(NanoOps.Compare(l, r) is { } c4 && c4 >= 0),
            _ => VgNanoValue.Null,
        };
    }

    private static VgNanoValue Add(VgNanoValue l, VgNanoValue r)
    {
        if (l.Kind is VgNanoKind.Text or VgNanoKind.List or VgNanoKind.Map
            || r.Kind is VgNanoKind.Text or VgNanoKind.List or VgNanoKind.Map)
            return VgNanoValue.Of(l.AsText() + r.AsText());
        return VgNanoValue.Of(l.AsNumber() + r.AsNumber());
    }
}

public static class NanoOps
{
    public static bool LooseEquals(VgNanoValue l, VgNanoValue r)
    {
        if (l.IsNull || r.IsNull)
            return l.IsNull && r.IsNull;
        if (l.Kind == r.Kind)
            return l.DeepEquals(r);
        if (l.Kind is VgNanoKind.List or VgNanoKind.Map or VgNanoKind.Entity
            || r.Kind is VgNanoKind.List or VgNanoKind.Map or VgNanoKind.Entity)
            return false;
        // Bool, number and text compare as numbers, as JavaScript does.
        return l.AsNumber() == r.AsNumber();
    }

    public static bool StrictEquals(VgNanoValue l, VgNanoValue r)
    {
        return l.Kind == r.Kind && l.DeepEquals(r);
    }

    /// <summary>Text compares as text when both sides are text; otherwise as numbers. Null if unordered (NaN).</summary>
    public static int? Compare(VgNanoValue l, VgNanoValue r)
    {
        if (l.Kind == VgNanoKind.Text && r.Kind == VgNanoKind.Text)
            return string.CompareOrdinal(l.Text, r.Text);
        var a = l.AsNumber();
        var b = r.AsNumber();
        if (double.IsNaN(a) || double.IsNaN(b))
            return null;
        return a.CompareTo(b);
    }
}

internal sealed class NanoExprParser
{
    private enum Tok
    {
        Number,
        String,
        Ident,
        Punct,
        End,
    }

    private static readonly string[] Puncts =
    {
        "===", "!==", "==", "!=", "<=", ">=", "&&", "||", "??",
        "(", ")", "[", "]", "{", "}", ",", ".", ":", "?", "!", "+", "-", "*", "/", "%", "<", ">", "|", "&",
    };

    private static readonly Dictionary<string, int> BinaryPrecedence = new()
    {
        ["??"] = 3,
        ["||"] = 4,
        ["&&"] = 5,
        ["&"] = 6, // bitwise, for vg13 flag checks (`checks & 1`); `|` is the pipe
        ["=="] = 7, ["!="] = 7, ["==="] = 7, ["!=="] = 7,
        ["<"] = 8, [">"] = 8, ["<="] = 8, [">="] = 8,
        ["+"] = 9, ["-"] = 9,
        ["*"] = 10, ["/"] = 10, ["%"] = 10,
    };

    private readonly string _src;
    private readonly int _line;
    private int _pos;
    private Tok _tok;
    private string _text = string.Empty;
    private double _number;

    public NanoExprParser(string src, int line)
    {
        _src = src;
        _line = line;
        Next();
    }

    public NanoExpr ParseAll()
    {
        var expr = ParsePipe();
        if (_tok != Tok.End)
            throw Error($"unexpected '{_text}'");
        return expr;
    }

    private NanoTemplateException Error(string message) => new($"{message} in '{_src.Trim()}'", _line);

    private void Next()
    {
        while (_pos < _src.Length && char.IsWhiteSpace(_src[_pos]))
        {
            _pos++;
        }

        if (_pos >= _src.Length)
        {
            _tok = Tok.End;
            _text = "end";
            return;
        }

        var c = _src[_pos];
        if (char.IsDigit(c) || c == '.' && _pos + 1 < _src.Length && char.IsDigit(_src[_pos + 1]))
        {
            var start = _pos;
            while (_pos < _src.Length && (char.IsDigit(_src[_pos]) || _src[_pos] == '.'))
            {
                _pos++;
            }
            if (_pos < _src.Length && (_src[_pos] == 'e' || _src[_pos] == 'E'))
            {
                _pos++;
                if (_pos < _src.Length && (_src[_pos] == '+' || _src[_pos] == '-'))
                    _pos++;
                while (_pos < _src.Length && char.IsDigit(_src[_pos]))
                {
                    _pos++;
                }
            }
            _text = _src[start.._pos];
            if (!double.TryParse(_text, NumberStyles.Float, CultureInfo.InvariantCulture, out _number))
                throw Error($"bad number '{_text}'");
            _tok = Tok.Number;
            return;
        }

        if (c == '\'' || c == '"')
        {
            var sb = new StringBuilder();
            _pos++;
            while (true)
            {
                if (_pos >= _src.Length)
                    throw Error("unterminated string");
                var ch = _src[_pos++];
                if (ch == c)
                    break;
                if (ch == '\\' && _pos < _src.Length)
                {
                    var esc = _src[_pos++];
                    sb.Append(esc switch { 'n' => '\n', 't' => '\t', _ => esc });
                    continue;
                }
                sb.Append(ch);
            }
            _tok = Tok.String;
            _text = sb.ToString();
            return;
        }

        if (char.IsLetter(c) || c == '_' || c == '$' || c == '#' || c == '~')
        {
            var start = _pos;
            _pos++;
            while (_pos < _src.Length && (char.IsLetterOrDigit(_src[_pos]) || _src[_pos] == '_' || _src[_pos] == '$'))
            {
                _pos++;
            }
            _tok = Tok.Ident;
            _text = _src[start.._pos];
            return;
        }

        foreach (var p in Puncts)
        {
            if (string.CompareOrdinal(_src, _pos, p, 0, p.Length) == 0)
            {
                _pos += p.Length;
                _tok = Tok.Punct;
                _text = p;
                return;
            }
        }

        throw Error($"unexpected character '{c}'");
    }

    private bool IsPunct(string p) => _tok == Tok.Punct && _text == p;

    private void Expect(string p)
    {
        if (!IsPunct(p))
            throw Error($"expected '{p}' but found '{_text}'");
        Next();
    }

    private NanoExpr ParsePipe()
    {
        var expr = ParseTernary();
        while (IsPunct("|"))
        {
            Next();
            if (_tok != Tok.Ident)
                throw Error("expected a function name after '|'");
            var name = _text;
            Next();
            var args = new List<NanoExpr> { expr };
            while (IsPunct(":"))
            {
                Next();
                args.Add(ParseBinary(3));
            }
            expr = new CallExpr(name, args, _line);
        }
        return expr;
    }

    private NanoExpr ParseTernary()
    {
        var cond = ParseBinary(3);
        if (!IsPunct("?"))
            return cond;
        Next();
        var a = ParseTernary();
        Expect(":");
        var b = ParseTernary();
        return new TernaryExpr(cond, a, b);
    }

    private NanoExpr ParseBinary(int minPrecedence)
    {
        var left = ParseUnary();
        while (_tok == Tok.Punct && BinaryPrecedence.TryGetValue(_text, out var prec) && prec >= minPrecedence)
        {
            var op = _text;
            Next();
            var right = ParseBinary(prec + 1);
            left = new BinaryExpr(op, left, right);
        }
        return left;
    }

    private NanoExpr ParseUnary()
    {
        if (IsPunct("!") || IsPunct("-") || IsPunct("+"))
        {
            var op = _text;
            Next();
            return new UnaryExpr(op, ParseUnary());
        }
        return ParsePostfix(ParsePrimary());
    }

    private NanoExpr ParsePostfix(NanoExpr expr)
    {
        while (true)
        {
            if (IsPunct("."))
            {
                Next();
                if (_tok != Tok.Ident)
                    throw Error("expected a field name after '.'");
                var member = _text;
                Next();
                if (IsPunct("(") && expr is NameExpr { Name: "helper" })
                {
                    // vg13 style: helper.round(x)
                    expr = new CallExpr(member, ParseArgs(), _line);
                    continue;
                }
                expr = new MemberExpr(expr, member);
            }
            else if (IsPunct("["))
            {
                Next();
                var index = ParsePipe();
                Expect("]");
                expr = new IndexExpr(expr, index);
            }
            else if (IsPunct("(") && expr is NameExpr name)
            {
                expr = new CallExpr(name.Name, ParseArgs(), _line);
            }
            else
            {
                return expr;
            }
        }
    }

    private List<NanoExpr> ParseArgs()
    {
        Expect("(");
        var args = new List<NanoExpr>();
        if (!IsPunct(")"))
        {
            while (true)
            {
                args.Add(ParsePipe());
                if (IsPunct(")"))
                    break;
                Expect(",");
            }
        }
        Expect(")");
        return args;
    }

    private NanoExpr ParsePrimary()
    {
        switch (_tok)
        {
            case Tok.Number:
            {
                var n = _number;
                Next();
                return new LiteralExpr(VgNanoValue.Of(n));
            }
            case Tok.String:
            {
                var s = _text;
                Next();
                return new LiteralExpr(VgNanoValue.Of(s));
            }
            case Tok.Ident:
            {
                var id = _text;
                Next();
                return id switch
                {
                    "true" => new LiteralExpr(VgNanoValue.True),
                    "false" => new LiteralExpr(VgNanoValue.False),
                    "null" or "undefined" => new LiteralExpr(VgNanoValue.Null),
                    _ => new NameExpr(id),
                };
            }
        }

        if (IsPunct("("))
        {
            Next();
            var e = ParsePipe();
            Expect(")");
            return e;
        }

        if (IsPunct("["))
        {
            Next();
            var items = new List<NanoExpr>();
            while (!IsPunct("]"))
            {
                items.Add(ParsePipe());
                if (!IsPunct("]"))
                    Expect(",");
            }
            Next();
            return new ListExpr(items);
        }

        if (IsPunct("{"))
        {
            Next();
            var fields = new List<(string, NanoExpr)>();
            while (!IsPunct("}"))
            {
                if (_tok is not (Tok.Ident or Tok.String or Tok.Number))
                    throw Error("expected a key");
                var key = _text;
                Next();
                Expect(":");
                fields.Add((key, ParseTernary()));
                if (!IsPunct("}"))
                    Expect(",");
            }
            Next();
            return new MapExpr(fields);
        }

        throw Error($"unexpected '{_text}'");
    }
}
