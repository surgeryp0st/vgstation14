# vg13's human examine (code/modules/mob/living/carbon/human/examine.dm), in vg13 HTML. The injury lines are in
# _VG/body.

vg-examine-wearing = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} wearing {$icon}{INDEFINITE($item)} {$item}. {$examine}
vg-examine-wearing-head = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} wearing {$icon}{INDEFINITE($item)} {$item} on {POSS-ADJ($target)} head. {$examine}
vg-examine-suit-storage = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} carrying {$icon}{INDEFINITE($item)} {$item} on {POSS-ADJ($target)} {$suit}. {$examine}
vg-examine-back = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}{INDEFINITE($item)} {$item} on {POSS-ADJ($target)} back. {$examine}
vg-examine-holding = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} holding {$icon}{INDEFINITE($item)} {$item} in {POSS-ADJ($target)} {$hand}. {$examine}
vg-examine-hand-left = left hand
vg-examine-hand-right = right hand
vg-examine-hand-other = hand
vg-examine-gloves = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}{INDEFINITE($item)} {$item} on {POSS-ADJ($target)} hands. {$examine}
vg-examine-belt = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}{INDEFINITE($item)} {$item} about {POSS-ADJ($target)} waist. {$examine}
vg-examine-shoes = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} wearing {$icon}{INDEFINITE($item)} {$item} on {POSS-ADJ($target)} feet. {$examine}
vg-examine-mask = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}{INDEFINITE($item)} {$item} on {POSS-ADJ($target)} face. {$examine}
vg-examine-glasses = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}{INDEFINITE($item)} {$item} covering {POSS-ADJ($target)} eyes. {$examine}
vg-examine-ears = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}{INDEFINITE($item)} {$item} on {POSS-ADJ($target)} ears. {$examine}

vg-examine-cuffed = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} handcuffed!</span>

vg-examine-jitter-high = <span class='danger'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} convulsing violently!</span>
vg-examine-jitter-medium = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} extremely jittery.</span>
vg-examine-jitter-low = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} twitching ever so slightly.</span>

vg-examine-oxygen = <span class='info'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} a bluish discoloration to {POSS-ADJ($target)} skin.</span>
vg-examine-toxin = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BASIC($target, "look", "looks")} sickly.</span>
vg-examine-radiation = <span class='blob'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} reddish blotches on {POSS-ADJ($target)} skin.</span>

vg-examine-unconscious = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)}n't responding to anything around {OBJECT($target)} and {CONJUGATE-BASIC($target, "seem", "seems")} to be asleep.</span>
vg-examine-not-breathing = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BASIC($target, "do", "does")} not appear to be breathing.</span>

vg-examine-malnourished = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} severely malnourished.</span>
vg-examine-chubby = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} quite chubby.</span>

vg-examine-brain-damage = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} a stupid expression on {POSS-ADJ($target)} face.
vg-examine-no-brain = <span class='notice'><b>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} had {POSS-ADJ($target)} brain removed.</b></span>

vg-examine-pulse-check = <span class='info'>{CAPITALIZE(THE($user))} checks {THE($target)}'s pulse.</span>
vg-examine-pulse = <span class='deadsay'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} a pulse!</span>
vg-examine-no-pulse = <span class='deadsay'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} no pulse...</span>
vg-examine-no-pulse-soulless = <span class='deadsay'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} no pulse and {POSS-ADJ($target)} soul has departed...</span>

vg-examine-link = Examine
