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
vg-seed-storage-bag-emptied = You empty {$count} {$count ->
    [one] item
   *[other] items
} into {THE($machine)}.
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

# Hydroponics tray (Content.Shared/_VG/Botany/Trays)
vg-tray-verb-close-lid = Close lid
vg-tray-verb-open-lid = Open lid
vg-tray-verb-light-on = Turn grow light on
vg-tray-verb-light-off = Turn grow light off
vg-tray-verb-label = Set tray label
vg-tray-tank-slot = Gas tank
vg-tray-lid-closed = You close {THE($tray)}'s lid, sealing the plant in.
vg-tray-lid-opened = You open {THE($tray)}'s lid.
vg-tray-lid-in-the-way = {CAPITALIZE(THE($tray))}'s lid is closed.
vg-tray-examine-lid-closed = Its lid is [color=cyan]closed[/color]; the plant is sealed in its own air.
vg-tray-examine-light-on = Its grow light is [color=yellow]on[/color].
vg-tray-examine-tank = It has {THE($tank)} connected to it.
vg-tray-bagged-produce = You put {$count} {$count ->
    [one] item
   *[other] items
} of produce into {THE($bag)}.
vg-tray-label-title = Hydroponics tray label
vg-tray-label-prompt = What should the tray's label say? Leave it empty to remove the label.
reagent-name-vg-hyperzine = hyperzine
reagent-desc-vg-hyperzine = A highly effective, long-lasting muscle stimulant. Makes plants mutate their metabolism.
reagent-name-vg-cocaine = cocaine
reagent-desc-vg-cocaine = A powerful nervous system stimulant. Works like hyperzine, plants included.
reagent-name-vg-creatine = creatine
reagent-desc-vg-creatine = A muscle-building supplement. Makes plants mutate how they develop.
reagent-name-vg-clonexadone = clonexadone
reagent-desc-vg-clonexadone = A cryogenic compound that rejuvenates plants, making them younger, and can mutate their hardiness.
reagent-name-vg-opium = opium
reagent-desc-vg-opium = An exceptional natural analgesic. Like bicaridine, it makes plants mutate their environmental tolerances.
reagent-name-vg-tannic-acid = tannic acid
reagent-desc-vg-tannic-acid = A natural burn remedy. Like kelotane, it makes plants mutate their hardiness.
