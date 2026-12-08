# vgstation13 attack messages.

vg-attack-punch = [color=red]{CAPITALIZE(THE($user))} {$verb} {THE($target)}![/color]
vg-attack-knockdown = [color=red][bold]{CAPITALIZE(THE($user))} has knocked down {THE($target)}![/bold][/color]
vg-attack-miss-unarmed = [color=orange][bold]{CAPITALIZE(THE($user))} misses {THE($target)}![/bold][/color]
vg-attack-miss-item = [color=orange][bold]{CAPITALIZE(THE($user))} misses {THE($target)} with {THE($item)}![/bold][/color]
vg-attack-miss-missing-limb = [color=orange][bold]{CAPITALIZE(THE($user))} misses {THE($target)} with {THE($item)} due to aiming at where {POSS-ADJ($target)} [color=red]{$limb}[/color] used to be![/bold][/color]
vg-attack-hit-item = [color=red]{CAPITALIZE(THE($user))} attacks {THE($target)} in the {$limb} with {THE($item)}![/color]

vg-disarm-slap = [color=red]{CAPITALIZE(THE($user))} slaps {THE($target)} in the face![/color]
vg-disarm-miss = [color=red]{CAPITALIZE(THE($user))} has attempted to disarm {THE($target)}![/color]
vg-disarm-push = [color=red][bold]{CAPITALIZE(THE($user))} has pushed {THE($target)}![/bold][/color]
vg-disarm-break-pull = [color=red]{CAPITALIZE(THE($user))} has broken {POSS-ADJ($target)} grip on {THE($pulled)}![/color]
vg-disarm-success = [color=red]{CAPITALIZE(THE($user))} has disarmed {THE($target)}![/color]

vg-grab-passive = [color=orange]{CAPITALIZE(THE($user))} grabs {THE($target)} passively![/color]
vg-grab-aggressive = [color=orange]{CAPITALIZE(THE($user))} has grabbed {THE($target)} aggressively (now hands)![/color]
vg-grab-neck = [color=orange]{CAPITALIZE(THE($user))} has reinforced {POSS-ADJ($user)} grip on {THE($target)} (now neck)![/color]
vg-grab-strangle-start = [color=red][bold]{CAPITALIZE(THE($user))} starts to tighten {POSS-ADJ($user)} grip on {THE($target)}'s neck![/bold][/color]
vg-grab-strangle = [color=red][bold]{CAPITALIZE(THE($user))} has tightened {POSS-ADJ($user)} grip on {THE($target)}'s neck![/bold][/color]
vg-grab-strangle-fail = [color=orange]{CAPITALIZE(THE($user))} was unable to tighten {POSS-ADJ($user)} grip on {THE($target)}'s neck![/color]
vg-grab-break-free = [color=red][bold]{CAPITALIZE(THE($target))} has broken free of {THE($user)}'s grip![/bold][/color]
vg-grab-break-headlock = [color=red][bold]{CAPITALIZE(THE($target))} has broken free of {THE($user)}'s headlock![/bold][/color]
vg-grab-buckled = You cannot grab {THE($target)}, {SUBJECT($target)} {CONJUGATE-BE($target)} buckled in!

vg-intent-help = help
vg-intent-disarm = disarm
vg-intent-grab = grab
vg-intent-harm = harm
vg-zone-selector-tooltip = Damage zone: {$zone}
vg-intent-selector-tooltip = Intent: {$intent}

# Key binds
ui-options-header-vg-combat = Intents and targeting
ui-options-function-vg-intent-help = Help intent
ui-options-function-vg-intent-disarm = Disarm intent
ui-options-function-vg-intent-grab = Grab intent
ui-options-function-vg-intent-harm = Harm intent
ui-options-function-vg-intent-cycle = Cycle intent
ui-options-function-vg-zone-head = Target head
ui-options-function-vg-zone-eyes = Target eyes
ui-options-function-vg-zone-mouth = Target mouth
ui-options-function-vg-zone-chest = Target chest
ui-options-function-vg-zone-groin = Target groin
ui-options-function-vg-zone-left-arm = Target left arm
ui-options-function-vg-zone-right-arm = Target right arm
ui-options-function-vg-zone-left-hand = Target left hand
ui-options-function-vg-zone-right-hand = Target right hand
ui-options-function-vg-zone-left-leg = Target left leg
ui-options-function-vg-zone-right-leg = Target right leg
ui-options-function-vg-zone-left-foot = Target left foot
ui-options-function-vg-zone-right-foot = Target right foot

vg-attack-verb-punches = punches
vg-attack-verb-scratches = scratches
vg-attack-verb-claws = claws
vg-attack-verb-slashes = slashes
vg-attack-verb-glomps = glomps
vg-shake-awake = {CAPITALIZE(THE($user))} shakes {THE($target)} trying to wake {OBJECT($target)} up!

vg-throw-hit = <span class='warning'>{CAPITALIZE(THE($target))} has been hit by {THE($item)}.</span>

# code/modules/reagents/reagent_dispenser.dm attempt_heating()
vg-fuel-tank-stupid = <span class='warning'>That was stupid of you.</span>

ui-options-function-vg-kick = Kick (vg13, not ported yet)
ui-options-function-vg-bite = Bite (vg13, not ported yet)

## vg13 kicks and bites (human_attackhand.dm)
vg-kick-verb-kicks = kicks
vg-kick-verb-stomps = stomps on
vg-kick-hit = {CAPITALIZE(THE($user))} {$verb} {THE($target)}!
vg-kick-miss = {CAPITALIZE(THE($user))} attempts to kick {THE($target)}!
vg-kick-weaken = {CAPITALIZE(THE($user))} weakens {THE($target)}!
vg-kick-trip = {CAPITALIZE(THE($user))} trips while attempting to kick {THE($target)}!
vg-kick-trip-self = While attempting to kick {THE($target)}, you trip and fall!
vg-bite-hit = {CAPITALIZE(THE($user))} has bitten {THE($target)}!
vg-kick-button = Kick instead of punching on harm intent
vg-bite-button = Bite instead of punching on harm intent

## vg13 resist() (living.dm)
ui-options-function-vg-resist = Resist
vg-resist-resists = [color=red][bold]{CAPITALIZE(THE($user))} resists![/bold][/color]
vg-resist-unbuckle-start = {CAPITALIZE(THE($user))} attempts to unbuckle {REFLEXIVE($user)}!
vg-resist-unbuckle-start-self = You attempt to unbuckle yourself (this will take around one minute, and you need to stay still).
vg-resist-unbuckle-done = [color=red][bold]{CAPITALIZE(THE($user))} manages to unbuckle {REFLEXIVE($user)}![/bold][/color]
vg-resist-unbuckle-done-self = You successfully unbuckle yourself.
vg-resist-unbuckle-interrupted = Your unbuckling attempt was interrupted.
vg-resist-roll = [color=red][bold]{CAPITALIZE(THE($user))} rolls on the floor, trying to put {REFLEXIVE($user)} out![/bold][/color]
vg-resist-roll-self = You stop, drop, and roll!
vg-resist-roll-done = [color=red][bold]{CAPITALIZE(THE($user))} has successfully extinguished {REFLEXIVE($user)}![/bold][/color]
vg-resist-roll-done-self = You extinguish yourself.

# vg13 throw_item(), /obj/structure/window/hitby(), /obj/machinery/door/window/hitby()
vg-throw-thrown = <span class='warning'>{CAPITALIZE(THE($user))} has thrown {THE($item)}.</span>
vg-throw-slams = <span class='danger'>{CAPITALIZE(THE($item))} slams into {THE($target)}.</span>
vg-throw-windoor-hit = <span class='warning'>The glass door was hit by {THE($item)}.</span>

# vg13 snacks/pie throw_impact(), explosive_pie throw_impact()
vg-pie-splats = <span class='warning'>{CAPITALIZE(THE($pie))} splats in {THE($target)}'s face!</span>
vg-pie-explodes = <span class='warning'>{CAPITALIZE(THE($pie))} explodes in {THE($target)}'s face!</span>

# vg13 throw mode, catching (/mob/living/carbon/hitby()) and the momentum-transfer code in /mob/living/hitby()
ui-options-function-vg-throw-mode = Toggle throw mode
ui-options-function-vg-face-north = Face north
ui-options-function-vg-face-south = Face south
ui-options-function-vg-face-east = Face east
ui-options-function-vg-face-west = Face west
vg-throw-no-hands = <span class='warning'>You have no hands with which to throw.</span>
vg-throw-catch = <span class='warning'>{CAPITALIZE(THE($user))} catches {THE($item)}!</span>
vg-throw-catch-wow = <span class='warning'>{CAPITALIZE(THE($user))} catches {THE($item)}. Wow!</span>
vg-throw-catch-fail = <span class='warning'>You fail to catch {THE($item)}!</span>
vg-throw-staggers = <span class='warning'>{CAPITALIZE(THE($target))} staggers under the impact!</span>
vg-throw-staggers-self = <span class='warning'>You stagger under the impact!</span>
vg-throw-pinned = <span class='warning'>{CAPITALIZE(THE($target))} is pinned to the wall by {THE($item)}!</span>
vg-throw-pinned-self = <span class='warning'>You are pinned to the wall by {THE($item)}!</span>

## vg13 shields (check_shields(), on_block(), shields.dm)
vg-shield-blocks = [color=orange]{CAPITALIZE(THE($user))} blocks {THE($blocked)} with {THE($shield)}![/color]
vg-shield-touch = [color=orange]{CAPITALIZE(THE($user))} attempts to touch {THE($target)}![/color]
vg-shield-bash = [color=red]{CAPITALIZE(THE($user))} bashes {THE($shield)} with {THE($item)}![/color]
vg-shield-buckler-breaks = [color=red][bold]{CAPITALIZE(THE($shield))} breaks apart![/bold][/color]
vg-shield-energy-clumsy = [color=red]You beat yourself in the head with {THE($shield)}.[/color]
vg-shield-energy-on = [color=blue]{CAPITALIZE(THE($shield))} is now active.[/color]
vg-shield-energy-off = [color=blue]{CAPITALIZE(THE($shield))} can now be concealed.[/color]
