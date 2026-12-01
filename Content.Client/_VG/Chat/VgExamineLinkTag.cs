using System.Diagnostics.CodeAnalysis;
using Content.Client.Examine;
using Content.Client.UserInterface.RichText;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Input;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     <c>[vgexamine="Examine" entity="12"]</c>: vg13's format_examine() link. Clicking it examines that entity, the
///     text going into chat like any other examine.
/// </summary>
public sealed partial class VgExamineLinkTag : IMarkupTagHandler
{
    [Dependency] private IEntityManager _entity = default!;

    public string Name => "vgexamine";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Value.TryGetString(out var text) ||
            !node.Attributes.TryGetValue("entity", out var param) || param.LongValue is not { } id)
        {
            return false;
        }

        var net = new NetEntity((int) id);
        var label = new Label
        {
            Text = text,
            FontOverride = VgChatFonts.LineFont(),
            FontColorOverride = TextLinkTag.DefaultLinkColor,
            MouseFilter = Control.MouseFilterMode.Stop,
            DefaultCursorShape = Control.CursorShape.Hand,
        };
        label.OnKeyBindDown += args =>
        {
            if (args.Function != EngineKeyFunctions.UIClick)
                return;

            var uid = _entity.GetEntity(net);
            if (_entity.EntityExists(uid))
                _entity.System<ExamineSystem>().DoExamine(uid);
            args.Handle();
        };

        control = label;
        return true;
    }
}
