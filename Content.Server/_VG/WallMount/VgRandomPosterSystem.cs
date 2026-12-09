// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.WallMount;
using Robust.Shared.Random;

namespace Content.Server._VG.WallMount;

/// <summary>Mapped vg13 posters pick their design. See <see cref="VgRandomPosterComponent"/>.</summary>
public sealed partial class VgRandomPosterSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgRandomPosterComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<VgRandomPosterComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Prototypes.Count == 0)
            return;

        var xform = Transform(ent);
        var poster = SpawnAtPosition(_random.Pick(ent.Comp.Prototypes), xform.Coordinates);
        _transform.SetLocalRotation(poster, xform.LocalRotation);
        if (TryComp<VgPixelOffsetComponent>(ent, out var offset))
        {
            var copy = EnsureComp<VgPixelOffsetComponent>(poster);
            copy.Pixels = offset.Pixels;
            Dirty(poster, copy);
        }
        QueueDel(ent);
    }
}
