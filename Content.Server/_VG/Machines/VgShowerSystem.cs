using Content.Server.Popups;
using Content.Shared._VG.Machines;
using Content.Shared._VG.Temperature;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Forensics.Components;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._VG.Machines;

/// <summary>
///     vg13 shower (watercloset.dm): attack_hand() turns it on or off and, turning on, washes everything on its turf;
///     process() washes, wets and warms or cools whatever is under it every machinery tick (2 s); update_icon() shows
///     the water and makes mist after 5 s on, which clears 25 s after it's turned off. Server-only.
/// </summary>
public sealed partial class VgShowerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;

    /// <summary>vg13 SS_WAIT_MACHINERY.</summary>
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MistAfterOn = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MistAfterOff = TimeSpan.FromSeconds(25);

    private const float T0C = 273.15f;
    /// <summary>vg13 check_heat(): cool water eases toward 37.5 C, freezing down to -137 C, searing up to 60 C.</summary>
    private const float CoolTarget = T0C + 37.5f;
    private const float FreezingTarget = T0C - 137f;
    private const float HotTarget = T0C + 60f;
    /// <summary>One degree a machinery tick.</summary>
    private const float DegreesPerTick = 1f;

    private readonly HashSet<EntityUid> _under = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgShowerComponent, InteractHandEvent>(OnInteractHand);
    }

    private void OnInteractHand(Entity<VgShowerComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;
        args.Handled = true;

        var on = !ent.Comp.On;
        SetOn(ent, on);
        var state = Loc.GetString(on ? "vg-shower-on" : "vg-shower-off");
        _popup.PopupEntity(Loc.GetString("vg-shower-turn-self", ("shower", ent.Owner), ("state", state)), ent, args.User);
        _popup.PopupEntity(Loc.GetString("vg-shower-turn-others", ("user", args.User), ("shower", ent.Owner), ("state", state)),
            ent, Filter.PvsExcept(args.User), true);

        if (on)
        {
            // Turning it on scrubs everything on its turf.
            foreach (var uid in Under(ent))
            {
                Wash(uid, 1f);
            }
        }
    }

    public void SetOn(Entity<VgShowerComponent> ent, bool on)
    {
        if (ent.Comp.On == on)
            return;
        ent.Comp.On = on;
        ent.Comp.NextTick = _timing.CurTime + Tick;
        ent.Comp.MistChange = _timing.CurTime + (on ? MistAfterOn : MistAfterOff);
        Dirty(ent);
        _appearance.SetData(ent, VgShowerVisuals.On, on);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgShowerComponent>();
        while (query.MoveNext(out var uid, out var shower))
        {
            if (shower.MistChange is { } change && now >= change)
            {
                shower.MistChange = null;
                // Freezing water makes no mist.
                _appearance.SetData(uid, VgShowerVisuals.Mist,
                    shower.On && shower.WaterTemperature != VgShowerTemperature.Freezing);
            }

            if (!shower.On || now < shower.NextTick)
                continue;
            shower.NextTick = now + Tick;

            foreach (var under in Under((uid, shower)))
            {
                if (TryComp<VgBodyTemperatureComponent>(under, out _) && TryComp<TemperatureComponent>(under, out var temp))
                    Heat((under, temp), shower.WaterTemperature);
                Wash(under, shower.CleanChance);
                _reactive.ReactionEntity(under, ReactionMethod.Touch, new ReagentQuantity("Water", shower.WaterPerTick));
            }

            // The turf: the mess (blood and the like) washes away.
            foreach (var mess in _lookup.GetEntitiesInRange<Content.Shared._VG.Cleaning.VgCleanableComponent>(Transform(uid).Coordinates, 0.4f))
            {
                if (_random.Prob(shower.CleanChance))
                    QueueDel(mess);
            }
        }
    }

    private HashSet<EntityUid> Under(Entity<VgShowerComponent> ent)
    {
        _under.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, 0.4f, _under, LookupFlags.Dynamic | LookupFlags.Sundries);
        _under.Remove(ent);
        return _under;
    }

    /// <summary>vg13 wash(): the thing, and what a mob holds and wears, each come clean on a roll.</summary>
    private void Wash(EntityUid uid, float chance)
    {
        if (_random.Prob(chance))
            Clean(uid);
        foreach (var item in _inventory.GetHandOrInventoryEntities(uid))
        {
            if (_random.Prob(chance))
                Clean(item);
        }
    }

    private void Clean(EntityUid uid)
    {
        // vg13 clean_blood(): bloody clothes, hands, shoes and feet.
        RemComp<Content.Shared._VG.Body.VgBloodStainedComponent>(uid);
        RemComp<Content.Shared._VG.Cleaning.VgTrackBloodComponent>(uid);
        if (!TryComp<ForensicsComponent>(uid, out var forensics))
            return;
        forensics.Fingerprints.Clear();
        forensics.Fibers.Clear();
        forensics.Residues.Clear();
        if (forensics.CanDnaBeCleaned)
            forensics.DNAs.Clear();
        Dirty(uid, forensics);
    }

    private void Heat(Entity<TemperatureComponent> ent, VgShowerTemperature water)
    {
        var temp = ent.Comp.Temperature;
        var target = water switch
        {
            VgShowerTemperature.Freezing => FreezingTarget,
            VgShowerTemperature.Hot => HotTarget,
            _ => CoolTarget,
        };
        var next = temp > target ? MathF.Max(target, temp - DegreesPerTick) : MathF.Min(target, temp + DegreesPerTick);
        if (next != temp)
            _temperature.VgSetTemperature((ent.Owner, ent.Comp), next);
    }
}
