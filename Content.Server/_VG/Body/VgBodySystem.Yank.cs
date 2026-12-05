using Content.Shared._VG.Body;
using Content.Shared.DoAfter;
using Content.Shared.Verbs;

namespace Content.Server._VG.Body;

public sealed partial class VgBodySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    /// <summary>vg13 do_after(U, src, 80).</summary>
    private static readonly TimeSpan YankDelay = TimeSpan.FromSeconds(8);

    private void InitializeYank()
    {
        SubscribeLocalEvent<VgBodyComponent, GetVerbsEvent<Verb>>(OnYankVerbs);
        SubscribeLocalEvent<VgBodyComponent, VgYankOutDoAfterEvent>(OnYankDoAfter);
    }

    /// <summary>
    ///     vg13 "Yank out object": one verb for each thing stuck in them that's big enough to pull out by hand.
    /// </summary>
    private void OnYankVerbs(Entity<VgBodyComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var user = args.User;
        foreach (var (item, _) in VisibleEmbedded(ent))
        {
            var embedded = item;
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("vg-yank-verb", ("item", Name(embedded))),
                Message = Loc.GetString("vg-yank-verb-desc"),
                Act = () => StartYank(ent, user, embedded),
            });
        }
    }

    public bool StartYank(Entity<VgBodyComponent> ent, EntityUid user, EntityUid item)
    {
        var found = VisibleEmbedded(ent).Find(e => e.Item == item);
        if (found.Item == default)
            return false;

        var limbName = Loc.GetString(found.Limb.Name);
        _vgPopup.Self(user, user == ent.Owner
                ? Loc.GetString("vg-yank-grip-self", ("item", Name(item)), ("limb", limbName))
                : Loc.GetString("vg-yank-grip", ("item", Name(item)), ("target", ent.Owner), ("limb", limbName)),
            null);

        // vg13 U.bloody_hands(S).
        SurgeryBlood(ent, user, null, false);

        return _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, user, YankDelay, new VgYankOutDoAfterEvent(),
            ent, ent, item)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void OnYankDoAfter(Entity<VgBodyComponent> ent, ref VgYankOutDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } item)
            return;

        args.Handled = YankOut(ent, args.User, item);
    }
}
