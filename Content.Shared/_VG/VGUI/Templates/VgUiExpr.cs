using System.Globalization;
using System.Linq;
using System.Text;

namespace Content.Shared._VG.VGUI.Templates;

public sealed class VgUiTemplateException(string message, int line) : Exception(line > 0 ? $"line {line}: {message}" : message)
{
    public int Line = line;
}

/// <summary>
/// Where names in a template expression are looked up: loop variables and tag parameters (innermost
/// first), then the data's fields.
/// </summary>
public sealed class VgUiScope
{
    public readonly VgUiScope? Parent;
    private readonly Dictionary<string, VgUiValue>? _vars;

    /// <summary>The root data; <c>data.x</c> or plain <c>x</c>.</summary>
    public readonly VgUiValue Data;

    public readonly VgUiContext Context;

    public VgUiScope(VgUiValue data, VgUiContext context)
    {
        Data = data;
        Context = context;
    }

    private VgUiScope(VgUiScope parent, Dictionary<string, VgUiValue> vars)
    {
        Parent = parent;
        _vars = vars;
        Data = parent.Data;
        Context = parent.Context;
    }

    public VgUiScope With(Dictionary<string, VgUiValue> vars) => new(this, vars);

    public VgUiValue Lookup(string name)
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
                return VgUiValue.Map(Context.Locals);
        }

        return Data.Get(name);
    }
}

/// <summary>What a template is evaluated with besides its data.</summary>
public sealed class VgUiContext
{
    /// <summary><c>ui.status</c>, <c>ui.title</c>, <c>ui.user</c>.</summary>
    public VgUiValue Ui = VgUiValue.Map(new Dictionary<string, VgUiValue>());

    /// <summary>Client-side state (<c>local.x</c>).</summary>
    public Dictionary<string, VgUiValue> Locals = new();

    /// <summary>Loads another template for <c>&lt;include&gt;</c>; null if it doesn't exist.</summary>
    public Func<string, VgUiTemplate?>? Resolve;

    /// <summary>Problems found while evaluating (unknown functions, missing includes).</summary>
    public readonly List<string> Errors = new();

    public void Error(string message)
    {
        if (Errors.Count < 20 && !Errors.Contains(message))
            Errors.Add(message);
    }
}

public abstract class VgUiExpr
{
    public abstract VgUiValue Eval(VgUiScope scope);

    public static VgUiExpr Parse(string text, int line = 0)
    {
        return new VgUiExprParser(text, line).ParseAll();
    }
}

internal sealed class LiteralExpr(VgUiValue value) : VgUiExpr
{
    public readonly VgUiValue Value = value;
    public override VgUiValue Eval(VgUiScope scope) => Value;
}

internal sealed class NameExpr(string name) : VgUiExpr
{
    public readonly string Name = name;
    public override VgUiValue Eval(VgUiScope scope) => scope.Lookup(Name);
}

internal sealed class MemberExpr(VgUiExpr target, string member) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope) => target.Eval(scope).Get(member);
}

internal sealed class IndexExpr(VgUiExpr target, VgUiExpr index) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope) => target.Eval(scope).Index(index.Eval(scope));
}

internal sealed class ListExpr(List<VgUiExpr> items) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope) => VgUiValue.List(items.Select(i => i.Eval(scope)));
}

internal sealed class MapExpr(List<(string Key, VgUiExpr Value)> fields) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope)
    {
        var map = new Dictionary<string, VgUiValue>();
        foreach (var (k, v) in fields)
        {
            map[k] = v.Eval(scope);
        }
        return VgUiValue.Map(map);
    }
}

internal sealed class CallExpr(string name, List<VgUiExpr> args, int line) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope)
    {
        if (!VgUiFunctions.All.TryGetValue(name, out var fn))
        {
            scope.Context.Error($"line {line}: unknown function '{name}'");
            return VgUiValue.Null;
        }

        var values = new VgUiValue[args.Count];
        for (var i = 0; i < args.Count; i++)
        {
            values[i] = args[i].Eval(scope);
        }
        return fn(values);
    }
}

internal sealed class UnaryExpr(string op, VgUiExpr operand) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope)
    {
        var v = operand.Eval(scope);
        return op switch
        {
            "!" => VgUiValue.Of(!v.Truthy),
            "-" => VgUiValue.Of(-v.AsNumber()),
            _ => VgUiValue.Of(v.AsNumber()),
        };
    }
}

internal sealed class TernaryExpr(VgUiExpr cond, VgUiExpr a, VgUiExpr b) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope) => cond.Eval(scope).Truthy ? a.Eval(scope) : b.Eval(scope);
}

internal sealed class BinaryExpr(string op, VgUiExpr left, VgUiExpr right) : VgUiExpr
{
    public override VgUiValue Eval(VgUiScope scope)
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
            "-" => VgUiValue.Of(l.AsNumber() - r.AsNumber()),
            "*" => VgUiValue.Of(l.AsNumber() * r.AsNumber()),
            "/" => VgUiValue.Of(l.AsNumber() / r.AsNumber()),
            "%" => VgUiValue.Of(l.AsNumber() % r.AsNumber()),
            "&" => VgUiValue.Of((double) ((long) l.AsNumber() & (long) r.AsNumber())),
            "==" => VgUiValue.Of(VgUiOps.LooseEquals(l, r)),
            "!=" => VgUiValue.Of(!VgUiOps.LooseEquals(l, r)),
            "===" => VgUiValue.Of(VgUiOps.StrictEquals(l, r)),
            "!==" => VgUiValue.Of(!VgUiOps.StrictEquals(l, r)),
            "<" => VgUiValue.Of(VgUiOps.Compare(l, r) is { } c1 && c1 < 0),
            ">" => VgUiValue.Of(VgUiOps.Compare(l, r) is { } c2 && c2 > 0),
            "<=" => VgUiValue.Of(VgUiOps.Compare(l, r) is { } c3 && c3 <= 0),
            ">=" => VgUiValue.Of(VgUiOps.Compare(l, r) is { } c4 && c4 >= 0),
            _ => VgUiValue.Null,
        };
    }

    private static VgUiValue Add(VgUiValue l, VgUiValue r)
    {
        if (l.Kind is VgUiKind.Text or VgUiKind.List or VgUiKind.Map
            || r.Kind is VgUiKind.Text or VgUiKind.List or VgUiKind.Map)
            return VgUiValue.Of(l.AsText() + r.AsText());
        return VgUiValue.Of(l.AsNumber() + r.AsNumber());
    }
}

public static class VgUiOps
{
    public static bool LooseEquals(VgUiValue l, VgUiValue r)
    {
        if (l.IsNull || r.IsNull)
            return l.IsNull && r.IsNull;
        if (l.Kind == r.Kind)
            return l.DeepEquals(r);
        if (l.Kind is VgUiKind.List or VgUiKind.Map or VgUiKind.Entity
            || r.Kind is VgUiKind.List or VgUiKind.Map or VgUiKind.Entity)
            return false;
        // Bool, number and text compare as numbers, as JavaScript does.
        return l.AsNumber() == r.AsNumber();
    }

    public static bool StrictEquals(VgUiValue l, VgUiValue r)
    {
        return l.Kind == r.Kind && l.DeepEquals(r);
    }

    /// <summary>Text compares as text when both sides are text; otherwise as numbers. Null if unordered (NaN).</summary>
    public static int? Compare(VgUiValue l, VgUiValue r)
    {
        if (l.Kind == VgUiKind.Text && r.Kind == VgUiKind.Text)
            return string.CompareOrdinal(l.Text, r.Text);
        var a = l.AsNumber();
        var b = r.AsNumber();
        if (double.IsNaN(a) || double.IsNaN(b))
            return null;
        return a.CompareTo(b);
    }
}

internal sealed class VgUiExprParser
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

    public VgUiExprParser(string src, int line)
    {
        _src = src;
        _line = line;
        Next();
    }

    public VgUiExpr ParseAll()
    {
        var expr = ParsePipe();
        if (_tok != Tok.End)
            throw Error($"unexpected '{_text}'");
        return expr;
    }

    private VgUiTemplateException Error(string message) => new($"{message} in '{_src.Trim()}'", _line);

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

    private VgUiExpr ParsePipe()
    {
        var expr = ParseTernary();
        while (IsPunct("|"))
        {
            Next();
            if (_tok != Tok.Ident)
                throw Error("expected a function name after '|'");
            var name = _text;
            Next();
            var args = new List<VgUiExpr> { expr };
            while (IsPunct(":"))
            {
                Next();
                args.Add(ParseBinary(3));
            }
            expr = new CallExpr(name, args, _line);
        }
        return expr;
    }

    private VgUiExpr ParseTernary()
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

    private VgUiExpr ParseBinary(int minPrecedence)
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

    private VgUiExpr ParseUnary()
    {
        if (IsPunct("!") || IsPunct("-") || IsPunct("+"))
        {
            var op = _text;
            Next();
            return new UnaryExpr(op, ParseUnary());
        }
        return ParsePostfix(ParsePrimary());
    }

    private VgUiExpr ParsePostfix(VgUiExpr expr)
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

    private List<VgUiExpr> ParseArgs()
    {
        Expect("(");
        var args = new List<VgUiExpr>();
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

    private VgUiExpr ParsePrimary()
    {
        switch (_tok)
        {
            case Tok.Number:
            {
                var n = _number;
                Next();
                return new LiteralExpr(VgUiValue.Of(n));
            }
            case Tok.String:
            {
                var s = _text;
                Next();
                return new LiteralExpr(VgUiValue.Of(s));
            }
            case Tok.Ident:
            {
                var id = _text;
                Next();
                return id switch
                {
                    "true" => new LiteralExpr(VgUiValue.True),
                    "false" => new LiteralExpr(VgUiValue.False),
                    "null" or "undefined" => new LiteralExpr(VgUiValue.Null),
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
            var items = new List<VgUiExpr>();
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
            var fields = new List<(string, VgUiExpr)>();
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
