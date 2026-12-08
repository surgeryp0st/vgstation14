# vg13 /obj/item/weapon/light (code/modules/power/lighting/lighting.dm)
vg-light-desc-ok = A replacement {$name}.
vg-light-desc-burned = A burnt-out {$name}.
vg-light-desc-broken = A broken {$name}.
vg-light-shatters = {CAPITALIZE(THE($light))} shatters.
vg-light-crush = You clench {THE($light)} in your hand, crushing it.
vg-light-whack = {CAPITALIZE(THE($light))} shatters as you whack it against {THE($target)}.
vg-light-rig-full = {CAPITALIZE(THE($light))} is already full!
vg-light-rig-no-effect = Injecting this solution wouldn't have any effect on {THE($light)}.
vg-light-fitting-tube = tube
vg-light-fitting-bulb = bulb

# vg13 /obj/item/device/lightreplacer (code/game/objects/items/devices/lightreplacer.dm)
vg-light-replacer-short-circuited = Short-circuited {$name}
vg-light-replacer-emagged = As you emag {THE($replacer)}, you unlock its true potential as the greatest hand-portable source of plasma imaginable. A shame the only use for this is injecting the plasma into the lights it deploys.
vg-light-replacer-full = {CAPITALIZE(THE($replacer))} can't hold any more {$sheets}!
vg-light-replacer-insert-sheets = You insert {$amount} sheets of {$sheets} into {THE($replacer)}.
vg-light-replacer-box-inserted-others = {CAPITALIZE(THE($user))} inserts {INDEFINITE($box)} {$box} into {THE($replacer)}.
vg-light-replacer-box-inserted-supply = You insert {THE($box)} into {THE($replacer)} to be used as the supply container.
vg-light-replacer-box-inserted-waste = You insert {THE($box)} into {THE($replacer)} to be used as the waste container.
vg-light-replacer-both-boxes = {CAPITALIZE(THE($replacer))} has both a supply box and a waste box and this box is empty. Remove one first if you want to insert a new one or use a light box with lights in it to insert them.
vg-light-replacer-accepts = {CAPITALIZE(THE($replacer))} accepts the lights in {THE($box)}.
vg-light-replacer-accepts-none = {CAPITALIZE(THE($replacer))} cannot accept any of the lights in {THE($box)}!
vg-light-replacer-no-supply = {CAPITALIZE(THE($replacer))} has no supply container!
vg-light-replacer-no-waste = {CAPITALIZE(THE($replacer))} has no waste container!
vg-light-replacer-pick-up-others = {CAPITALIZE(THE($user))} picks up the broken {$light} using {THE($replacer)}.
vg-light-replacer-pick-up = You pick up {THE($light)} using {THE($replacer)}.
vg-light-replacer-pick-up-broken = You pick up the broken {$light} using {THE($replacer)}.
vg-light-replacer-no-compatible = {CAPITALIZE(THE($replacer))} has no compatible light!
vg-light-replacer-replace = You replace the {$fitting} with {THE($replacer)}.
vg-light-replacer-waste-full = {CAPITALIZE(THE($replacer))}'s waste container is full and it drops the removed light on the floor!
vg-light-replacer-no-waste-drop = {CAPITALIZE(THE($replacer))} has no waste container and it drops the removed light on the floor!
vg-light-replacer-rigs = {CAPITALIZE(THE($replacer))} injects a small amount of plasma into {THE($light)}.
vg-light-replacer-remove-others = {CAPITALIZE(THE($user))} removes {THE($box)} from {THE($replacer)}.
vg-light-replacer-remove-supply = You remove {THE($replacer)}'s supply container, {THE($box)}.
vg-light-replacer-remove-waste = You remove {THE($replacer)}'s waste container, {THE($box)}.
vg-light-replacer-no-cardboard = {CAPITALIZE(THE($replacer))} is out of cardboard!
vg-light-replacer-fold-supply = {CAPITALIZE(THE($replacer))} constructs a new supply container.
vg-light-replacer-fold-waste = {CAPITALIZE(THE($replacer))} constructs a new waste container.
vg-light-replacer-no-glass = {CAPITALIZE(THE($replacer))} doesn't have enough glass to make that!
vg-light-replacer-built = {CAPITALIZE(THE($replacer))} successfully fabricates {INDEFINITE($light)} {$light}.
vg-light-replacer-built-dropped = {CAPITALIZE(THE($replacer))} successfully fabricates {INDEFINITE($light)} {$light}, but it drops it on the floor.
vg-light-replacer-recycled = {CAPITALIZE(THE($replacer))} recycles its {$box} box, producing {$glass} units of glass.

# vg13 /obj/machinery/light
vg-light-fixture-examine-on = It is turned on.
vg-light-fixture-examine-off = It is turned off.
vg-light-fixture-examine-burned = The {$fitting} is burnt out.
vg-light-fixture-examine-broken = The {$fitting} has been smashed.
vg-light-fixture-examine-removed = The {$fitting} has been removed.
vg-light-fixture-no-light = There is no {$fitting} in this light.
vg-light-fixture-too-hot = You try to remove the light {$fitting}, but it's too hot and you don't want to burn your hand.
vg-light-fixture-remove = You remove the light {$fitting}.
vg-light-fixture-already = There is a {$fitting} already inserted.
vg-light-fixture-wrong-type = This type of light requires a {$fitting}.
vg-light-fixture-hit = You hit the light!
vg-light-fixture-smashed = You hit the light, and it smashes!
vg-light-fixture-smashed-others = {CAPITALIZE(THE($user))} smashed the light!
vg-light-fixture-stick = You stick {THE($item)} into the light socket!

# vg13 /obj/item/mounted/frame/light_fixture
vg-light-frame-begin = You begin attaching {THE($frame)} to {THE($wall)}.
vg-light-frame-attach = You attach {THE($frame)} to {THE($wall)}.
vg-light-frame-attach-others = {CAPITALIZE(THE($user))} attaches {THE($frame)} to {THE($wall)}.
vg-light-fitting-large-tube = large tube

# vg13 /obj/item/floor_light_frame
vg-light-floor-frame-floor-only = {CAPITALIZE(THE($frame))} can only be installed on a floor.
vg-light-floor-frame-taken = There is already a floor light here!
vg-light-floor-frame-begin = You begin installing {THE($frame)} into the floor.
vg-light-floor-frame-install = You install {THE($frame)} into the floor.
vg-light-floor-frame-install-others = {CAPITALIZE(THE($user))} installs {THE($frame)} into the floor.

# vg13 rgb_upgrade
vg-light-rgb-examine = [color=#4488ff]it is NT-35322 RGB compliant![/color]
vg-light-rgb-nothing = There's nothing to connect {THE($tool)} to on {THE($fixture)}.
vg-light-rgb-already = This light is already customizable.
vg-light-rgb-insert = You insert {THE($item)} into {THE($fixture)}, allowing multitool customization.
vg-light-rgb-remove = You remove some plastic from {THE($fixture)}.
vg-light-rgb-remove-others = {CAPITALIZE(THE($user))} removes some plastic from {THE($fixture)}.
vg-light-rgb-title = Programmable Lights
vg-light-rgb-color = Colour ({$colors}, or #rrggbb; blank keeps it)
vg-light-rgb-power = Power (at most {$max}; blank keeps it)
vg-light-rgb-range = Range (at most {$max}; blank keeps it)

# vg13 /obj/item/stack/light_w
vg-stack-wired-glass = wired glass sheet
vg-wired-glass-attach = You attach some wires to {THE($glass)}.
vg-wired-glass-not-enough = There is not enough wire in this coil. You need at least two lengths.
