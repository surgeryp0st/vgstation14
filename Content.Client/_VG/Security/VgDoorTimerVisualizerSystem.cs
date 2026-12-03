using System.Numerics;
using Content.Shared._VG.Security;
using Robust.Client.GameObjects;

namespace Content.Client._VG.Security;

/// <summary>
///     vg13 door timer update_display()/texticon() (brigdoors.dm, from status_display.dm): each line is drawn right to
///     left from status_display.dmi's character states, 5 pixels apart, ending 23 pixels right of the sprite's origin;
///     two lines sit 9 and 17 pixels down. Broken shows the AI's blue screen; unpowered, the bare frame.
/// </summary>
public sealed class VgDoorTimerVisualizerSystem : VisualizerSystem<VgDoorTimerComponent>
{
    private const string LayerPrefix = "vgDoorTimer";

    /// <summary>The status display states dmi2rsi renamed (they aren't valid file names).</summary>
    private static readonly Dictionary<char, string> Renamed = new()
    {
        [':'] = "_",
        ['*'] = "__2",
        ['/'] = "__3",
        ['.'] = "__4",
        ['?'] = "__5",
    };

    protected override void OnAppearanceChange(EntityUid uid, VgDoorTimerComponent component, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } sprite)
            return;

        Entity<SpriteComponent?> ent = (uid, sprite);
        for (var i = 0; SpriteSystem.LayerMapTryGet(ent, LayerPrefix + i, out _, false); i++)
        {
            SpriteSystem.RemoveLayer(ent, LayerPrefix + i);
        }

        if (!AppearanceSystem.TryGetData<string>(uid, VgDoorTimerVisuals.Screen, out var screen, args.Component) ||
            screen == "")
            return;

        var layers = 0;
        if (screen == "bsod")
        {
            AddChar(ent, ref layers, "ai_bsod", Vector2.Zero);
            return;
        }

        var lines = screen.Split('\n');
        var ys = lines.Length == 1 ? new[] { -13 } : new[] { -9, -17 };
        for (var line = 0; line < lines.Length && line < ys.Length; line++)
        {
            var text = lines[line];
            for (var d = 1; d <= text.Length; d++)
            {
                var c = text[text.Length - d];
                if (c == ' ')
                    continue;
                var state = Renamed.GetValueOrDefault(c, c.ToString());
                AddChar(ent, ref layers, state, new Vector2(-(d - 1) * 5 + 23, ys[line]) / 32f);
            }
        }
    }

    private void AddChar(Entity<SpriteComponent?> ent, ref int layers, string state, Vector2 offset)
    {
        var index = SpriteSystem.AddRsiLayer(ent, state);
        SpriteSystem.LayerMapSet(ent, LayerPrefix + layers, index);
        SpriteSystem.LayerSetOffset(ent, index, offset);
        layers++;
    }
}
