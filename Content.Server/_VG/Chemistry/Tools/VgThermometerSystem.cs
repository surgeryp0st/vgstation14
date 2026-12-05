using System.Globalization;
using Content.Server.Popups;
using Content.Shared._VG.Body;
using Content.Shared._VG.Chemistry.Tools;
using Content.Shared._VG.Clothing;
using Content.Shared._VG.Combat;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Placeable;
using Content.Shared.Temperature.Components;
using Content.Server._VG.Chemistry.Machines;
using Robust.Shared.Audio.Systems;

namespace Content.Server._VG.Chemistry.Tools;

/// <summary>
///     vg13 thermometer.dm. On a container (or the one on a heater or cooler) it reads the reagents' temperature; on a
///     person, on help intent aiming at an uncovered mouth, it reads their body temperature after 2 seconds; on any other
///     intent a glass one is smashed over their head, splashing them with its mercury. Mercury thermometers read to the
///     nearest 5 C; the electronic one reads exactly, in C and K. Used in hand, it shows the last reading.
/// </summary>
public sealed partial class VgThermometerSystem : EntitySystem
{
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private VgClothingSystem _clothing = default!;
    [Dependency] private ReactiveSystem _reactive = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgThermometerComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<VgThermometerComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<VgThermometerComponent, VgThermometerDoAfterEvent>(OnDoAfter);
    }

    private void OnUseInHand(Entity<VgThermometerComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        _popup.PopupEntity(Loc.GetString("vg-thermometer-last", ("reading", ent.Comp.LastReading ?? "")), ent, args.User);
        args.Handled = true;
    }

    private void OnAfterInteract(Entity<VgThermometerComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        // The container on a heater, cooler or Bunsen burner.
        if ((HasComp<VgChemTemperComponent>(target) || HasComp<Content.Server._VG.Kitchen.VgBunsenBurnerComponent>(target)) &&
            TryComp<ItemPlacerComponent>(target, out var placer))
        {
            foreach (var held in placer.PlacedEntities)
            {
                target = held;
                break;
            }
        }

        if (HasComp<MobStateComponent>(target))
        {
            args.Handled = true;
            if (CompOrNull<VgIntentComponent>(args.User)?.Intent is { } intent && intent != VgIntent.Help)
            {
                CritFail(ent, target, args.User);
                return;
            }

            if (CompOrNull<VgIntentComponent>(args.User)?.Zone != VgLimbs.Mouth || MouthCovered(target))
                return;

            _popup.PopupEntity(Loc.GetString("vg-thermometer-start-mouth", ("user", args.User), ("target", target)), args.User, Robust.Shared.Player.Filter.PvsExcept(args.User), true);
            _popup.PopupEntity(Loc.GetString("vg-thermometer-start-mouth-self", ("target", target)), args.User, args.User);
            _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(2), new VgThermometerDoAfterEvent(), ent, target, ent)
            {
                BreakOnMove = true,
                NeedHand = true,
            });
            return;
        }

        if (Temperature(target) is not { } temperature)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("vg-thermometer-measure", ("target", target)), args.User, args.User);
        Read(ent, temperature, args.User);
    }

    private void OnDoAfter(Entity<VgThermometerComponent> ent, ref VgThermometerDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !TryComp<TemperatureComponent>(target, out var temp))
            return;

        args.Handled = true;
        Read(ent, temp.Temperature, args.User);
    }

    private float? Temperature(EntityUid target)
    {
        foreach (var (_, soln) in _solutions.EnumerateSolutions((target, null)))
        {
            return soln.Comp.Solution.Temperature;
        }

        return null;
    }

    /// <summary>vg13 measure_*_temperature(): round(T - 273.15, 5) C, or exact C and K for the electronic one.</summary>
    public string Read(Entity<VgThermometerComponent> ent, float kelvin, EntityUid? user)
    {
        var celsius = kelvin - 273.15f;
        var reading = ent.Comp.Electronic
            ? Loc.GetString("vg-thermometer-reading-electronic", ("c", celsius.ToString("0.##", CultureInfo.InvariantCulture)), ("k", kelvin.ToString("0.##", CultureInfo.InvariantCulture)))
            : Loc.GetString("vg-thermometer-reading", ("c", MathF.Round(celsius / 5) * 5));

        ent.Comp.LastTemperature = kelvin;
        ent.Comp.LastReading = reading;
        if (!ent.Comp.Electronic)
        {
            _appearance.SetData(ent, VgThermometerVisuals.Reading,
                kelvin >= 373.15f ? VgThermometerReading.High : kelvin <= 273.15f ? VgThermometerReading.Low : VgThermometerReading.Normal);
        }

        if (user != null)
            _popup.PopupEntity(Loc.GetString("vg-thermometer-reads", ("reading", reading)), user.Value, user.Value);
        return reading;
    }

    private bool MouthCovered(EntityUid target)
    {
        foreach (var slot in new[] { "head", "mask" })
        {
            if (_inventory.TryGetSlotEntity(target, slot, out var item) &&
                _clothing.Get(item.Value) is { } clothing &&
                (clothing.CoverageFlags & VgBodyParts.Mouth) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>vg13 crit_fail(): smashed over their head, its contents splashed on them, a broken thermometer left.</summary>
    private void CritFail(Entity<VgThermometerComponent> ent, EntityUid target, EntityUid user)
    {
        if (ent.Comp.Broken is not { } broken)
            return;

        _popup.PopupEntity(Loc.GetString("vg-thermometer-smash", ("user", user), ("target", target), ("item", ent.Owner)), user, Robust.Shared.Player.Filter.PvsExcept(user), true);
        _popup.PopupEntity(Loc.GetString("vg-thermometer-smash-self", ("target", target), ("item", ent.Owner)), user, user);

        foreach (var (_, soln) in _solutions.EnumerateSolutions((ent.Owner, null)))
        {
            var splash = _solutions.SplitSolution(soln, soln.Comp.Solution.Volume);
            _reactive.DoEntityReaction(target, splash, ReactionMethod.Touch);
        }

        _audio.PlayPvs(ent.Comp.BreakSound, Transform(user).Coordinates);
        _hands.TryDrop(user, ent.Owner);
        Spawn(broken, Transform(user).Coordinates);
        QueueDel(ent);
    }
}
