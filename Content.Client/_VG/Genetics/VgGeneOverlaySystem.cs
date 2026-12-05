using Content.Shared._VG.Genetics;
using Content.Shared.Humanoid;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._VG.Genetics;

/// <summary>
///     vg13 update_mutations(): what some genes draw on the mob from effects/genetics.dmi (OnDrawUnderlays()), on
///     MUTATIONS_LAYER, under the clothes: heat resistance's cold aura, cold resistance's fire aura (both together, one
///     "coldfire"), telekinesis's glowing head and horns.
/// </summary>
public sealed class VgGeneOverlaySystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    private static readonly ResPath Rsi = new("_VG/effects/genetics.rsi");
    private static readonly string[] States = { "cold_s", "fire_s", "coldfire_s", "telekinesishead_s", "horns_s" };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgDnaComponent, AfterAutoHandleStateEvent>((uid, comp, _) => Update((uid, comp)));
        SubscribeLocalEvent<VgDnaComponent, ComponentStartup>((uid, comp, _) => Update((uid, comp)));
    }

    public static HashSet<string> Overlays(VgDnaComponent dna)
    {
        var set = new HashSet<string>();
        var heat = dna.Mutations.Contains(VgMutations.ResistHeat);
        var cold = dna.Mutations.Contains(VgMutations.ResistCold);
        if (heat && cold)
            set.Add("coldfire_s");
        else if (heat)
            set.Add("cold_s");
        else if (cold)
            set.Add("fire_s");

        if (dna.Mutations.Contains(VgMutations.Tk))
            set.Add("telekinesishead_s");
        if (dna.Mutations.Contains(VgMutations.Horns))
            set.Add("horns_s");
        return set;
    }

    private void Update(Entity<VgDnaComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var show = Overlays(ent.Comp);
        foreach (var state in States)
        {
            var key = "vg_gene_" + state;
            var visible = show.Contains(state);
            if (!_sprite.LayerMapTryGet((ent, sprite), key, out var index, false))
            {
                if (!visible)
                    continue;

                // Above the body, below the underwear and clothes.
                int? at = _sprite.LayerMapTryGet((ent, sprite), HumanoidVisualLayers.UndergarmentBottom, out var under, false)
                    ? under
                    : null;
                index = _sprite.AddLayer((ent, sprite), new SpriteSpecifier.Rsi(Rsi, state), at);
                _sprite.LayerMapSet((ent, sprite), key, index);
            }

            _sprite.LayerSetVisible((ent, sprite), index, visible);
        }
    }
}
