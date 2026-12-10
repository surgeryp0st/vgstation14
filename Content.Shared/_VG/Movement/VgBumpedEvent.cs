// SPDX-License-Identifier: AGPL-3.0-or-later
namespace Content.Shared._VG.Movement;

/// <summary>
///     vg13 Bumped(): raised on something dense when <see cref="Bumper"/> walks or is pushed into it (server only).
///     Handle it to stop the bump doing anything else.
/// </summary>
[ByRefEvent]
public record struct VgBumpedEvent(EntityUid Bumper, bool Handled = false);
