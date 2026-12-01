using Content.Shared._VG.Body;
using Content.Shared._VG.Chat;
using Content.Shared._VG.Popups;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;

namespace Content.Shared._VG.Combat;

/// <summary>
///     vg13 /mob/living/hitby(): "X has been hit by the toolbox." for everyone who sees a thrown object hit a mob.
/// </summary>
public sealed partial class VgThrowHitMessageSystem : EntitySystem
{
    [Dependency] private VgPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VgBodyComponent, ThrowHitByEvent>(OnHitBy);
    }

    private void OnHitBy(Entity<VgBodyComponent> ent, ref ThrowHitByEvent args)
    {
        // vg13 only says it for objects, not mobs thrown into each other.
        if (HasComp<MobStateComponent>(args.Thrown))
            return;

        var message = VgChatFormat.Wrap("vg-throw-hit",
            ("target", Identity.Entity(ent, EntityManager)), ("item", args.Thrown));
        _popup.Visible(ent, message, message, null, PopupType.SmallCaution);
    }
}
