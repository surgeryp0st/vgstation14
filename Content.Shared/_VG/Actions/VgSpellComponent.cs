using Robust.Shared.GameStates;

namespace Content.Shared._VG.Actions;

/// <summary>
///     Marks an action as a vg13 spell (/spell): its button goes in a spell master's menu on the vg HUD
///     (code/_onclick/hud/spell_screen_objects.dm) instead of the row of action buttons.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class VgSpellComponent : Component
{
    /// <summary>Which spell master holds it (vg13's master_type).</summary>
    [DataField]
    public VgSpellMaster Master = VgSpellMaster.Spells;

    /// <summary>
    ///     vg13 spell_base: the button's background, screen_spells.dmi's "[base]_spell_base" and "[base]_spell_ready".
    /// </summary>
    [DataField("base")]
    public string Base = "wiz";
}

/// <summary>vg13's spell masters (/obj/abstract/screen/movable/spell_master and its subtypes).</summary>
public enum VgSpellMaster : byte
{
    /// <summary>"Spells", the wizard's, at ui_spell_master.</summary>
    Spells,

    /// <summary>"Mutant Powers", at ui_genetic_master.</summary>
    Genetic,

    /// <summary>"Racial Abilities", at ui_racial_master.</summary>
    Racial,

    /// <summary>"Alien Abilities", at ui_alien_master.</summary>
    Alien,
}
