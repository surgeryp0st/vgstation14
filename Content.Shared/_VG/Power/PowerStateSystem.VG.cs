using Content.Shared.Power.Components;

namespace Content.Shared.Power.EntitySystems;

public abstract partial class PowerStateSystem
{
    /// <summary>
    ///     VG: a machine's idle draw from vg13 (<c>VgPowerUseSystem</c>), applied now if it's idle.
    /// </summary>
    public void VgSetIdleDraw(Entity<PowerStateComponent?> ent, float idle)
    {
        if (!_powerStateQuery.Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.IdlePowerDraw = idle;
        if (!ent.Comp.IsTurnedOn)
            _powerReceiverSystem.SetLoad(ent.Owner, idle);
    }
}
