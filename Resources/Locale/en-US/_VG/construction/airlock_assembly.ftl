## vg13 airlock assemblies (door_assembly.dm) and taking airlocks apart (airlock.dm)

vg-airlock-assembly-name = { $stage ->
    [secured] Secured{" "}
    [wired] Wired{" "}
    [near-finished] Near Finished{" "}
   *[none] {""}
}{ $glass ->
    [true] Window{" "}
   *[false] {""}
}{ $base } Assembly
vg-airlock-assembly-mineral = { $mineral } Airlock

vg-airlock-assembly-weld-start = { CAPITALIZE(THE($user)) } dissassembles the airlock assembly.
vg-airlock-assembly-weld-start-self = You start to dissassemble the airlock assembly.
vg-airlock-assembly-weld = You dissasembled the airlock assembly!
vg-airlock-assembly-unglass-start = { CAPITALIZE(THE($user)) } welds the glass panel out of the airlock assembly.
vg-airlock-assembly-unglass-start-self = You start to weld the glass panel out of the airlock assembly.
vg-airlock-assembly-unglass = You welded the glass panel out!
vg-airlock-assembly-unplate-start = { CAPITALIZE(THE($user)) } welds the { $mineral } plating off the airlock assembly.
vg-airlock-assembly-unplate-start-self = You start to weld the { $mineral } plating off the airlock assembly.
vg-airlock-assembly-unplate = You welded the { $mineral } plating off!
vg-airlock-assembly-anchor-start = { CAPITALIZE(THE($user)) } secures the airlock assembly to the floor.
vg-airlock-assembly-anchor-start-self = You start to secure the airlock assembly to the floor.
vg-airlock-assembly-anchor = You secured the airlock assembly!
vg-airlock-assembly-unanchor-start = { CAPITALIZE(THE($user)) } unsecures the airlock assembly from the floor.
vg-airlock-assembly-unanchor-start-self = You start to unsecure the airlock assembly from the floor.
vg-airlock-assembly-unanchor = You unsecured the airlock assembly!
vg-airlock-assembly-wire-start = { CAPITALIZE(THE($user)) } wires the airlock assembly.
vg-airlock-assembly-wire-start-self = You start to wire the airlock assembly.
vg-airlock-assembly-wire = You wire the Airlock!
vg-airlock-assembly-unwire-start = { CAPITALIZE(THE($user)) } cuts the wires from the airlock assembly.
vg-airlock-assembly-unwire-start-self = You start to cut the wires from airlock assembly.
vg-airlock-assembly-unwire = You cut the airlock wires.!
vg-airlock-assembly-electronics = { CAPITALIZE(THE($user)) } installs the electronics into the airlock assembly.
vg-airlock-assembly-electronics-self = You installed { THE($electronics) }!
vg-airlock-assembly-unelectronics-start = { CAPITALIZE(THE($user)) } removes the electronics from the airlock assembly.
vg-airlock-assembly-unelectronics-start-self = You start to remove electronics from the airlock assembly.
vg-airlock-assembly-unelectronics = You removed the access electronics!
vg-airlock-assembly-sheet-start = { CAPITALIZE(THE($user)) } adds { $sheet } to the airlock assembly.
vg-airlock-assembly-sheet-start-self = You start to install { $sheet } into the airlock assembly.
vg-airlock-assembly-glass = You installed reinforced glass windows into the airlock assembly!
vg-airlock-assembly-plate = You installed { $mineral } plating into the airlock assembly!
vg-airlock-assembly-finish = You finish the airlock!

vg-airlock-revert = { CAPITALIZE(THE($user)) } removes the electronics from the airlock assembly.
vg-airlock-revert-self = You removed the access electronics!
