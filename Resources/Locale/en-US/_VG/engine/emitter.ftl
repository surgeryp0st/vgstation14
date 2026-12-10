# vg13 emitter.dm.
vg-emitter-secure-first = {CAPITALIZE(THE($target))} needs to be firmly secured to the floor first.
vg-emitter-no-wire = {CAPITALIZE(THE($target))} isn't connected to a wire.
vg-emitter-locked = {CAPITALIZE(THE($target))}'s controls are locked!
vg-emitter-off = {$user} turns {THE($target)} off.
vg-emitter-off-self = You turn {THE($target)} off.
vg-emitter-on = {$user} turns {THE($target)} on.
vg-emitter-on-self = You turn {THE($target)} on.
vg-emitter-lock-broken = The lock appears to be broken.
vg-emitter-access-denied = Access denied.
vg-emitter-now-locked = The controls are now locked.
vg-emitter-now-unlocked = The controls are now unlocked.
vg-emitter-lock-online = The controls can only be locked when {THE($target)} is online
vg-emitter-emag = {$user} shorts out {THE($target)}'s lock.
vg-emitter-emag-self = You short out {THE($target)}'s lock.
vg-emitter-turn-off-first = Turn off {THE($target)} first.

# vg13 field_generator.dm.
vg-field-gen-secure-first = {CAPITALIZE(THE($target))} needs to be firmly secured to the floor first.
vg-field-gen-cant-off = You are unable to turn off {THE($target)} once it is online.
vg-field-gen-on = {$user} turns on {THE($target)}
vg-field-gen-on-self = You turn on {THE($target)}.
vg-field-gen-turn-off-first = Turn off {THE($target)} first.
vg-field-gen-shuts-down = {CAPITALIZE(THE($target))} shuts down!

## Singularity (vg13 singularity.dm)
vg-singularity-size-1 = { CAPITALIZE(THE($singularity)) } shrinks to a rather pitiful size.
vg-singularity-grow-3 = { CAPITALIZE(THE($singularity)) } noticeably grows in size.
vg-singularity-shrink-3 = { CAPITALIZE(THE($singularity)) } shrinks to a less powerful size.
vg-singularity-grow-5 = { CAPITALIZE(THE($singularity)) } expands to a reasonable size.
vg-singularity-shrink-5 = { CAPITALIZE(THE($singularity)) } has returned to a safe size.
vg-singularity-grow-7 = { CAPITALIZE(THE($singularity)) } expands to a dangerous size.
vg-singularity-shrink-7 = Miraculously, { THE($singularity) } shrinks back to a containable size.
vg-singularity-grow-9 = { CAPITALIZE(THE($singularity)) } has grown out of control!
vg-singularity-shrink-9 = { CAPITALIZE(THE($singularity)) } miraculously shrinks and loses its supermatter properties.
vg-singularity-pull-held = { CAPITALIZE(THE($singularity)) } pulls { THE($item) } from your grip!
vg-singularity-mezzer-safe = You stare directly into { THE($singularity) }, good thing you had your protective eyewear on!
vg-singularity-mezzer = { CAPITALIZE(THE($mob)) } stares blankly at { THE($singularity) }!
vg-singularity-mezzer-self = You stare directly into { THE($singularity) } and feel weak.

## Particle accelerator (vg13 particle_accelerator/*.dm)
vg-pa-bolt = { $user } secures { THE($target) } to the floor.
vg-pa-bolt-self = You secure the external bolts.
vg-pa-unbolt = { $user } detaches { THE($target) } from the floor.
vg-pa-unbolt-self = You remove the external bolts.
vg-pa-wire = { $user } adds wires to { THE($target) }.
vg-pa-wire-self = You add some wires.
vg-pa-unwire = { $user } removes some wires from { THE($target) }.
vg-pa-unwire-self = You remove some wires.
vg-pa-close = { $user } closes { THE($target) }'s access panel.
vg-pa-close-self = You close the access panel.
vg-pa-open = { $user } opens { THE($target) }'s access panel.
vg-pa-open-self = You open the access panel.
vg-pa-examine-0 = A { $part }, looks like it's not attached to the flooring.
vg-pa-examine-1 = A { $part }, it is missing some cables.
vg-pa-examine-2 = A { $part }, the panel is open.
vg-pa-examine-3 = The { $part } is assembled.
vg-pa-desc-EndCap = This is where Alpha particles are generated from \[REDACTED\].
vg-pa-desc-FuelChamber = This is where the Alpha particles are accelerated to [bold][italic]radical speeds[/italic][/bold].
vg-pa-desc-PowerBox = This uses electromagnetic waves to focus the Alpha-Particles.
vg-pa-desc-EmitterCenter = This launchs the Alpha particles, might not want to stand near this end.
vg-pa-desc-EmitterLeft = This launchs the Alpha particles, might not want to stand near this end.
vg-pa-desc-EmitterRight = This launchs the Alpha particles, might not want to stand near this end.
vg-pa-desc-ControlBox = The { $part } is assembled.
vg-pa-ui-status = Status
vg-pa-ui-missing = Unable to detect all parts!
vg-pa-ui-scan = Run Scan
vg-pa-ui-ready = All parts in place.
vg-pa-ui-power-on = Power:On
vg-pa-ui-power-off = Power:Off
vg-pa-ui-toggle = Toggle Power
vg-pa-ui-strength = Particle Strength: { $strength }

## Radiation collector (vg13 collector.dm)
vg-rad-collector-locked = The controls are locked!
vg-rad-collector-toggle = { $user } turns { THE($target) } { $state }.
vg-rad-collector-toggle-self = You turn { THE($target) } { $state }.
vg-rad-collector-reading = { CAPITALIZE(THE($tool)) } registers that { $watts } is being produced every cycle.
vg-rad-collector-reading-off = { CAPITALIZE(THE($tool)) } registers that the unit is currently not producing power.
vg-rad-collector-secure-first = { CAPITALIZE(THE($target)) } needs to be secured to the floor first.
vg-rad-collector-has-tank = A plasma tank is already loaded.
vg-rad-collector-denied = Access denied!
vg-rad-collector-now-locked = The controls are now locked.
vg-rad-collector-now-unlocked = The controls are now unlocked.
vg-rad-collector-lock-active = The controls can only be locked when { THE($target) } is active
vg-rad-collector-remove-tank = Remove the plasma tank first.

## Thermoelectric generator (vg13 generator.dm, circulator.dm)
vg-circulator-outlet = Its outlet port is to the { $dir }.
vg-teg-ui-output = Total output
vg-teg-ui-top = Top circulator
vg-teg-ui-bottom = Bottom circulator
vg-teg-ui-left = Left circulator
vg-teg-ui-right = Right circulator
vg-teg-ui-flow = Flow capacity
vg-teg-ui-in-pressure = Inlet pressure
vg-teg-ui-in-temp = Inlet temperature
vg-teg-ui-out-pressure = Outlet pressure
vg-teg-ui-out-temp = Outlet temperature
