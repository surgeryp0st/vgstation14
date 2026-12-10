// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Content.Server._VG.NanoUI;
using Content.Shared._VG.NanoUI;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._VG;

/// <summary>
///     Not a test: <c>Tools/_VG/render/dump.ps1</c> runs it to save a machine's NanoUI window as the server builds it
///     (template, title, size and data) for <c>render.ps1</c> to draw. <c>VG_RENDER_DUMP</c> lists entity prototypes
///     (comma-separated), <c>VG_RENDER_DUMP_DIR</c> is where <c>&lt;prototype&gt;.json</c> goes, and
///     <c>VG_RENDER_ACTOR</c> is who looks (default <c>MobHuman</c>).
/// </summary>
[TestFixture]
[Explicit("run by Tools/_VG/render/dump.ps1")]
public sealed class VgRenderDumpTest
{
    [Test]
    public async Task Dump()
    {
        var protos = (Environment.GetEnvironmentVariable("VG_RENDER_DUMP") ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var dir = Environment.GetEnvironmentVariable("VG_RENDER_DUMP_DIR") ?? Path.GetTempPath();
        var actorProto = Environment.GetEnvironmentVariable("VG_RENDER_ACTOR") ?? "MobHuman";
        Assert.That(protos, Is.Not.Empty, "set VG_RENDER_DUMP");
        Directory.CreateDirectory(dir);

        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Dirty = true });
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        var entMan = server.EntMan;
        var nano = entMan.System<VgNanoUiSystem>();

        var spawned = new List<(string Proto, EntityUid Uid)>();
        EntityUid actor = default;
        await server.WaitPost(() =>
        {
            actor = entMan.SpawnEntity(actorProto, map.GridCoords);
            for (var i = 0; i < protos.Length; i++)
            {
                spawned.Add((protos[i], entMan.SpawnEntity(protos[i], map.GridCoords.Offset(new Vector2(1 + i, 0)))));
            }
        });
        await pair.RunTicksSync(10);

        await server.WaitAssertion(() =>
        {
            foreach (var (proto, uid) in spawned)
            {
                Assert.That(entMan.TryGetComponent(uid, out VgNanoUiComponent? comp), $"{proto} has no NanoUI");
                var data = nano.GetData(uid, actor);
                var title = comp!.Title.Length > 0 ? comp.Title : entMan.GetComponent<MetaDataComponent>(uid).EntityName;

                using var stream = File.Create(Path.Combine(dir, $"{proto}.json"));
                using var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true });
                json.WriteStartObject();
                json.WriteNumber("vgNanoDump", 1);
                json.WriteString("template", comp.Template);
                json.WriteString("title", title);
                json.WriteNumber("width", comp.Width);
                json.WriteNumber("height", comp.Height);
                json.WriteString("user", entMan.GetComponent<MetaDataComponent>(actor).EntityName);
                json.WritePropertyName("data");
                Write(json, data);
                json.WriteEndObject();
            }
        });

        await pair.CleanReturnAsync();
    }

    private static void Write(Utf8JsonWriter json, VgNanoValue value)
    {
        switch (value.Kind)
        {
            case VgNanoKind.Map:
                json.WriteStartObject();
                foreach (var (key, field) in value.Fields!.OrderBy(f => f.Key))
                {
                    json.WritePropertyName(key);
                    Write(json, field);
                }
                json.WriteEndObject();
                break;
            case VgNanoKind.List:
                json.WriteStartArray();
                foreach (var item in value.Items!)
                {
                    Write(json, item);
                }
                json.WriteEndArray();
                break;
            case VgNanoKind.Bool:
                json.WriteBooleanValue(value.Truthy);
                break;
            case VgNanoKind.Number:
                json.WriteNumberValue(value.Number);
                break;
            case VgNanoKind.Null:
                json.WriteNullValue();
                break;
            case VgNanoKind.Entity:
                json.WriteNumberValue(value.Entity.Id);
                break;
            default:
                json.WriteStringValue(value.AsText());
                break;
        }
    }
}
