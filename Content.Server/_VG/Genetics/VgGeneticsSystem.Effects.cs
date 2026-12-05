using System.Linq;
using System.Text;
using Content.Server.Chat.Systems;
using Content.Shared._VG.Genetics;
using Content.Shared._VG.Life;
using Content.Shared._VG.Nutrition;
using Content.Shared._VG.Status;
using Content.Shared.Chat;
using Content.Shared.Chemistry;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Systems;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Genetics;

/// <summary>
///     What vg13's disability genes do while active: OnMobLife() (handle_mutations_and_radiation.dm,
///     handle_disabilities.dm) and OnSay() speech changes. Disabilities shared with character setup are handled by
///     <see cref="Preferences.VgHandicapSystem"/>.
/// </summary>
public sealed partial class VgGeneticsSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VgStatusSystem _status = default!;

    public static readonly ProtoId<VgGenePrototype> Hallucinate = "VgGeneHallucinate";
    public static readonly ProtoId<VgGenePrototype> Cough = "VgGeneCough";
    public static readonly ProtoId<VgGenePrototype> Tourettes = "VgGeneTourettes";
    public static readonly ProtoId<VgGenePrototype> Nervous = "VgGeneNervousness";
    public static readonly ProtoId<VgGenePrototype> Dizzy = "VgGeneDizzy";
    public static readonly ProtoId<VgGenePrototype> Elvis = "VgGeneElvis";
    public static readonly ProtoId<VgGenePrototype> Fat = "VgGeneFat";
    public static readonly ProtoId<VgGenePrototype> Lisp = "VgGeneLisp";
    public static readonly ProtoId<VgGenePrototype> Loud = "VgGeneLoud";
    public static readonly ProtoId<VgGenePrototype> Smile = "VgGeneSmile";
    public static readonly ProtoId<VgGenePrototype> Swedish = "VgGeneSwedish";
    public static readonly ProtoId<VgGenePrototype> Unintelligible = "VgGeneUnintelligible";
    public static readonly ProtoId<VgGenePrototype> Whisper = "VgGeneWhisper";

    private static readonly string[] Swears = { "SHIT", "PISS", "FUCK", "CUNT", "COCKSUCKER", "MOTHERFUCKER", "TITS" };
    private const int VgFatOverEat = 600;

    private void InitializeEffects()
    {
        SubscribeLocalEvent<VgDnaComponent, VgLifeTickEvent>(OnLifeTick);
        SubscribeLocalEvent<VgDnaComponent, AccentGetEvent>(OnAccent);
        SubscribeLocalEvent<VgDnaComponent, ReactionEntityEvent>(OnReaction);
    }

    /// <summary>vg13 /datum/reagent/mutagen and its subtypes.</summary>
    private static readonly HashSet<string> Mutagens = new() { "UnstableMutagen", "metastable" };

    /// <summary>
    ///     vg13 mutagen reaction_mob(): splashed on (a third of the time) or taken in, a random gene's block goes on
    ///     (98% a bad one), the genes are checked, and an identity block changes at most once a second.
    /// </summary>
    private void OnReaction(Entity<VgDnaComponent> ent, ref ReactionEntityEvent args)
    {
        if (!Mutagens.Contains(args.Reagent.ID))
            return;

        if (args.Method == ReactionMethod.Touch && !_random.Prob(0.33f))
            return;

        if (_random.Prob(0.98f))
            RandMutBad(ent);
        else
            RandMutGood(ent);

        DomutCheck(ent);

        var now = _timing.CurTime;
        if (ent.Comp.LastAppearanceMutation is not { } last || last + TimeSpan.FromSeconds(1) < now)
        {
            RandMutIdentity(ent);
            ent.Comp.LastAppearanceMutation = now;
        }
    }

    private void OnActivated(EntityUid uid, VgGenePrototype gene)
    {
        // vg13 fat gene: overeatduration up to 600, so M_FAT comes on.
        if (gene.ID == Fat && TryComp<VgNutritionComponent>(uid, out var nutrition) && nutrition.OverEatDuration < 500)
        {
            nutrition.OverEatDuration = VgFatOverEat;
            Dirty(uid, nutrition);
        }
    }

    private void OnDeactivated(EntityUid uid, VgGenePrototype gene)
    {
        if (gene.ID == Fat && TryComp<VgNutritionComponent>(uid, out var nutrition))
        {
            nutrition.OverEatDuration = Math.Max(0, nutrition.OverEatDuration - VgFatOverEat);
            Dirty(uid, nutrition);
        }
    }

    private void OnLifeTick(Entity<VgDnaComponent> ent, ref VgLifeTickEvent args)
    {
        var genes = ent.Comp.ActiveGenes;
        if (genes.Count == 0 || _mobState.IsDead(ent))
            return;

        // vg13 gene.OnMobLife().
        if (genes.Contains(Nervous) && _random.Prob(0.1f))
            _status.Stutter(ent, 10);

        if (genes.Contains(Dizzy))
            _status.Dizzy(ent, 300);

        if (genes.Contains(Elvis) && _random.Prob(0.15f))
        {
            var key = _random.Prob(0.5f)
                ? Loc.GetString("vg-gene-elvis-dance", ("user", ent.Owner), ("moves", Loc.GetString($"vg-gene-elvis-moves-{_random.Next(1, 11)}")))
                : Loc.GetString($"vg-gene-elvis-act-{_random.Next(1, 8)}", ("user", ent.Owner));
            _chat.TrySendInGameICMessage(ent, key, InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);
        }

        // vg13 handle_disabilities(): hallucinations come in bursts.
        if (genes.Contains(Hallucinate) && _random.Prob(0.04f) && _status.GetHallucination(ent) < 1)
            _status.AddHallucination(ent, 20);

        // vg13 avoids stunlocks: nothing below while paralysed.
        if (_status.IsParalysed(ent))
            return;

        if (genes.Contains(Cough) && _random.Prob(0.05f))
        {
            _hands.TryDrop(ent.Owner, checkActionBlocker: false);
            _chat.TryEmoteWithChat(ent, "Cough", ignoreActionBlocker: true);
        }

        if (genes.Contains(Tourettes))
        {
            if (_random.Prob(0.07f))
                _chat.TrySendInGameICMessage(ent, _random.Pick(Swears), InGameICChatType.Speak, false, ignoreActionBlocker: true);

            if (_random.Prob(0.03f))
                _chat.TrySendInGameICMessage(ent, Loc.GetString("vg-gene-twitch"), InGameICChatType.Emote, ChatTransmitRange.Normal, ignoreActionBlocker: true);

            if (_random.Prob(0.1f))
                _status.Jitter(ent, 10);
        }
    }

    /// <summary>vg13 OnSay(): the speech filters, then the genes that rewrite the whole line.</summary>
    private void OnAccent(Entity<VgDnaComponent> ent, ref AccentGetEvent args)
    {
        var genes = ent.Comp.ActiveGenes;
        if (genes.Count == 0 || string.IsNullOrEmpty(args.Message))
            return;

        var message = args.Message;
        foreach (var id in genes.OrderBy(g => g.Id))
        {
            if (!_prototypes.TryIndex(id, out var gene) || gene.SpeechFilter is not { } filterId)
                continue;

            if (_prototypes.TryIndex(filterId, out var filter))
                message = filter.Filter(message, list => _random.Pick(list));
        }

        if (genes.Contains(Smile) && _random.Prob(0.3f))
            message += " check your privilege.";

        if (genes.Contains(Swedish) && _random.Prob(0.3f))
            message += " Bork" + _random.Pick(new[] { "", ", bork", ", bork, bork" }) + "!";

        if (genes.Contains(Lisp))
            message = LispSpeech(message);

        if (genes.Contains(Unintelligible))
            message = Scramble(message);

        if (genes.Contains(Loud))
            message = LoudSpeech(message);

        args.Message = message;
    }

    /// <summary>vg13 lisp gene: "ss" to "thh", "s" to "th".</summary>
    public static string LispSpeech(string message)
    {
        return message.Replace("ss", "thh").Replace("s", "th");
    }

    /// <summary>vg13 loud gene: every sentence yelled.</summary>
    public static string LoudSpeech(string message)
    {
        return message.Replace(".", "!").Replace("?", "?!").Replace("!", "!!").ToUpperInvariant();
    }

    /// <summary>vg13 unintelligable gene: the words shuffled, punctuation dropped, shouted.</summary>
    private string Scramble(string message)
    {
        var words = message.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        var result = new List<string>();
        while (words.Count > 0)
        {
            var word = _random.PickAndTake(words).TrimEnd('.', ',', ';', '!', ':', '?');
            if (word.Length > 0)
                result.Add(word);
        }

        return string.Join(' ', result).ToUpperInvariant() + "!!";
    }

    /// <summary>vg13 M_WHISPER: everything said comes out as a whisper.</summary>
    public bool ForcesWhisper(EntityUid uid)
    {
        return HasGene(uid, Whisper);
    }
}
