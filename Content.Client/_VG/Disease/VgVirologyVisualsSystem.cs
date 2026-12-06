using System.Numerics;
using Content.Client._VG.UserInterface;
using Content.Shared._VG.Disease;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Disease;

/// <summary>
///     vg13 virology update_icon()s: the growth dish's layers, and the incubator's, centrifuge's and analyser's dishes,
///     vials and lights.
/// </summary>
public sealed class VgVirologyVisualsSystem : VisualizerSystem<VgVirologyVisualsComponent>
{
    /// <summary>
    ///     vg13's 5 pixels between incubator slots.
    /// </summary>
    private static readonly Vector2 SlotStep = new(0, -5 / 32f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<VgBrowserPageEvent>(OnBrowserPage);
    }

    private void OnBrowserPage(VgBrowserPageEvent ev)
    {
        var window = new VgBrowserPageWindow(new Vector2(ev.Width, ev.Height), ev.Html) { Title = ev.Title };
        window.OpenCentered();
    }

    protected override void OnAppearanceChange(EntityUid uid, VgVirologyVisualsComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        var ent = (uid, sprite);
        switch (component.Kind)
        {
            case VgVirologyKind.Dish:
                if (AppearanceSystem.TryGetData<VgDishVisual>(uid, VgVirologyVisuals.Dish, out var dish, args.Component))
                    DrawDish(ent, dish, HasComp<Content.Shared.Item.ItemComponent>(uid));
                break;
            case VgVirologyKind.Incubator:
                DrawIncubator(uid, ent, args.Component);
                break;
            case VgVirologyKind.Centrifuge:
                DrawCentrifuge(uid, ent, args.Component);
                break;
            case VgVirologyKind.Analyser:
                DrawAnalyser(uid, ent, args.Component);
                break;
            case VgVirologyKind.Splicer:
                DrawSplicer(uid, ent, args.Component);
                break;
        }
    }

    /// <summary>
    ///     Sets a layer by key, creating it the first time.
    /// </summary>
    private void Layer(Entity<SpriteComponent> ent, string key, string? state, Color? color = null, Vector2? offset = null,
        bool unshaded = false)
    {
        var index = SpriteSystem.LayerMapReserve((ent.Owner, ent.Comp), key);
        if (state == null)
        {
            SpriteSystem.LayerSetVisible((ent.Owner, ent.Comp), index, false);
            return;
        }

        SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), index, state);
        SpriteSystem.LayerSetColor((ent.Owner, ent.Comp), index, color ?? Color.White);
        SpriteSystem.LayerSetOffset((ent.Owner, ent.Comp), index, offset ?? Vector2.Zero);
        SpriteSystem.LayerSetVisible((ent.Owner, ent.Comp), index, true);
        if (unshaded)
            ent.Comp.LayerSetShader(index, "unshaded");
    }

    /// <summary>
    ///     vg13 virusdish update_icon(), or the broken dish's overlays.
    /// </summary>
    private void DrawDish(Entity<SpriteComponent> ent, VgDishVisual dish, bool whole)
    {
        if (!whole)
        {
            SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), 0, dish.Virus ? "brokendish-outline" : "brokendish");
            Layer(ent, "dish-bottom", dish.Virus ? "brokendish-color" : null, dish.Color);
            Layer(ent, "dish-pattern", dish.Virus ? $"pattern-{dish.Pattern}b" : null, dish.PatternColor);
            return;
        }

        if (!dish.Virus)
        {
            SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), 0, dish.Open ? "virusdish1" : "virusdish");
            foreach (var key in new[] { "dish-bottom", "dish-pattern", "dish-lid", "dish-pattern2", "dish-reflection", "dish-label" })
            {
                Layer(ent, key, null);
            }

            return;
        }

        SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), 0, "virusdish-outline");
        var alpha = (dish.Growth * 255 / 200 + 127) / 255f;
        Layer(ent, "dish-bottom", "virusdish-bottom", dish.Color);
        if (dish.Open)
        {
            Layer(ent, "dish-lid", "virusdish-open", dish.Color);
            Layer(ent, "dish-pattern", $"pattern-{dish.Pattern}", dish.PatternColor.WithAlpha(Math.Clamp(alpha, 0, 1)));
            Layer(ent, "dish-pattern2", null);
            Layer(ent, "dish-reflection", null);
        }
        else
        {
            // vg13: the pattern under the lid, and again faintly over it.
            Layer(ent, "dish-pattern", $"pattern-{dish.Pattern}", dish.PatternColor.WithAlpha(Math.Clamp(alpha, 0, 1)));
            Layer(ent, "dish-lid", "virusdish-closed", dish.Color);
            Layer(ent, "dish-pattern2", $"pattern-{dish.Pattern}", dish.PatternColor.WithAlpha(Math.Clamp(alpha * 0.6f, 0, 1)));
            Layer(ent, "dish-reflection", "virusdish-reflection");
        }

        Layer(ent, "dish-label", dish.Analysed ? "virusdish-label" : dish.Outdated ? "virusdish-outdated" : null);
    }

    private void DrawIncubator(EntityUid uid, Entity<SpriteComponent> ent, AppearanceComponent appearance)
    {
        if (AppearanceSystem.TryGetData<string>(uid, VgVirologyVisuals.State, out var state, appearance))
            SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), 0, state);
        AppearanceSystem.TryGetData<int>(uid, VgVirologyVisuals.Special, out var on, appearance);
        Layer(ent, "light", on == 1 ? "incubator_light" : null, unshaded: true);
        Layer(ent, "glass", on == 1 ? "incubator_glass" : null, unshaded: true);

        AppearanceSystem.TryGetData<VgSlotVisuals>(uid, VgVirologyVisuals.Slots, out var slots, appearance);
        for (var i = 0; i < 3; i++)
        {
            var slot = slots != null && i < slots.Slots.Count ? slots.Slots[i] : null;
            var offset = SlotStep * i;
            var p = $"slot{i}-";
            if (slot is not { } s)
            {
                foreach (var key in new[] { "outline", "content", "gauge", "grown", "reagents", "major", "minor" })
                {
                    Layer(ent, p + key, null);
                }

                continue;
            }

            Layer(ent, p + "outline", "smalldish2-outline", Color.White.WithAlpha(0.5f), offset);
            Layer(ent, p + "content", s.Virus ? "smalldish2-color" : "smalldish2-empty",
                (s.Virus ? s.Color : Color.White).WithAlpha(0.5f), offset);
            var lit = state != "incubator0";
            Layer(ent, p + "gauge", s.Virus && lit ? $"incubator_growth{s.Gauge}" : null, offset: offset, unshaded: true);
            Layer(ent, p + "grown", s.Grown ? s.GrownUpdate ? "incubator_grown_update" : "incubator_grown" : null, offset: offset,
                unshaded: true);
            Layer(ent, p + "reagents", s.Dry ? "incubator_reagents" : null, offset: offset, unshaded: true);
            Layer(ent, p + "major", s.Major ? "incubator_major" : null, offset: offset, unshaded: true);
            Layer(ent, p + "minor", s.Minor ? "incubator_minor" : null, offset: offset, unshaded: true);
        }
    }

    private void DrawCentrifuge(EntityUid uid, Entity<SpriteComponent> ent, AppearanceComponent appearance)
    {
        AppearanceSystem.TryGetData<string>(uid, VgVirologyVisuals.State, out var state, appearance);
        if (state != null)
            SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), 0, state);
        var spin = state == "centrifuge_moving";
        Layer(ent, "light", spin ? "centrifuge_light" : null, unshaded: true);
        Layer(ent, "glow", spin ? "centrifuge_glow" : null, unshaded: true);
        AppearanceSystem.TryGetData<int>(uid, VgVirologyVisuals.Special, out var special, appearance);
        Layer(ent, "special", special > 0 ? "centrifuge_special" : null, unshaded: true);

        AppearanceSystem.TryGetData<VgSlotVisuals>(uid, VgVirologyVisuals.Slots, out var slots, appearance);
        for (var i = 0; i < 4; i++)
        {
            var slot = slots != null && i < slots.Slots.Count ? slots.Slots[i] : null;
            var n = i + 1;
            var suffix = spin ? "_moving" : "";
            Layer(ent, $"vial{n}", slot != null ? $"centrifuge_vial{n}{suffix}" : null);
            Layer(ent, $"vial{n}-fill", slot is { Fill: > 0 } s ? $"centrifuge_vial{n}_filling{suffix}" : null, slot?.Color);
        }
    }

    /// <summary>
    ///     vg13 diseasesplicer update_icon(): the dish, its green scan pattern (or a question mark), the glass while
    ///     working and the buffer light.
    /// </summary>
    private void DrawSplicer(EntityUid uid, Entity<SpriteComponent> ent, AppearanceComponent appearance)
    {
        AppearanceSystem.TryGetData<string>(uid, VgVirologyVisuals.State, out var state, appearance);
        if (state != null)
            SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), 0, state);
        AppearanceSystem.TryGetData<int>(uid, VgVirologyVisuals.Special, out var special, appearance);
        AppearanceSystem.TryGetData<VgSlotVisuals>(uid, VgVirologyVisuals.Slots, out var slots, appearance);
        var dish = slots is { Slots.Count: > 0 } ? slots.Slots[0] : null;
        var dishOffset = new Vector2(-1 / 32f, -13 / 32f);
        var powered = state != "splicer0";
        Layer(ent, "dish-outline", dish != null ? "smalldish2-outline" : null, Color.White.WithAlpha(0.5f), dishOffset);
        Layer(ent, "dish-content", dish is { } d ? d.Virus ? "smalldish2-color" : "smalldish2-empty" : null,
            (dish is { Virus: true } ? dish.Value.Color : Color.White).WithAlpha(0.5f), dishOffset);
        Layer(ent, "scan", powered && dish is { Virus: true } v ? v.Grown ? $"pattern-{v.Gauge}b" : "splicer_unknown" : null,
            dish is { Grown: true } ? Color.FromHex("#00FF00") : Color.White, dish is { Grown: true } ? new Vector2(-2 / 32f, 4 / 32f) : null,
            true);
        Layer(ent, "glass", (special & 2) != 0 ? "splicer_glass" : null, unshaded: true);
        Layer(ent, "buffer", (special & 1) != 0 ? "splicer_buffer" : null, unshaded: true);
    }

    private void DrawAnalyser(EntityUid uid, Entity<SpriteComponent> ent, AppearanceComponent appearance)
    {
        if (AppearanceSystem.TryGetData<string>(uid, VgVirologyVisuals.State, out var state, appearance))
            SpriteSystem.LayerSetRsiState((ent.Owner, ent.Comp), 0, state);
        AppearanceSystem.TryGetData<int>(uid, VgVirologyVisuals.Special, out var processing, appearance);
        Layer(ent, "light", processing == 1 ? "analyser_light" : null, unshaded: true);

        AppearanceSystem.TryGetData<VgSlotVisuals>(uid, VgVirologyVisuals.Slots, out var slots, appearance);
        var dish = slots is { Slots.Count: > 0 } ? slots.Slots[0] : null;
        Layer(ent, "dish-outline", dish != null ? "smalldish-outline" : null);
        Layer(ent, "dish-content", dish is { } d ? d.Virus ? "smalldish-color" : "smalldish-empty" : null, dish?.Color);
    }
}

/// <summary>
///     A vg13 /datum/browser popup the server opened: one page of HTML.
/// </summary>
public sealed class VgBrowserPageWindow : VgBrowserWindow
{
    public VgBrowserPageWindow(Vector2 size, string html) : base(size)
    {
        foreach (var line in html.Split(new[] { "<br>", "<BR>", "<br />", "<br/>" }, StringSplitOptions.None))
        {
            Page.AddChild(Html(line));
        }
    }
}
