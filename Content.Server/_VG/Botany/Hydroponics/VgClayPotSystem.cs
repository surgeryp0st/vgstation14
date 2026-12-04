using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Popups;
using Content.Shared.Burial.Components;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>
///     vg13 clay pots (hydro_tools.dm /obj/item/claypot) and potted plants (flora.dm
///     /obj/structure/flora/pottedplant/claypot). The transplant itself is the tray's (VgHydroTraySystem.Plots).
/// </summary>
public sealed class VgClayPotSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private VgPopupSystem _vgPopup = default!;

    private static readonly ProtoId<TagPrototype> BotanyShovelTag = "BotanyShovel";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgClayPotComponent, InteractUsingEvent>(OnPotInteractUsing);
        SubscribeLocalEvent<VgClayPotComponent, LandEvent>(OnLand);
        SubscribeLocalEvent<VgPottedPlantComponent, InteractUsingEvent>(OnPottedInteractUsing);
        SubscribeLocalEvent<VgPottedPlantComponent, VgUnpotDoAfterEvent>(OnUnpot);
        SubscribeLocalEvent<VgPottedPlantComponent, ExaminedEvent>(OnExamined);
    }

    private bool IsShovel(EntityUid uid) => HasComp<ShovelComponent>(uid) || _tag.HasTag(uid, BotanyShovelTag);

    private void Self(EntityUid user, string key, params (string, object)[] args)
    {
        _vgPopup.Self(user, VgChatFormat.Wrap(key, args), null);
    }

    // ------------------------------------------------------------------ /obj/item/claypot

    private void OnPotInteractUsing(Entity<VgClayPotComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<VgGrownComponent>(args.Used))
            Self(args.User, "vg-claypot-transplant-hint");
        else if (IsShovel(args.Used))
            Self(args.User, "vg-claypot-nothing", ("pot", ent.Owner));
        else
            return;
        args.Handled = true;
    }

    /// <summary>vg13 throw_impact(): prob(40) to smash into clay fragments.</summary>
    private void OnLand(Entity<VgClayPotComponent> ent, ref LandEvent args)
    {
        if (!_random.Prob(ent.Comp.ShatterChance))
            return;

        var coords = Transform(ent).Coordinates;
        _audio.PlayPvs(ent.Comp.ShatterSound, coords);
        _vgPopup.Visible(ent, VgChatFormat.Wrap("vg-claypot-smashed", ("pot", ent.Owner)), null, null);
        Spawn(ent.Comp.Fragments, coords.Offset(_random.NextVector2(3f / 32f)));
        QueueDel(ent);
    }

    // ------------------------------------------------------------------ /obj/structure/flora/pottedplant/claypot

    private void OnPottedInteractUsing(Entity<VgPottedPlantComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (IsShovel(args.Used) && !string.IsNullOrEmpty(ent.Comp.PlantName))
        {
            args.Handled = true;
            Self(args.User, "vg-potted-dig-start", ("plant", ent.Comp.PlantName), ("pot", ent.Owner));
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, ent.Comp.DigDelay, new VgUnpotDoAfterEvent(), ent, ent, args.Used)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                NeedHand = true,
            });
            return;
        }

        if (HasComp<VgGrownComponent>(args.Used))
        {
            args.Handled = true;
            Self(args.User, "vg-potted-already", ("pot", ent.Owner));
        }
    }

    private void OnUnpot(Entity<VgPottedPlantComponent> ent, ref VgUnpotDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;
        args.Handled = true;

        _audio.PlayPvs(ent.Comp.DigSound, ent);
        _vgPopup.Visible(args.User,
            VgChatFormat.Wrap("vg-potted-dig-others", ("user", args.User), ("plant", ent.Comp.PlantName), ("pot", ent.Owner)),
            VgChatFormat.Wrap("vg-potted-dig-self", ("plant", ent.Comp.PlantName), ("pot", ent.Owner)),
            null);
        Spawn(ent.Comp.Pot, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    private void OnExamined(Entity<VgPottedPlantComponent> ent, ref ExaminedEvent args)
    {
        if (!string.IsNullOrEmpty(ent.Comp.PlantName))
            args.PushMarkup(Loc.GetString("vg-potted-examine", ("plant", ent.Comp.PlantName)));
    }
}
