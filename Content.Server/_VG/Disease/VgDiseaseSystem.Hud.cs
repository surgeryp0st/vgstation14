// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Disease;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Server._VG.Disease;

// vg13 pathogen_hud.dm: what science goggles show. The marks are components only sent to those who have the HUD on.
public sealed partial class VgDiseaseSystem
{
    [Dependency] private ISharedPlayerManager _playerManager = default!;
    [Dependency] private Robust.Shared.Audio.Systems.SharedAudioSystem _hudAudio = default!;
    [Dependency] private Content.Shared.Popups.SharedPopupSystem _hudPopup = default!;

    private static readonly SoundSpecifier HudClick = new SoundPathSpecifier("/Audio/_VG/Misc/click.ogg");
    private static readonly TimeSpan HudInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextHud;
    private readonly HashSet<EntityUid> _hudViewers = new();
    private readonly HashSet<EntityUid> _hudMarked = new();
    private readonly List<EntityUid> _hudStale = new();

    private void InitializeHud()
    {
        SubscribeLocalEvent<VgPathogenMarkComponent, ComponentGetStateAttemptEvent>(OnMarkGetState);
        SubscribeLocalEvent<VgPathogenHudComponent, UseInHandEvent>(OnHudUse);
        SubscribeLocalEvent<VgPathogenHudComponent, GetVerbsEvent<ActivationVerb>>(OnHudVerbs);
    }

    /// <summary>The mob wears a pathogen HUD over its eyes, switched on.</summary>
    public bool SeesPathogens(EntityUid mob)
    {
        return _inventory.TryGetSlotEntity(mob, "eyes", out var eyes)
               && TryComp<VgPathogenHudComponent>(eyes, out var hud) && hud.On;
    }

    private void OnMarkGetState(Entity<VgPathogenMarkComponent> ent, ref ComponentGetStateAttemptEvent args)
    {
        // A null player is a replay or a full-state save.
        if (args.Player?.AttachedEntity is not { } mob || !SeesPathogens(mob))
            args.Cancelled = args.Player != null;
    }

    private void OnHudUse(Entity<VgPathogenHudComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        ToggleHud(ent, args.User);
    }

    private void OnHudVerbs(Entity<VgPathogenHudComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;
        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("vg-pathogen-hud-verb"),
            Act = () => ToggleHud(ent, user),
        });
    }

    /// <summary>vg13 /obj/item/clothing/glasses/scanner toggle().</summary>
    public void ToggleHud(Entity<VgPathogenHudComponent> ent, EntityUid user)
    {
        ent.Comp.On = !ent.Comp.On;
        Dirty(ent);
        _hudAudio.PlayPvs(HudClick, user, AudioParams.Default.WithVolume(-8f));
        _hudPopup.PopupEntity(Loc.GetString(ent.Comp.On ? "vg-pathogen-hud-on" : "vg-pathogen-hud-off"), user, user);
        _nextHud = TimeSpan.Zero;
    }

    /// <summary>
    ///     Keeps the marks in step with what is infected (vg13's infected_items, infected_contact_mobs,
    ///     infected_cleanables and pathogen_clouds lists), and sends them afresh when someone new can see them.
    /// </summary>
    private void UpdateHud()
    {
        if (_timing.CurTime < _nextHud)
            return;
        _nextHud = _timing.CurTime + HudInterval;

        _hudMarked.Clear();

        var contaminated = EntityQueryEnumerator<VgPathogenContaminatedComponent>();
        while (contaminated.MoveNext(out var uid, out var comp))
        {
            if (comp.Diseases.Count > 0)
                Mark(uid, HasComp<ItemComponent>(uid) ? VgPathogenMark.Contact : VgPathogenMark.Blood);
        }

        var clouds = EntityQueryEnumerator<VgPathogenCloudComponent>();
        while (clouds.MoveNext(out var uid, out _))
        {
            Mark(uid, VgPathogenMark.Airborne);
        }

        // vg13 AddToGoggleView(): only what spreads by touch or grows on suits shows on its carrier.
        var carriers = EntityQueryEnumerator<VgDiseaseCarrierComponent>();
        while (carriers.MoveNext(out var uid, out var carrier))
        {
            foreach (var disease in carrier.Diseases.Values)
            {
                if ((disease.Spread & (VgSpread.Contact | VgSpread.Colony)) == 0)
                    continue;
                Mark(uid, VgPathogenMark.Contact);
                break;
            }
        }

        _hudStale.Clear();
        var marks = EntityQueryEnumerator<VgPathogenMarkComponent>();
        while (marks.MoveNext(out var uid, out _))
        {
            if (!_hudMarked.Contains(uid))
                _hudStale.Add(uid);
        }
        foreach (var uid in _hudStale)
        {
            RemComp<VgPathogenMarkComponent>(uid);
        }

        // Someone who just put the goggles on (or switched them on) has none of the marks yet.
        var newViewer = false;
        var viewers = new HashSet<EntityUid>();
        foreach (var session in _playerManager.Sessions)
        {
            if (session.AttachedEntity is not { } mob || !SeesPathogens(mob))
                continue;
            viewers.Add(mob);
            newViewer |= !_hudViewers.Contains(mob);
        }
        _hudViewers.Clear();
        _hudViewers.UnionWith(viewers);

        if (!newViewer)
            return;
        var all = EntityQueryEnumerator<VgPathogenMarkComponent>();
        while (all.MoveNext(out var uid, out var mark))
        {
            Dirty(uid, mark);
        }
    }

    private void Mark(EntityUid uid, VgPathogenMark kind)
    {
        _hudMarked.Add(uid);
        var mark = EnsureComp<VgPathogenMarkComponent>(uid);
        if (mark.Kind == kind)
            return;
        mark.Kind = kind;
        Dirty(uid, mark);
    }
}
