using Content.Server.Stack;
using Content.Shared.Interaction;
using Content.Shared.Tools.Systems;
using Robust.Server.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._VG.Construction;

/// <summary>See <see cref="VgWrenchDismantleComponent"/>.</summary>
public sealed class VgWrenchDismantleSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StackSystem _stacks = default!;

    private static readonly ProtoId<Content.Shared.Tools.ToolQualityPrototype> Wrench = "Anchoring";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgWrenchDismantleComponent, InteractUsingEvent>(OnInteractUsing);
    }

    private void OnInteractUsing(Entity<VgWrenchDismantleComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !_tool.HasQuality(args.Used, Wrench))
            return;
        args.Handled = true;
        Dismantle(ent);
    }

    /// <summary>Takes it apart into its sheets, which are returned.</summary>
    public List<EntityUid> Dismantle(Entity<VgWrenchDismantleComponent> ent)
    {
        var coords = _transform.GetMoverCoordinates(ent);
        if (ent.Comp.Sound != null)
            _audio.PlayPvs(ent.Comp.Sound, coords);
        var spawned = _stacks.SpawnMultipleAtPosition(ent.Comp.Stack, ent.Comp.Amount, coords);
        QueueDel(ent);
        return spawned;
    }
}
