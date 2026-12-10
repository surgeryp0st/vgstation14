using System.Globalization;
using System.Linq;
using System.Text;

namespace Content.Shared._VG.VGUI.Templates;

/// <summary>Functions templates can call (and pipe into). See docs/_VG/vgui.md.</summary>
public static class VgUiFunctions
{
    public static readonly Dictionary<string, Func<VgUiValue[], VgUiValue>> All = new()
    {
        ["round"] = a => VgUiValue.Of(Round(Num(a, 0), (int) Num(a, 1))),
        ["precisionRound"] = a => VgUiValue.Of(Round(Num(a, 0), (int) Num(a, 1))),
        ["floor"] = a => VgUiValue.Of(Math.Floor(Num(a, 0))),
        ["ceil"] = a => VgUiValue.Of(Math.Ceiling(Num(a, 0))),
        ["abs"] = a => VgUiValue.Of(Math.Abs(Num(a, 0))),
        ["min"] = a => VgUiValue.Of(a.Length == 0 ? 0 : a.Min(v => v.AsNumber())),
        ["max"] = a => VgUiValue.Of(a.Length == 0 ? 0 : a.Max(v => v.AsNumber())),
        ["clamp"] = a => VgUiValue.Of(Math.Clamp(Num(a, 0), Num(a, 1), Math.Max(Num(a, 1), Num(a, 2)))),
        ["len"] = a => VgUiValue.Of(Len(Arg(a, 0))),
        ["str"] = a => VgUiValue.Of(Arg(a, 0).AsText()),
        ["num"] = a => VgUiValue.Of(Num(a, 0)),
        ["upper"] = a => VgUiValue.Of(Arg(a, 0).AsText().ToUpperInvariant()),
        ["lower"] = a => VgUiValue.Of(Arg(a, 0).AsText().ToLowerInvariant()),
        ["format"] = Format,
        ["string"] = Format,
        ["number"] = a => VgUiValue.Of(FormatThousands(Num(a, 0))),
        ["formatNumber"] = a => VgUiValue.Of(FormatThousands(Num(a, 0))),
        ["percent"] = a => VgUiValue.Of(Percent(Num(a, 0), a.Length > 1 ? Num(a, 1) : 0, a.Length > 2 ? Num(a, 2) : 1)),
        ["contains"] = Contains,
        ["keys"] = a => Arg(a, 0).Kind == VgUiKind.Map
            ? VgUiValue.List(Arg(a, 0).Fields!.Keys.Select(VgUiValue.Of))
            : VgUiValue.List(new List<VgUiValue>()),
        ["where"] = Where,
        ["search"] = Search,
        ["sortby"] = SortBy,
        ["reverse"] = a => VgUiValue.List(Items(Arg(a, 0)).AsEnumerable().Reverse()),
        ["take"] = a => VgUiValue.List(Items(Arg(a, 0)).Take(Math.Max(0, (int) Num(a, 1)))),
        ["xor"] = a => VgUiValue.Of((long) Num(a, 0) ^ (long) Num(a, 1)),
        ["dangerToClass"] = a => VgUiValue.Of(StatusClass(Num(a, 0))),
        ["statusToClass"] = a => VgUiValue.Of(StatusClass(Num(a, 0))),
    };

    private static VgUiValue Arg(VgUiValue[] a, int i) => i < a.Length ? a[i] : VgUiValue.Null;

    private static double Num(VgUiValue[] a, int i) => Arg(a, i).AsNumber();

    private static List<VgUiValue> Items(VgUiValue v) => v.Kind switch
    {
        VgUiKind.List => v.Items!,
        VgUiKind.Map => v.Fields!.Values.ToList(),
        _ => new List<VgUiValue>(),
    };

    private static int Len(VgUiValue v) => v.Kind switch
    {
        VgUiKind.List => v.Items!.Count,
        VgUiKind.Map => v.Fields!.Count,
        VgUiKind.Text => v.Text!.Length,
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
        var text = VgUiValue.FormatNumber(n);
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

    private static VgUiValue Format(VgUiValue[] a)
    {
        if (a.Length == 0)
            return VgUiValue.EmptyText;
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
        return VgUiValue.Of(sb.ToString());
    }

    private static VgUiValue Contains(VgUiValue[] a)
    {
        var haystack = Arg(a, 0);
        var needle = Arg(a, 1);
        if (haystack.Kind == VgUiKind.List)
            return VgUiValue.Of(haystack.Items!.Any(i => VgUiOps.LooseEquals(i, needle)));
        return VgUiValue.Of(haystack.AsText().Contains(needle.AsText(), StringComparison.OrdinalIgnoreCase));
    }

    private static VgUiValue Where(VgUiValue[] a)
    {
        var field = Arg(a, 1).AsText();
        var value = Arg(a, 2);
        return VgUiValue.List(Items(Arg(a, 0)).Where(item =>
        {
            var f = item.Get(field);
            if (value.Kind == VgUiKind.Text && f.Kind == VgUiKind.Text)
                return f.Text!.Contains(value.Text!, StringComparison.OrdinalIgnoreCase);
            return VgUiOps.LooseEquals(f, value);
        }));
    }

    private static VgUiValue Search(VgUiValue[] a)
    {
        var list = Items(Arg(a, 0));
        var field = Arg(a, 1).AsText();
        var text = Arg(a, 2).AsText().Trim();
        if (text.Length == 0)
            return VgUiValue.List(list);
        return VgUiValue.List(list.Where(item =>
            item.Get(field).AsText().Contains(text, StringComparison.OrdinalIgnoreCase)));
    }

    private static VgUiValue SortBy(VgUiValue[] a)
    {
        var field = Arg(a, 1).AsText();
        var list = Items(Arg(a, 0)).ToList();
        // Stable: equal items keep their order.
        var sorted = list
            .Select((item, i) => (item, i))
            .OrderBy(p => p.item.Get(field), Comparer<VgUiValue>.Create((x, y) =>
                x.Kind == VgUiKind.Text && y.Kind == VgUiKind.Text
                    ? string.Compare(x.Text, y.Text, StringComparison.OrdinalIgnoreCase)
                    : VgUiOps.Compare(x, y) ?? 0))
            .ThenBy(p => p.i)
            .Select(p => p.item);
        return VgUiValue.List(sorted);
    }
}
