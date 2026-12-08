// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.NodeContainer.Nodes;
using Content.Server.Power.Nodes;
using Content.Shared._VG.Power;
using Content.Shared.NodeContainer;
using Robust.Shared.Map.Components;

namespace Content.Server._VG.Power;

/// <summary>
///     The node of a vg13 cable (<see cref="VgCableComponent"/>), joined as vg13's get_connections() does: through
///     each end, to a wire on the next turf with an end pointing back, to a wire on its own turf with the same end,
///     and through a diagonal end to the wires around the corner. The knot (end 0) joins the machines on the turf.
/// </summary>
[DataDefinition]
public sealed partial class VgCableNode : Node
{
    /// <summary>Whether a machine on the cable's turf connects to it.</summary>
    public bool Knot(IEntityManager entMan) => Ends(entMan) is { } ends && (ends.Item1 == 0 || ends.Item2 == 0);

    private (int, int)? Ends(IEntityManager entMan)
    {
        return entMan.TryGetComponent<VgCableComponent>(Owner, out var cable) ? (cable.D1, cable.D2) : null;
    }

    private bool HasEnd(IEntityManager entMan, int end)
    {
        return Ends(entMan) is { } ends && (ends.Item1 == end || ends.Item2 == end);
    }

    private static Vector2i Step(int dir)
    {
        return new Vector2i(((dir & 4) != 0 ? 1 : 0) - ((dir & 8) != 0 ? 1 : 0),
            ((dir & 1) != 0 ? 1 : 0) - ((dir & 2) != 0 ? 1 : 0));
    }

    private static int Opposite(int dir)
    {
        return ((dir & 1) << 1) | ((dir & 2) >> 1) | ((dir & 4) << 1) | ((dir & 8) >> 1);
    }

    public override IEnumerable<Node> GetReachableNodes(
        Entity<TransformComponent> xform,
        EntityQuery<NodeContainerComponent> nodeQuery,
        EntityQuery<TransformComponent> xformQuery,
        Entity<MapGridComponent>? grid,
        IEntityManager entMan)
    {
        if (!xform.Comp.Anchored || grid is not { } gridEnt || Ends(entMan) is not { } ends)
            yield break;

        var map = entMan.System<SharedMapSystem>();
        var tile = map.TileIndicesFor(gridEnt, xform.Comp.Coordinates);

        for (var i = 0; i < 2; i++)
        {
            var end = i == 0 ? ends.Item1 : ends.Item2;
            if (i == 1 && end == ends.Item1)
                break;

            // Its own turf: wires with the same end, and at the knot the machines.
            foreach (var node in NodeHelpers.GetNodesInTile(nodeQuery, gridEnt, tile, map))
            {
                if (node == this)
                    continue;
                if (node is VgCableNode other && other.HasEnd(entMan, end))
                    yield return node;
                else if (end == 0 && node is CableDeviceNode)
                    yield return node;
            }

            // Up and down (16, 32) lead to other z-levels.
            if (end == 0 || end > 10)
                continue;

            foreach (var node in With(nodeQuery, gridEnt, tile + Step(end), Opposite(end), map, entMan))
                yield return node;

            if ((end & (end - 1)) == 0)
                continue;

            // A diagonal end also meets the wires around the corner.
            var vertical = end & 3;
            var horizontal = end & 12;
            foreach (var node in With(nodeQuery, gridEnt, tile + Step(vertical), end ^ 3, map, entMan))
                yield return node;
            foreach (var node in With(nodeQuery, gridEnt, tile + Step(horizontal), end ^ 12, map, entMan))
                yield return node;
        }
    }

    private static IEnumerable<Node> With(EntityQuery<NodeContainerComponent> nodeQuery, Entity<MapGridComponent> grid,
        Vector2i tile, int end, SharedMapSystem map, IEntityManager entMan)
    {
        foreach (var node in NodeHelpers.GetNodesInTile(nodeQuery, grid, tile, map))
        {
            if (node is VgCableNode other && other.HasEnd(entMan, end))
                yield return node;
        }
    }
}
