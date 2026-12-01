using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     <c>[vgicon="" entity="12"]</c>: vg13's bicon(), an entity's sprite drawn inline at text size, as in "He is
///     holding [icon] a crowbar". Draws nothing if the client doesn't know the entity.
/// </summary>
public sealed partial class VgIconTag : IMarkupTagHandler
{
    [Dependency] private IEntityManager _entity = default!;

    public const int Size = 16;

    public string Name => "vgicon";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        if (!node.Attributes.TryGetValue("entity", out var param) || param.LongValue is not { } id)
            return false;

        var uid = _entity.GetEntity(new NetEntity((int) id));
        if (!_entity.EntityExists(uid))
            return false;

        var view = new SpriteView
        {
            SetSize = new Vector2(Size, Size),
            Stretch = SpriteView.StretchMode.Fit,
            OverrideDirection = Direction.South,
            MouseFilter = Control.MouseFilterMode.Ignore,
        };
        view.SetEntity(uid);
        control = view;
        return true;
    }
}
