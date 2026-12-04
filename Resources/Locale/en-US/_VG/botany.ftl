## /vg/station13 botany port (Content.Shared/_VG/Botany)

# Plant traits: state lines (plant examine / analyzer) and names (seed storage notes)
vg-plant-trait-thorny-state = It is covered in sharp thorns.
vg-plant-trait-thorny-name = thorny
vg-plant-trait-stinging-state = It is covered in tiny stingers.
vg-plant-trait-stinging-name = stinging
vg-plant-trait-juicy-state = Its fruit is excessively juicy.
vg-plant-trait-juicy-name = juicy
vg-plant-trait-teleporting-state = Its fruit seems spatially unstable.
vg-plant-trait-teleporting-name = teleporting
vg-plant-trait-bioluminescent-state = It is bioluminescent.
vg-plant-trait-bioluminescent-name = bioluminescent
vg-plant-trait-noreact-state = Its chemicals are stabilised and do not react.
vg-plant-trait-noreact-name = stable chemicals

# Trait effects
vg-plant-trait-thorny-harvest = You are prickled by the sharp thorns on {THE($plant)}! You need gloves to harvest it.
vg-plant-trait-thorny-pickup = You are prickled by the sharp thorns on {THE($plant)}!
vg-plant-trait-stinging-stung = You are stung by {THE($plant)}!

# Produce examine
vg-produce-examine-stinging = [color=red]It's covered in tiny stingers.[/color]
vg-produce-examine-thorny = [color=red]It's covered in sharp thorns.[/color]
vg-produce-examine-juicy = It looks ripe and excessively juicy.
vg-produce-examine-teleporting = It seems to be spatially unstable.
vg-produce-splat = {CAPITALIZE(THE($produce))} has been squashed.
vg-produce-teleport-splat = {CAPITALIZE(THE($produce))} splatters, causing a distortion in space-time!

# Seed storage
vg-seed-storage-empty = No seeds in storage!
vg-seed-storage-unpowered = {CAPITALIZE(THE($machine))} has no power.
vg-seed-storage-bag-emptied = You put the seeds into {THE($machine)}.
vg-seed-storage-bag-no-seeds = There are no seeds in the bag.
vg-seed-storage-brim = You fill {THE($machine)} to the brim.
vg-seed-storage-full = {CAPITALIZE(THE($machine))} is full.
vg-seed-storage-added = You add {THE($item)} to {THE($machine)}.
vg-seed-storage-extracted = You extract some seeds from {THE($item)}.
vg-seed-note-lum = LUM
vg-seed-note-lum-desc = This plant is bioluminescent.
vg-seed-note-creep = CREEP
vg-seed-note-creep-desc = This plant is capable of growing beyond the confines of a tray.
vg-seed-note-vine = VINE
vg-seed-note-vine-desc = This plant is a robust and vigorous vine that will spread rapidly.
vg-seed-note-vora = VORA
vg-seed-note-vora-desc = This plant is voracious and will eat tray pests and weeds for sustenance.
vg-seed-note-carn = CARN
vg-seed-note-carn-desc = This plant is carnivorous and poses a significant threat to living things around it.
vg-seed-note-splat = SPLAT
vg-seed-note-splat-desc = This plant's fruit is soft-skinned and abundantly juicy.
vg-seed-note-slip = SLIP
vg-seed-note-slip-desc = This plant's fruit is excessively soft and juicy.
vg-seed-note-nomut = NOMUT
vg-seed-note-nomut-desc = This plant does not possess genetics that are alterable.
vg-seed-note-blood = BLOOD
vg-seed-note-blood-desc = This plant is a highly specialized hematophage that will only draw nutrients from blood.
vg-seed-note-temp = TEMP
vg-seed-note-temp-desc = This plant will gradually alter the local room temperature to match its ideal habitat.
vg-seed-note-cgas = CGAS
vg-seed-note-cgas-desc = This plant will consume gas from the environment.
vg-seed-note-absor = ABSOR
vg-seed-note-absor-desc = This plant will convert consumed gas to reagents.
vg-seed-note-egas = EGAS
vg-seed-note-egas-desc = This plant will exude gas into the environment.
vg-seed-note-thorn = THORN
vg-seed-note-thorn-desc = This plant possesses a cover of sharp thorns.
vg-seed-note-sting = STING
vg-seed-note-sting-desc = This plant possesses a cover of fine stingers capable of releasing chemicals on touch.
vg-seed-note-wood = WOOD
vg-seed-note-wood-desc = This is a ligneous plant with strong and robust stems.
vg-seed-note-tele = TELE
vg-seed-note-tele-desc = This plant possesses a high degree of temporal/spatial instability and may cause spontaneous bluespace disruptions.
vg-seed-note-htox = HTOX
vg-seed-note-htox-desc = This plant can only survive in extremely toxic environments.
vg-seed-note-tox = TOX
vg-seed-note-tox-desc = This plant requires a balanced toxin and water environment.
vg-seed-storage-sort-tooltip = Click to sort by this column. Click again to reverse.
vg-seed-storage-column-name = Name
vg-seed-storage-column-lifespan = Lifespan
vg-seed-storage-column-endurance = Endurance
vg-seed-storage-column-maturation = Maturation
vg-seed-storage-column-production = Production
vg-seed-storage-column-yield = Yield
vg-seed-storage-column-potency = Potency
vg-seed-storage-column-stock = Stock
vg-seed-storage-column-notes = Notes
vg-seed-storage-column-dispense = Dispense
vg-seed-storage-dispense-all = All
vg-seed-storage-dump-verb = Empty into {THE($machine)}

# Reagent grinder (Content.Shared/_VG/Kitchen)
vg-grinder-dump-verb = Empty into {THE($machine)}
vg-grinder-dump-full = {CAPITALIZE(THE($machine))} is full.
vg-seed-storage-column-name-short = Name
vg-seed-storage-column-lifespan-short = Life
vg-seed-storage-column-endurance-short = End.
vg-seed-storage-column-maturation-short = Mat.
vg-seed-storage-column-production-short = Prod.
vg-seed-storage-column-yield-short = Yield
vg-seed-storage-column-potency-short = Pot.
vg-seed-storage-column-stock-short = Stock

# /vg/ hydroponics chemicals (Resources/Prototypes/_VG/Reagents/botany.yml)
reagent-name-vg-ammonium-nitrate = ammonium nitrate
reagent-desc-vg-ammonium-nitrate = A nitrogen-rich fertilizer. Works on plants much like diethylamine.
reagent-name-vg-insecticide = insecticide
reagent-desc-vg-insecticide = A broad pesticide that clears pests out of hydroponics trays. Do not ingest!
reagent-name-vg-metastable-mutagen = metastable mutagen
reagent-desc-vg-metastable-mutagen = A modified variant of unstable mutagen that causes controlled mutations in plants: only their chemicals change.

# Hydroponics tray (Content.Server/_VG/Botany/Hydroponics/VgHydroTraySystem)
vg-tray-verb-label = Set tray label
vg-tray-tank-slot = Gas tank
vg-tray-label-title = Hydroponics tray label
vg-tray-label-prompt = What should the tray's label say? Leave it empty to remove the label.
reagent-name-vg-hyperzine = hyperzine
reagent-desc-vg-hyperzine = A highly effective, long-lasting muscle stimulant. Makes plants mutate their metabolism.
reagent-name-vg-cocaine = cocaine
reagent-desc-vg-cocaine = A powerful nervous system stimulant. Works like hyperzine, plants included.
reagent-name-vg-creatine = creatine
reagent-desc-vg-creatine = A muscle-building supplement. Makes plants mutate how they develop.
reagent-name-vg-opium = opium
reagent-desc-vg-opium = An exceptional natural analgesic. Like bicaridine, it makes plants mutate their environmental tolerances.
reagent-name-vg-tannic-acid = tannic acid
reagent-desc-vg-tannic-acid = A natural burn remedy. Like kelotane, it makes plants mutate their hardiness.
vg-grinder-cannot-refine = Cannot refine into a reagent.
vg-grinder-too-full = {CAPITALIZE(THE($machine))} is too full for {THE($item)}.

vg-vending-category-seeds = Seeds
