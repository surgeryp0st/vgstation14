using System.Linq;
using Content.Shared.Botany.Components;
using Content.Shared.Botany.Events;
using Content.Shared.Botany.Items.Components;
using Content.Shared.Botany.Items.Systems;
using Content.Shared.Botany.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Utility;

namespace Content.Shared._VG.Botany.Trays;

/// <summary>
/// /vg/station13 hydroponics tray features. The atmos side of the lid (sealed air, gas tank top-up) is server-only,
/// see the server's VgTraySystem.
/// </summary>
public abstract partial class SharedVgTraySystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private PlantHarvestSystem _harvest = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;

    // ------------------------------------------------------------------ verbs

    [SubscribeLocalEvent]
    private void OnAltVerbs(Entity<VgTrayComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        // Alt-click toggles the lid, like /vg/'s Ctrl-click.
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.LidClosed ? "vg-tray-verb-open-lid" : "vg-tray-verb-close-lid"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/open.svg.192dpi.png")),
            Act = () => ToggleLid(ent, user),
            Priority = 2,
        });
    }

    [SubscribeLocalEvent]
    private void OnVerbs(Entity<VgTrayComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString(ent.Comp.LightOn ? "vg-tray-verb-light-off" : "vg-tray-verb-light-on"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/light.svg.192dpi.png")),
            Act = () => ToggleLight(ent, user),
        });
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("vg-tray-verb-label"),
            Icon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/settings.svg.192dpi.png")),
            Act = () =>
            {
                var ev = new VgTrayLabelRequestEvent(user);
                RaiseLocalEvent(ent, ref ev);
            },
        });
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<VgTrayComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(VgTrayComponent)))
        {
            if (ent.Comp.LidClosed)
                args.PushMarkup(Loc.GetString("vg-tray-examine-lid-closed"));
            if (ent.Comp.LightOn)
                args.PushMarkup(Loc.GetString("vg-tray-examine-light-on"));
            if (_itemSlots.GetItemOrNull(ent.Owner, ent.Comp.TankSlotId) is { } tank)
                args.PushMarkup(Loc.GetString("vg-tray-examine-tank", ("tank", tank)));
        }
    }

    // ------------------------------------------------------------------ lid and light

    public void ToggleLid(Entity<VgTrayComponent> ent, EntityUid? user)
    {
        ent.Comp.LidClosed = !ent.Comp.LidClosed;
        Dirty(ent);

        _audio.PlayPredicted(ent.Comp.LidClosed ? ent.Comp.LidCloseSound : ent.Comp.LidOpenSound, ent, user);
        if (user != null)
            _popup.PopupEntity(Loc.GetString(ent.Comp.LidClosed ? "vg-tray-lid-closed" : "vg-tray-lid-opened", ("tray", ent.Owner)), ent, user.Value);

        UpdateClosedMarker(ent);
        OnLidChanged(ent);
    }

    /// <summary>
    /// Moves air in or out of the sealed tray. Server only.
    /// </summary>
    protected virtual void OnLidChanged(Entity<VgTrayComponent> ent)
    {
    }

    /// <summary>
    /// Keeps <see cref="VgInClosedTrayComponent"/> on the tray's plant while the lid is closed.
    /// </summary>
    protected void UpdateClosedMarker(Entity<VgTrayComponent> ent)
    {
        if (!TryComp<PlantTrayComponent>(ent, out var tray) || tray.PlantEntity is not { } plant)
            return;

        if (ent.Comp.LidClosed)
            EnsureComp<VgInClosedTrayComponent>(plant).Tray = ent.Owner;
        else
            RemComp<VgInClosedTrayComponent>(plant);
    }

    public void ToggleLight(Entity<VgTrayComponent> ent, EntityUid? user)
    {
        ent.Comp.LightOn = !ent.Comp.LightOn;
        Dirty(ent);
        _light.SetEnabled(ent, ent.Comp.LightOn);
        _audio.PlayPredicted(ent.Comp.LightSound, ent, user);
    }

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<VgTrayComponent> ent, ref MapInitEvent args)
    {
        _light.SetEnabled(ent, ent.Comp.LightOn);
    }

    // ------------------------------------------------------------------ the lid blocks working on the plant

    private bool BlockedByLid(Entity<VgTrayComponent> ent, EntityUid user)
    {
        if (!ent.Comp.LidClosed)
            return false;

        _popup.PopupEntity(Loc.GetString("vg-tray-lid-in-the-way", ("tray", ent.Owner)), ent, user);
        return true;
    }

    [SubscribeLocalEvent(before: [typeof(BotanySeedSystem)])]
    private void OnPlantingAttempt(Entity<VgTrayComponent> ent, ref PlantingSeedAttemptEvent args)
    {
        if (!args.Cancelled && BlockedByLid(ent, args.User))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnHoeAttempt(Entity<VgTrayComponent> ent, ref TrayHoeAttemptEvent args)
    {
        if (!args.Cancelled && BlockedByLid(ent, args.User))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnShovelAttempt(Entity<VgTrayComponent> ent, ref TrayShovelAttemptEvent args)
    {
        if (!args.Cancelled && BlockedByLid(ent, args.User))
            args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnCompostAttempt(Entity<VgTrayComponent> ent, ref CompostingProduceAttemptEvent args)
    {
        if (!args.Cancelled && BlockedByLid(ent, args.User))
            args.Cancel();
    }

    [SubscribeLocalEvent(before: [typeof(PlantHarvestSystem)])]
    private void OnHarvestAttempt(Entity<VgInClosedTrayComponent> ent, ref PlantHarvestAttemptEvent args)
    {
        if (!args.Cancelled && TryComp<VgTrayComponent>(ent.Comp.Tray, out var tray) && BlockedByLid((ent.Comp.Tray, tray), args.User))
            args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnSampleAttempt(Entity<VgInClosedTrayComponent> ent, ref PlantSampleAttemptEvent args)
    {
        if (!args.Cancelled && TryComp<VgTrayComponent>(ent.Comp.Tray, out var tray) && BlockedByLid((ent.Comp.Tray, tray), args.User))
            args.Cancel();
    }

    // ------------------------------------------------------------------ plant bag harvesting

    /// <summary>
    /// /vg/: using a plant bag on a tray harvests it and bags the produce at your feet.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnInteractUsing(Entity<VgTrayComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp<StorageComponent>(args.Used, out var bag))
            return;

        if (!TryComp<PlantTrayComponent>(ent, out var tray) || tray.PlantEntity is not { } plant)
            return;

        if (!TryComp<PlantHolderComponent>(plant, out var holder) || !holder.ReadyForHarvest)
            return;

        args.Handled = true;
        if (!_harvest.TryHandleHarvest(plant, args.User, args.Used))
            return;

        // Produce is spawned at the harvester's feet.
        var bagged = 0;
        foreach (var produce in _lookup.GetEntitiesInRange<ProduceComponent>(Transform(args.User).Coordinates, 1f).ToList())
        {
            if (_storage.Insert(args.Used, produce, out _, user: args.User, playSound: false))
                bagged++;
        }

        if (bagged > 0)
            _popup.PopupEntity(Loc.GetString("vg-tray-bagged-produce", ("count", bagged), ("bag", args.Used)), ent, args.User);
    }
}
