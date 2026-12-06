using System.Numerics;
using Content.Client.Examine;
using Content.Client.Gameplay;
using Content.Client.Storage;
using Content.Client.Verbs.UI;
using Content.Shared._VG.Storage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Input;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controllers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Input;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._VG.UserInterface.Hud;

/// <summary>
///     vg13's storage display (storage.dm orient2hud(), standard_orient_objs()): an open bag shows as a row of boxes in
///     the HUD from tile 4,2, seven to a row, with what's inside in them and a close button after them. A click on an
///     item takes it (or uses what's in your hand on it); a click on the boxes puts what's in your hand in. Replaces
///     SS14's storage window while vg13 storage (<see cref="Content.Shared._VG.CCVar.VgCCVars.Storage"/>) is on.
/// </summary>
public sealed class VgStorageUIController : UIController, IOnStateExited<GameplayState>
{
    [Dependency] private IPlayerManager _player = default!;
    [UISystemDependency] private readonly SpriteSystem? _sprite = default;

    private static readonly ResPath StorageRsi = new("/Textures/_VG/mob/screen_storage.rsi");
    private const int Columns = 7;

    private StorageBoundUserInterface? _open;

    /// <summary>The bags the open one was opened from, which show again when it closes.</summary>
    private readonly Stack<StorageBoundUserInterface> _outer = new();
    private VgHudLayout? _layout;
    private readonly List<Control> _controls = new();
    private readonly List<EntityUid> _shown = new();
    private int _shownStacks;

    /// <summary>The storage shown, for tests.</summary>
    public StorageBoundUserInterface? OpenStorage => _open;

    /// <summary>The boxes, items and close button shown (boxes first), for tests.</summary>
    public IReadOnlyList<Control> Controls => _controls;

    /// <summary>Shows the storage as vg13's boxes; false to leave it to SS14's window.</summary>
    public bool TryOpen(StorageBoundUserInterface bui)
    {
        var layout = UIManager.GetUIController<VgHudUIController>().Layout;
        if (layout == null || _sprite == null || !EntityManager.System<VgStorageSystem>().Enabled)
            return false;

        // vg13 shows one storage at a time (s_active). A bag opened from inside this one leaves it open underneath, as
        // SS14's nested storage does.
        if (_open != null && _open != bui)
        {
            if (EntityManager.System<Robust.Shared.Containers.SharedContainerSystem>().ContainsEntity(_open.Owner, bui.Owner))
                _outer.Push(_open);
            else
                _open.Close();
        }

        _open = bui;
        _layout = layout;
        Rebuild();
        return true;
    }

    /// <summary>The storage's interface closed.</summary>
    public void Closed(StorageBoundUserInterface bui)
    {
        if (_open != bui)
            return;
        _open = null;
        Clear();

        // Back to the bag it was in, if that's still open.
        while (_outer.TryPop(out var outer))
        {
            if (outer.IsOpened && TryOpen(outer))
                return;
        }
    }

    public void OnStateExited(GameplayState state)
    {
        _open = null;
        _outer.Clear();
        Clear();
    }

    private void Clear()
    {
        foreach (var control in _controls)
        {
            control.Orphan();
        }
        _controls.Clear();
        _shown.Clear();
    }

    public override void FrameUpdate(FrameEventArgs args)
    {
        base.FrameUpdate(args);
        if (_open == null)
            return;

        var layout = UIManager.GetUIController<VgHudUIController>().Layout;
        if (layout != _layout || !EntityManager.TryGetComponent<StorageComponent>(_open.Owner, out var storage))
        {
            _layout = layout;
            if (layout == null)
            {
                _open.Close();
                return;
            }
            Rebuild();
            return;
        }

        var contents = storage.Container.ContainedEntities;
        var changed = contents.Count != _shown.Count;
        for (var i = 0; !changed && i < contents.Count; i++)
        {
            changed = contents[i] != _shown[i];
        }
        if (changed || StackTotal(contents) != _shownStacks)
            Rebuild();
    }

    private void Rebuild()
    {
        Clear();
        if (_open == null || _layout == null || _sprite == null
            || !EntityManager.TryGetComponent<StorageComponent>(_open.Owner, out var storage))
        {
            return;
        }

        var storageUid = _open.Owner;
        var vg = EntityManager.System<VgStorageSystem>();
        var spec = vg.Get(storageUid);
        var contents = storage.Container.ContainedEntities;
        _shown.AddRange(contents);
        _shownStacks = StackTotal(contents);

        // vg13 display_contents_with_number: one box per kind, with how many.
        var shown = new List<(EntityUid Item, int Number)>();
        foreach (var item in contents)
        {
            var number = EntityManager.TryGetComponent<StackComponent>(item, out var stack) ? stack.Count : 1;
            var proto = EntityManager.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID;
            var index = spec.DisplayContentsWithNumber && proto != null
                ? shown.FindIndex(s => EntityManager.GetComponent<MetaDataComponent>(s.Item).EntityPrototype?.ID == proto)
                : -1;
            if (index >= 0)
                shown[index] = (shown[index].Item, shown[index].Number + number);
            else
                shown.Add((item, number));
        }

        // orient2hud(): up to seven columns (fewer if it has fewer slots), a row for every seven things.
        var cols = Math.Min(Columns, spec.StorageSlots) - 1;
        if (cols < 0)
            cols = Columns - 1;
        var rows = shown.Count > Columns ? (shown.Count - 1) / Columns : 0;

        // The boxes, "4:16,2:16 to [4+cols]:16,[2+rows]:16".
        var block = _sprite.Frame0(new SpriteSpecifier.Rsi(StorageRsi, "block"));
        for (var x = 0; x <= cols; x++)
        {
            for (var y = 0; y <= rows; y++)
            {
                var box = new VgScreenButton { Layers = new[] { block } };
                box.OnClicked += _ => InsertHeld(storageUid);
                Add(box, $"{4 + x}:16,{2 + y}:16");
            }
        }

        // standard_orient_objs(): what's inside, from the top left, a row at a time.
        var cx = 4;
        var cy = 2 + rows;
        foreach (var (item, number) in shown)
        {
            var piece = new VgStorageItem(item, storageUid, spec.DisplayContentsWithNumber && number > 1 ? number : null);
            piece.ToolTip = EntityManager.GetComponent<MetaDataComponent>(item).EntityName;
            Add(piece, $"{cx}:16,{cy}:16");
            cx++;
            if (cx > 4 + cols)
            {
                cx = 4;
                cy--;
            }
        }

        var closer = new VgScreenButton
        {
            Layers = new[] { _sprite.Frame0(new SpriteSpecifier.Rsi(StorageRsi, "x")) },
            ToolTip = Loc.GetString("vg-hud-storage-close"),
        };
        closer.OnClicked += _ => _open?.Close();
        Add(closer, $"{4 + cols + 1}:16,2:16");

        // vg13 xtra: a full row of things but still room, so the box over the close button takes more.
        if (shown.Count > 0 && shown.Count % Columns == 0 && !vg.IsFull(storageUid, storage))
        {
            var size = Math.Clamp(vg.BiggestFit(storageUid, storage), VgStorageSystem.Tiny, VgStorageSystem.Huge);
            var xtra = new VgScreenButton
            {
                Layers = new[] { _sprite.Frame0(new SpriteSpecifier.Rsi(StorageRsi, "xtra_inv")) },
                ToolTip = Loc.GetString("vg-hud-storage-xtra", ("size", Loc.GetString($"vg-hud-storage-size-{size}"))),
                Modulate = Color.White.WithAlpha(210 / 255f),
            };
            xtra.OnClicked += _ => InsertHeld(storageUid);
            Add(xtra, $"{4 + cols + 1}:16,2:16");
        }
    }

    /// <summary>What the stacks inside add up to, so the numbers update when one grows or shrinks.</summary>
    private int StackTotal(IReadOnlyList<EntityUid> contents)
    {
        var total = 0;
        foreach (var item in contents)
        {
            if (EntityManager.TryGetComponent<StackComponent>(item, out var stack))
                total += stack.Count;
        }
        return total;
    }

    private void Add(Control control, string loc)
    {
        _layout!.Place(control, loc, Vector2.One);
        _controls.Add(control);
    }

    /// <summary>vg13 storage Click(): what's in the active hand goes in.</summary>
    private void InsertHeld(EntityUid storageUid)
    {
        if (_player.LocalEntity is not { } player
            || !EntityManager.System<SharedHandsSystem>().TryGetActiveItem(player, out var held)
            || !EntityManager.TryGetComponent<StorageComponent>(storageUid, out var storage))
        {
            return;
        }

        var storageSystem = EntityManager.System<SharedStorageSystem>();
        if (!storageSystem.TryGetAvailableGridSpace((storageUid, storage), (held.Value, null), out var location))
            return;
        EntityManager.RaisePredictiveEvent(new StorageInsertItemIntoLocationEvent(
            EntityManager.GetNetEntity(held.Value), EntityManager.GetNetEntity(storageUid), location.Value));
    }

    /// <summary>
    ///     An item in a box: its sprite, clicked to take it out (or use what's in your hand on it), examined or given
    ///     its verbs like SS14's storage pieces.
    /// </summary>
    public sealed class VgStorageItem : Control
    {
        [Dependency] private IEntityManager _entity = default!;
        [Dependency] private IUserInterfaceManager _ui = default!;

        private readonly EntityUid _item;
        private readonly EntityUid _storage;

        public EntityUid Item => _item;

        public VgStorageItem(EntityUid item, EntityUid storage, int? number = null)
        {
            IoCManager.InjectDependencies(this);
            _item = item;
            _storage = storage;
            MouseFilter = MouseFilterMode.Stop;
            var view = new SpriteView
            {
                OverrideDirection = Direction.South,
                Stretch = SpriteView.StretchMode.Fill,
                // Sized by the sprite as it is, not turned 45 degrees (SS14's default), so a 32 px icon fills the box.
                WorldRotation = Angle.Zero,
                MouseFilter = MouseFilterMode.Ignore,
            };
            view.SetEntity(item);
            AddChild(view);

            // vg13's maptext count, white at the bottom left.
            if (number != null)
            {
                AddChild(new Label
                {
                    Text = number.Value.ToString(),
                    FontColorOverride = Color.White,
                    VerticalAlignment = VAlignment.Bottom,
                    HorizontalAlignment = HAlignment.Left,
                    MouseFilter = MouseFilterMode.Ignore,
                });
            }
        }

        protected override void KeyBindDown(GUIBoundKeyEventArgs args)
        {
            base.KeyBindDown(args);
            if (args.Function == EngineKeyFunctions.UIClick)
            {
                _entity.RaisePredictiveEvent(new StorageInteractWithItemEvent(
                    _entity.GetNetEntity(_item), _entity.GetNetEntity(_storage)));
            }
            else if (args.Function == ContentKeyFunctions.ExamineEntity)
                _entity.System<ExamineSystem>().DoExamine(_item);
            else if (args.Function == EngineKeyFunctions.UseSecondary)
                _ui.GetUIController<VerbMenuUIController>().OpenVerbMenu(_item);
            // Using it where it is (a bag inside the bag opens), as on SS14's storage pieces.
            else if (args.Function == ContentKeyFunctions.ActivateItemInWorld)
                _entity.RaisePredictiveEvent(new InteractInventorySlotEvent(_entity.GetNetEntity(_item), altInteract: false));
            else if (args.Function == ContentKeyFunctions.AltActivateItemInWorld)
                _entity.RaisePredictiveEvent(new InteractInventorySlotEvent(_entity.GetNetEntity(_item), altInteract: true));
            else
                return;
            args.Handle();
        }
    }
}
