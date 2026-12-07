// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Server._VG.Photography;
using Content.Shared._VG.NanoUI;
using Content.Shared._VG.Photography;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Server._VG.PDA;

// vg13 PDA/cart/misc.dm: the camera cartridge's Camera and Show Photos; PDA.dm's photo slot; photos in messages.
public sealed partial class VgPdaSystem
{
    [Dependency] private VgPhotoSystem _photo = default!;

    public const string ScanCamera = "scanCamera";
    public const string Photos = "photos";

    /// <summary>vg13 /obj/item/device/pda photo: a photo put into the PDA goes with its messages.</summary>
    public const string PhotoContainer = "vg-pda-photo";

    private Entity<VgPhotoComponent>? PhotoOf(EntityUid pda)
    {
        return _container.TryGetContainer(pda, PhotoContainer, out var slot) && slot.ContainedEntities.Count > 0
                                                                              && TryComp<VgPhotoComponent>(slot.ContainedEntities[0], out var photo)
            ? (slot.ContainedEntities[0], photo)
            : null;
    }

    /// <summary>vg13 attackby(): a photo goes in if there is none.</summary>
    private bool TryInsertPhoto(Entity<VgPdaComponent> ent, EntityUid user, EntityUid photo)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, PhotoContainer);
        if (slot.ContainedEntity != null || !_hands.TryDropIntoContainer(user, photo, slot))
            return false;
        _popup.PopupEntity(Loc.GetString("vg-pda-cartridge-insert", ("cartridge", photo), ("pda", ent.Owner)), ent, user);
        _nano.Update(ent);
        return true;
    }

    /// <summary>vg13 "Eject Photo".</summary>
    private void EjectPhoto(Entity<VgPdaComponent> ent, EntityUid user)
    {
        if (PhotoOf(ent) is not { } photo || !_container.TryGetContainer(ent, PhotoContainer, out var slot))
            return;
        if (_container.Remove(photo.Owner, slot))
            _hands.PickupOrDrop(user, photo);
    }

    /// <summary>
    ///     vg13 create_message(): the picture that goes with a message. vg13 asks which of a camera cartridge's
    ///     photos to send; here it is the one marked in Show Photos, and otherwise the photo in the PDA.
    /// </summary>
    private (int Image, int Size) MessagePhoto(Entity<VgPdaComponent> ent)
    {
        if (CartridgeOf(ent) is { } cart && cart.Comp.AttachPhoto is { } attach && attach < cart.Comp.StoredPhotos.Count)
            return (cart.Comp.StoredPhotos[attach].Image, cart.Comp.StoredPhotos[attach].Size);
        return PhotoOf(ent) is { } photo ? (photo.Comp.Image, photo.Comp.PhotoSize) : (0, 3);
    }

    /// <summary>vg13 /datum/pda_app/cart/scanner/camera/afterattack(): a picture into the cartridge.</summary>
    private void CameraScan(Entity<VgPdaComponent> ent, EntityUid user, EntityCoordinates click)
    {
        if (CartridgeOf(ent) is not { } cart || !click.IsValid(EntityManager))
            return;
        var image = _photo.Capture(user, click, 3, out var info);
        cart.Comp.StoredPhotos.Add(new VgStoredPhoto(image, info, 3, $"photo {++cart.Comp.PhotoNumber}"));
        Tell(user, "<span class='notice'>New photo added to camera.</span>");
        _audio.PlayPvs(VgPhotoSystem.Polaroid, ent);
        _nano.Update(ent);
    }

    /// <summary>vg13 /datum/pda_app/cart/show_photos/get_dat().</summary>
    private void PhotosData(VgPdaCartridgeComponent cart, EntityUid user, Dictionary<string, object?> data)
    {
        data["photos"] = cart.StoredPhotos.Select((photo, i) =>
        {
            _photo.Send(user, photo.Image);
            return (object?) new Dictionary<string, object?>
            {
                ["id"] = _photo.SceneOf(photo.Image).Id,
                ["size"] = photo.Size,
                ["name"] = photo.Name,
                ["width"] = VgPhotography.DisplayLength(photo.Size),
                ["attach"] = cart.AttachPhoto == i,
            };
        }).ToList();
    }

    private void PhotosAction(VgPdaCartridgeComponent cart, ref VgNanoActionEvent args)
    {
        switch (args.Action)
        {
            case "clearPhotos":
                cart.StoredPhotos.Clear();
                cart.PhotoNumber = 0;
                cart.AttachPhoto = null;
                break;

            case "attachPhoto" when args.TryGetInt("index", out var index) && index >= 0 && index < cart.StoredPhotos.Count:
                cart.AttachPhoto = cart.AttachPhoto == index ? null : index;
                break;
        }
    }
}

/// <summary>vg13 /obj/item/weapon/cartridge/camera stored_photos: a photo kept in the cartridge.</summary>
public sealed record VgStoredPhoto(int Image, string Info, int Size, string Name);
