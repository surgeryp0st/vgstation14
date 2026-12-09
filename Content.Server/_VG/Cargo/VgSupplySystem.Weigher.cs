// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server.Power.EntitySystems;
using Content.Shared._VG.Cargo;
using Content.Shared._VG.Chat;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Storage.Components;
using Robust.Shared.Containers;

namespace Content.Server._VG.Cargo;

/// <summary>vg13's crate weigher (code/datums/cargo_forwarding.dm).</summary>
public sealed partial class VgSupplySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private Content.Shared.Hands.EntitySystems.SharedHandsSystem _hands = default!;

    private readonly HashSet<EntityUid> _onWeigher = new();

    private void InitializeWeigher()
    {
        SubscribeLocalEvent<VgCrateWeigherComponent, InteractUsingEvent>(OnWeigherInteractUsing);
        SubscribeLocalEvent<VgCrateWeigherComponent, InteractHandEvent>(OnWeigherInteractHand);
        SubscribeLocalEvent<VgCrateWeigherComponent, ExaminedEvent>(OnWeigherExamined);
    }

    /// <summary>vg13's attackby(): a manifest goes in the slot.</summary>
    private void OnWeigherInteractUsing(Entity<VgCrateWeigherComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<VgSupplyManifestComponent>(args.Used))
            return;
        var slot = _container.EnsureContainer<ContainerSlot>(ent, VgCrateWeigherComponent.ManifestSlot);
        if (slot.ContainedEntity != null)
            return;
        args.Handled = true;
        if (!_container.Insert(args.Used, slot))
            return;
        _popup.Self(args.User, Loc.GetString("vg-weigher-add", ("paper", args.Used), ("machine", ent.Owner)), null);
    }

    /// <summary>vg13's attack_hand(): the manifest comes back out.</summary>
    private void OnWeigherInteractHand(Entity<VgCrateWeigherComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !_container.TryGetContainer(ent, VgCrateWeigherComponent.ManifestSlot, out var slot) ||
            slot.ContainedEntities.Count == 0)
            return;
        args.Handled = true;
        var manifest = slot.ContainedEntities[0];
        _popup.Self(args.User, Loc.GetString("vg-weigher-remove", ("paper", manifest), ("machine", ent.Owner)), null);
        _container.Remove(manifest, slot);
        _hands.PickupOrDrop(args.User, manifest);
    }

    private void OnWeigherExamined(Entity<VgCrateWeigherComponent> ent, ref ExaminedEvent args)
    {
        args.PushMarkup(Loc.GetString(Manifest(ent) != null ? "vg-weigher-has-manifest" : "vg-weigher-slot"));
    }

    private EntityUid? Manifest(EntityUid weigher) =>
        _container.TryGetContainer(weigher, VgCrateWeigherComponent.ManifestSlot, out var slot) && slot.ContainedEntities.Count > 0
            ? slot.ContainedEntities[0]
            : null;

    /// <summary>vg13's Crossed()/Uncrossed(): the plate goes down under a crate, and the manifest is printed.</summary>
    private void UpdateWeighers()
    {
        var query = EntityQueryEnumerator<VgCrateWeigherComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var weigher, out var xform))
        {
            if (!_power.IsPowered(uid))
                continue;

            _onWeigher.Clear();
            _lookup.GetEntitiesInRange(xform.Coordinates, 0.3f, _onWeigher, LookupFlags.Dynamic | LookupFlags.Sundries);
            var crate = _onWeigher.FirstOrDefault(e => e != uid && (IsCrate(e) || HasComp<VgLargeCrateComponent>(e)) && !_container.IsEntityInContainer(e));

            if (weigher.Crate != null && (crate == default || crate != weigher.Crate))
            {
                // vg13's remove_crate().
                weigher.Crate = null;
                weigher.PrintAt = null;
                _appearance.SetData(uid, VgCrateWeigherVisuals.Down, false);
                Spring(uid, weigher);
            }

            if (crate == default)
                continue;

            if (weigher.Crate == null)
            {
                weigher.Crate = crate;
                weigher.PrintAt = _timing.CurTime + weigher.PrintDelay;
                _appearance.SetData(uid, VgCrateWeigherVisuals.Down, true);
                Spring(uid, weigher);
            }

            if (weigher.PrintAt is { } at && _timing.CurTime >= at)
            {
                weigher.PrintAt = null;
                if (Manifest(uid) is { } manifest)
                    Weigh(uid, weigher, crate, manifest);
            }
        }
    }

    private void Spring(EntityUid uid, VgCrateWeigherComponent weigher)
    {
        if (_timing.CurTime < weigher.NextSound)
            return;
        _audio.PlayPvs(weigher.Spring, uid);
        weigher.NextSound = _timing.CurTime + TimeSpan.FromSeconds(2);
    }

    /// <summary>The weight goes on the manifest, which drops out, and the forward is weighed.</summary>
    public void Weigh(EntityUid uid, VgCrateWeigherComponent weigher, EntityUid crate, EntityUid manifest)
    {
        // vg13 meant to add each thing's weight class, but tests the crate, so everything weighs 5.
        var weight = 5 * CrateContents(crate).Count();
        _audio.PlayPvs(weigher.Chime, uid);
        _popup.Visible(uid, Loc.GetString("vg-weigher-print", ("machine", uid), ("paper", manifest)), null, null);
        if (TryComp<PaperComponent>(manifest, out var paper))
        {
            _paper.SetContent((manifest, paper), paper.Content +
                VgHtml.ToMarkup($"<br>Total object weight: {weight}kg<br>CHECK CONTENTS AND STAMP BELOW THE LINE TO CONFIRM RECEIPT OF GOODS<hr>"));
        }

        _container.TryRemoveFromContainer(manifest);
        _transform.SetCoordinates(manifest, Transform(uid).Coordinates);

        foreach (var forward in Forwards)
        {
            if (forward.Crate == crate)
                forward.Weighed = true;
        }

        UpdateConsoles();
    }
}
