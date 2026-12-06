using System.Globalization;
using System.Linq;
using System.Text;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.NanoUI;

public enum VgNanoKind : byte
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
/// A NanoUI value: the data the server sends a window, and every value a template works with.
/// Immutable once built. Lists and maps hold other values.
/// </summary>
[Serializable, NetSerializable]
public sealed class VgNanoValue
{
    public static readonly VgNanoValue Null = new(VgNanoKind.Null);
    public static readonly VgNanoValue True = new(VgNanoKind.Bool) { Number = 1 };
    public static readonly VgNanoValue False = new(VgNanoKind.Bool) { Number = 0 };
    public static readonly VgNanoValue EmptyText = new(VgNanoKind.Text) { Text = string.Empty };

    public VgNanoKind Kind { get; private set; }

    /// <summary>The number, or 1/0 for a bool.</summary>
    public double Number { get; private set; }

    public string? Text { get; private set; }

    public List<VgNanoValue>? Items { get; private set; }

    public Dictionary<string, VgNanoValue>? Fields { get; private set; }

    public NetEntity Entity { get; private set; }

    private VgNanoValue(VgNanoKind kind)
    {
        Kind = kind;
    }

    // For the serializer.
    private VgNanoValue() { }

    public static VgNanoValue Of(bool value) => value ? True : False;

    public static VgNanoValue Of(double value) => new(VgNanoKind.Number) { Number = value };

    public static VgNanoValue Of(string? value) =>
        value == null ? Null : value.Length == 0 ? EmptyText : new VgNanoValue(VgNanoKind.Text) { Text = value };

    public static VgNanoValue Of(NetEntity value) => new(VgNanoKind.Entity) { Entity = value };

    public static VgNanoValue List(List<VgNanoValue> items) => new(VgNanoKind.List) { Items = items };

    public static VgNanoValue List(IEnumerable<VgNanoValue> items) => List(items.ToList());

    public static VgNanoValue Map(Dictionary<string, VgNanoValue> fields) => new(VgNanoKind.Map) { Fields = fields };

    public bool IsNull => Kind == VgNanoKind.Null;

    /// <summary>JavaScript truthiness: null, false, 0, NaN and '' are false; lists and maps are true.</summary>
    public bool Truthy => Kind switch
    {
        VgNanoKind.Null => false,
        VgNanoKind.Bool or VgNanoKind.Number => Number != 0 && !double.IsNaN(Number),
        VgNanoKind.Text => Text!.Length > 0,
        VgNanoKind.Entity => Entity.IsValid(),
        _ => true,
    };

    /// <summary>JavaScript's ToNumber, roughly.</summary>
    public double AsNumber()
    {
        switch (Kind)
        {
            case VgNanoKind.Null:
                return 0;
            case VgNanoKind.Bool:
            case VgNanoKind.Number:
                return Number;
            case VgNanoKind.Text:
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
            case VgNanoKind.Null:
                return string.Empty;
            case VgNanoKind.Bool:
                return Number != 0 ? "true" : "false";
            case VgNanoKind.Number:
                return FormatNumber(Number);
            case VgNanoKind.Text:
                return Text!;
            case VgNanoKind.List:
                return string.Join(",", Items!.Select(i => i.AsText()));
            case VgNanoKind.Entity:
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

    public VgNanoValue Get(string field)
    {
        if (Kind == VgNanoKind.Map && Fields!.TryGetValue(field, out var v))
            return v;
        if (field == "length")
        {
            if (Kind == VgNanoKind.List)
                return Of(Items!.Count);
            if (Kind == VgNanoKind.Text)
                return Of(Text!.Length);
        }
        return Null;
    }

    public VgNanoValue Index(VgNanoValue index)
    {
        if (Kind == VgNanoKind.List && index.Kind is VgNanoKind.Number or VgNanoKind.Text)
        {
            var n = index.AsNumber();
            if (n >= 0 && n < Items!.Count && n == Math.Floor(n))
                return Items[(int) n];
            return Null;
        }
        if (Kind == VgNanoKind.Text && index.Kind == VgNanoKind.Number)
        {
            var n = index.Number;
            if (n >= 0 && n < Text!.Length && n == Math.Floor(n))
                return Of(Text[(int) n].ToString());
            return Null;
        }
        return Get(index.AsText());
    }

    /// <summary>Deep equality.</summary>
    public bool DeepEquals(VgNanoValue other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (Kind != other.Kind)
            return false;
        switch (Kind)
        {
            case VgNanoKind.Null:
                return true;
            case VgNanoKind.Bool:
            case VgNanoKind.Number:
                return Number.Equals(other.Number);
            case VgNanoKind.Text:
                return Text == other.Text;
            case VgNanoKind.Entity:
                return Entity == other.Entity;
            case VgNanoKind.List:
                if (Items!.Count != other.Items!.Count)
                    return false;
                for (var i = 0; i < Items.Count; i++)
                {
                    if (!Items[i].DeepEquals(other.Items[i]))
                        return false;
                }
                return true;
            case VgNanoKind.Map:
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
            case VgNanoKind.Text:
                sb.Append('"').Append(Text).Append('"');
                break;
            case VgNanoKind.List:
                sb.Append('[');
                for (var i = 0; i < Items!.Count; i++)
                {
                    if (i > 0)
                        sb.Append(", ");
                    Items[i].Write(sb);
                }
                sb.Append(']');
                break;
            case VgNanoKind.Map:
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
            case VgNanoKind.Null:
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
public sealed class VgNanoPatch(string[] path, VgNanoValue value)
{
    public string[] Path = path;
    public VgNanoValue Value = value;
}

public static class VgNanoDiff
{
    /// <summary>
    /// The patches that turn <paramref name="old"/> into <paramref name="current"/>: changed map fields
    /// are patched one by one, and so are list items while the list keeps its length; anything else is
    /// replaced whole. A removed map field is patched to null.
    /// </summary>
    public static List<VgNanoPatch> Diff(VgNanoValue old, VgNanoValue current)
    {
        var patches = new List<VgNanoPatch>();
        Diff(old, current, new List<string>(), patches);
        return patches;
    }

    private static void Diff(VgNanoValue old, VgNanoValue current, List<string> path, List<VgNanoPatch> patches)
    {
        if (old.DeepEquals(current))
            return;

        if (old.Kind == VgNanoKind.Map && current.Kind == VgNanoKind.Map)
        {
            foreach (var (k, v) in current.Fields!)
            {
                path.Add(k);
                if (old.Fields!.TryGetValue(k, out var ov))
                    Diff(ov, v, path, patches);
                else
                    patches.Add(new VgNanoPatch(path.ToArray(), v));
                path.RemoveAt(path.Count - 1);
            }
            foreach (var k in old.Fields!.Keys)
            {
                if (current.Fields.ContainsKey(k))
                    continue;
                path.Add(k);
                patches.Add(new VgNanoPatch(path.ToArray(), VgNanoValue.Null));
                path.RemoveAt(path.Count - 1);
            }
            return;
        }

        if (old.Kind == VgNanoKind.List && current.Kind == VgNanoKind.List && old.Items!.Count == current.Items!.Count)
        {
            for (var i = 0; i < current.Items.Count; i++)
            {
                path.Add(i.ToString(CultureInfo.InvariantCulture));
                Diff(old.Items[i], current.Items[i], path, patches);
                path.RemoveAt(path.Count - 1);
            }
            return;
        }

        patches.Add(new VgNanoPatch(path.ToArray(), current));
    }

    /// <summary>Applies patches, returning a new tree (the old one is left as it was).</summary>
    public static VgNanoValue Apply(VgNanoValue root, IEnumerable<VgNanoPatch> patches)
    {
        foreach (var patch in patches)
        {
            root = Set(root, patch.Path, 0, patch.Value);
        }
        return root;
    }

    private static VgNanoValue Set(VgNanoValue node, string[] path, int depth, VgNanoValue value)
    {
        if (depth == path.Length)
            return value;

        var key = path[depth];
        if (node.Kind == VgNanoKind.List
            && int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
            && index >= 0 && index < node.Items!.Count)
        {
            var items = new List<VgNanoValue>(node.Items);
            items[index] = Set(items[index], path, depth + 1, value);
            return VgNanoValue.List(items);
        }

        var fields = node.Kind == VgNanoKind.Map
            ? new Dictionary<string, VgNanoValue>(node.Fields!)
            : new Dictionary<string, VgNanoValue>();
        var child = fields.TryGetValue(key, out var c) ? c : VgNanoValue.Null;
        var updated = Set(child, path, depth + 1, value);
        if (updated.IsNull && depth + 1 == path.Length)
            fields.Remove(key);
        else
            fields[key] = updated;
        return VgNanoValue.Map(fields);
    }
}
