using Content.Shared.EntityEffects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._VG.Chemistry;

/// <summary>
///     vg13 atom <c>color</c> set by a reagent (colorful reagent): the whole sprite is drawn in this colour, for good.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class VgReagentColorComponent : Component
{
    [DataField, AutoNetworkedField]
    public Color Color = Color.White;
}

/// <summary>
///     Colours things with vg13 colorful reagent's <c>random_color_list</c>.
/// </summary>
public sealed class VgReagentColorSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>vg13 colorful_reagent random_color_list.</summary>
    public static readonly Color[] Colors =
    {
        Color.FromHex("#00aedb"), Color.FromHex("#a200ff"), Color.FromHex("#f47835"), Color.FromHex("#d41243"),
        Color.FromHex("#d11141"), Color.FromHex("#00b159"), Color.FromHex("#00aedb"), Color.FromHex("#f37735"),
        Color.FromHex("#ffc425"), Color.FromHex("#008744"), Color.FromHex("#0057e7"), Color.FromHex("#d62d20"),
        Color.FromHex("#ffa700"),
    };

    public void RandomColor(EntityUid uid)
    {
        var comp = EnsureComp<VgReagentColorComponent>(uid);
        comp.Color = _random.Pick(Colors);
        Dirty(uid, comp);
    }
}

/// <summary>
///     vg13 colorful reagent on_mob_life(): the mob takes a random colour every Life() tick it's in the body.
/// </summary>
public sealed partial class VgRandomColor : VgReagentEffect
{
    public override void Apply(VgReagentArgs args)
    {
        args.System<VgReagentColorSystem>().RandomColor(args.Target);
    }
}

/// <summary>
///     vg13 colorful reagent reaction_mob()/reaction_obj(): splashed on, it colours what it touches.
/// </summary>
public sealed partial class VgColorTouch : EntityEffectBase<VgColorTouch>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}

public sealed class VgColorTouchSystem : EntityEffectSystem<TransformComponent, VgColorTouch>
{
    [Dependency] private VgReagentColorSystem _color = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<VgColorTouch> args)
    {
        _color.RandomColor(entity.Owner);
    }
}

/// <summary>
///     Asks the server to make a thing glow green for a while (vg13 anthracene, <c>set_light(4)</c> in
///     LIGHT_COLOR_GREEN). Answered by the server's VgReagentGlowSystem.
/// </summary>
[ByRefEvent]
public record struct VgReagentGlowEvent(float Seconds);

/// <summary>
///     vg13 anthracene on_mob_life(): the mob glows green while it's in the body. Each Life() tick keeps the glow on a
///     little longer than the next tick, so it goes out once the anthracene is gone.
/// </summary>
public sealed partial class VgGlow : VgReagentEffect
{
    [DataField]
    public float Seconds = 2.5f;

    public override void Apply(VgReagentArgs args)
    {
        var ev = new VgReagentGlowEvent(Seconds);
        args.EntityManager.EventBus.RaiseLocalEvent(args.Target, ref ev);
    }
}

/// <summary>
///     vg13 anthracene reaction_mob(): splashed on, it glows green for a second per unit.
/// </summary>
public sealed partial class VgGlowTouch : EntityEffectBase<VgGlowTouch>
{
    public override string? EntityEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys) => null;
}

public sealed class VgGlowTouchSystem : EntityEffectSystem<TransformComponent, VgGlowTouch>
{
    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<VgGlowTouch> args)
    {
        var ev = new VgReagentGlowEvent(args.Scale);
        RaiseLocalEvent(entity.Owner, ref ev);
    }
}
