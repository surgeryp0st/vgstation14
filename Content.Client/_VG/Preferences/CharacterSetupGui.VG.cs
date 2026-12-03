using Robust.Client.UserInterface;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby.UI;

public sealed partial class CharacterSetupGui
{
    /// <summary>
    ///     SS14's list of characters (with delete) only shows with SS14's own editor.
    /// </summary>
    private void SetupVgPicker(HumanoidProfileEditor editor)
    {
        if (Characters.Parent is not { } list)
            return;

        var separator = list.Parent!.GetChild(list.GetPositionInParent() + 1);
        void Show(bool show) => list.Visible = separator.Visible = show;

        Show(false);
        editor.VgSs14Toggled += Show;
    }
}
