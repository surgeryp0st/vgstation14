using System.Globalization;
using System.Linq;
using System.Text;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.VGUI;

public enum VgUiKind : byte
{
    Null,
    Bool,
    Number,
    Text,
    List,
    Map,
    Entity,
}

/// <summary>
/// A VGUI value: the data the server sends a window, and every value a template works with.
/// Immutable once built. Lists and maps hold other values.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgUiValue
{
    public static readonly VgUiValue Null = new(VgUiKind.Null);
    public static readonly VgUiValue True = new(VgUiKind.Bool) { Number = 1 };
    public static readonly VgUiValue False = new(VgUiKind.Bool) { Number = 0 };
    public static readonly VgUiValue EmptyText = new(VgUiKind.Text) { Text = string.Empty };

    public VgUiKind Kind { get; private set; }

    /// <summary>The number, or 1/0 for a bool.</summary>
    public double Number { get; private set; }

    public string? Text { get; private set; }

    public List<VgUiValue>? Items { get; private set; }

    public Dictionary<string, VgUiValue>? Fields { get; private set; }

    public NetEntity Entity { get; private set; }

    private VgUiValue(VgUiKind kind)
    {
        Kind = kind;
    }

    // For the serializer.
    private VgUiValue() { }

    public static VgUiValue Of(bool value) => value ? True : False;

    public static VgUiValue Of(double value) => new(VgUiKind.Number) { Number = value };

    public static VgUiValue Of(string? value) =>
        value == null ? Null : value.Length == 0 ? EmptyText : new VgUiValue(VgUiKind.Text) { Text = value };

    public static VgUiValue Of(NetEntity value) => new(VgUiKind.Entity) { Entity = value };

    public static VgUiValue List(List<VgUiValue> items) => new(VgUiKind.List) { Items = items };

    public static VgUiValue List(IEnumerable<VgUiValue> items) => List(items.ToList());

    public static VgUiValue Map(Dictionary<string, VgUiValue> fields) => new(VgUiKind.Map) { Fields = fields };

    public bool IsNull => Kind == VgUiKind.Null;

    /// <summary>JavaScript truthiness: null, false, 0, NaN and '' are false; lists and maps are true.</summary>
    public bool Truthy => Kind switch
    {
        VgUiKind.Null => false,
        VgUiKind.Bool or VgUiKind.Number => Number != 0 && !double.IsNaN(Number),
        VgUiKind.Text => Text!.Length > 0,
        VgUiKind.Entity => Entity.IsValid(),
        _ => true,
    };

    /// <summary>JavaScript's ToNumber, roughly.</summary>
    public double AsNumber()
    {
        switch (Kind)
        {
            case VgUiKind.Null:
                return 0;
            case VgUiKind.Bool:
            case VgUiKind.Number:
                return Number;
            case VgUiKind.Text:
                var t = Text!.Trim();
                if (t.Length == 0)
                    return 0;
                return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : double.NaN;
            default:
                return double.NaN;
        }
    }

    /// <summary>JavaScript's ToString, roughly (lists join with commas, maps print as [object]).</summary>
    public string AsText()
    {
        switch (Kind)
        {
            case VgUiKind.Null:
                return string.Empty;
            case VgUiKind.Bool:
                return Number != 0 ? "true" : "false";
            case VgUiKind.Number:
                return FormatNumber(Number);
            case VgUiKind.Text:
                return Text!;
            case VgUiKind.List:
                return string.Join(",", Items!.Select(i => i.AsText()));
            case VgUiKind.Entity:
                return Entity.ToString();
            default:
                return "[object]";
        }
    }

    public static string FormatNumber(double n)
    {
        if (double.IsNaN(n))
            return "NaN";
        if (double.IsPositiveInfinity(n))
            return "Infinity";
        if (double.IsNegativeInfinity(n))
            return "-Infinity";
        if (n == Math.Floor(n) && Math.Abs(n) < 1e15)
            return ((long) n).ToString(CultureInfo.InvariantCulture);
        return n.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    public VgUiValue Get(string field)
    {
        if (Kind == VgUiKind.Map && Fields!.TryGetValue(field, out var v))
            return v;
        if (field == "length")
        {
            if (Kind == VgUiKind.List)
                return Of(Items!.Count);
            if (Kind == VgUiKind.Text)
                return Of(Text!.Length);
        }
        return Null;
    }

    public VgUiValue Index(VgUiValue index)
    {
        if (Kind == VgUiKind.List && index.Kind is VgUiKind.Number or VgUiKind.Text)
        {
            var n = index.AsNumber();
            if (n >= 0 && n < Items!.Count && n == Math.Floor(n))
                return Items[(int) n];
            return Null;
        }
        if (Kind == VgUiKind.Text && index.Kind == VgUiKind.Number)
        {
            var n = index.Number;
            if (n >= 0 && n < Text!.Length && n == Math.Floor(n))
                return Of(Text[(int) n].ToString());
            return Null;
        }
        return Get(index.AsText());
    }

    /// <summary>Deep equality.</summary>
    public bool DeepEquals(VgUiValue other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (Kind != other.Kind)
            return false;
        switch (Kind)
        {
            case VgUiKind.Null:
                return true;
            case VgUiKind.Bool:
            case VgUiKind.Number:
                return Number.Equals(other.Number);
            case VgUiKind.Text:
                return Text == other.Text;
            case VgUiKind.Entity:
                return Entity == other.Entity;
            case VgUiKind.List:
                if (Items!.Count != other.Items!.Count)
                    return false;
                for (var i = 0; i < Items.Count; i++)
                {
                    if (!Items[i].DeepEquals(other.Items[i]))
                        return false;
                }
                return true;
            case VgUiKind.Map:
                if (Fields!.Count != other.Fields!.Count)
                    return false;
                foreach (var (k, v) in Fields)
                {
                    if (!other.Fields.TryGetValue(k, out var ov) || !v.DeepEquals(ov))
                        return false;
                }
                return true;
        }
        return false;
    }

    public override string ToString()
    {
        var sb = new StringBuilder();
        Write(sb);
        return sb.ToString();
    }

    private void Write(StringBuilder sb)
    {
        switch (Kind)
        {
            case VgUiKind.Text:
                sb.Append('"').Append(Text).Append('"');
                break;
            case VgUiKind.List:
                sb.Append('[');
                for (var i = 0; i < Items!.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");
                    Items[i].Write(sb);
                }
                sb.Append(']');
                break;
            case VgUiKind.Map:
                sb.Append('{');
                var first = true;
                foreach (var (k, v) in Fields!)
                {
                    if (!first)
                        sb.Append(", ");
                    first = false;
                    sb.Append(k).Append(": ");
                    v.Write(sb);
                }
                sb.Append('}');
                break;
            case VgUiKind.Null:
                sb.Append("null");
                break;
            default:
                sb.Append(AsText());
                break;
        }
    }
}

/// <summary>
/// One change to a window's data: the value at <see cref="Path"/> (field names, or list indexes as
/// text) is replaced. An empty path replaces everything.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgUiPatch(string[] path, VgUiValue value)
{
    public string[] Path = path;
    public VgUiValue Value = value;
}

public static class VgUiDiff
{
    /// <summary>
    /// The patches that turn <paramref name="old"/> into <paramref name="current"/>: changed map fields
    /// are patched one by one, and so are list items while the list keeps its length; anything else is
    /// replaced whole. A removed map field is patched to null.
    /// </summary>
    public static List<VgUiPatch> Diff(VgUiValue old, VgUiValue current)
    {
        var patches = new List<VgUiPatch>();
        Diff(old, current, new List<string>(), patches);
        return patches;
    }

    private static void Diff(VgUiValue old, VgUiValue current, List<string> path, List<VgUiPatch> patches)
    {
        if (old.DeepEquals(current))
            return;

        if (old.Kind == VgUiKind.Map && current.Kind == VgUiKind.Map)
        {
            foreach (var (k, v) in current.Fields!)
            {
                path.Add(k);
                if (old.Fields!.TryGetValue(k, out var ov))
                    Diff(ov, v, path, patches);
                else
                    patches.Add(new VgUiPatch(path.ToArray(), v));
                path.RemoveAt(path.Count - 1);
            }
            foreach (var k in old.Fields!.Keys)
            {
                if (current.Fields.ContainsKey(k))
                    continue;
                path.Add(k);
                patches.Add(new VgUiPatch(path.ToArray(), VgUiValue.Null));
                path.RemoveAt(path.Count - 1);
            }
            return;
        }

        if (old.Kind == VgUiKind.List && current.Kind == VgUiKind.List && old.Items!.Count == current.Items!.Count)
        {
            for (var i = 0; i < current.Items.Count; i++)
            {
                path.Add(i.ToString(CultureInfo.InvariantCulture));
                Diff(old.Items[i], current.Items[i], path, patches);
                path.RemoveAt(path.Count - 1);
            }
            return;
        }

        patches.Add(new VgUiPatch(path.ToArray(), current));
    }

    /// <summary>Applies patches, returning a new tree (the old one is left as it was).</summary>
    public static VgUiValue Apply(VgUiValue root, IEnumerable<VgUiPatch> patches)
    {
        foreach (var patch in patches)
        {
            root = Set(root, patch.Path, 0, patch.Value);
        }
        return root;
    }

    private static VgUiValue Set(VgUiValue node, string[] path, int depth, VgUiValue value)
    {
        if (depth == path.Length)
            return value;

        var key = path[depth];
        if (node.Kind == VgUiKind.List
            && int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
            && index >= 0 && index < node.Items!.Count)
        {
            var items = new List<VgUiValue>(node.Items);
            items[index] = Set(items[index], path, depth + 1, value);
            return VgUiValue.List(items);
        }

        var fields = node.Kind == VgUiKind.Map
            ? new Dictionary<string, VgUiValue>(node.Fields!)
            : new Dictionary<string, VgUiValue>();
        var child = fields.TryGetValue(key, out var c) ? c : VgUiValue.Null;
        var updated = Set(child, path, depth + 1, value);
        if (updated.IsNull && depth + 1 == path.Length)
            fields.Remove(key);
        else
            fields[key] = updated;
        return VgUiValue.Map(fields);
    }
}
