using Content.Shared._VG.Kitchen;

namespace Content.Shared._VG.Nutrition;

public sealed partial class VgIngestionSystem
{
    /// <summary>vg13 snack After_Consume(): a plate left behind keeps the colour of what was eaten off it.</summary>
    public void TrashSpawned(EntityUid food, EntityUid trash)
    {
        if (!TryComp<VgPlateComponent>(trash, out var plate))
            return;

        // Where vg13 averages the sprite, a plain bread tint.
        plate.TrashColor = TryComp<VgFoodComponent>(food, out var vgFood) && vgFood.FillingColor != Color.White
            ? vgFood.FillingColor
            : Color.FromHex("#D8B880");
        plate.Clean = false;
        Dirty(trash, plate);
    }
}
