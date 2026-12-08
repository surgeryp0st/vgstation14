using Content.Server._VG.Explosion;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Kitchen;
using Content.Shared._VG.Popups;
using Content.Shared._VG.Species;
using Content.Shared._VG.Status;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._VG.Kitchen;

/// <summary>
///     vg13 pie throw_impact() (code/modules/reagents/reagent_containers/food/snacks.dm): see <see cref="VgPieComponent"/>.
/// </summary>
public sealed partial class VgPieSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private VgPopupSystem _popup = default!;
    [Dependency] private VgStatusSystem _status = default!;
    [Dependency] private VgSpeciesSystem _species = default!;
    [Dependency] private VgExplosionSystem _explosion = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgPieComponent, ThrowDoHitEvent>(OnHit);
        SubscribeLocalEvent<VgPieComponent, LandEvent>(OnLand);
    }

    private void OnHit(Entity<VgPieComponent> ent, ref ThrowDoHitEvent args)
    {
        if (!HasComp<MobStateComponent>(args.Target) || TerminatingOrDeleted(ent))
            return;

        var target = args.Target;
        if (ent.Comp.Explosive)
        {
            var boom = VgChatFormat.Wrap("vg-pie-explodes", ("pie", ent.Owner), ("target", Identity.Entity(target, EntityManager)));
            _popup.Visible(ent, boom, boom, null, PopupType.LargeCaution);
            _explosion.Explode(_transform.GetMapCoordinates(target), -1, 0, 1, ent);
            QueueDel(ent);
            return;
        }

        var message = VgChatFormat.Wrap("vg-pie-splats", ("pie", ent.Owner), ("target", Identity.Entity(target, EntityManager)));
        _popup.Visible(ent, message, message, null, PopupType.MediumCaution);

        // vg13 instant_blindness(12), the "blurry" screen and the cream on the face.
        _status.Blind(target, 12);
        var pied = EnsureComp<VgPiedComponent>(target);
        pied.Prefix = _species.Get(target)?.ID switch
        {
            "Vox" => "vox",
            "Grey" => "grey",
            "Insectoid" => "insect",
            _ => "",
        };
        pied.Start = _timing.CurTime;
        Dirty(target, pied);
    }

    /// <summary>
    ///     vg13 throw_impact(get_turf(src)) at the end of every throw: a smudge, the tin, the splat, and no more pie.
    /// </summary>
    private void OnLand(Entity<VgPieComponent> ent, ref LandEvent args)
    {
        if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent) || _container.IsEntityInContainer(ent))
            return;

        var coords = Transform(ent).Coordinates;
        if (ent.Comp.Explosive)
        {
            _explosion.Explode(_transform.GetMapCoordinates(ent), -1, 0, 1, ent);
            QueueDel(ent);
            return;
        }

        Spawn(ent.Comp.Smudge, coords);
        if (TryComp<EdibleComponent>(ent, out var edible))
        {
            foreach (var trash in edible.Trash)
            {
                Spawn(trash, coords);
            }
        }

        _audio.PlayPvs(ent.Comp.SplatSound, coords);
        QueueDel(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgPiedComponent>();
        while (query.MoveNext(out var uid, out var pied))
        {
            if (now >= pied.Start + VgPiedComponent.Total)
                RemCompDeferred<VgPiedComponent>(uid);
        }
    }
}
