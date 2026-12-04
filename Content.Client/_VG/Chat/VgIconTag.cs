using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._VG.Chat;

/// <summary>
///     <c>[vgicon="" entity="12"]</c> or <c>[vgicon="" proto="ClothingHeadsetGrey"]</c>: vg13's bicon(), a sprite drawn
///     inline at text size, as in "He is holding [icon] a crowbar". <c>entity</c> draws that entity as it is now (and
///     nothing if the client doesn't know it); <c>proto</c> draws the prototype's look, for things that can be out of
///     view, like the radio a message came through. The sprite is cropped to its visible pixels (<see cref="VgIconView"/>).
/// </summary>
public sealed partial class VgIconTag : IMarkupTagHandler
{
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IResourceManager _resources = default!;

    public const int Size = 16;

    public string Name => "vgicon";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;

        if (node.Attributes.TryGetValue("proto", out var protoParam) && protoParam.StringValue is { } protoId)
        {
            if (!_prototype.HasIndex<EntityPrototype>(protoId))
                return false;

            var protoView = new VgIconView(_entity, _resources);
            protoView.SetPrototype(protoId);
            Style(protoView);
            control = protoView;
            return true;
        }

        if (!node.Attributes.TryGetValue("entity", out var param) || param.LongValue is not { } id)
            return false;

        var uid = _entity.GetEntity(new NetEntity((int) id));
        if (!_entity.EntityExists(uid) || !_entity.HasComponent<SpriteComponent>(uid))
            return false;

        var view = new VgIconView(_entity, _resources);
        Style(view);
        view.SetEntity(uid);
        control = view;
        return true;
    }

    private static void Style(SpriteView view)
    {
        // VgIconView sizes itself to the sprite it draws.
        view.MouseFilter = Control.MouseFilterMode.Ignore;
    }
}
