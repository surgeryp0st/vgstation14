namespace Content.Shared._VG.Guns;

/// <summary>
///     A vg13 projectile that goes off where it hits (rocket.dm to_bump()): explosion(devastation, heavy, light)
///     and empulse(heavy, light) there.
/// </summary>
[RegisterComponent]
public sealed partial class VgExplodeOnHitComponent : Component
{
    [DataField]
    public int Devastation = -1;

    [DataField]
    public int Heavy = -1;

    [DataField]
    public int Light = -1;

    [DataField]
    public int EmpHeavy = -1;

    [DataField]
    public int EmpLight = -1;

    public bool Done;
}
