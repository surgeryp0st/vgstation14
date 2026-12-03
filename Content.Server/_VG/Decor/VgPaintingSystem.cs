using Content.Shared._VG.Decor;
using Robust.Shared.Random;

namespace Content.Server._VG.Decor;

/// <summary>vg13 paintings. See <see cref="VgPaintingComponent"/>.</summary>
public sealed partial class VgPaintingSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPaintingComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgPaintingComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Random)
            ent.Comp.Paint = _random.Pick(VgPaintingComponent.Available);
        SetPaint(ent, ent.Comp.Paint);
    }

    /// <summary>vg13 update_painting(): the picture's name and description.</summary>
    public void SetPaint(Entity<VgPaintingComponent> ent, string paint)
    {
        ent.Comp.Paint = paint;
        _appearance.SetData(ent, VgPaintingVisuals.Paint, paint);
        var key = VgPaintingComponent.Named.Contains(paint) ? paint.ToLowerInvariant() : "blank";
        _meta.SetEntityName(ent, Loc.GetString($"vg-painting-{key}-name"));
        _meta.SetEntityDescription(ent, Loc.GetString($"vg-painting-{key}-desc"));
    }
}
