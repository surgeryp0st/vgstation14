## vg13 breakable objects (code/game/objects/breakable.dm)

vg-breakable-examine = [color=#6685f5]{$text}[/color]
vg-breakable-examine-dented = It is dented.
vg-breakable-examine-cracked = It is cracked.

# take_hit_text ("..., denting it!"), take_hit_text2 ("The flashlight dents!") and breaks_text.
vg-breakable-word-denting = denting
vg-breakable-word-dents = dents
vg-breakable-word-cracking = cracking
vg-breakable-word-chipping = chipping
vg-breakable-word-cracks = cracks
vg-breakable-word-chips = chips
vg-breakable-word-breaks-apart = breaks apart
vg-breakable-word-shatters = shatters

# generate_break_text(): how the sentence about a blow ends.
vg-breakable-end = !
vg-breakable-end-glances = , but it glances off!
vg-breakable-end-glances-word = , but it {$word} off!
vg-breakable-end-hit = , {$word} it!

vg-breakable-takes-hit = [color=red]{CAPITALIZE(THE($target))} {$word}![/color]
vg-breakable-attack = [color=red]{CAPITALIZE(THE($user))} attacks {THE($target)} with {THE($item)}{$end}[/color]
vg-breakable-attack-self = [color=blue]You attack {THE($target)} with {THE($item)}{$end}[/color]
vg-breakable-animal = [color=red]{CAPITALIZE(THE($user))} attacks {THE($target)}{$end}[/color]
vg-breakable-animal-self = [color=blue]You attack {THE($target)}{$end}[/color]

## kick_act() and bite_act() on objects
vg-kick-item = [color=red][bold]{CAPITALIZE(THE($user))} kicks {THE($target)}{$end}[/bold][/color]
vg-kick-item-self = [color=red][bold]You kick {THE($target)}{$end}[/bold][/color]
vg-kick-item-attempt = [color=red][bold]{CAPITALIZE(THE($user))} attempts to kick {THE($target)}![/bold][/color]
vg-kick-item-attempt-self = [color=red][bold]You attempt to kick {THE($target)}![/bold][/color]
vg-kick-item-strain = [color=red][bold]Dumb move! You strain a muscle.[/bold][/color]
vg-kick-shoes-on = [color=blue]{CAPITALIZE(THE($user))} kicks {THE($target)} and slips them on![/color]
vg-kick-shoes-on-self = [color=blue]You kick {THE($target)} and slip them on![/color]
vg-kick-object = [color=red]{CAPITALIZE(THE($user))} kicks {THE($target)}{$end}[/color]
vg-kick-object-self = [color=blue]You kick {THE($target)}{$end}[/color]
vg-kick-object-roundhouse = [color=red]{CAPITALIZE(THE($user))} roundhouse kicks {THE($target)}{$end}[/color]
vg-kick-object-roundhouse-self = [color=blue]You roundhouse kick {THE($target)}{$end}[/color]
vg-bite-object = [color=red]{CAPITALIZE(THE($user))} leans over and bites {THE($target)}![/color]
vg-bite-object-self = [color=blue]You lean over and bite {THE($target)}{$end}[/color]
vg-bite-object-ouch = [color=blue]You lean over and bite {THE($target)}... ouch![/color]
