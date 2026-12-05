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

vg-examine-dwarf = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} a short, sturdy creature fond of drink and industry.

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

# show_client_status_on_examine: no mind at all, or a disconnected player.
vg-examine-catatonic = <span class='deadsay'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} totally catatonic. The stresses of life in deep space must have been too much for {OBJECT($target)}. Any recovery is unlikely.</span>
vg-examine-ssd = {CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} a vacant, braindead stare...

# The security HUD's record block; vg13's criminal statuses.
vg-examine-security-data = <span class='deptradio'><b><u>Security Data</u></b></span>
vg-examine-criminal-status = <span class='deptradio'>Criminal status:</span> [{$status}]
vg-examine-criminal-status-none = None
vg-examine-criminal-status-wanted = *Arrest*
vg-examine-criminal-status-incarcerated = Incarcerated
vg-examine-criminal-status-hostile = *Arrest*
vg-examine-criminal-status-eliminated = *Arrest*
vg-examine-criminal-status-paroled = Parolled
vg-examine-criminal-status-discharged = Released
vg-examine-criminal-status-suspected = Suspected

# Blood-stained items (vg13 is_blood_stained() / a_stained()) and bloody hands.
vg-examine-wearing-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} wearing {$icon}a {$stain} {$item}! {$examine}</span>
vg-examine-wearing-head-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} wearing {$icon}a {$stain} {$item} on {POSS-ADJ($target)} head! {$examine}</span>
vg-examine-suit-storage-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} carrying {$icon}a {$stain} {$item} on {POSS-ADJ($target)} {$suit}! {$examine}</span>
vg-examine-back-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}a {$stain} {$item} on {POSS-ADJ($target)} back! {$examine}</span>
vg-examine-holding-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} holding {$icon}a {$stain} {$item} in {POSS-ADJ($target)} {$hand}! {$examine}</span>
vg-examine-gloves-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}a {$stain} {$item} on {POSS-ADJ($target)} hands! {$examine}</span>
vg-examine-belt-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}a {$stain} {$item} about {POSS-ADJ($target)} waist! {$examine}</span>
vg-examine-shoes-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-BE($target)} wearing {$icon}a {$stain} {$item} on {POSS-ADJ($target)} feet! {$examine}</span>
vg-examine-mask-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}a {$stain} {$item} on {POSS-ADJ($target)} face! {$examine}</span>
vg-examine-glasses-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}a {$stain} {$item} covering {POSS-ADJ($target)} eyes! {$examine}</span>
vg-examine-ears-stained = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} {$icon}a {$stain} {$item} on {POSS-ADJ($target)} ears! {$examine}</span>
vg-examine-stain = <span style='color: {$color}'>blood-stained</span>
vg-examine-bloody-hands = <span class='warning'>{CAPITALIZE(SUBJECT($target))} {CONJUGATE-HAVE($target)} <span style='color: {$color}'>blood-stained</span> hands!</span>

## vg13 medical HUD (VgMedicalRecordSystem)
vg-examine-medical-data = <span class='deptradio'><b><u>Medical Data</u></b></span>
vg-examine-medical-status = <span class='deptradio'>Physical status:</span> [{$physical}] <span class='deptradio'>Mental status:</span> [{$mental}]
vg-medical-record-verb-physical = Physical status
vg-medical-record-verb-mental = Mental status
