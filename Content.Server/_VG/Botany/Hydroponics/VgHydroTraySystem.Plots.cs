using Content.Server.Stack;
using Content.Shared._VG.Botany.Hydroponics;
using Content.Shared._VG.Chat;
using Content.Shared.DoAfter;
using Content.Shared.Tools.Components;

namespace Content.Server._VG.Botany.Hydroponics;

/// <summary>
///     vg13 soil.dm: soil plots and plastic trays, which come apart when empty, and transplanting a plant into a clay
///     pot (hydro_tray.dm attackby() with a shovel).
/// </summary>
public sealed partial class VgHydroTraySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private StackSystem _stack = default!;

    /// <summary>vg13 drop_stack(): an empty soil plot dug up or plastic tray wrenched apart.</summary>
    private void Scrap(Entity<VgHydroTrayComponent> ent, EntityUid user, EntityUid tool)
    {
        var tray = ent.Comp;
        if (tray.IsPlastic)
        {
            if (TryComp<ToolComponent>(tool, out var toolComp))
                _tool.PlayToolSound(tool, toolComp, user);
            Self(user, "vg-tray-plastic-deconstruct", ("tray", ent.Owner));
        }
        else
            Self(user, "vg-tray-soil-clear", ("tray", ent.Owner));

        if (tray.Scrap is { } scrap && tray.ScrapAmount > 0)
            _stack.SpawnMultipleAtPosition(scrap, tray.ScrapAmount, Transform(ent).Coordinates);
        QueueDel(ent);
    }

    private void StartTransplant(Entity<VgHydroTrayComponent> ent, EntityUid user)
    {
        // vg13 locate() in range(user, 1): the first clay pot within a tile of the user.
        Entity<VgClayPotComponent>? pot = null;
        foreach (var found in _lookup.GetEntitiesInRange<VgClayPotComponent>(Transform(user).Coordinates, 1.5f))
        {
            pot = found;
            break;
        }

        if (pot is not { } p)
        {
            Self(user, "vg-tray-need-claypot");
            return;
        }

        if (p.Comp.BeingPotted)
        {
            Self(user, "vg-tray-claypot-busy");
            return;
        }

        _audio.PlayPvs(ent.Comp.ShovelSound, ent);
        var args = new DoAfterArgs(EntityManager, user, ent.Comp.TransplantDelay, new VgTransplantDoAfterEvent(), ent, ent, p)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };
        if (_doAfter.TryStartDoAfter(args))
            p.Comp.BeingPotted = true;
    }

    private void OnTransplant(Entity<VgHydroTrayComponent> ent, ref VgTransplantDoAfterEvent args)
    {
        if (args.Used is not { } potUid || !TryComp<VgClayPotComponent>(potUid, out var pot))
            return;

        pot.BeingPotted = false;
        var tray = ent.Comp;
        if (args.Cancelled || args.Handled || tray.Seed is not { } seed || TerminatingOrDeleted(potUid))
            return;
        args.Handled = true;

        _vgPopup.Visible(args.User,
            VgChatFormat.Wrap("vg-tray-transplant-others", ("user", args.User), ("plant", seed.DisplayName), ("pot", potUid)),
            VgChatFormat.Wrap("vg-tray-transplant-self", ("plant", seed.DisplayName), ("pot", potUid)),
            null);

        var potted = Spawn(pot.Potted, Transform(potUid).Coordinates);
        var comp = EnsureComp<VgPottedPlantComponent>(potted);
        comp.PlantName = seed.DisplayName;
        comp.PlantRsi = tray.Visuals.PlantRsi;
        // vg13 plant_appearance: dead, harvest(-n) or stage-n; the lid's "-constrained" doesn't come along.
        comp.PlantState = tray.Visuals.PlantState?.Replace("-constrained", string.Empty);
        comp.Large = seed.Large;
        Dirty(potted, comp);
        _meta.SetEntityName(potted, Loc.GetString("vg-potted-plant-name", ("plant", seed.DisplayName)));

        // vg13 set_light(get_biolum()): a glowing plant keeps glowing.
        if (seed.Biolum && !tray.Dead)
        {
            var light = _light.EnsureLight(potted);
            _light.SetRadius(potted, 1 + MathF.Ceiling(seed.Potency / 10f) + 0.5f, light);
            _light.SetColor(potted, seed.BiolumColour ?? Color.White, light);
            _light.SetEnabled(potted, true, light);
        }

        QueueDel(potUid);
        RemovePlant(ent);
    }
}
