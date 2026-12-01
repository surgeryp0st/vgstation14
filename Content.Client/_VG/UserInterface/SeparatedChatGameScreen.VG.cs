using Robust.Client.UserInterface.Controls;

namespace Content.Client.UserInterface.Screens;

/// <summary>
///     BYOND's layout: the map in a square on the left, as tall as the window, and the chat filling the rest. The split
///     follows the window instead of being dragged. Hooked from a <c>// VG</c> line in the constructor.
/// </summary>
public sealed partial class SeparatedChatGameScreen
{
    private void VgSquareViewport()
    {
        ScreenContainer.ResizeMode = SplitContainer.SplitResizeMode.NotResizable;
        ScreenContainer.OnResized += VgFitSplit;
        VgFitSplit();
    }

    private void VgFitSplit()
    {
        var size = ScreenContainer.Size;
        if (size.X <= 0 || size.Y <= 0)
            return;

        // As wide as it is tall, leaving the chat its minimum width.
        var viewportWidth = Math.Clamp(size.Y, 0f, size.X - SeparatedChatPanel.MinWidth);
        ScreenContainer.SplitFraction = viewportWidth / size.X;
    }
}
