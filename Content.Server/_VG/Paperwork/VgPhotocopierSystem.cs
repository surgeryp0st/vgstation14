using System.Text.RegularExpressions;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Server._VG.VGUI;
using Content.Shared._VG.Paperwork;
using Content.Shared._VG.VGUI;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Robust.Server.GameObjects;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Server._VG.Paperwork;

/// <summary>vg13 photocopiers. See <see cref="VgPhotocopierComponent"/>.</summary>
public sealed partial class VgPhotocopierSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private PaperSystem _paper = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VgUiSystem _vgui = default!;

    // vg13: replacetext(copied, "color:", "nocolor:"), so the copy is all in the toner's colour.
    private static readonly Regex ColourTags = new(@"\[/?color(=[^\]]*)?\]", RegexOptions.Compiled);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VgPhotocopierComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<VgPhotocopierComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<VgPhotocopierComponent, VgUiDataEvent>(OnVgUiData);
        SubscribeLocalEvent<VgPhotocopierComponent, VgUiActionEvent>(OnVgUiAction);
        SubscribeLocalEvent<VgPhotocopierComponent, EntRemovedFromContainerMessage>((uid, comp, _) => UpdateUi((uid, comp)));
    }

    private void OnInit(Entity<VgPhotocopierComponent> ent, ref ComponentInit args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, VgPhotocopierComponent.ContainerId);
    }

    private EntityUid? Paper(EntityUid uid)
    {
        return _container.TryGetContainer(uid, VgPhotocopierComponent.ContainerId, out var slot) && slot.ContainedEntities.Count > 0
            ? slot.ContainedEntities[0]
            : null;
    }

    /// <summary>vg13 attackby().</summary>
    private void OnInteractUsing(Entity<VgPhotocopierComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var paper = HasComp<PaperComponent>(args.Used);
        var toner = TryComp<VgTonerComponent>(args.Used, out var cartridge);
        if (!paper && !toner)
            return;
        args.Handled = true;

        // vg13 asks "Cancel current print job?", but its check never holds: anything put in cancels the job.
        ent.Comp.Printing = 0;

        if (paper)
        {
            if (Paper(ent) != null)
            {
                _popup.PopupEntity(Loc.GetString("vg-photocopier-full", ("copier", ent)), ent, args.User);
                return;
            }
            if (!_container.Insert(args.Used, _container.GetContainer(ent, VgPhotocopierComponent.ContainerId)))
                return;
            _popup.PopupEntity(Loc.GetString("vg-photocopier-insert", ("item", args.Used), ("copier", ent)), ent, args.User);
            ent.Comp.ScanEnd = _timing.CurTime + ent.Comp.ScanTime;
            _appearance.SetData(ent, VgPhotocopierVisuals.Scanning, true);
        }
        else
        {
            if (ent.Comp.Toner > 0)
            {
                _popup.PopupEntity(Loc.GetString("vg-photocopier-toner-not-empty"), ent, args.User);
                return;
            }
            ent.Comp.Toner = cartridge!.Toner;
            _popup.PopupEntity(Loc.GetString("vg-photocopier-insert", ("item", args.Used), ("copier", ent)), ent, args.User);
            QueueDel(args.Used);
        }
        UpdateUi(ent);
    }

    private void OnVgUiData(Entity<VgPhotocopierComponent> ent, ref VgUiDataEvent args)
    {
        args.Data = new
        {
            HasPaper = Paper(ent) != null,
            ent.Comp.Copies,
            ent.Comp.Toner,
        };
    }

    /// <summary>vg13 Topic(): machinery won't answer without power.</summary>
    private void OnVgUiAction(Entity<VgPhotocopierComponent> ent, ref VgUiActionEvent args)
    {
        if (!_power.IsPowered(ent.Owner))
            return;

        switch (args.Action)
        {
            case "copy":
                Copy(ent, args.Actor);
                break;
            case "remove":
                ent.Comp.Printing = 0;
                if (Paper(ent) is { } paper)
                {
                    _hands.PickupOrDrop(args.Actor, paper);
                    _popup.PopupEntity(Loc.GetString("vg-photocopier-remove", ("item", paper), ("copier", ent)), ent, args.Actor);
                }
                break;
            case "min":
                ent.Comp.Printing = 0;
                if (ent.Comp.Copies > 1)
                    ent.Comp.Copies--;
                break;
            case "add":
                ent.Comp.Printing = 0;
                if (ent.Comp.Copies < ent.Comp.MaxCopies)
                    ent.Comp.Copies++;
                break;
        }
    }

    /// <summary>vg13 make_copy(): starts the print job.</summary>
    public void Copy(Entity<VgPhotocopierComponent> ent, EntityUid? user)
    {
        if (ent.Comp.Printing > 0)
        {
            if (user != null)
                _popup.PopupEntity(Loc.GetString("vg-photocopier-busy", ("copier", ent)), ent, user.Value, PopupType.SmallCaution);
            return;
        }
        if (Paper(ent) == null)
            return;
        ent.Comp.Printing = Math.Clamp(ent.Comp.Copies, 0, ent.Comp.MaxCopies);
        ent.Comp.NextCopy = _timing.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgPhotocopierComponent>();
        while (query.MoveNext(out var uid, out var copier))
        {
            if (copier.ScanEnd is { } scan && now >= scan)
            {
                copier.ScanEnd = null;
                _appearance.SetData(uid, VgPhotocopierVisuals.Scanning, false);
            }

            if (copier.Printing <= 0 || now < copier.NextCopy)
                continue;

            if (copier.Toner <= 0 || Paper(uid) is not { } original)
            {
                copier.Printing = 0;
                continue;
            }

            PrintOne((uid, copier), original);
            copier.Printing--;
            copier.NextCopy = now + copier.CopyDelay;
            UpdateUi((uid, copier));
        }
    }

    private void PrintOne(Entity<VgPhotocopierComponent> ent, EntityUid original)
    {
        var proto = MetaData(original).EntityPrototype?.ID ?? "Paper";
        var copy = Spawn(proto, Transform(ent).Coordinates);
        // Lots of toner makes it dark; little makes shitty grey copies.
        var colour = ent.Comp.Toner > 3 ? "#101010" : "#808080";
        var text = ColourTags.Replace(Comp<PaperComponent>(original).Content, "");
        if (TryComp<PaperComponent>(copy, out var paper))
            _paper.SetContent((copy, paper), $"[color={colour}]{text}[/color]");
        _metaData.SetEntityName(copy, Name(original));
        ent.Comp.Toner--;
    }

    private void UpdateUi(Entity<VgPhotocopierComponent> ent)
    {
        _vgui.Update(ent);
    }
}
