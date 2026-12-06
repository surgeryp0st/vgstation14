using System.Globalization;
using System.Linq;
using System.Text;

namespace Content.Shared._VG.NanoUI.Templates;

/// <summary>Functions templates can call (and pipe into). See docs/_VG/nanoui.md.</summary>
public static class NanoFunctions
{
    public static readonly Dictionary<string, Func<VgNanoValue[], VgNanoValue>> All = new()
    {
        ["round"] = a => VgNanoValue.Of(Round(Num(a, 0), (int) Num(a, 1))),
        ["precisionRound"] = a => VgNanoValue.Of(Round(Num(a, 0), (int) Num(a, 1))),
        ["floor"] = a => VgNanoValue.Of(Math.Floor(Num(a, 0))),
        ["ceil"] = a => VgNanoValue.Of(Math.Ceiling(Num(a, 0))),
        ["abs"] = a => VgNanoValue.Of(Math.Abs(Num(a, 0))),
        ["min"] = a => VgNanoValue.Of(a.Length == 0 ? 0 : a.Min(v => v.AsNumber())),
        ["max"] = a => VgNanoValue.Of(a.Length == 0 ? 0 : a.Max(v => v.AsNumber())),
        ["clamp"] = a => VgNanoValue.Of(Math.Clamp(Num(a, 0), Num(a, 1), Math.Max(Num(a, 1), Num(a, 2)))),
        ["len"] = a => VgNanoValue.Of(Len(Arg(a, 0))),
        ["str"] = a => VgNanoValue.Of(Arg(a, 0).AsText()),
        ["num"] = a => VgNanoValue.Of(Num(a, 0)),
        ["upper"] = a => VgNanoValue.Of(Arg(a, 0).AsText().ToUpperInvariant()),
        ["lower"] = a => VgNanoValue.Of(Arg(a, 0).AsText().ToLowerInvariant()),
        ["format"] = Format,
        ["string"] = Format,
        ["number"] = a => VgNanoValue.Of(FormatThousands(Num(a, 0))),
        ["formatNumber"] = a => VgNanoValue.Of(FormatThousands(Num(a, 0))),
        ["percent"] = a => VgNanoValue.Of(Percent(Num(a, 0), a.Length > 1 ? Num(a, 1) : 0, a.Length > 2 ? Num(a, 2) : 1)),
        ["contains"] = Contains,
        ["keys"] = a => Arg(a, 0).Kind == VgNanoKind.Map
            ? VgNanoValue.List(Arg(a, 0).Fields!.Keys.Select(VgNanoValue.Of))
            : VgNanoValue.List(new List<VgNanoValue>()),
        ["where"] = Where,
        ["search"] = Search,
        ["sortby"] = SortBy,
        ["reverse"] = a => VgNanoValue.List(Items(Arg(a, 0)).AsEnumerable().Reverse()),
        ["take"] = a => VgNanoValue.List(Items(Arg(a, 0)).Take(Math.Max(0, (int) Num(a, 1)))),
        ["xor"] = a => VgNanoValue.Of((long) Num(a, 0) ^ (long) Num(a, 1)),
        ["dangerToClass"] = a => VgNanoValue.Of(StatusClass(Num(a, 0))),
        ["statusToClass"] = a => VgNanoValue.Of(StatusClass(Num(a, 0))),
    };

    private static VgNanoValue Arg(VgNanoValue[] a, int i) => i < a.Length ? a[i] : VgNanoValue.Null;

    private static double Num(VgNanoValue[] a, int i) => Arg(a, i).AsNumber();

    private static List<VgNanoValue> Items(VgNanoValue v) => v.Kind switch
    {
        VgNanoKind.List => v.Items!,
        VgNanoKind.Map => v.Fields!.Values.ToList(),
        _ => new List<VgNanoValue>(),
    };

    private static int Len(VgNanoValue v) => v.Kind switch
    {
        VgNanoKind.List => v.Items!.Count,
        VgNanoKind.Map => v.Fields!.Count,
        VgNanoKind.Text => v.Text!.Length,
        _ => 0,
    };

    public static double Round(double value, int places)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
            return value;
        places = Math.Clamp(places, 0, 10);
        var m = Math.Pow(10, places);
        // JavaScript's Math.round: halves go up.
        return Math.Floor(value * m + 0.5) / m;
    }

    private static string StatusClass(double level) => level switch
    {
        0 => "good",
        1 => "average",
        _ => "bad",
    };

    private static double Percent(double value, double min, double max)
    {
        if (max == min)
            return 0;
        return Math.Round(Math.Clamp((value - min) / (max - min), 0, 1) * 100);
    }

    public static string FormatThousands(double n)
    {
        var text = VgNanoValue.FormatNumber(n);
        var dot = text.IndexOf('.');
        var whole = dot < 0 ? text : text[..dot];
        var frac = dot < 0 ? string.Empty : text[dot..];
        var neg = whole.StartsWith('-');
        if (neg)
            whole = whole[1..];
        var sb = new StringBuilder();
        for (var i = 0; i < whole.Length; i++)
        {
            if (i > 0 && (whole.Length - i) % 3 == 0)
                sb.Append(',');
            sb.Append(whole[i]);
        }
        return (neg ? "-" : string.Empty) + sb + frac;
    }

    private static VgNanoValue Format(VgNanoValue[] a)
    {
        if (a.Length == 0)
            return VgNanoValue.EmptyText;
        var text = a[0].AsText();
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '{')
            {
                var close = text.IndexOf('}', i);
                if (close > i
                    && int.TryParse(text.AsSpan(i + 1, close - i - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
                {
                    sb.Append(Arg(a, n + 1).AsText());
                    i = close;
                    continue;
                }
            }
            sb.Append(text[i]);
        }
        return VgNanoValue.Of(sb.ToString());
    }

    private static VgNanoValue Contains(VgNanoValue[] a)
    {
        var haystack = Arg(a, 0);
        var needle = Arg(a, 1);
        if (haystack.Kind == VgNanoKind.List)
            return VgNanoValue.Of(haystack.Items!.Any(i => NanoOps.LooseEquals(i, needle)));
        return VgNanoValue.Of(haystack.AsText().Contains(needle.AsText(), StringComparison.OrdinalIgnoreCase));
    }

    private static VgNanoValue Where(VgNanoValue[] a)
    {
        var field = Arg(a, 1).AsText();
        var value = Arg(a, 2);
        return VgNanoValue.List(Items(Arg(a, 0)).Where(item =>
        {
            var f = item.Get(field);
            if (value.Kind == VgNanoKind.Text && f.Kind == VgNanoKind.Text)
                return f.Text!.Contains(value.Text!, StringComparison.OrdinalIgnoreCase);
            return NanoOps.LooseEquals(f, value);
        }));
    }

    private static VgNanoValue Search(VgNanoValue[] a)
    {
        var list = Items(Arg(a, 0));
        var field = Arg(a, 1).AsText();
        var text = Arg(a, 2).AsText().Trim();
        if (text.Length == 0)
            return VgNanoValue.List(list);
        return VgNanoValue.List(list.Where(item =>
            item.Get(field).AsText().Contains(text, StringComparison.OrdinalIgnoreCase)));
    }

    private static VgNanoValue SortBy(VgNanoValue[] a)
    {
        var field = Arg(a, 1).AsText();
        var list = Items(Arg(a, 0)).ToList();
        // Stable: equal items keep their order.
        var sorted = list
            .Select((item, i) => (item, i))
            .OrderBy(p => p.item.Get(field), Comparer<VgNanoValue>.Create((x, y) =>
                x.Kind == VgNanoKind.Text && y.Kind == VgNanoKind.Text
                    ? string.Compare(x.Text, y.Text, StringComparison.OrdinalIgnoreCase)
                    : NanoOps.Compare(x, y) ?? 0))
            .ThenBy(p => p.i)
            .Select(p => p.item);
        return VgNanoValue.List(sorted);
    }
}
