using System.Globalization;
using System.IO;
using System.Linq;
using YamlDotNet.RepresentationModel;

namespace Content.Shared._VG.NanoUI;

/// <summary>Reads YAML into a <see cref="VgNanoValue"/>, for template previews' sample data.</summary>
public static class VgNanoYaml
{
    public static VgNanoValue Parse(string yaml)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        if (stream.Documents.Count == 0)
            return VgNanoValue.Map(new Dictionary<string, VgNanoValue>());
        return Convert(stream.Documents[0].RootNode);
    }

    private static VgNanoValue Convert(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode map:
            {
                var fields = new Dictionary<string, VgNanoValue>();
                foreach (var (key, value) in map) // not map.Children: the client sandbox refuses it
                {
                    if (key is YamlScalarNode { Value: { } k })
                        fields[k] = Convert(value);
                }
                return VgNanoValue.Map(fields);
            }
            case YamlSequenceNode seq:
                return VgNanoValue.List(seq.Children.Select(Convert).ToList());
            case YamlScalarNode scalar:
            {
                var text = scalar.Value ?? string.Empty;
                if (scalar.Style is YamlDotNet.Core.ScalarStyle.SingleQuoted or YamlDotNet.Core.ScalarStyle.DoubleQuoted)
                    return VgNanoValue.Of(text);
                switch (text)
                {
                    case "" or "~" or "null":
                        return VgNanoValue.Null;
                    case "true":
                        return VgNanoValue.True;
                    case "false":
                        return VgNanoValue.False;
                }
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                    return VgNanoValue.Of(n);
                return VgNanoValue.Of(text);
            }
        }
        return VgNanoValue.Null;
    }
}
