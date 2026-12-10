using Robust.Shared.Prototypes;
using System.Collections;
using System.Reflection;
using Content.Shared._VG.VGUI;
using Content.Shared.FixedPoint;

namespace Content.Server._VG.VGUI;

/// <summary>
/// Turns what a machine's <see cref="VgUiDataEvent"/> handler returns into a <see cref="VgUiValue"/>:
/// public properties and fields of records and classes become map fields (first letter lowercased),
/// dictionaries become maps, other enumerables lists.
/// </summary>
public static class VgUiConvert
{
    private const int MaxDepth = 24;

    private static readonly Dictionary<Type, (string Name, Func<object, object?> Get)[]> Members = new();

    public static VgUiValue From(object? value, IEntityManager entMan)
    {
        return From(value, entMan, 0);
    }

    private static VgUiValue From(object? value, IEntityManager entMan, int depth)
    {
        if (depth > MaxDepth)
            return VgUiValue.Null;

        switch (value)
        {
            case null:
                return VgUiValue.Null;
            case VgUiValue v:
                return v;
            case bool b:
                return VgUiValue.Of(b);
            case string s:
                return VgUiValue.Of(s);
            case char c:
                return VgUiValue.Of(c.ToString());
            case byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal:
                return VgUiValue.Of(Convert.ToDouble(value));
            case FixedPoint2 f:
                return VgUiValue.Of(f.Double());
            case TimeSpan t:
                return VgUiValue.Of(t.TotalSeconds);
            case Enum e:
                return VgUiValue.Of(e.ToString());
            case EntityUid uid:
                return uid.IsValid() && entMan.EntityExists(uid)
                    ? VgUiValue.Of(entMan.GetNetEntity(uid))
                    : VgUiValue.Null;
            case NetEntity net:
                return VgUiValue.Of(net);
            // Prototype ids are their id text (for <sprite proto>), not a map of the struct's fields.
            case EntProtoId proto:
                return VgUiValue.Of(proto.Id);
            case IDictionary dict:
            {
                var fields = new Dictionary<string, VgUiValue>();
                foreach (DictionaryEntry entry in dict)
                {
                    var key = entry.Key.ToString();
                    if (key != null)
                        fields[key] = From(entry.Value, entMan, depth + 1);
                }
                return VgUiValue.Map(fields);
            }
            case IEnumerable list:
            {
                var items = new List<VgUiValue>();
                foreach (var item in list)
                {
                    items.Add(From(item, entMan, depth + 1));
                }
                return VgUiValue.List(items);
            }
        }

        var type = value.GetType();
        if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(ProtoId<>) || type.GetGenericTypeDefinition() == typeof(EntProtoId<>)))
            return VgUiValue.Of(value.ToString() ?? string.Empty);
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
            return From(Convert.ChangeType(value, Nullable.GetUnderlyingType(type)!), entMan, depth);

        var map = new Dictionary<string, VgUiValue>();
        foreach (var (name, get) in GetMembers(type))
        {
            map[name] = From(get(value), entMan, depth + 1);
        }
        return VgUiValue.Map(map);
    }

    private static (string Name, Func<object, object?> Get)[] GetMembers(Type type)
    {
        lock (Members)
        {
            if (Members.TryGetValue(type, out var cached))
                return cached;

            var list = new List<(string, Func<object, object?>)>();
            foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                // Records have a compiler-made EqualityContract; skip it and indexers.
                if (!prop.CanRead || prop.GetIndexParameters().Length > 0 || prop.Name == "EqualityContract")
                    continue;
                list.Add((FieldName(prop.Name), prop.GetValue));
            }
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                list.Add((FieldName(field.Name), field.GetValue));
            }

            var result = list.ToArray();
            Members[type] = result;
            return result;
        }
    }

    public static string FieldName(string member)
    {
        if (member.Length == 0 || char.IsLower(member[0]))
            return member;
        return char.ToLowerInvariant(member[0]) + member[1..];
    }
}
