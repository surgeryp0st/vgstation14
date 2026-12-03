using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._VG.Weapons;

/// <summary>vg13 bear trap: prying it off someone, by hand (4 s, 60%) or with a crowbar (3 s).</summary>
[Serializable, NetSerializable]
public sealed partial class VgBearTrapPryDoAfterEvent : SimpleDoAfterEvent
{
    public bool Crowbar;

    public VgBearTrapPryDoAfterEvent(bool crowbar)
    {
        Crowbar = crowbar;
    }

    public override DoAfterEvent Clone()
    {
        return new VgBearTrapPryDoAfterEvent(Crowbar);
    }
}

[Serializable, NetSerializable]
public enum VgBearTrapVisuals : byte
{
    Armed,
}
