# vg13 frying pan and cooktops (pan.dm, cooktop.dm).
vg-pan-grab = The thought of stuffing {THE($victim)} into {THE($pan)} amuses you.
vg-pan-no-idea = You have no idea what you can cook with {THE($item)}.
vg-pan-full = {CAPITALIZE(THE($pan))} is completely full!
vg-pan-brim = You fill {THE($pan)} to the brim.
vg-pan-add-others = {CAPITALIZE(THE($user))} adds {THE($item)} to {THE($pan)}.
vg-pan-add = You add {THE($item)} to {THE($pan)}.
vg-pan-take = You take {THE($item)} out of {THE($pan)}.
vg-pan-empty = {CAPITALIZE(THE($pan))} is empty.
vg-pan-verb-take = Take something out
vg-pan-verb-dump = Dump contents
vg-pan-dump-verb = Dump into {THE($pan)}
vg-pan-done = {CAPITALIZE(THE($food))} looks done.

vg-pan-drop-others = {CAPITALIZE(THE($user))} {$verb}{ $onto ->
    [none] {" "}out {THE($pan)}'s contents.
   *[other] {" "}{THE($pan)}'s contents onto { $onto ->
        [self] {REFLEXIVE($user)}
       *[other] {THE($target)}
    }.
}
vg-pan-drop-self = You { $verb ->
    [spills] spill
    [splashes] splash
    [pours] pour
    [empties] empty
   *[dumps] dump
}{ $onto ->
    [none] {" "}out {THE($pan)}'s contents.
   *[other] {" "}{THE($pan)}'s contents onto { $onto ->
        [self] yourself
       *[other] {THE($target)}
    }.
}
vg-pan-spill-onto-others = {CAPITALIZE(THE($pan))}'s contents spill out onto {THE($target)}!
vg-pan-spill-onto-self = {CAPITALIZE(THE($pan))}'s contents spill out onto you!
vg-pan-spill-out = {CAPITALIZE(THE($pan))}'s contents spill out!

vg-pan-examine-drying-self = It looks like you're using it as a drying pan.
vg-pan-examine-drying = It looks like {THE($wearer)} is using it as a drying pan.
vg-pan-examine-empty = It's empty.
vg-pan-examine-contains = It contains:

vg-cooktop-occupied = {CAPITALIZE(THE($vessel))} is already there.
vg-cooktop-examine = There's {INDEFINITE($vessel)} {$vessel} on it.
vg-cooktop-examine-empty = There's {INDEFINITE($vessel)} {$vessel} on it, which is empty.
vg-cooktop-examine-contains = There's {INDEFINITE($vessel)} {$vessel} on it, containing:
