// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Shared._VG.Drinks;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.Reagent;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Client._VG.Drinks;

/// <summary>
///     vg13 drinkingglass.dm update_icon(): the glass is drawn as the main reagent's glass (glass_icon_state), or as a
///     plain glass with the drink's colour in it.
/// </summary>
public sealed class VgDrinkingGlassVisualsSystem : VisualizerSystem<VgDrinkingGlassComponent>
{
    [Dependency] private IPrototypeManager _proto = default!;

    protected override void OnAppearanceChange(EntityUid uid, VgDrinkingGlassComponent comp, ref AppearanceChangeEvent args)
    {
        if (args.Sprite == null)
            return;

        Entity<SpriteComponent?> ent = (uid, args.Sprite);
        if (!SpriteSystem.LayerMapTryGet(ent, VgGlassLayers.Base, out var baseLayer, false))
            return;
        var hasFill = SpriteSystem.LayerMapTryGet(ent, VgGlassLayers.Fill, out var fillLayer, false);

        AppearanceSystem.TryGetData<float>(uid, SolutionContainerVisuals.FillFraction, out var fraction, args.Component);
        string? state = null;
        var plain = false;
        if (fraction > 0 && AppearanceSystem.TryGetData<string>(uid, SolutionContainerVisuals.BaseOverride, out var reagent, args.Component))
        {
            _proto.TryIndex<VgGlassPrototype>(reagent, out var glass);
            state = comp.Mug ? glass?.MugState : glass?.State;
            plain = state == null;
            state ??= comp.PlainState;
        }

        SpriteSystem.LayerSetRsiState(ent, baseLayer, state ?? comp.EmptyState);
        if (!hasFill)
            return;

        SpriteSystem.LayerSetVisible(ent, fillLayer, plain);
        if (plain && AppearanceSystem.TryGetData<Color>(uid, SolutionContainerVisuals.Color, out var color, args.Component))
            SpriteSystem.LayerSetColor(ent, fillLayer, color);
    }
}
