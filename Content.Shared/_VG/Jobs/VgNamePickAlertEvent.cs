using Content.Shared.Actions;
using Content.Shared.Alert;

namespace Content.Shared._VG.Jobs;

/// <summary>vg13 /obj/abstract/screen/alert/name_pick Click(): asks for a new name.</summary>
public sealed partial class VgNamePickAlertEvent : BaseAlertEvent;

/// <summary>vg13 /spell/targeted/oathbreak: the mime breaks their oath of silence, for good.</summary>
public sealed partial class VgMimeOathbreakActionEvent : InstantActionEvent;
