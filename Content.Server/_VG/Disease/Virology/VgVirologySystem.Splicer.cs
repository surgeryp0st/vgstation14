using System.Linq;
using Content.Shared._VG.Disease;
using Content.Shared._VG.VGUI;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Power;
using Robust.Shared.Containers;

namespace Content.Server._VG.Disease.Virology;

/// <summary>
///     vg13 diseasesplicer.dm and the GNA disk.
/// </summary>
public sealed partial class VgVirologySystem
{
    public const string SplicerContainer = "vg_splicer_dish";
    public const string GnaDiskPrototype = "VgGnaDisk";

    private void InitializeSplicer()
    {
        SubscribeLocalEvent<VgDiseaseSplicerComponent, ComponentInit>(OnSplicerInit);
        SubscribeLocalEvent<VgDiseaseSplicerComponent, InteractUsingEvent>(OnSplicerInteractUsing);
        SubscribeLocalEvent<VgDiseaseSplicerComponent, VgSplicerMessage>(OnSplicerMessage);
        SubscribeLocalEvent<VgDiseaseSplicerComponent, VgUiDataEvent>(OnSplicerUiData);
        SubscribeLocalEvent<VgDiseaseSplicerComponent, VgUiActionEvent>(OnSplicerUiAction);
        SubscribeLocalEvent<VgDiseaseSplicerComponent, EntRemovedFromContainerMessage>(OnSplicerRemoved);
        SubscribeLocalEvent<VgDiseaseSplicerComponent, PowerChangedEvent>((uid, comp, _) => UpdateSplicer((uid, comp)));

        SubscribeLocalEvent<VgGnaDiskComponent, ExaminedEvent>(OnDiskExamined);
    }

    private void UpdateSplicers(TimeSpan now)
    {
        var query = EntityQueryEnumerator<VgDiseaseSplicerComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextProcess)
                continue;
            comp.NextProcess = now + ProcessDelay;
            ProcessSplicer((uid, comp));
        }
    }

    private void OnSplicerInit(Entity<VgDiseaseSplicerComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, SplicerContainer);
    }

    private void OnSplicerInteractUsing(Entity<VgDiseaseSplicerComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (HasComp<VgVirusDishComponent>(args.Used))
        {
            args.Handled = true;
            if (ent.Comp.Dish != null)
            {
                _vgPopup.Self(args.User, Loc.GetString("vg-virology-splicer-has-dish", ("machine", ent)), null);
                return;
            }

            if (!_container.Insert(args.Used, _container.GetContainer(ent, SplicerContainer)))
                return;
            ent.Comp.Dish = args.Used;
            _audio.PlayPvs(Click, ent);
        }
        else if (TryComp<VgGnaDiskComponent>(args.Used, out var disk))
        {
            // vg13: swiping a disk copies it into the buffer.
            args.Handled = true;
            _vgPopup.Visible(args.User, Loc.GetString("vg-virology-splicer-swipe-others", ("user", args.User), ("disk", args.Used), ("machine", ent)),
                Loc.GetString("vg-virology-splicer-swipe-self", ("disk", args.Used), ("machine", ent)), null);
            ent.Comp.Memory = disk.Effect?.Copy();
            ent.Comp.Analysed = true;
        }
        else
        {
            return;
        }

        UpdateSplicer(ent);
        _vgui.Open(ent, args.User);
    }

    private void OnSplicerRemoved(Entity<VgDiseaseSplicerComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (ent.Comp.Dish == args.Entity)
            ent.Comp.Dish = null;
        UpdateSplicer(ent);
    }

    private void OnSplicerMessage(Entity<VgDiseaseSplicerComponent> ent, ref VgSplicerMessage args)
    {
        if (ent.Comp.Scanning > 0 || ent.Comp.Splicing > 0 || ent.Comp.Burning > 0)
            return;

        switch (args.Action)
        {
            case VgSplicerAction.EraseBuffer:
                ent.Comp.Memory = null;
                break;
            case VgSplicerAction.EjectDish:
                EjectSplicerDish(ent, args.Actor);
                break;
            case VgSplicerAction.Extract:
                DishToBuffer(ent, args.Stage);
                break;
            case VgSplicerAction.Splice:
                BufferToDish(ent, args.Actor);
                break;
            case VgSplicerAction.Burn:
                if (ent.Comp.Memory != null)
                    ent.Comp.Burning = VgDiseaseSplicerComponent.Ticks;
                break;
        }

        UpdateSplicer(ent);
    }

    private (EntityUid Uid, VgVirusDishComponent Comp)? SplicerDish(Entity<VgDiseaseSplicerComponent> ent)
    {
        return ent.Comp.Dish is { } uid && TryComp<VgVirusDishComponent>(uid, out var dish) ? (uid, dish) : null;
    }

    /// <summary>
    ///     vg13 dish2buffer(): the stage's gene into the buffer, at the cost of the dish.
    /// </summary>
    private void DishToBuffer(Entity<VgDiseaseSplicerComponent> ent, int stage)
    {
        if (SplicerDish(ent) is not { } dish || dish.Comp.Disease is not { } d || SplicerError(dish.Comp) != null)
            return;

        var effect = d.Effects.Find(e => e.Stage == stage);
        if (effect == null)
            return;

        ent.Comp.Memory = effect.Copy();
        ent.Comp.Scanning = VgDiseaseSplicerComponent.Ticks;
        ent.Comp.Analysed = dish.Comp.Analysed;
        ent.Comp.Spliced = false;
        ent.Comp.Dish = null;
        QueueDel(dish.Uid);
    }

    /// <summary>
    ///     vg13 buffer2dish(): the buffered gene replaces the dish's symptom of the same stage.
    /// </summary>
    private void BufferToDish(Entity<VgDiseaseSplicerComponent> ent, EntityUid user)
    {
        if (ent.Comp.Memory is not { } memory || SplicerDish(ent) is not { } dish || dish.Comp.Disease is not { } d)
            return;

        var index = d.Effects.FindIndex(e => e.Stage == memory.Stage);
        if (index < 0)
            return;

        d.Log.Add($"{memory.Id} spliced in by {ToPrettyString(user)} (replaces {d.Effects[index].Id})");
        d.Effects[index] = memory.Copy();
        ent.Comp.Splicing = VgDiseaseSplicerComponent.Ticks;
        ent.Comp.Spliced = true;
    }

    /// <summary>
    ///     vg13 eject_dish(): a spliced strain gets a new ID, a shifted colour and its own database entry.
    /// </summary>
    private void EjectSplicerDish(Entity<VgDiseaseSplicerComponent> ent, EntityUid? user)
    {
        if (SplicerDish(ent) is not { } dish)
            return;

        if (ent.Comp.Spliced && dish.Comp.Disease is { } d)
        {
            d.SubId = _random.Next(0, 10000);
            const string hexes = "789abcde";
            var mix = Color.FromHex("#" + string.Concat(Enumerable.Range(0, 6).Select(_ => hexes[_random.Next(hexes.Length)])));
            d.Color = Color.InterpolateBetween(d.Color, mix, 0.25f);
            _disease.AddToDb(d);
            _disease.Say(ent, Loc.GetString("vg-virology-splicer-updated"));
            dish.Comp.Info = _disease.Info(d);
            dish.Comp.Analysed = true;
            RenameDish((dish.Uid, dish.Comp));
            UpdateDish((dish.Uid, dish.Comp));
            ent.Comp.Spliced = false;
        }

        _container.Remove(dish.Uid, _container.GetContainer(ent, SplicerContainer));
        ent.Comp.Dish = null;
        if (user != null && _interaction.InRangeUnobstructed(user.Value, ent.Owner))
            _hands.PickupOrDrop(user.Value, dish.Uid);
    }

    /// <summary>
    ///     vg13 splicer process(): the scan, splice and burn count down; a burn prints the disk.
    /// </summary>
    private void ProcessSplicer(Entity<VgDiseaseSplicerComponent> ent)
    {
        if (!_power.IsPowered(ent.Owner))
            return;

        var changed = false;
        if (ent.Comp.Scanning > 0 && --ent.Comp.Scanning == 0)
        {
            AlertNoise(ent, "beep");
            changed = true;
        }

        if (ent.Comp.Splicing > 0 && --ent.Comp.Splicing == 0)
        {
            AlertNoise(ent);
            changed = true;
        }

        if (ent.Comp.Burning > 0 && --ent.Comp.Burning == 0)
        {
            changed = true;
            if (ent.Comp.Memory is { } memory)
            {
                var disk = Spawn(GnaDiskPrototype, Transform(ent).Coordinates);
                EnsureComp<VgGnaDiskComponent>(disk).Effect = memory.Copy();
                _meta.SetEntityName(disk, ent.Comp.Analysed
                    ? Loc.GetString("vg-virology-disk-named", ("name", Loc.GetString($"vg-disease-effect-{memory.Id}")), ("stage", memory.Stage))
                    : Loc.GetString("vg-virology-disk-unknown", ("stage", memory.Stage)));
            }

            AlertNoise(ent);
        }

        if (changed)
            UpdateSplicer(ent);
    }

    /// <summary>
    ///     vg13's dish_error.
    /// </summary>
    private static string? SplicerError(VgVirusDishComponent? dish)
    {
        if (dish == null)
            return "vg-virology-splicer-error-no-dish";
        if (dish.Disease == null)
            return "vg-virology-splicer-error-no-virus";
        if (!dish.Analysed)
            return "vg-virology-splicer-error-not-analysed";
        if (dish.Growth < 50)
            return "vg-virology-splicer-error-growth";
        return null;
    }

    private void UpdateSplicer(Entity<VgDiseaseSplicerComponent> ent)
    {
        var powered = _power.IsPowered(ent.Owner);
        var dish = SplicerDish(ent);
        _appearance.SetData(ent, VgVirologyVisuals.State, powered ? "splicer" : "splicer0");
        var busy = ent.Comp.Scanning > 0 || ent.Comp.Splicing > 0;
        _appearance.SetData(ent, VgVirologyVisuals.Special, !powered ? 0 : (ent.Comp.Memory != null ? 1 : 0) | (busy ? 2 : 0));
        VgSlotVisual? slot = null;
        if (dish is { } dd)
        {
            var d = dd.Comp.Disease;
            slot = new VgSlotVisual(d != null, d?.Color ?? Color.White, d?.Pattern ?? 1, dd.Comp.Analysed, false, false, false, false, 0);
        }

        _appearance.SetData(ent, VgVirologyVisuals.Slots, new VgSlotVisuals(new List<VgSlotVisual?> { slot }));

        _vgui.Update(ent);
    }

    /// <summary>vg13 Topic(): erase_buffer, burn_buffer_to_disk, splice_buffer_to_dish, eject_dish and dish_effect_to_buffer.</summary>
    private void OnSplicerUiAction(Entity<VgDiseaseSplicerComponent> ent, ref VgUiActionEvent args)
    {
        args.TryGetInt("stage", out var stage);
        VgSplicerMessage? message = args.Action switch
        {
            "erase_buffer" => new VgSplicerMessage(VgSplicerAction.EraseBuffer),
            "burn_buffer_to_disk" => new VgSplicerMessage(VgSplicerAction.Burn),
            "splice_buffer_to_dish" => new VgSplicerMessage(VgSplicerAction.Splice),
            "eject_dish" => new VgSplicerMessage(VgSplicerAction.EjectDish),
            "dish_effect_to_buffer" => new VgSplicerMessage(VgSplicerAction.Extract, stage),
            _ => null,
        };
        if (message == null)
            return;
        message.Actor = args.Actor;
        RaiseLocalEvent(ent, message);
    }

    /// <summary>vg13 disease_splicer.tmpl's data, with its field names.</summary>
    private void OnSplicerUiData(Entity<VgDiseaseSplicerComponent> ent, ref VgUiDataEvent args)
    {
        var dish = SplicerDish(ent);

        string? dishName = null;
        var effects = new List<VgSplicerEffect>();
        if (dish is { Comp.Disease: { } disease } known)
        {
            dishName = known.Comp.Analysed ? disease.Name() : Loc.GetString("vg-virology-unknown", ("form", VgDisease.FormName(disease.Form)));
        }

        var error = SplicerError(dish?.Comp);
        if (error == null && dish?.Comp.Disease is { } dd2)
        {
            foreach (var e in dd2.Effects)
            {
                effects.Add(new VgSplicerEffect(e.Stage, Loc.GetString($"vg-disease-effect-{e.Id}")));
            }
        }

        var memory = ent.Comp.Memory is { } m
            ? Loc.GetString("vg-virology-splicer-memory", ("name", ent.Comp.Analysed ? Loc.GetString($"vg-disease-effect-{m.Id}") : Loc.GetString("vg-virology-splicer-unknown-strand")),
                ("stage", m.Stage))
            : null;

        args.Data = new Dictionary<string, object?>
        {
            ["splicing"] = ent.Comp.Splicing > 0,
            ["scanning"] = ent.Comp.Scanning > 0,
            ["burning"] = ent.Comp.Burning > 0,
            ["memorybank"] = memory,
            ["dish_name"] = dishName,
            ["dish_error"] = error != null ? Loc.GetString(error) : null,
            ["dish_effects"] = effects,
        };
    }

    private void OnDiskExamined(Entity<VgGnaDiskComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Effect is not { } effect)
            return;
        args.PushMarkup(Loc.GetString("vg-virology-disk-strength", ("value", effect.Multiplier)));
        args.PushMarkup(Loc.GetString("vg-virology-disk-occurrence", ("value", effect.Chance)));
    }
}
