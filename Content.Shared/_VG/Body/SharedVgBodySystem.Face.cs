using Content.Shared.IdentityManagement;
using Content.Shared.IdentityManagement.Components;

namespace Content.Shared._VG.Body;

/// <summary>vg13's disfigured faces and husks.</summary>
public enum VgDisfigureType : byte
{
    Brute,
    Burn,
    Frostbite,
}

public abstract partial class SharedVgBodySystem
{
    /// <summary>vg13 head take_damage(): more burn than this on the head disfigures the face.</summary>
    private const float DisfigureBurn = 40;

    /// <summary>vg13 updatehealth(): maxHealth - burn below health_threshold_dead (-100) makes a husk.</summary>
    private const float HuskBurn = 200;

    private void InitializeFace()
    {
        SubscribeLocalEvent<VgBodyComponent, SeeIdentityAttemptEvent>(OnSeeIdentity);
    }

    /// <summary>
    ///     vg13 get_face_name(): nobody can tell who this is without a head, with a disfigured face, or as a husk.
    /// </summary>
    public static bool IsFaceHidden(VgBodyComponent body)
    {
        return body.Husk || !body.Limbs.TryGetValue(VgLimbs.Head, out var head) || !head.IsExisting || head.Disfigured;
    }

    private void OnSeeIdentity(Entity<VgBodyComponent> ent, ref SeeIdentityAttemptEvent args)
    {
        if (IsFaceHidden(ent.Comp))
            args.Cancel();
    }

    /// <summary>
    ///     vg13 head take_damage() and updatehealth(): a burnt face disfigures, a body burnt past dead is a husk. The
    ///     server decides; the client gets it with the body's state.
    /// </summary>
    private void CheckFace(Entity<VgBodyComponent> ent)
    {
        if (!Net.IsServer)
            return;

        if (ent.Comp.Limbs.TryGetValue(VgLimbs.Head, out var head) && head.IsExisting && !head.Disfigured &&
            head.BurnDamage > DisfigureBurn)
        {
            // vg13: "frostbite" when the burn is the cold's.
            Disfigure(ent, ent.Comp.TakingColdDamage ? VgDisfigureType.Frostbite : VgDisfigureType.Burn);
        }

        if (!ent.Comp.Husk && GetOrganicDamage(ent.Comp).Burn > HuskBurn)
            ChangeToHusk(ent);
    }

    /// <summary>vg13 /datum/organ/external/head/disfigure().</summary>
    public void Disfigure(Entity<VgBodyComponent> ent, VgDisfigureType type)
    {
        if (!ent.Comp.Limbs.TryGetValue(VgLimbs.Head, out var head) || !head.IsExisting || head.Disfigured)
            return;

        var kind = type switch
        {
            VgDisfigureType.Burn => "burn",
            VgDisfigureType.Frostbite => "frostbite",
            _ => "brute",
        };
        // Surgery predicts this; the message comes from the server, once.
        if (Net.IsServer)
        {
            _vgPopup.Visible(ent,
                Loc.GetString($"vg-disfigure-{kind}-others", ("target", Identity.Entity(ent, EntityManager))),
                Loc.GetString($"vg-disfigure-{kind}-self"),
                null);
        }

        head.Disfigured = true;
        Dirty(ent);
        UpdateLimbs(ent);
        FaceChanged(ent);
    }

    /// <summary>vg13 ChangeToHusk(): no hair, a disfigured face, a husk's colour and no blood.</summary>
    public void ChangeToHusk(Entity<VgBodyComponent> ent)
    {
        if (ent.Comp.Husk)
            return;

        ent.Comp.Husk = true;
        Dirty(ent);
        Disfigure(ent, VgDisfigureType.Brute);
        RemoveBlood(ent, 10000);
        UpdateLimbs(ent);
        FaceChanged(ent);
    }

    /// <summary>vg13 face surgery's cauterize end_step(): the face is put back together.</summary>
    public void RepairFace(Entity<VgBodyComponent> ent)
    {
        if (!ent.Comp.Limbs.TryGetValue(VgLimbs.Head, out var head) || !head.Disfigured)
            return;

        head.Disfigured = false;
        Dirty(ent);
        UpdateLimbs(ent);
        FaceChanged(ent);
    }

    /// <summary>The face, or the whole look, changed: names and appearance follow.</summary>
    protected virtual void FaceChanged(EntityUid uid)
    {
    }
}
