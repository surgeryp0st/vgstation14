using Content.Shared._VG.CCVar;

namespace Content.Server.Power.EntitySystems;

public sealed partial class PowerNetSystem
{
    private float _vgPowerInterval;
    private float _vgPowerElapsed;

    private void VgInitializePower()
    {
        Subs.CVar(_cfg, VgCCVars.PowerInterval, v => _vgPowerInterval = v, true);
    }

    /// <summary>
    ///     vg13's power controller ticks on its own clock rather than every game tick: true when the networks are due,
    ///     with <paramref name="frameTime"/> the time since they were last solved.
    /// </summary>
    private bool VgPowerTick(ref float frameTime)
    {
        _vgPowerElapsed += frameTime;
        if (_vgPowerElapsed < _vgPowerInterval)
            return false;

        frameTime = _vgPowerElapsed;
        _vgPowerElapsed = 0;
        return true;
    }
}
