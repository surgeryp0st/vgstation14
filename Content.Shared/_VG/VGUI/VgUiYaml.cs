using System.Globalization;
using System.IO;
using System.Linq;
using YamlDotNet.RepresentationModel;

namespace Content.Shared._VG.VGUI;

/// <summary>Reads YAML into a <see cref="VgUiValue"/>, for template previews' sample data.</summary>
public static class VgUiYaml
{
    public static VgUiValue Parse(string yaml)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        if (stream.Documents.Count == 0)
            return VgUiValue.Map(new Dictionary<string, VgUiValue>());
        return Convert(stream.Documents[0].RootNode);
    }

    private static VgUiValue Convert(YamlNode node)
    {
        switch (node)
        {
            case YamlMappingNode map:
            {
                var fields = new Dictionary<string, VgUiValue>();
                foreach (var (key, value) in map) // not map.Children: the client sandbox refuses it
                {
                    if (key is YamlScalarNode { Value: { } k })
                        fields[k] = Convert(value);
                }
                return VgUiValue.Map(fields);
            }
            case YamlSequenceNode seq:
                return VgUiValue.List(seq.Children.Select(Convert).ToList());
            case YamlScalarNode scalar:
            {
                var text = scalar.Value ?? string.Empty;
                if (scalar.Style is YamlDotNet.Core.ScalarStyle.SingleQuoted or YamlDotNet.Core.ScalarStyle.DoubleQuoted)
                    return VgUiValue.Of(text);
                switch (text)
                {
                    case "" or "~" or "null":
                        return VgUiValue.Null;
                    case "true":
                        return VgUiValue.True;
                    case "false":
                        return VgUiValue.False;
                }
                if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                    return VgUiValue.Of(n);
                return VgUiValue.Of(text);
            }
        }
        return VgUiValue.Null;
    }
}
