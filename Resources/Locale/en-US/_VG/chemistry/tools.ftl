## vg13 thermometer.dm
vg-thermometer-measure = You measure the temperature of {THE($target)} with the thermometer.
vg-thermometer-reads = The temperature reads: {$reading}
vg-thermometer-last = Last recorded temperature: {$reading}
vg-thermometer-reading = {$c} °C
vg-thermometer-reading-electronic = {$c} °C | {$k}K
vg-thermometer-start-mouth = {CAPITALIZE(THE($user))} starts taking {THE($target)}'s temperature.
vg-thermometer-start-mouth-self = You start taking the temperature of {THE($target)}.
vg-thermometer-smash = {CAPITALIZE(THE($user))} smashes {THE($item)} over {THE($target)}'s head!
vg-thermometer-smash-self = You smash {THE($item)} over {THE($target)}'s head.

## vg13 mortar.dm
vg-mortar-already-full = There's already something inside!
vg-mortar-cannot-grind = You can't grind that!
vg-mortar-placed = You place {THE($item)} in {THE($mortar)}.
vg-mortar-take-out = Take out
vg-mortar-nothing = There is nothing to be crushed.
vg-mortar-no-space = There is no more space inside!
vg-mortar-juice = You smash the contents into juice!
vg-mortar-dust = You grind the contents into dust!
vg-mortar-nothingness = You smash the contents into nothingness.
vg-mortar-examine-full = It has an unground {$item} inside.
vg-mortar-examine-empty = It has nothing to be crushed.

## vg13 electrolyzer.dm
vg-electrolyzer-examine = It holds {$count} {$count ->
    [one] container
   *[other] containers
}.
vg-electrolyzer-removed = You remove the containers from the electrolyzer.
vg-electrolyzer-has-beakers = The electrolyzer contains beakers!
vg-electrolyzer-disassemble = You disassemble the electrolyzer.
vg-electrolyzer-too-big = {CAPITALIZE(THE($item))} is too big to fit.
vg-electrolyzer-too-complex = That mixture is too complex!
vg-electrolyzer-full = The grenade can not hold more containers.
vg-electrolyzer-need-pair = The electrolyzer requires one active beaker and one empty beaker!
vg-electrolyzer-added-active = You add {THE($item)} to the electrolyzer as the active container.
vg-electrolyzer-added-empty = You add {THE($item)} to the electrolyzer as the empty container.
vg-electrolyzer-need-both = There must be both an empty and active beaker.
vg-electrolyzer-no-reaction = The system didn't react...
vg-electrolyzer-electrolyzes = The system electrolyzes!

## vg13 centrifuge.dm
vg-centrifuge-examine = It contains {$count} empty containers{$active ->
    [true] {" "}and an active container!
   *[false] .
}
vg-centrifuge-pried = You pry out the rods, destroying the filter.
vg-centrifuge-added-passive = You add a passive container. It now contains {$count}.
vg-centrifuge-added-active = You insert an active container.
vg-centrifuge-has-active = There is already an active container.
vg-centrifuge-removed = You remove everything from the centrifuge.
vg-centrifuge-nothing = There is nothing to eject!
vg-centrifuge-flush-verb = Flush
vg-centrifuge-needs-containers = {CAPITALIZE(THE($centrifuge))} needs an active container and multiple passive containers to work.
vg-centrifuge-groans = {CAPITALIZE(THE($centrifuge))} groans as it spits out containers.
vg-centrifuge-drain = With no remaining containers, the rest of the concoction swirls down the drain...
vg-centrifuge-plops = The now-empty active container plops out.

reagent-name-vg-silica = silica
reagent-desc-vg-silica = Fine particles of silicon dioxide, often found as a component of rock.
reagent-name-vg-ethylcyanoacrylate = ethyl cyanoacrylate
reagent-desc-vg-ethylcyanoacrylate = An esther of low viscosity used as an intermediate component of glue production.
reagent-name-vg-luminol = luminol
reagent-desc-vg-luminol = A chemical that exhibits chemiluminescence in the presence of blood due to the iron and copper in the hemoglobin.
reagent-name-vg-nitroglycerin = nitroglycerin
reagent-desc-vg-nitroglycerin = Nitroglycerin is a heavy, colorless, oily, explosive liquid obtained by nitrating glycerol.
vg-reagent-nitroglycerin-headache = You feel a throbbing pain in your head
vg-reagent-explosion-small = The solution violently explodes.
vg-reagent-explosion-knockdown = The explosion knocks you down.

## vg13 /datum/reagents get_examine() (Content.Shared/_VG/Chemistry/SharedSolutionContainerSystem.VG.cs)
vg-solution-examine-contains = It contains:
vg-solution-examine-reagent = [color=#0000CC]{$amount} units of {$name}[/color]
vg-solution-examine-nothing = It contains [color=#0000CC]nothing[/color].
