# vg13 hydroponics (seeds.dm, grown.dm).
vg-seed-packet-name = packet of {$seed} {$noun}
vg-seed-packet-desc = It has a picture of {$plant} on the front.
vg-seed-packet-variety = It's tagged as variety [color=#0000cc]#{$uid}.[/color]
vg-seed-packet-yield = Plant Yield: [color=#0000cc]{$yield}[/color]
vg-seed-packet-potency = Plant Potency: [color=#0000cc]{$potency}[/color]
vg-produce-name-bluespace = blue-space {$name}
vg-produce-name-stinging = stinging {$name}
vg-produce-name-slippery = slippery {$name}

# vg13 hydroponics trays (hydro_tray.dm), in vg13's HTML.
vg-tray-overtaken = <span class='info'>The {$tray} has been overtaken by {$plant}</span>.
vg-tray-already-planted = <span class='alert'>{CAPITALIZE(THE($tray))} already has seeds in it!</span>
vg-tray-empty-packet = The packet seems to be empty. You throw it away.
vg-tray-plant = You plant the {$seed} {$noun}.
vg-tray-dig-lid = <span class='warning'>You can't dig soil while the lid is shut.</span>
vg-tray-need-claypot = <span class='warning'>You need an empty clay pot next to you.</span>
vg-tray-sample-nothing = There is nothing to take a sample from in {THE($tray)}.
vg-tray-sample-already = You have already sampled from this plant.
vg-tray-sample-dead = The plant is dead.
vg-tray-sample-port = You carefully pass {THE($tool)} through the tray's access port, and take a sample from the {$plant}.
vg-tray-sample = You take a sample from the {$plant}.
vg-tray-no-weeds = <span class='alert'>This plot is completely devoid of weeds. It doesn't need uprooting.</span>
vg-tray-weeding-others = <span class='alert'>{$user} starts uprooting the weeds.</span>
vg-tray-weeding-self = <span class='alert'>You remove the weeds from {THE($tray)}.</span>
vg-tray-weeding-port = <span class='alert'>You pass the hoe through the access port and remove the weeds from {THE($tray)}.</span>
vg-tray-compost = You use {THE($produce)} as compost for {THE($tray)}.
vg-tray-plant-attacked = <span class='danger'>The {$plant} has been attacked by {$user} with {THE($item)}!</span>
vg-tray-remove-dead-lid = You can't remove the dead plant while the lid is shut.
vg-tray-remove-dead = You remove the dead plant from {THE($tray)}.
vg-tray-harvest-lid = You can't harvest from the plant while the lid is shut.
vg-tray-harvest-fail = <span class='warning'>You fail to harvest anything useful.</span>
vg-tray-harvest = You harvest from the {$plant}.
vg-plant-trait-thorns-prickled = <span class='danger'>You are prickled by the sharp thorns on the {$plant}!</span>
vg-plant-trait-stung-by = <span class='danger'>You are stung by the {$plant}!</span>
vg-plant-ligneous-need-blade = <span class='warning'>The stems on this plant are too tough to cut by hand, you'll need something sharp in one of your hands to harvest it.</span>
vg-tray-verb-lid = Toggle Tray Lid
vg-tray-verb-light = Toggle Light
vg-tray-lid-close = You close the tray's lid.
vg-tray-lid-open = You open the tray's lid.

vg-tray-examine-growing = [color=#0000cc]{$plant}[/color] is growing here.
vg-tray-examine-unhealthy = The plant looks [color=red]unhealthy.[/color]
vg-tray-examine-wilting = The plant looks [color=red]old and wilting.[/color]
vg-tray-examine-dead = {CAPITALIZE(THE($tray))} is full of dead plant matter.
vg-tray-examine-empty = You can grow plants in there. It's full of sensors that will inform you of the plant's well-being
vg-tray-examine-empty-soil = You can grow plants in there.
vg-tray-examine-water = Water: {$level}/100
vg-tray-examine-toxin = Toxin: {$level}/100
vg-tray-examine-nutrient = Nutrient: {$level}/100
vg-tray-examine-blood = [color=red]Blood:[/color] {$level}/100
vg-tray-examine-weeds = {CAPITALIZE(THE($tray))} is [color=red]filled with weeds![/color]
vg-tray-examine-pests = {CAPITALIZE(THE($tray))} is [color=red]filled with tiny worms![/color]
vg-tray-examine-alert-toxin = The tray's [color=red]toxicity level alert[/color] is flashing red.
vg-tray-examine-alert-light = The tray's [color=red]improper light level alert[/color] is blinking.
vg-tray-examine-alert-heat = The tray's [color=red]improper temperature alert[/color] is blinking.
vg-tray-examine-alert-kpa = The tray's [color=red]improper environment pressure alert[/color] is blinking.
vg-tray-examine-alert-gas = The tray's [color=red]improper gas environment alert[/color] is blinking.
vg-tray-examine-sensors = The tray's sensor suite is reporting a light level of {$light} lumens and a temperature of {$temperature}K.

# vg13 hydroponics_mutations.dm.
vg-plant-mutate-generic = <span class='notice'>The {$plant} {$text}</span>
vg-plant-mutate-quivers = quivers!
vg-plant-mutate-wobbles = wobbles!
vg-plant-mutate-shakes = shakes!
vg-plant-mutate-rustles = rustles!
vg-plant-mutate-wriggles = wriggles!
vg-plant-mutate-hungry = shudders hungrily.
vg-plant-mutate-empty-gland = <span class='notice'>The {$plant} grows an empty gland.</span>
vg-plant-mutate-gland-withers = <span class='notice'>A gland on the {$plant} withers and dies.</span>
vg-plant-mutate-gland-grows = <span class='notice'>The {$plant} develops a strange-looking gland.</span>
vg-plant-mutate-products = <span class='notice'>The {$plant} seems to be growing something weird.</span>
vg-plant-mutate-thorny = <span class='notice'>The {$plant} spontaneously develops mean-looking thorns!</span>
vg-plant-mutate-unthorny = <span class='notice'>The {$plant} sheds its thorns away...</span>
vg-plant-mutate-ligneous = <span class='notice'>The {$plant} seems to grow a cover of robust bark.</span>
vg-plant-mutate-unligneous = <span class='notice'>The {$plant}'s bark slowly sheds away...</span>
vg-plant-mutate-stinging = <span class='notice'>The {$plant} sprouts a coat of chemical stingers!</span>
vg-plant-mutate-unstinging = <span class='notice'>The {$plant}'s stingers dry off and break...</span>
vg-plant-mutate-appearance = <span class='notice'>The {$plant} suddenly looks a little different.</span>
vg-plant-mutate-glow = <span class='notice'>The {$plant} begins to glow!</span>
vg-plant-mutate-unglow = <span class='notice'>The {$plant}'s glow dims...</span>
vg-plant-mutate-glow-colour = <span class='notice'>The {$plant}'s glow <font color='{$colour}'>changes colour</font>!</span>
vg-plant-mutate-hematophage = <span class='notice'>The {$plant} shudders thirstily, turning red at the roots!</span>
vg-plant-mutate-unhematophage = <span class='notice'>The {$plant}'s red roots slowly wash their color out...</span>
vg-plant-mutate-spread-creeper = <span class='notice'>The {$plant} shifts in the tray!</span>
vg-plant-mutate-spread-vine = <span class='notice'>The {$plant} spasms visibly, violently thrashing in the tray!</span>
vg-plant-mutate-spread-none = <span class='notice'>The {$plant} recedes into the tray.</span>
vg-plant-mutate-harvest-repeat = <span class='notice'>The {$plant} roots deep and sprouts new stalks!</span>
vg-plant-mutate-harvest-once = <span class='notice'>The {$plant} wilts away some of its roots.</span>
vg-plant-mutate-teleporting = <span class='notice'>The {$plant} wobbles unstably, glowing blue for a moment!</span>
vg-plant-mutate-unteleporting = <span class='notice'>The {$plant} slowly becomes spatial-temporally stable again.</span>
vg-plant-mutate-species = <span class='alert'>The</span> <span class='italics,alert'>{$previous}</span> <span class='alert'>{$plural} suddenly mutated into</span> <span class='italics,alert'>{$plant}!</span>

## vg13 plant analyzer (Content.Server/_VG/Botany/Hydroponics/VgPlantAnalyzerSystem.cs)
vg-plant-analyzer-window = Plant analyzer
vg-plant-analyzer-print-verb = Print Plant Report
vg-plant-analyzer-nothing = {CAPITALIZE(THE($analyzer))} can tell you nothing about {THE($target)}.
vg-plant-analyzer-scan = {CAPITALIZE(THE($user))} runs the scanner over {THE($target)}.
vg-plant-analyzer-no-data = No plant scan data in memory.
vg-plant-analyzer-nothing-to-print = There is no plant scan data to print.
vg-plant-analyzer-not-ready = {CAPITALIZE(THE($analyzer))} is not yet ready to print again.
vg-plant-analyzer-printed = {CAPITALIZE(THE($analyzer))} spits out a piece of paper.
vg-plant-analyzer-title = Plant data for {$title}
vg-plant-analyzer-general = General Data
vg-plant-analyzer-endurance = Endurance
vg-plant-analyzer-yield = Yield
vg-plant-analyzer-lifespan = Lifespan
vg-plant-analyzer-maturation = Maturation time
vg-plant-analyzer-production = Production time
vg-plant-analyzer-potency = Potency
vg-plant-analyzer-reagent-data = Reagent Data
vg-plant-analyzer-will-produce = This plant will produce:
vg-plant-analyzer-contains = This sample contains:
vg-plant-analyzer-units = {$units} {$units ->
    [one] unit
   *[other] units
}
vg-plant-analyzer-other = Other Data
vg-plant-analyzer-repeat = This plant can be harvested repeatedly.
vg-plant-analyzer-auto-harvest = This plant harvests itself when ready.
vg-plant-analyzer-mutable = This plant is highly mutable.
vg-plant-analyzer-immutable = This plant does not possess genetics that are alterable.
vg-plant-analyzer-mutants = It exhibits a high degree of potential subspecies mutations.
vg-plant-analyzer-products = The mature plant will produce {$count ->
    [one] fruit
   *[other] {$count} varieties of fruit
}.
vg-plant-analyzer-no-nutrients = It does not require nutrients to subsist.
vg-plant-analyzer-nutrients = It consumes {$amount} {$amount ->
    [1] unit
   *[other] units
} of nutrient per cycle.
vg-plant-analyzer-no-fluids = It does not require any fluids to subsist.
vg-plant-analyzer-water = It requires {$amount} {$amount ->
    [1] unit
   *[other] units
} of water per cycle.
vg-plant-analyzer-toxins = It requires {$amount} {$amount ->
    [1] unit
   *[other] units
} of toxins per cycle.
vg-plant-analyzer-both = It requires {$amount} units of both water and toxins per cycle.
vg-plant-analyzer-heat = It thrives in a temperature of {$ideal} Kelvin and can tolerate deviations of up to {$tolerance} Kelvin.
vg-plant-analyzer-pressure = It can tolerate pressures between {$low} and {$high} kPa.
vg-plant-analyzer-light = It thrives in a light level of {$ideal} lumens, and can tolerate a deviation of up to {$tolerance} lumens from it.
vg-plant-analyzer-affinity-low = It has a toxin affinity of {$affinity} and will get damaged if exposed to them.
vg-plant-analyzer-affinity-high = It has a toxin affinity of {$affinity} and will require toxins as a fluid, getting damaged if exposed to water.
vg-plant-analyzer-affinity-mid = It has a toxin affinity of {$affinity} and requires both water and toxins, being able somewhat to tolerate either.
vg-plant-analyzer-pests-low = It has a pest tolerance of {$tolerance}. It is highly sensitive to them.
vg-plant-analyzer-pests-high = It has a pest tolerance of {$tolerance}. It is remarkably resistant to them.
vg-plant-analyzer-pests-mid = It has a pest tolerance of {$tolerance}. It is average.
vg-plant-analyzer-weeds-low = It has a weed tolerance of {$tolerance}. It is highly sensitive to them.
vg-plant-analyzer-weeds-high = It has a weed tolerance of {$tolerance}. It is remarkably resistant to them.
vg-plant-analyzer-weeds-mid = It has a weed tolerance of {$tolerance}. It is average.
vg-plant-analyzer-consume-gas = It will consume {$moles} moles of {$gas} from the environment per cycle.
vg-plant-analyzer-gas-absorb = It will absorb the consumed gases, slowly gaining potency as it does.<br>Its produce can also absorb the consumed gases and will slowly turn them into reagents.
vg-plant-analyzer-exude-gas = It will exude {$moles} moles of {$gas} into the environment per cycle.
vg-plant-analyzer-creep = It is capable of growing beyond the confines of a tray.
vg-plant-analyzer-vine = It is a robust and vigorous vine that will spread rapidly.
vg-plant-analyzer-hematophage = It is a highly specialized hematophage that will only draw nutrients from blood.
vg-plant-analyzer-omnivorous = It is omnivorous and will eat tray pests and weeds for sustenance.
vg-plant-analyzer-carnivorous = It is carnivorous and poses a significant threat to living things around it.
vg-plant-analyzer-alter-temp = It will gradually alter the local room temperature to match its ideal habitat.
vg-plant-analyzer-ligneous = It is a ligneous plant with strong and robust stems.
vg-plant-analyzer-thorny = It possesses a cover of sharp thorns.
vg-plant-analyzer-stinging = It possesses a cover of fine stingers capable of releasing chemicals on touch.
vg-plant-analyzer-teleporting = It possesses a high degree of temporal/spatial instability and may cause spontaneous bluespace disruptions.
vg-plant-analyzer-juicy = Its fruit is soft-skinned and abundantly juicy.
vg-plant-analyzer-very-juicy = Its fruit is excessively soft and juicy.
vg-plant-analyzer-biolum = It is bio-luminescent.
vg-plant-analyzer-biolum-white = It is bio-luminescent and glows pure white.
vg-plant-analyzer-biolum-colour = It is <font color='{$colour}'>bio-luminescent</font>.

## The analyzer's window (Content.Client/_VG/Botany/Hydroponics/VgPlantAnalyzerWindow.xaml)
vg-plant-analyzer-ui-print = Print report
vg-plant-analyzer-ui-clear = Clear
vg-plant-analyzer-ui-variety = variety #{$uid}
vg-plant-analyzer-ui-genes = Genes
vg-plant-analyzer-ui-traits = Traits
vg-plant-analyzer-ui-tray = Tray
vg-plant-analyzer-ui-needs = Needs and tolerances
vg-plant-analyzer-ui-consumes = Consumes per cycle
vg-plant-analyzer-ui-exudes = Exudes per cycle
vg-plant-analyzer-ui-gas-absorb = Absorbs them, gaining potency; its produce turns them into reagents.
vg-plant-analyzer-ui-produces = Grows (at this potency)
vg-plant-analyzer-ui-contains = This sample contains
vg-plant-analyzer-ui-in-tray = Poured in the tray
vg-plant-analyzer-ui-none = None
vg-plant-analyzer-ui-health = Health
vg-plant-analyzer-ui-growth = Growth
vg-plant-analyzer-ui-dead = Dead
vg-plant-analyzer-ui-ready = Ready to harvest
vg-plant-analyzer-ui-age = Age {$age} of {$maturation} to mature
vg-plant-analyzer-ui-water = Water
vg-plant-analyzer-ui-blood = Blood
vg-plant-analyzer-ui-toxins = Toxins
vg-plant-analyzer-ui-water-toxins = Water and toxins
vg-plant-analyzer-ui-fluid = Fluids
vg-plant-analyzer-ui-nutrients = Nutrients
vg-plant-analyzer-ui-pests = Pests
vg-plant-analyzer-ui-weeds = Weeds
vg-plant-analyzer-ui-tolerates = tolerates {$amount}
vg-plant-analyzer-ui-warn-light = Improper light level
vg-plant-analyzer-ui-warn-heat = Improper temperature
vg-plant-analyzer-ui-warn-pressure = Improper environment pressure
vg-plant-analyzer-ui-warn-gas = Improper gas environment
vg-plant-analyzer-ui-temperature = Temperature
vg-plant-analyzer-ui-pressure = Pressure
vg-plant-analyzer-ui-light = Light
vg-plant-analyzer-ui-ideal = {$ideal} {$unit} ± {$tolerance}
vg-plant-analyzer-ui-range = {$low} to {$high} {$unit}
vg-plant-analyzer-ui-per-cycle = {$amount} u per cycle
vg-plant-analyzer-ui-not-needed = Not needed
vg-plant-analyzer-ui-affinity = Toxin affinity
vg-plant-analyzer-ui-affinity-low = {$affinity}: drinks water, hurt by toxins
vg-plant-analyzer-ui-affinity-mid = {$affinity}: drinks both
vg-plant-analyzer-ui-affinity-high = {$affinity}: drinks toxins, hurt by water
vg-plant-analyzer-ui-pest-tolerance = Pest tolerance
vg-plant-analyzer-ui-weed-tolerance = Weed tolerance
vg-plant-analyzer-ui-sensitivity-low = {$tolerance}: sensitive
vg-plant-analyzer-ui-sensitivity-mid = {$tolerance}: average
vg-plant-analyzer-ui-sensitivity-high = {$tolerance}: resistant
vg-plant-analyzer-tag-perennial = Perennial
vg-plant-analyzer-tag-auto-harvest = Self-harvesting
vg-plant-analyzer-tag-mutable = Highly mutable
vg-plant-analyzer-tag-immutable = Immutable
vg-plant-analyzer-tag-subspecies = Subspecies
vg-plant-analyzer-tag-varieties = Several fruits
vg-plant-analyzer-tag-creeper = Creeper
vg-plant-analyzer-tag-vine = Spreading vine
vg-plant-analyzer-tag-hematophage = Hematophage
vg-plant-analyzer-tag-omnivorous = Omnivorous
vg-plant-analyzer-tag-carnivorous = Carnivorous
vg-plant-analyzer-tag-alters-temp = Alters heat
vg-plant-analyzer-tag-ligneous = Ligneous
vg-plant-analyzer-tag-thorny = Thorny
vg-plant-analyzer-tag-stinging = Stinging
vg-plant-analyzer-tag-teleporting = Bluespace
vg-plant-analyzer-tag-juicy = Juicy
vg-plant-analyzer-tag-very-juicy = Very juicy
vg-plant-analyzer-tag-glows = Bioluminescent

## Soil, plastic trays and clay pots (soil.dm, hydro_tools.dm, flora.dm)
vg-tray-soil-clear = You clear up {THE($tray)}!
vg-tray-plastic-deconstruct = You deconstruct {THE($tray)}!
vg-tray-claypot-hint = <span class='warning'>You must place the pot on the ground and use a spade on {THE($tray)} to make a transplant.</span>
vg-tray-claypot-busy = <span class='warning'>You must finish transplanting your current plant before starting another.</span>
vg-tray-transplant-others = <span class='notice'>{CAPITALIZE(THE($user))} transplants the {$plant} into {THE($pot)}.</span>
vg-tray-transplant-self = <span class='notice'>You transplant the {$plant} into {THE($pot)}.</span>
vg-potted-plant-name = potted {$plant}
vg-potted-examine = <span class='info'>You can see {$plant} planted in it.</span>
vg-potted-already = <span class='warning'>There is already a plant in {THE($pot)}</span>
vg-potted-dig-start = <span class='notice'>You start removing the {$plant} from {THE($pot)}.</span>
vg-potted-dig-others = <span class='notice'>{CAPITALIZE(THE($user))} removes the {$plant} from {THE($pot)}.</span>
vg-potted-dig-self = <span class='notice'>You remove the {$plant} from {THE($pot)}.</span>
vg-claypot-transplant-hint = <span class='warning'>You have to transplant the plant into the pot directly from the hydroponic tray, using a spade.</span>
vg-claypot-nothing = <span class='warning'>There is no plant to remove in {THE($pot)}.</span>
vg-claypot-smashed = <span class='warning'>{CAPITALIZE(THE($pot))} has been smashed.</span>
vg-stack-sandstone = sandstone brick
