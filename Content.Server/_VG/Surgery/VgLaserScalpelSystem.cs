using Content.Shared._VG.Chat;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Surgery;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;

namespace Content.Server._VG.Surgery;

/// <summary>vg13 /obj/item/tool/scalpel/laser: see <see cref="VgLaserScalpelComponent"/>.</summary>
public sealed class VgLaserScalpelSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly SoundSpecifier ScrewdriverSound = new SoundPathSpecifier("/Audio/Items/screwdriver.ogg");

    public override void Initialize()
    {
        SubscribeLocalEvent<VgLaserScalpelComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgLaserScalpelComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgLaserScalpelComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgLaserScalpelComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgLaserScalpelComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInit(Entity<VgLaserScalpelComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Slot = _containers.EnsureContainer<ContainerSlot>(ent, VgLaserScalpelComponent.ContainerId);
    }

    private void OnMapInit(Entity<VgLaserScalpelComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Slot.ContainedEntity == null)
            _containers.Insert(Spawn(ent.Comp.Cautery), ent.Comp.Slot);
    }

    private void Chat(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, VgHtml.ToMarkup(Loc.GetString(key, args)), null);
    }

    /// <summary>vg13 attack_self(): switch modes, if the cautery is there.</summary>
    private void OnUseInHand(Entity<VgLaserScalpelComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;
        Toggle(ent, args.User);
    }

    public void Toggle(Entity<VgLaserScalpelComponent> ent, EntityUid user)
    {
        if (!ent.Comp.CauteryMode && ent.Comp.Slot.ContainedEntity == null)
        {
            Chat(user, "vg-laser-scalpel-no-cautery", ("scalpel", Name(ent)));
            return;
        }

        Chat(user, ent.Comp.CauteryMode ? "vg-laser-scalpel-cut-mode" : "vg-laser-scalpel-cautery-mode");
        ent.Comp.CauteryMode = !ent.Comp.CauteryMode;
        Dirty(ent);
    }

    /// <summary>vg13 attackby(): a screwdriver in cautery mode takes the cautery off; a laser cautery goes on.</summary>
    private void OnInteractUsing(Entity<VgLaserScalpelComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_tools.HasQuality(args.Used, "Screwing"))
        {
            if (!ent.Comp.CauteryMode || ent.Comp.Slot.ContainedEntity is not { } held)
                return;

            args.Handled = true;
            _containers.Remove(held, ent.Comp.Slot);
            _audio.PlayPvs(ScrewdriverSound, ent, AudioParams.Default.WithVolume(-10));
            Chat(args.User, "vg-laser-scalpel-detach", ("cautery", Name(held)), ("scalpel", Name(ent)));
            ent.Comp.CauteryMode = false;
            Dirty(ent);
            return;
        }

        if (MetaData(args.Used).EntityPrototype?.ID != ent.Comp.Cautery.Id && !HasComp<VgLaserCauteryComponent>(args.Used))
            return;

        args.Handled = true;
        if (ent.Comp.Slot.ContainedEntity != null)
        {
            Chat(args.User, "vg-laser-scalpel-already", ("scalpel", Name(ent)));
            return;
        }

        if (!_hands.TryDrop(args.User, args.Used) || !_containers.Insert(args.Used, ent.Comp.Slot))
            return;

        _audio.PlayPvs(ScrewdriverSound, ent, AudioParams.Default.WithVolume(-10));
        Chat(args.User, "vg-laser-scalpel-attach", ("cautery", Name(args.Used)), ("scalpel", Name(ent)));
    }

    private void OnExamined(Entity<VgLaserScalpelComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(ent.Comp.CauteryMode ? "vg-laser-scalpel-examine-cautery" : "vg-laser-scalpel-examine-cut",
            ("scalpel", Name(ent))));
    }
}
