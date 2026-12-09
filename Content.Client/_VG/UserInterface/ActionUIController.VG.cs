using Content.Shared.Actions.Components;

namespace Content.Client.UserInterface.Systems.Actions;

/// <summary>
///     The vg HUD's spell and action buttons (<c>VgPowersUIController</c>) press actions as SS14's action bar does.
/// </summary>
public sealed partial class ActionUIController
{
    /// <summary>
    ///     vg13 spell/action button Click(): casts it, or for one that needs a target, starts (or stops) picking one.
    /// </summary>
    public void VgPress(EntityUid actionId)
    {
        if (_actionsSystem?.GetAction(actionId) is not { } action)
            return;

        if (EntityManager.TryGetComponent<TargetActionComponent>(action, out var target))
            ToggleTargeting((action, action.Comp, target));
        else
            _actionsSystem.TriggerAction(action);
    }
}
