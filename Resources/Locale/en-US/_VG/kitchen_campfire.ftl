vg-campfire-examine-cool = It looks cool enough to recover usable wood or scatter it by hand.
vg-campfire-no-room = There isn't enough room in {THE($fire)} for another whole plank.
vg-campfire-add-wood-title = How much wood would you like to add to {THE($fire)}?
vg-campfire-add-wood-prompt = You may add a maximum of {$max} {$max ->
    [1] plank
   *[other] planks
}.
vg-campfire-add-wood-others = {CAPITALIZE(THE($user))} adds some wood to {THE($fire)}.
vg-campfire-add-wood-self = You add some wood to {THE($fire)}.
vg-campfire-recover-none = There isn't enough usable wood left in {THE($fire)} to recover a whole plank.
vg-campfire-recover-title = How much wood would you like to recover from {THE($fire)}?
vg-campfire-recover-prompt = You may recover a maximum of {$max} {$max ->
    [1] plank
   *[other] planks
}.
vg-campfire-recover-others = {CAPITALIZE(THE($user))} recovers some wood from {THE($fire)}.
vg-campfire-recover-self = You recover {$count} {$count ->
    [1] plank
   *[other] planks
} from {THE($fire)}.
vg-campfire-wood = It contains {$count} recoverable whole {$count ->
    [1] plank
   *[other] planks
}{$partly ->
    [true] {" "}and some partly-burnt wood.
   *[false] .
}
vg-campfire-wood-almost = Almost no usable wood remains; only partly-burnt fuel is left.
vg-campfire-wood-none = No usable wood remains.
vg-campfire-verb-recover = Recover wood
vg-campfire-verb-scatter = Scatter campfire
vg-campfire-scatter-start-others = {CAPITALIZE(THE($user))} begins scattering {THE($fire)}.
vg-campfire-scatter-start-self = You begin scattering {THE($fire)}.
vg-campfire-scatter-others = {CAPITALIZE(THE($user))} scatters {THE($fire)}.
vg-campfire-scatter-self = You scatter {THE($fire)}.
vg-campfire-no-oxygen = You try to light {THE($fire)}, but it won't catch on fire!
vg-campfire-light = {CAPITALIZE(THE($user))} lights {THE($fire)} with {THE($item)}.
vg-campfire-light-welder = {CAPITALIZE(THE($user))} casually lights {THE($fire)} with {THE($item)}, what a badass.
vg-campfire-light-zippo = With a single flick of their wrist, {THE($user)} smoothly lights {THE($fire)} with {THE($item)}. Damn, that's cool.
vg-campfire-light-zippo-clumsy = With a single flick of their wrist, {THE($user)} smoothly lights {THE($fire)} as well as themselves with {THE($item)}. Damn, that's cool.
vg-campfire-light-lighter = After some fiddling, {THE($user)} manages to light {THE($fire)} with {THE($item)}.
vg-campfire-light-esword = {CAPITALIZE(THE($user))} raises {POSS-ADJ($user)} {$item}, lighting {THE($fire)}. Holy fucking shit.
vg-campfire-light-igniter = {CAPITALIZE(THE($user))} fiddles with {POSS-ADJ($user)} {$item}, and manages to light {THE($fire)}.
vg-campfire-hands-others = {CAPITALIZE(THE($user))} slides {POSS-ADJ($user)} hands straight into {THE($fire)}!
vg-campfire-hands-self = You accidentally slide your hands into {THE($fire)}!
vg-campfire-warm-others = {CAPITALIZE(THE($user))} warms {POSS-ADJ($user)} hands around {THE($fire)}.
vg-campfire-warm-self = You warm your hands around {THE($fire)}.
vg-campfire-walk-in-others = {CAPITALIZE(THE($user))} walks into {THE($fire)}, and is set alight!
vg-campfire-walk-in-self = You walk into {THE($fire)}, and are set alight!
vg-campfire-dies-down = {CAPITALIZE(THE($fire))} dies down.

vg-spit-no-campfire = There's no campfire to cook on!
vg-spit-not-lit = The campfire isn't lit.
vg-spit-dismantle-others = {CAPITALIZE(THE($user))} dissassembles {THE($spit)}.
vg-spit-dismantle-self = You dissassemble {THE($spit)}.
