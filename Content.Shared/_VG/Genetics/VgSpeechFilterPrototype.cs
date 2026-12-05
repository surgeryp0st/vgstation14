using System.Text.RegularExpressions;
using Robust.Shared.Prototypes;

namespace Content.Shared._VG.Genetics;

/// <summary>
///     vg13's /datum/speech_filter (genes/speech.dm): regex replacements run over what a mob says, in order.
/// </summary>
[Prototype("vgSpeechFilter")]
public sealed partial class VgSpeechFilterPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public List<VgSpeechFilterRule> Rules = new();

    /// <summary>vg13 FilterSpeech(). <paramref name="pick"/> picks one of several replacements.</summary>
    public string Filter(string message, Func<IReadOnlyList<string>, string> pick)
    {
        foreach (var rule in Rules)
        {
            message = rule.Apply(message, pick);
        }

        return message;
    }
}

[DataDefinition]
public sealed partial class VgSpeechFilterRule
{
    /// <summary>The regex (vg13's, with \b and groups).</summary>
    [DataField(required: true)]
    public string Pattern = string.Empty;

    /// <summary>One replacement (may use $1), or several to pick from for each match (addPickReplacement).</summary>
    [DataField(required: true)]
    public List<string> Replace = new();

    /// <summary>vg13 addWordReplacement(): only whole words.</summary>
    [DataField]
    public bool Word;

    [DataField]
    public bool CaseSensitive;

    private Regex? _regex;

    public string Apply(string message, Func<IReadOnlyList<string>, string> pick)
    {
        if (Replace.Count == 0)
            return message;

        _regex ??= new Regex(Word ? $@"\b{Pattern}\b" : Pattern,
            CaseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);

        return Replace.Count == 1
            ? _regex.Replace(message, Replace[0])
            : _regex.Replace(message, _ => pick(Replace));
    }
}
