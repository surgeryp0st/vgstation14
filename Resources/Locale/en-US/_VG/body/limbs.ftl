vg-limb-chest = chest
vg-limb-groin = groin
vg-limb-head = head
vg-limb-l-arm = left arm
vg-limb-r-arm = right arm
vg-limb-l-hand = left hand
vg-limb-r-hand = right hand
vg-limb-l-leg = left leg
vg-limb-r-leg = right leg
vg-limb-l-foot = left foot
vg-limb-r-foot = right foot
vg-limb-eyes = eyes
vg-limb-mouth = mouth

vg-limb-encased-ribcage = ribcage
vg-limb-encased-skull = skull

vg-limb-fracture-others = You hear a loud cracking sound coming from {THE($target)}.
vg-limb-fracture-self = Something feels like it shattered in your {$limb}!

vg-limb-severed-others = {CAPITALIZE(POSS-ADJ($target))} {$limb} flies off in an arc!
vg-limb-severed-self = Your {$limb} goes flying off!
vg-limb-lost-leg = The shock of losing your leg knocks you down!
vg-limb-sterile = You are now sterile.

vg-limb-explode-1 = {CAPITALIZE(POSS-ADJ($target))} {$limb} is mangled to bits!
vg-limb-explode-2 = {CAPITALIZE(POSS-ADJ($target))} {$limb} explodes into gory red paste!
vg-limb-explode-3 = {CAPITALIZE(POSS-ADJ($target))} {$limb} collapses into a lump of gore!
vg-limb-explode-robotic-2 = {CAPITALIZE(POSS-ADJ($target))} {$limb} is completely wrecked!
vg-limb-explode-robotic-3 = {CAPITALIZE(POSS-ADJ($target))} {$limb} is ripped into loose shreds!

vg-limb-wound-widens-others = The wound on {POSS-ADJ($target)} {$limb} widens with a nasty ripping sound.
vg-limb-wound-widens-self = The wound on your {$limb} widens with a nasty ripping sound.

vg-limb-internal-bleeding-rip = You feel something rip in your {$limb}!
vg-limb-internal-bleeding-pain = You feel a stabbing pain in your {$limb}!

vg-limb-drop-broken = {CAPITALIZE(THE($target))} cries out and drops what {SUBJECT($target)} {CONJUGATE-BE($target)} holding in {POSS-ADJ($target)} {$limb}!

vg-limb-head-name = {$owner}'s head
vg-organ-brain-name = {$owner}'s brain
vg-organ-dead-name = dead {$name}

# vg13 /datum/emote/living/carbon/sound/scream sound_message
vg-emote-scream-agony = screams in agony!

# vg13 bullet shrapnel (shard.dm, human_damage.dm)
vg-shrapnel-name = {$shot} shrapnel
vg-shrapnel-desc = {$desc} It looks like it was fired from {$gun}.

## vg13 severed head attackby(): taking the brain out.
vg-head-no-brain = <span class='warning'>That head has no brain to remove!</span>
vg-head-cut-others = <span class='warning'>{$user} cuts {$owner}'s head open with the {$tool}.</span>
vg-head-cut-self = <span class='notice'>You cut {$owner}'s open with the {$tool}!</span>
vg-head-saw-others = <span class='warning'>{$user} saws {$owner}'s head open with the {$tool}.</span>
vg-head-saw-self = <span class='notice'>You saw {$owner}'s head open with the {$tool}.</span>
vg-head-sever-brain-others = <span class='warning'>{$user} severs {$owner}'s brain connections delicately with the {$tool}.</span>
vg-head-sever-brain-self = <span class='notice'>You sever {$owner}'s brain connections delicately with the {$tool}!</span>
vg-head-sever-spine-others = <span class='warning'>{$user} severs {$owner}'s spine connections delicately with the {$tool}.</span>
vg-head-sever-spine-self = <span class='notice'>You sever {$owner}'s spine connections delicately with the {$tool}!</span>

## vg13 head disfigure().
vg-disfigure-brute-others = <span class='warning'>You hear a sickening cracking sound coming from {THE($target)}'s face.</span>
vg-disfigure-brute-self = <span class='danger'>Your face becomes an unrecognizable, mangled mess!</span>
vg-disfigure-burn-others = <span class='warning'>{CAPITALIZE(THE($target))}'s face melts away, turning into a mangled mess!</span>
vg-disfigure-burn-self = <span class='danger'>Your face melts away into an unrecognizable, mangled mess!</span>
vg-disfigure-frostbite-others = <span class='warning'>{CAPITALIZE(THE($target))}'s frozen face blisters and cracks.</span>
vg-disfigure-frostbite-self = <span class='danger'>Your face blisters and numbs away!</span>
vg-limb-head-disfigured-name = disfigured head
vg-head-shock = <span class='notice'>You use the {$tool} to induce a small electric shock into the {$head}.</span>
vg-head-shock-no-brain = <span class='warning'>The {$head} has no brain!</span>
vg-head-shock-twitch = <span class='notice'>{$part} of the {$head} twitch ever so slightly.</span>
vg-head-shock-blank = <span class='notice'>The {$head} stares blankly forward. The pupils dilate but otherwise it does not react to stimuli.</span>
vg-head-shock-unresponsive = <span class='danger'>The {$head} seems unresponsive to shock stimuli.</span>
