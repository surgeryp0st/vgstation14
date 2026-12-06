using Robust.Shared.Random;
using Content.Shared._VG.Chemistry;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using System.Linq;
using JetBrains.Annotations;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._VG.Chemistry;

/// <summary>
///     A thing glowing green from anthracene until <see cref="Until"/>. <see cref="AddedLight"/> says the light is
///     anthracene's own, to take away again.
/// </summary>
[RegisterComponent]
public sealed partial class VgReagentGlowComponent : Component
{
    [DataField]
    public TimeSpan Until;

    [DataField]
    public bool AddedLight;

    [DataField]
    public Color? OldColor;

    [DataField]
    public float OldRadius;

    [DataField]
    public bool OldEnabled;
}

/// <summary>
///     vg13 anthracene: <c>light_color = LIGHT_COLOR_GREEN; set_light(4)</c>, then back to how it was.
/// </summary>
public sealed class VgReagentGlowSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedPointLightSystem _light = default!;

    /// <summary>vg13 LIGHT_COLOR_GREEN.</summary>
    public static readonly Color Green = Color.FromHex("#64C864");

    public const float Radius = 4;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TransformComponent, VgReagentGlowEvent>(OnGlow);
    }

    private void OnGlow(EntityUid uid, TransformComponent xform, ref VgReagentGlowEvent args)
    {
        Glow(uid, args.Seconds);
    }

    public void Glow(EntityUid uid, float seconds)
    {
        var until = _timing.CurTime + TimeSpan.FromSeconds(seconds);
        if (TryComp<VgReagentGlowComponent>(uid, out var glow))
        {
            if (until > glow.Until)
                glow.Until = until;
            return;
        }

        glow = AddComp<VgReagentGlowComponent>(uid);
        glow.Until = until;
        if (_light.TryGetLight(uid, out var existing))
        {
            glow.OldColor = existing.Color;
            glow.OldRadius = existing.Radius;
            glow.OldEnabled = existing.Enabled;
        }
        else
        {
            glow.AddedLight = true;
        }

        var light = _light.EnsureLight(uid);
        _light.SetColor(uid, Green, light);
        _light.SetRadius(uid, Radius, light);
        _light.SetEnabled(uid, true, light);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgReagentGlowComponent>();
        while (query.MoveNext(out var uid, out var glow))
        {
            if (now < glow.Until)
                continue;

            if (glow.AddedLight)
            {
                _light.RemoveLightDeferred(uid);
            }
            else if (_light.TryGetLight(uid, out var light))
            {
                _light.SetColor(uid, glow.OldColor ?? light.Color, light);
                _light.SetRadius(uid, glow.OldRadius, light);
                _light.SetEnabled(uid, glow.OldEnabled, light);
            }

            RemCompDeferred<VgReagentGlowComponent>(uid);
        }
    }
}

/// <summary>
///     vg13 anthracene reaction_turf(): spilled on a floor, the floor glows green for a second per unit.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgGlowTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero || tile.Tile.IsEmpty)
            return FixedPoint2.Zero;

        var coords = entityManager.System<SharedMapSystem>().GridTileToLocal(tile.GridUid,
            entityManager.GetComponent<MapGridComponent>(tile.GridUid), tile.GridIndices);
        // A green light on the tile that goes out (despawns) after a second per unit.
        var glow = entityManager.SpawnEntity("VgAnthraceneGlow", coords);
        entityManager.EnsureComponent<TimedDespawnComponent>(glow).Lifetime = reactVolume.Float();
        return FixedPoint2.Zero;
    }
}

/// <summary>
///     vg13 untable mutagen reaction_obj(): spilled on a table, the table melts into a gooey grey mass.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgMeltTablesTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        var proto = IoCManager.Resolve<Robust.Shared.Prototypes.IPrototypeManager>();
        var popup = entityManager.System<Content.Shared.Popups.SharedPopupSystem>();
        if (!entityManager.TryGetComponent<MapGridComponent>(tile.GridUid, out var grid))
            return FixedPoint2.Zero;

        // Tables are anchored to their tile.
        var tables = entityManager.System<SharedMapSystem>()
            .GetAnchoredEntities(tile.GridUid, grid, tile.GridIndices).ToList();

        foreach (var table in tables)
        {
            if (entityManager.GetComponent<MetaDataComponent>(table).EntityPrototype is not { } tableProto
                || !IsTable(proto, tableProto.ID))
            {
                continue;
            }

            var coords = entityManager.GetComponent<TransformComponent>(table).Coordinates;
            var name = entityManager.GetComponent<MetaDataComponent>(table).EntityName;
            var molten = entityManager.SpawnEntity("VgMoltenItem", coords);
            entityManager.System<MetaDataSystem>().SetEntityDescription(molten,
                Loc.GetString("vg-molten-item-desc", ("item", name)));
            popup.PopupCoordinates(Loc.GetString("vg-untable-melts", ("table", name)), coords,
                Content.Shared.Popups.PopupType.MediumCaution);
            entityManager.QueueDeleteEntity(table);
        }

        return FixedPoint2.Zero;
    }

    /// <summary>vg13 /obj/structure/table: SS14's tables (and vg13's, which are SS14's with vg13's icons).</summary>
    public static bool IsTable(Robust.Shared.Prototypes.IPrototypeManager proto, string id)
    {
        foreach (var (parent, _) in proto.EnumerateAllParents<Robust.Shared.Prototypes.EntityPrototype>(id, includeSelf: true))
        {
            if (parent == "TableBase")
                return true;
        }
        return false;
    }
}

/// <summary>
///     vg13 metatable mutagen reaction_obj(): spilled on a table, the table turns into another kind of table.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class VgReshapeTablesTileReaction : ITileReaction
{
    /// <summary>vg13's tabletypes: plain, wooden, poker, glass, plasma glass, reinforced, clockwork.</summary>
    [DataField]
    public List<string> Tables = new()
        { "Table", "TableWood", "TableCard", "TableGlass", "TablePlasmaGlass", "TableReinforced", "TableBrass" };

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero ||
            !entityManager.TryGetComponent<MapGridComponent>(tile.GridUid, out var grid))
        {
            return FixedPoint2.Zero;
        }

        var proto = IoCManager.Resolve<Robust.Shared.Prototypes.IPrototypeManager>();
        var random = IoCManager.Resolve<Robust.Shared.Random.IRobustRandom>();
        var popup = entityManager.System<Content.Shared.Popups.SharedPopupSystem>();
        var tables = entityManager.System<SharedMapSystem>()
            .GetAnchoredEntities(tile.GridUid, grid, tile.GridIndices).ToList();

        foreach (var table in tables)
        {
            if (entityManager.GetComponent<MetaDataComponent>(table).EntityPrototype is not { } tableProto
                || !VgMeltTablesTileReaction.IsTable(proto, tableProto.ID))
            {
                continue;
            }

            var xform = entityManager.GetComponent<TransformComponent>(table);
            var coords = xform.Coordinates;
            var rotation = xform.LocalRotation;
            popup.PopupCoordinates(Loc.GetString("vg-metatable-reshapes",
                ("table", entityManager.GetComponent<MetaDataComponent>(table).EntityName)), coords,
                Content.Shared.Popups.PopupType.Medium);
            entityManager.QueueDeleteEntity(table);
            var replacement = entityManager.SpawnEntity(random.Pick(Tables), coords);
            entityManager.System<SharedTransformSystem>().SetLocalRotation(replacement, rotation);
        }

        return FixedPoint2.Zero;
    }
}
