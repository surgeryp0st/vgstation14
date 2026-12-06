using Robust.Shared.Prototypes;
using System.Collections;
using System.Reflection;
using Content.Shared._VG.NanoUI;
using Content.Shared.FixedPoint;

namespace Content.Server._VG.NanoUI;

/// <summary>
/// Turns what a machine's <see cref="VgNanoDataEvent"/> handler returns into a <see cref="VgNanoValue"/>:
/// public properties and fields of records and classes become map fields (first letter lowercased),
/// dictionaries become maps, other enumerables lists.
/// </summary>
public static class VgNanoConvert
{
    private const int MaxDepth = 24;

    private static readonly Dictionary<Type, (string Name, Func<object, object?> Get)[]> Members = new();

    public static VgNanoValue From(object? value, IEntityManager entMan)
    {
        return From(value, entMan, 0);
    }

    private static VgNanoValue From(object? value, IEntityManager entMan, int depth)
    {
        if (depth > MaxDepth)
            return VgNanoValue.Null;

        switch (value)
        {
            case null:
                return VgNanoValue.Null;
            case VgNanoValue v:
                return v;
            case bool b:
                return VgNanoValue.Of(b);
            case string s:
                return VgNanoValue.Of(s);
            case char c:
                return VgNanoValue.Of(c.ToString());
            case byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal:
                return VgNanoValue.Of(Convert.ToDouble(value));
            case FixedPoint2 f:
                return VgNanoValue.Of(f.Double());
            case TimeSpan t:
                return VgNanoValue.Of(t.TotalSeconds);
            case Enum e:
                return VgNanoValue.Of(e.ToString());
            case EntityUid uid:
                return uid.IsValid() && entMan.EntityExists(uid)
                    ? VgNanoValue.Of(entMan.GetNetEntity(uid))
                    : VgNanoValue.Null;
            case NetEntity net:
                return VgNanoValue.Of(net);
            // Prototype ids are their id text (for <sprite proto>), not a map of the struct's fields.
            case EntProtoId proto:
                return VgNanoValue.Of(proto.Id);
            case IDictionary dict:
            {
                var fields = new Dictionary<string, VgNanoValue>();
                foreach (DictionaryEntry entry in dict)
                {
                    var key = entry.Key.ToString();
                    if (key != null)
                        fields[key] = From(entry.Value, entMan, depth + 1);
                }
                return VgNanoValue.Map(fields);
            }
            case IEnumerable list:
            {
                var items = new List<VgNanoValue>();
                foreach (var item in list)
                {
                    items.Add(From(item, entMan, depth + 1));
                }
                return VgNanoValue.List(items);
            }
        }

        var type = value.GetType();
        if (type.IsGenericType && (type.GetGenericTypeDefinition() == typeof(ProtoId<>) || type.GetGenericTypeDefinition() == typeof(EntProtoId<>)))
            return VgNanoValue.Of(value.ToString() ?? string.Empty);
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Nullable<>))
            return From(Convert.ChangeType(value, Nullable.GetUnderlyingType(type)!), entMan, depth);

        var map = new Dictionary<string, VgNanoValue>();
        foreach (var (name, get) in GetMembers(type))
        {
            map[name] = From(get(value), entMan, depth + 1);
        }
        return VgNanoValue.Map(map);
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
