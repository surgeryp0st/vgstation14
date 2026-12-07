// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared.Access.Components;
using Robust.Shared.Containers;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Access.Systems;

public sealed partial class AccessReaderSystem
{
    private void VgInitialize()
    {
        SubscribeLocalEvent<AccessReaderComponent, EntInsertedIntoContainerMessage>(VgOnBoardInserted);
    }

    /// <summary>
    ///     A door reads its access from the electronics inside it and ignores its own list. Access a map gives the
    ///     door itself (dmm2map, from vg13's req_access) moves to the electronics as they are put in.
    /// </summary>
    private void VgOnBoardInserted(Entity<AccessReaderComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (_gameTiming.ApplyingState
            || ent.Comp.AccessLists.Count == 0
            || args.Container.ID != ent.Comp.ContainerAccessProvider
            || !TryComp<AccessReaderComponent>(args.Entity, out var board))
            return;

        board.AccessLists = [.. ent.Comp.AccessLists];
        board.AccessListsOriginal = [.. ent.Comp.AccessLists];
        ent.Comp.AccessLists.Clear();
        ent.Comp.AccessListsOriginal = null;
        Dirty(args.Entity, board);
        Dirty(ent);
    }
}
