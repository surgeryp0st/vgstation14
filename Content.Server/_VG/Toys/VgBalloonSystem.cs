using Content.Server.Atmos.EntitySystems;
using Content.Server.Stack;
using Content.Shared._VG.Body;
using Content.Shared._VG.Breathing;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared._VG.Toys;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Weapons.Melee;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.Toys;

/// <summary>
///     vg13 balloons (toys.dm): blown up in hand with your breath, or on a gas tank with its gas; a sharp thing pops one,
///     letting its gas out; cable ties a string on. Latex gloves on a tank make two glove balloons. See
///     <see cref="VgBalloonComponent"/>. Not ported: long and shaped balloons, popping by bullets or fire.
/// </summary>
public sealed class VgBalloonSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgSpeciesSystem _species = default!;

    /// <summary>vg13 /obj/item/clothing/gloves/latex.</summary>
    private static readonly EntProtoId LatexGloves = "ClothingHandsGlovesLatex";

    private static readonly EntProtoId GloveBalloon = "VgBalloonGlove";
    private static readonly ProtoId<StackPrototype> Cable = "Cable";

    private static readonly SoundSpecifier InflateSound = new SoundPathSpecifier("/Audio/_VG/Misc/balloon_inflate.ogg");
    private static readonly SoundSpecifier PopSound = new SoundPathSpecifier("/Audio/_VG/Misc/balloon_pop.ogg");

    /// <summary>The gas inside inflated balloons.</summary>
    private readonly Dictionary<EntityUid, GasMixture> _air = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgBalloonComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<VgBalloonComponent, ComponentShutdown>((uid, _, _) => _air.Remove(uid));
        SubscribeLocalEvent<VgBalloonComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgBalloonComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<GasTankComponent, InteractUsingEvent>(OnTankInteractUsing);
    }

    private void OnMapInit(Entity<VgBalloonComponent> ent, ref MapInitEvent args)
    {
        if (!ent.Comp.RandomColor || ent.Comp.Color != null)
            return;
        ent.Comp.Color = new Color((byte) _random.Next(256), (byte) _random.Next(256), (byte) _random.Next(256));
        Dirty(ent);
    }

    public GasMixture? Air(EntityUid balloon)
    {
        return _air.GetValueOrDefault(balloon);
    }

    /// <summary>vg13 attack_self(): a human with lungs blows it up.</summary>
    private void OnUseInHand(Entity<VgBalloonComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || ent.Comp.Inflated == null)
            return;
        args.Handled = true;
        if (HasComp<VgBodyComponent>(args.User) && !HasLungs(args.User))
        {
            _popup.Self(args.User, Loc.GetString("vg-balloon-no-lungs", ("balloon", ent.Owner)), null, PopupType.Small);
            return;
        }
        Inflate(ent, args.User, null);
    }

    private bool HasLungs(EntityUid uid)
    {
        if (_species.Get(uid)?.NoBreathe == true || !TryComp<VgBodyComponent>(uid, out var body))
            return false;
        foreach (var organ in body.Organs.Values)
        {
            if (organ.Id == VgOrgans.Lungs)
                return true;
        }
        return false;
    }

    /// <summary>vg13 inflate(): with your breath (half a mole of what your lungs breathe out), or with a tank's gas.</summary>
    public EntityUid? Inflate(Entity<VgBalloonComponent> ent, EntityUid? user, GasMixture? from)
    {
        if (ent.Comp.Inflated is not { } inflatedProto)
            return null;
        var coords = Transform(user ?? ent.Owner).Coordinates;
        var inflated = Spawn(inflatedProto, coords);
        if (TryComp<VgBalloonComponent>(inflated, out var inflatedComp))
        {
            inflatedComp.Color = ent.Comp.Color;
            Dirty(inflated, inflatedComp);
        }

        var volume = ent.Comp.Volume;
        GasMixture air;
        if (from == null)
        {
            air = new GasMixture(volume) { Temperature = Atmospherics.T20C };
            if (user != null && HasComp<VgBodyComponent>(user))
            {
                if (TryComp<VgBreathingComponent>(user, out var breathing))
                    air.AdjustMoles(breathing.WasteGas, 0.5f);
            }
            else
            {
                air.AdjustMoles(Gas.CarbonDioxide, 0.5f);
            }
        }
        else
        {
            var moles = Atmospherics.OneAtmosphere * volume / (Atmospherics.R * from.Temperature);
            air = from.Remove(moles);
            air.Volume = volume;
        }
        _air[inflated] = air;

        if (user != null)
        {
            _hands.TryDrop(user.Value, ent.Owner, checkActionBlocker: false);
            _hands.PickupOrDrop(user.Value, inflated);
            _popup.Self(user.Value, Loc.GetString("vg-balloon-blow", ("balloon", ent.Owner)), null, PopupType.Small);
        }
        _audio.PlayPvs(InflateSound, coords);
        QueueDel(ent);
        return inflated;
    }

    private void OnInteractUsing(Entity<VgBalloonComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || ent.Comp.Inflated != null)
            return;

        // vg13: SHARP_TIP or HOT_EDGE pops it.
        if (CompOrNull<MeleeWeaponComponent>(args.Used)?.Damage.VgSharpness > 0)
        {
            args.Handled = true;
            _popup.Visible(args.User, Loc.GetString("vg-balloon-pop-others", ("user", args.User), ("balloon", ent.Owner)),
                Loc.GetString("vg-balloon-pop-self", ("balloon", ent.Owner)), null);
            Pop(ent);
            return;
        }

        if (ent.Comp.Strung is { } strung && TryComp<StackComponent>(args.Used, out var stack) && stack.StackTypeId == Cable)
        {
            args.Handled = true;
            if (!_stacks.TryUse((args.Used, stack), 1))
                return;
            _popup.Self(args.User, Loc.GetString("vg-balloon-string", ("cable", args.Used), ("balloon", ent.Owner)), null,
                PopupType.Small);
            var tied = Spawn(strung, Transform(ent).Coordinates);
            if (TryComp<VgBalloonComponent>(tied, out var tiedComp))
            {
                tiedComp.Color = ent.Comp.Color;
                Dirty(tied, tiedComp);
            }
            if (_air.Remove(ent, out var air))
                _air[tied] = air;
            QueueDel(ent);
        }
    }

    /// <summary>vg13 pop(): the gas goes into the room.</summary>
    public void Pop(Entity<VgBalloonComponent> ent)
    {
        _audio.PlayPvs(PopSound, Transform(ent).Coordinates);
        if (_air.Remove(ent, out var air))
            _atmos.MergeContainingMixture(ent.Owner, air);
        QueueDel(ent);
    }

    /// <summary>vg13 tank attackby(): a balloon or latex gloves are blown up from the tank, if it has an atmosphere in it.</summary>
    private void OnTankInteractUsing(Entity<GasTankComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;
        var balloon = TryComp<VgBalloonComponent>(args.Used, out var balloonComp) && balloonComp.Inflated != null;
        var gloves = MetaData(args.Used).EntityPrototype?.ID == LatexGloves.Id;
        if (!balloon && !gloves)
            return;
        args.Handled = true;

        var tankAir = ent.Comp.Air;
        if (tankAir.Pressure < Atmospherics.OneAtmosphere)
        {
            _popup.Self(args.User, Loc.GetString("vg-balloon-tank-empty"), null);
            return;
        }
        _popup.Self(args.User, Loc.GetString("vg-balloon-tank-inflate", ("balloon", args.Used), ("tank", ent.Owner)), null,
            PopupType.Small);

        if (balloon)
        {
            Inflate((args.Used, balloonComp!), args.User, tankAir);
            return;
        }

        _hands.TryDrop(args.User, args.Used, checkActionBlocker: false);
        var coords = Transform(args.User).Coordinates;
        for (var i = 0; i < 2; i++)
        {
            var glove = Spawn(GloveBalloon, coords);
            Inflate((glove, Comp<VgBalloonComponent>(glove)), args.User, tankAir);
        }
        QueueDel(args.Used);
    }
}
