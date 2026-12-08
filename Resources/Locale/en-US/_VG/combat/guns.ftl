
vg-gun-pull-magazine = You pull {THE($magazine)} out of {THE($gun)}!
vg-gun-unload = You unload {THE($round)} from {THE($gun)}!
vg-gun-empty = You empty {THE($gun)}!
vg-gun-nothing-loaded = Nothing loaded in {THE($gun)}!
vg-gun-rounds = Has {$count} {$count ->
    [one] round
   *[other] rounds
} remaining.
vg-gun-mode-set = {CAPITALIZE(THE($gun))} is now set to {$mode}.
vg-gun-bison-pump = You pull the pump at the back of the gun.
vg-gun-bison-pump-full = You pull the pump at the back of the gun. Looks like the inner battery is fully charged now.
vg-gun-toggle-mode = Flick the mode toggle
vg-gun-roulette-fires = {CAPITALIZE(THE($user))} fires {INDEFINITE($shot)} {$shot} from {POSS-ADJ($user)} {$gun}!
vg-gun-must-wield = You must dual-wield {THE($gun)} before you can fire it!
vg-wield-too-heavy = You can't wield {THE($item)} as it's too heavy.
vg-gun-power-meter = [color=#6666ff]The power meter reads {$percent}%.[/color]
vg-gun-no-recharge-port = The gun lacks a recharge port.
vg-gun-no-recharge-reactor = Your gun's recharge port was removed to make room for a miniaturized reactor.
vg-gun-no-recharge-magic = The recharger rejects the magical apparatus.
vg-gun-cell-in = You slide the cell into {THE($gun)}.
vg-gun-cell-swap = You quickly swap the cell of {THE($gun)}.
vg-gun-cell-out = You slide the energy cell out of {THE($gun)}.
vg-gun-detach-cell = Detach cell
vg-gun-cover-opened = You open {THE($gun)}'s cover.
vg-gun-cover-closed = You close {THE($gun)}'s cover.
vg-gun-cover-open = {CAPITALIZE(THE($gun))}'s cover is open! Close it before firing!
vg-gun-cover-closed-mag = {CAPITALIZE(THE($gun))}'s cover is closed! You can't insert a new mag!
vg-gun-cover-remove-mag = You remove the magazine from {THE($gun)}.
vg-gun-toggle-flick = You flick the toggle into the {$mode} position.
vg-gun-toggle-examine = [color=#6666ff]It is in the {$mode} mode. Toggle with alt-click.[/color]
vg-gun-click = [color=red]*click*[/color]
vg-gun-click-click = *click click*
vg-gun-mouth-start = [color=red]{CAPITALIZE(THE($user))} sticks {POSS-ADJ($user)} gun in {POSS-ADJ($user)} mouth, ready to pull the trigger...[/color]
vg-gun-mouth-cancel = {CAPITALIZE(THE($user))} decided life was worth living.
vg-gun-mouth-trigger = [color=red]{CAPITALIZE(THE($user))} pulls the trigger.[/color]
vg-gun-mouth-ow = Ow...
vg-gun-roulette-already = [color=red]You're already doing that.[/color]
vg-gun-roulette-aim = [color=red]Aim for your head or put it in your mouth.[/color]
vg-gun-roulette-head = [color=red][bold]{CAPITALIZE(THE($user))} puts {THE($gun)} against {POSS-ADJ($user)} head, ready to pull the trigger...[/bold][/color]
vg-gun-roulette-mouth = [color=red][bold]{CAPITALIZE(THE($user))} puts {THE($gun)} in {POSS-ADJ($user)} mouth, ready to pull the trigger...[/bold][/color]
vg-gun-roulette-chicken = [color=red]{CAPITALIZE(THE($user))} chickened out.[/color]
vg-gun-roulette-fires-self = [color=red][bold]{CAPITALIZE(THE($user))} fires {THE($gun)}![/bold][/color]
vg-gun-roulette-fires-you = [color=red][bold]You fire {THE($gun)}![/bold][/color]
vg-gun-roulette-spin = [color=red]{CAPITALIZE(THE($user))} spins the chamber of the revolver.[/color]
vg-gun-roulette-spin-self = [color=red]You spin the revolver's chamber.[/color]
vg-gun-roulette-load = [color=red]{CAPITALIZE(THE($user))} loads a single bullet into the revolver and spins the chamber.[/color]
vg-gun-roulette-load-self = [color=red]You load a single bullet into the chamber and spin it.[/color]
vg-gun-roulette-full = [color=red]It's already full of ammo.[/color]
vg-shot-plasma-knockdown = [color=red]The force of the bolt knocks you off your feet![/color]
vg-shot-scrambler = [color=red]The scrambler ray's energy makes you feel lightheaded and sick![/color]

# vg13 play_firesound()
vg-gun-fires = <span class='warning'>{CAPITALIZE(THE($user))} fires {THE($gun)}!</span>
vg-gun-fires-self = <span class='warning'>You fire {THE($gun)}!</span>

# vg13 gun parts (gun_parts.dm, projectile.dm attackby() and RemoveAttach())
vg-gun-part-silencer-on = You screw {THE($part)} onto {THE($gun)}.
vg-gun-part-silencer-off = You unscrew {THE($part)} from {THE($gun)}.
vg-gun-part-silencer-examine = [color=red]It has {INDEFINITE($part)} {$part} attached to the barrel.[/color]
vg-gun-part-scope-on = You attach {THE($part)} onto {THE($gun)}.
vg-gun-part-scope-off = You release {THE($part)} from {THE($gun)}.
vg-gun-part-scope-unwielded = You must dual-wield {THE($gun)} before you can use scope on it!
vg-gun-part-scope-verb = Toggle Scope
vg-gun-part-remove-verb = Remove Attachments
vg-gun-part-magwell-on = You apply {THE($part)} to {THE($gun)}. It won't be coming off in one piece.
vg-gun-part-magwell-off = You destroy the strange magwell attachment.
vg-gun-part-magwell-examine = [color=red]There's something strange screwed into the magwell.[/color]
vg-gun-no-magazine = There is no magazine to remove!
vg-gun-remove-magazine-verb = Remove Ammo / Magazine
