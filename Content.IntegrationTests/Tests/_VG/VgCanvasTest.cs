#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Server._VG.Painting;
using Content.Shared._VG.Painting;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     vg13 custom paintings: canvases painted on, hung on walls and taken down, put on easels, framed and glassed,
///     covered by pouring paint; palettes mixing colours on the brush; the paint tool's colour maths.
/// </summary>
[TestFixture]
[TestOf(typeof(VgCanvasSystem))]
public sealed class VgCanvasTest
{
    private static EntityCoordinates At(EntityUid grid, int x, int y) => new(grid, x + 0.5f, y + 0.5f);

    [Test]
    public async Task PaintToolMaths()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        await server.WaitAssertion(() =>
        {
            var white = Color.White;
            var red = Color.FromHex("#FF0000");

            // Full strength covers; RYB mixing as the browser paint tool does.
            Assert.That(VgCanvas.RybBlend(red, white, 1).ToHexNoAlpha(), Is.EqualTo("#FF0000"));
            Assert.That(VgCanvas.RybBlend(red, white, 0).ToHexNoAlpha(), Is.EqualTo("#FFFFFF"));

            // Nano paint lights the nanomap; ordinary paint darkens it again.
            var bitmap = new List<Color> { white };
            var nanomap = new List<Color> { Color.Black };
            VgCanvas.PixelDraw(bitmap, nanomap, 0, red, 1, VgPaintLight.Full);
            Assert.That(nanomap[0].ToHexNoAlpha(), Is.EqualTo("#FF0000"));
            VgCanvas.PixelDraw(bitmap, nanomap, 0, Color.FromHex("#0000FF"), 1, VgPaintLight.None);
            Assert.That(nanomap[0].ToHexNoAlpha(), Is.EqualTo("#000000"));
            Assert.That(bitmap[0].ToHexNoAlpha(), Is.EqualTo("#0000FF"));

            // A line fills the pixels skipped between two points.
            Assert.That(VgCanvas.Line(0, 0, 4, 0).ToList(), Is.EqualTo(new[] { (1, 0), (2, 0), (3, 0) }));

            Assert.That(VgCanvas.Materials(new[] { "acrylic" }), Is.EqualTo("an acrylic painting"));
            Assert.That(VgCanvas.Materials(new[] { "pen ink", "crayon" }), Is.EqualTo("a pen ink and crayon drawing"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CanvasesHangAndRest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var entMan = server.EntMan;
        EntityUid user = default, heldCanvas = default;

        await server.WaitAssertion(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            var maps = entMan.System<SharedMapSystem>();
            for (var x = 0; x < 6; x++)
            for (var y = 0; y < 4; y++)
                maps.SetTile(grid, map.Grid.Comp, new Vector2i(x, y), plating);

            var canvases = entMan.System<VgCanvasSystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var interaction = entMan.System<SharedInteractionSystem>();
            user = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));

            // A new canvas is blank.
            var canvas = entMan.SpawnEntity("VgCanvas", At(grid, 1, 1));
            var comp = entMan.GetComponent<VgCanvasComponent>(canvas);
            Assert.That(comp.Bitmap, Has.Count.EqualTo(14 * 14));
            Assert.That(entMan.GetComponent<MetaDataComponent>(canvas).EntityName, Is.EqualTo("small canvas"));

            // Painted with a brush dipped in acrylic, and given a plaque.
            var brush = entMan.SpawnEntity("VgPaintingBrush", At(grid, 1, 1));
            var tool = entMan.GetComponent<VgPaintToolComponent>(brush);
            tool.Color = Color.FromHex("#FF0000");
            tool.Components = new List<string> { "acrylic" };
            Assert.That(hands.TryPickupAnyHand(user, brush));
            var bitmap = new List<Color>(comp.Bitmap) { [0] = Color.FromHex("#FF0000") };
            canvases.Paint((canvas, comp), user, bitmap, new List<Color>(comp.Nanomap), "Sunflowers", "Vincent", "Yellow.");
            Assert.That(entMan.GetComponent<MetaDataComponent>(canvas).EntityName,
                Is.EqualTo("Sunflowers, an acrylic painting by Vincent"));
            Assert.That(entMan.GetComponent<MetaDataComponent>(canvas).EntityDescription, Does.Contain("Yellow."));

            // Framed with a plank, covered with glass; then the brush can't paint it.
            var plank = entMan.SpawnEntity("MaterialWoodPlank", At(grid, 1, 1));
            interaction.InteractUsing(user, plank, canvas, At(grid, 1, 1));
            Assert.That(comp.Framed);
            var glass = entMan.SpawnEntity("SheetGlass", At(grid, 1, 1));
            interaction.InteractUsing(user, glass, canvas, At(grid, 1, 1));
            Assert.That(comp.Glass);

            // Hung on the wall next to the painter: a structure a tile toward the wall, with the same painting.
            var wall = entMan.SpawnEntity("WallSolid", At(grid, 1, 2));
            Assert.That(hands.TryDrop(user, brush));
            Assert.That(hands.TryPickupAnyHand(user, canvas));
            interaction.InteractUsing(user, canvas, wall, At(grid, 1, 2));
            Assert.That(entMan.Deleted(canvas) || entMan.IsQueuedForDeletion(canvas), "the item became the hung canvas");
            var hung = entMan.EntityQuery<VgCanvasComponent>().Single(c => c.Hung);
            Assert.That(hung.HangOffset, Is.EqualTo(new System.Numerics.Vector2(0, 1)));
            Assert.That(hung.Bitmap[0].ToHexNoAlpha(), Is.EqualTo("#FF0000"));
            Assert.That(hung.Title, Is.EqualTo("Sunflowers"));
            Assert.That(hung.Framed && hung.Glass);

            // Taken down by hand: back in the hand as the item.
            interaction.InteractHand(user, hung.Owner);
            var held = (EntityUid?) entMan.EntityQuery<VgCanvasComponent>()
                .Single(c => !c.Hung && !entMan.IsQueuedForDeletion(c.Owner)).Owner;
            Assert.That(hands.IsHolding(user, held), "picked up");
            Assert.That(entMan.GetComponent<VgCanvasComponent>(held!.Value).Hung, Is.False);
            Assert.That(entMan.GetComponent<VgCanvasComponent>(held.Value).Author, Is.EqualTo("Vincent"));
            heldCanvas = held.Value;
        });

        // The hung canvas is deleted at the end of the tick.
        await server.WaitRunTicks(1);

        await server.WaitAssertion(() =>
        {
            var interaction = entMan.System<SharedInteractionSystem>();
            var held = (EntityUid?) heldCanvas;

            // On an easel, and off it again as an item when the easel goes.
            var easel = entMan.SpawnEntity("VgEasel", At(grid, 2, 1));
            Assert.That(interaction.InteractUsing(user, held!.Value, easel, At(grid, 2, 1)), "handled");
            var easelComp = entMan.GetComponent<VgEaselComponent>(easel);
            Assert.That(easelComp.Canvas, Is.Not.Null);
            Assert.That(entMan.GetComponent<VgCanvasComponent>(easelComp.Canvas!.Value).Easel, Is.EqualTo(easel));
            entMan.DeleteEntity(easel);
            Assert.That(entMan.EntityQuery<VgCanvasComponent>().Count(c => !c.Hung && !entMan.IsQueuedForDeletion(c.Owner)),
                Is.EqualTo(1), "the canvas comes off as an item");
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task PouringAndPalettes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var grid = map.Grid.Owner;
        var entMan = server.EntMan;
        EntityUid user = default, canvas = default, brush = default, palette = default;

        await server.WaitPost(() =>
        {
            var plating = new Tile(server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
            entMan.System<SharedMapSystem>().SetTile(grid, map.Grid.Comp, new Vector2i(1, 1), plating);
            var hands = entMan.System<SharedHandsSystem>();
            user = entMan.SpawnEntity("MobHuman", At(grid, 1, 1));
            canvas = entMan.SpawnEntity("VgCanvasLarge", At(grid, 1, 1));
            var bucket = entMan.SpawnEntity("VgPaintBucketBlue", At(grid, 1, 1));
            Assert.That(hands.TryPickupAnyHand(user, bucket));
            entMan.System<SharedInteractionSystem>().InteractUsing(user, bucket, canvas, At(grid, 1, 1));
        });

        // Pouring takes a second.
        await server.WaitRunTicks(90);

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgCanvasComponent>(canvas);
            Assert.That(comp.Bitmap, Has.Count.EqualTo(24 * 24));
            Assert.That(comp.Bitmap.All(c => c.ToHexNoAlpha() == comp.Bitmap[0].ToHexNoAlpha()));
            Assert.That(comp.Bitmap[0].B, Is.GreaterThan(0.5f), "covered in blue");
            Assert.That(comp.Components, Does.Contain("acrylic"));

            // A palette takes the brush's colour, and gives it back to a clean brush.
            var hands = entMan.System<SharedHandsSystem>();
            Assert.That(hands.TryDrop(user, hands.GetActiveItem(user)!.Value));
            brush = entMan.SpawnEntity("VgPaintingBrush", At(grid, 1, 1));
            var tool = entMan.GetComponent<VgPaintToolComponent>(brush);
            tool.Color = Color.FromHex("#FF0000");
            palette = entMan.SpawnEntity("VgPalette", At(grid, 1, 1));
            Assert.That(hands.TryPickupAnyHand(user, brush));
            entMan.System<SharedInteractionSystem>().InteractUsing(user, brush, palette, At(grid, 1, 1));
            var colors = entMan.GetComponent<VgPaletteComponent>(palette).Colors;
            Assert.That(colors, Has.Count.EqualTo(1));

            Assert.That(hands.TryPickupAnyHand(user, palette));
            tool.Color = null;
            entMan.System<VgCanvasSystem>().PaletteApply((palette, entMan.GetComponent<VgPaletteComponent>(palette)), user, 0, 0.5f);
            Assert.That(tool.Color?.ToHexNoAlpha(), Is.EqualTo("#FF0000"));

            // With paint on the brush, applying mixes: yellow on the brush and red on the palette, both orange.
            tool.Color = Color.FromHex("#FFFF00");
            entMan.System<VgCanvasSystem>().PaletteApply((palette, entMan.GetComponent<VgPaletteComponent>(palette)), user, 0, 0.5f);
            Assert.That(tool.Color?.ToHexNoAlpha(), Is.EqualTo("#FFBF80"));
            Assert.That(colors[0].Color.ToHexNoAlpha(), Is.EqualTo("#FFBF80"));

            // The brush with the palette in the other hand paints with the palette's colours.
            var utensil = entMan.System<VgCanvasSystem>().Utensil(user, brush);
            Assert.That(utensil, Is.Not.Null);
            Assert.That(utensil!.Palette, Has.Count.EqualTo(1));
            Assert.That(utensil.MaxStrength, Is.EqualTo(1));

            // A pen only shades.
            var pen = entMan.SpawnEntity("VgPenBlue", At(grid, 1, 1));
            var penUtensil = entMan.System<VgCanvasSystem>().Utensil(user, pen);
            Assert.That(penUtensil!.MaxStrength, Is.EqualTo(VgCanvas.PencilStrength));
            Assert.That(penUtensil.Palette.Single().Color.ToHexNoAlpha(), Is.EqualTo("#0000FF"));
        });

        await pair.CleanReturnAsync();
    }
    /// <summary>
    ///     The painting window is a NanoUI: it opens with the brush's colour (not black), paints it, paints a template's
    ///     region, and saves to the canvas; the palette's window draws too.
    /// </summary>
    [Test]
    public async Task PaintingWindowPaintsTheBrushColour()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        EntityUid user = default, canvas = default, palette = default;
        var cols = 0;

        await server.WaitPost(() =>
        {
            var air = new Content.Shared.Atmos.GasMixture(Content.Shared.Atmos.Atmospherics.CellVolume) { Temperature = Content.Shared.Atmos.Atmospherics.T20C };
            air.AdjustMoles(Content.Shared.Atmos.Gas.Oxygen, 21.824779f);
            air.AdjustMoles(Content.Shared.Atmos.Gas.Nitrogen, 82.10312f);
            entMan.System<Content.Server.Atmos.EntitySystems.AtmosphereSystem>().SetMapAtmosphere(map.MapUid, false, air);

            user = entMan.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
            canvas = entMan.SpawnEntity("VgCanvas", map.GridCoords);
            cols = entMan.GetComponent<VgCanvasComponent>(canvas).Width;
            var brush = entMan.SpawnEntity("VgPaintingBrush", map.GridCoords);
            entMan.GetComponent<VgPaintToolComponent>(brush).Color = Color.FromHex("#FF0000");
            Assert.That(entMan.System<SharedHandsSystem>().TryPickupAnyHand(user, brush));
            entMan.System<SharedInteractionSystem>().InteractUsing(user, brush, canvas, map.GridCoords);
            palette = entMan.SpawnEntity("VgPalette", map.GridCoords);
        });

        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var cCanvas = client.EntMan.GetEntity(entMan.GetNetEntity(canvas));
            Assert.That(client.EntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(cCanvas, Content.Shared._VG.NanoUI.VgNanoUiKey.Key,
                out Content.Client._VG.NanoUI.VgNanoBoundUserInterface? bui), "the painting window opened");
            var view = bui!.Window!.View;
            Assert.That(view.Errors, Is.Empty);
            var painting = (Content.Client._VG.NanoUI.VgNanoPainting) view.Named["canvas"];
            Assert.That(painting.Paint.ToHexNoAlpha(), Is.EqualTo("#FF0000"), "paints the brush's colour");
            Assert.That(painting.Disabled, Is.False);

            // vg13's Import and Template tabs draw, and a template's region is painted over.
            view.SetLocal("tab", Content.Shared._VG.NanoUI.VgNanoValue.Of("import"));
            Assert.That(view.Errors, Is.Empty);
            var template = Content.Client._VG.NanoUI.VgPaintingTemplate.Parse(
                "{\"w\":2,\"rgn\":[{\"clr\":\"#ff0000\",\"txt\":\"A\"},{\"clr\":\"#00ff00\",\"txt\":\"B\"}],\"bmp\":[1,0,1,1]}",
                painting.CanvasWidth, painting.CanvasHeight, out var error);
            Assert.That(template, Is.Not.Null, error);
            painting.Template = template;
            view.SetLocal("tab", Content.Shared._VG.NanoUI.VgNanoValue.Of("template"));
            Assert.That(view.Errors, Is.Empty);
            painting.PaintRegion(1);
            Assert.That(Content.Client._VG.NanoUI.VgPaintingTemplate.Parse("nonsense", 2, 2, out _), Is.Null);

            var args = new Dictionary<string, string> { ["title"] = "Red", ["author"] = "Bob", ["description"] = "" };
            painting.AddArgs(args);
            bui.SendMessage(new Content.Shared._VG.NanoUI.VgNanoActionMessage("save", args));
        });

        // Three seconds' work.
        await pair.RunTicksSync((int) (server.Timing.TickRate * 4));

        await server.WaitAssertion(() =>
        {
            var comp = entMan.GetComponent<VgCanvasComponent>(canvas);
            Assert.Multiple(() =>
            {
                Assert.That(comp.Bitmap[0].ToHexNoAlpha(), Is.EqualTo("#FF0000"));
                Assert.That(comp.Bitmap[1].ToHexNoAlpha(), Is.Not.EqualTo("#FF0000"), "not in the region");
                Assert.That(comp.Bitmap[cols + 1].ToHexNoAlpha(), Is.EqualTo("#FF0000"));
                Assert.That(comp.Title, Is.EqualTo("Red"));
            });

            entMan.System<SharedUserInterfaceSystem>().CloseUi(canvas, Content.Shared._VG.NanoUI.VgNanoUiKey.Key, user);
            entMan.System<SharedUserInterfaceSystem>().OpenUi(palette, Content.Shared._VG.NanoUI.VgNanoUiKey.Key, user);
        });

        await pair.RunTicksSync(20);

        await client.WaitAssertion(() =>
        {
            var cPalette = client.EntMan.GetEntity(entMan.GetNetEntity(palette));
            Assert.That(client.EntMan.System<SharedUserInterfaceSystem>().TryGetOpenUi(cPalette, Content.Shared._VG.NanoUI.VgNanoUiKey.Key,
                out Content.Client._VG.NanoUI.VgNanoBoundUserInterface? bui), "the palette window opened");
            Assert.That(bui!.Window!.View.Errors, Is.Empty);
        });

        await pair.CleanReturnAsync();
    }
}
