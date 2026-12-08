using System.Numerics;
using Content.Shared._VG.Wield;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Wieldable;
using Content.Shared.Wieldable.Components;
using Robust.Shared.GameObjects;

namespace Content.Server._VG.Wield;

/// <summary>
///     vg13 update_wield() on guns with a scope: wielding the Hecate doubles how far its holder sees
///     (client.changeView(view * 2)), and letting go puts the view back.
/// </summary>
public sealed class VgWieldSystem : EntitySystem
{
    [Dependency] private SharedContentEyeSystem _contentEye = default!;
    [Dependency] private SharedEyeSystem _eye = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgWieldComponent, ItemWieldedEvent>(OnWielded);
        SubscribeLocalEvent<VgWieldComponent, ItemUnwieldedEvent>(OnUnwielded);
        SubscribeLocalEvent<VgWieldComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnWielded(Entity<VgWieldComponent> ent, ref ItemWieldedEvent args)
    {
        // vg13 handing(): a telescopic sight is off again after every wield (scope_toggled = 0).
        UpdateView(ent, args.User, !ent.Comp.ZoomNeedsScope);
    }

    private void OnUnwielded(Entity<VgWieldComponent> ent, ref ItemUnwieldedEvent args)
    {
        Restore(ent);
    }

    private void OnShutdown(Entity<VgWieldComponent> ent, ref ComponentShutdown args)
    {
        Restore(ent);
    }

    /// <summary>
    ///     Sets the holder's view to what the item gives now: wielded, and with its scope on where it needs one.
    /// </summary>
    public void UpdateView(Entity<VgWieldComponent> ent, EntityUid user, bool scopeOn = true)
    {
        Restore(ent);
        if (ent.Comp.Zoom <= 0 || ent.Comp.ZoomNeedsScope && !scopeOn ||
            !TryComp<WieldableComponent>(ent, out var wieldable) || !wieldable.Wielded ||
            !TryComp<ContentEyeComponent>(user, out var eye))
        {
            return;
        }

        ent.Comp.BackupZoom = eye.TargetZoom;
        ent.Comp.Zoomed = user;
        var zoom = eye.TargetZoom * ent.Comp.Zoom;
        _contentEye.SetMaxZoom(user, Vector2.Max(eye.MaxZoom, zoom), eye);
        _contentEye.SetZoom(user, zoom, true, eye);
        _eye.SetPvsScale(user, MathF.Max(zoom.X, zoom.Y));
    }

    private void Restore(Entity<VgWieldComponent> ent)
    {
        if (ent.Comp.Zoomed is not { } user || ent.Comp.BackupZoom is not { } zoom)
            return;

        ent.Comp.Zoomed = null;
        ent.Comp.BackupZoom = null;
        if (!TryComp<ContentEyeComponent>(user, out var eye))
            return;

        _contentEye.SetZoom(user, zoom, true, eye);
        _eye.SetPvsScale(user, MathF.Max(1, MathF.Max(zoom.X, zoom.Y)));
    }
}
