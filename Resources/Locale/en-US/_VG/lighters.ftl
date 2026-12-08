# vg13 cigs_lighters.dm: lighters, matches and lighting smokes
vg-flame-lit-name = lit {$name}
vg-flame-burnt-name = burnt {$name}

vg-lighter-examine-lit = The lighter is lit.
vg-lighter-examine-unlit = The lighter is unlit.
vg-lighter-no-flame-others = <span class='rose'>{CAPITALIZE(THE($user))} attempts to light {THE($item)} to no avail.</span>
vg-lighter-no-flame-self = <span class='notice'>You try to light {THE($item)}, but no flame appears.</span>
vg-lighter-light-others = <span class='notice'>{CAPITALIZE(THE($user))} manages to light {THE($item)}.</span>
vg-lighter-light-self = <span class='notice'>You manage to light {THE($item)}.</span>
vg-lighter-try-others = <span class='notice'>{CAPITALIZE(THE($user))} tries to light {THE($item)}.</span>
vg-lighter-try-self = <span class='notice'>You try to light {THE($item)}.</span>
vg-lighter-off-others = <span class='notice'>{CAPITALIZE(THE($user))} quietly shuts off {THE($item)}.</span>
vg-lighter-off-self = <span class='notice'>You quietly shut off {THE($item)}.</span>
vg-lighter-shuts-off = <span class='warning'>Without warning, {THE($item)} suddenly shuts off.</span>
vg-lighter-goes-out-weakly = <span class='warning'>Without warning, the flame on {THE($item)} suddenly goes out in a weak fashion.</span>
vg-lighter-refuel-others = <span class='notice'>{CAPITALIZE(THE($user))} refuels {THE($item)}.</span>
vg-lighter-refuel-self = <span class='notice'>You refuel {THE($item)}.</span>
vg-zippo-light-others = <span class='rose'>Without even breaking stride, {THE($user)} flips open and lights {THE($item)} in one smooth movement.</span>
vg-zippo-light-self = <span class='rose'>Without even breaking stride, you flip open and light {THE($item)} in one smooth movement.</span>
vg-zippo-off-others = <span class='rose'>You hear a quiet click as {THE($user)} shuts off {THE($item)} without even looking at what {SUBJECT($user)} {CONJUGATE-BE($user)} doing. Wow.</span>
vg-zippo-off-self = <span class='rose'>You hear a quiet click as you shut off {THE($item)} without even looking at what you are doing.</span>

vg-match-examine-lit = The match is lit.
vg-match-examine-unlit = The match is unlit and ready to be used.
vg-match-examine-burnt = The match is burnt.
vg-match-goes-out-weakly = The flame on {THE($item)} suddenly goes out in a weak fashion.
vg-match-lit-with-others = {CAPITALIZE(THE($user))} lights {THE($item)} with {THE($tool)}.
vg-match-lit-with-self = You light {THE($item)} with {THE($tool)}.
vg-match-strike-others = {CAPITALIZE(THE($user))} strikes {THE($item)} on {$surface}.
vg-match-strike-self = You strike {THE($item)} on {$surface}.
vg-match-the-floor = the floor

vg-smoke-already-lit = <span class='warning'>{CAPITALIZE(THE($item))} is already lit.</span>
vg-smoke-wet = <span class='warning'>You fail to light {THE($item)}. It appears to be wet.</span>
vg-smoke-light-welder = <span class='notice'>{CAPITALIZE(THE($user))} casually lights {POSS-ADJ($user)} {$item} with {THE($tool)}, what a badass.</span>
vg-smoke-light-zippo = <span class='rose'>With a single flick of their wrist, {THE($user)} smoothly lights {POSS-ADJ($user)} {$item} with {THE($tool)}. Damn, that's cool.</span>
vg-smoke-light-zippo-clumsy = <span class='rose'>With a single flick of their wrist, {THE($user)} smoothly lights {POSS-ADJ($user)} {$item} </span><span class='danger'>as well as themselves</span><span class='rose'> with {THE($tool)}. Damn, that's cool.</span>
vg-smoke-light-lighter = <span class='notice'>After some fiddling, {THE($user)} manages to light {POSS-ADJ($user)} {$item} with {THE($tool)}.</span>
vg-smoke-light-esword = <span class='warning'>{CAPITALIZE(THE($user))} raises {POSS-ADJ($user)} {$tool}, lighting {THE($item)}. Holy fucking shit.</span>
vg-smoke-light-generic = <span class='notice'>{CAPITALIZE(THE($user))} lights {POSS-ADJ($user)} {$item} with {THE($tool)}.</span>
vg-smoke-light-for-lighter = <span class='notice'>{CAPITALIZE(THE($user))} holds {POSS-ADJ($user)} {$tool} out for {THE($target)} and lights {THE($item)}.</span>
vg-smoke-light-for-zippo = <span class='rose'>{CAPITALIZE(THE($user))} whips {POSS-ADJ($user)} {$tool} out and holds it for {THE($target)}. Their arm is as steady as the unflickering flame they light {THE($item)} with.</span>
vg-smoke-light-for-match = <span class='notice'>{CAPITALIZE(THE($user))} holds {THE($tool)} out for {THE($target)}, and lights {POSS-ADJ($target)} {$item}.</span>
