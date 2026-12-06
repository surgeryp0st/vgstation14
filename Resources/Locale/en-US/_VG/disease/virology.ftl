# vg13 virology (code/modules/virus2): growth dishes, the incubator, centrifuge, analyser and immunity scanner.

reagent-name-vg-vaccine = vaccine
reagent-desc-vg-vaccine = A subunit vaccine. Introduces antigens without pathogenic particles to the body, allowing the immune system to produce enough antibodies to prevent any current or future infection.

vg-virology-unknown = Unknown {$form}
vg-virology-dish = growth dish
vg-virology-dish-named = growth dish ({$name})
vg-virology-dish-smashed = <span class='danger'>The virus dish is smashed to bits!</span>
vg-virology-dish-shatters = <span class='danger'>The virus dish shatters on impact!</span>
vg-virology-dish-disinfected = [color=#0000cc]This one appears to have been disinfected.[/color]
vg-virology-dish-lid-open = [color=#0000cc]Its lid is open![/color]
vg-virology-dish-lid-closed = [color=#0000cc]Its lid is closed![/color]
vg-virology-dish-sticker = [color=#0000cc]There is a sticker with some printed information on it.[/color]
vg-virology-dish-read = Read sticker

vg-virology-ping = <span class='notice'>{CAPITALIZE(THE($machine))} pings.</span>
vg-virology-beep = <span class='notice'>{CAPITALIZE(THE($machine))} beeps.</span>
vg-virology-buzz = <span class='notice'>{CAPITALIZE(THE($machine))} buzzes.</span>
vg-virology-unpowered = <span class='notice'>Deprived of power, {THE($machine)} is unresponsive.</span>
vg-virology-add-others = <span class='notice'>{CAPITALIZE(THE($user))} adds {THE($item)} to {THE($machine)}.</span>
vg-virology-add-self = <span class='notice'>You add {THE($item)} to {THE($machine)}.</span>
vg-virology-insert-others = <span class='notice'>{CAPITALIZE(THE($user))} inserts {THE($item)} in {THE($machine)}.</span>
vg-virology-insert-self = <span class='notice'>You insert {THE($item)} in {THE($machine)}.</span>

vg-virology-panel-power = Power Status:
vg-virology-panel-on = On
vg-virology-panel-off = Off
vg-virology-panel-controls = Controls
vg-virology-panel-insert = Insert
vg-virology-panel-eject = Eject
vg-virology-panel-cancel = Cancel
vg-virology-panel-empty = empty

vg-virology-incubator-title = Pathogenic Incubator
vg-virology-incubator-dishes = Dishes
vg-virology-incubator-name = Dish name
vg-virology-incubator-growth = Growth
vg-virology-incubator-reagents = Reagents
vg-virology-incubator-major = Major mutations
vg-virology-incubator-minor = Minor mutations
vg-virology-incubator-flush = Flush ({$volume}u)
vg-virology-incubator-focus-label = Focus on stage:
vg-virology-incubator-full = <span class='warning'>There is no more room inside {THE($machine)}. Remove a dish first.</span>
vg-virology-incubator-lid = <span class='warning'>You must open the dish's lid before it can be put inside the incubator. Be sure to wear proper protection first (at least a sterile mask and latex gloves).</span>
vg-virology-incubator-occupied = <span class='warning'>This slot is already occupied. Remove the dish first.</span>
vg-virology-incubator-focus-off = <span class='notice'>The effect focusing is now turned off.</span>
vg-virology-incubator-focus = <span class='notice'>{CAPITALIZE(THE($machine))} will now focus on stage {$stage}.</span>

vg-virology-centrifuge-title = Isolation Centrifuge
vg-virology-centrifuge-vials = Vials
vg-virology-centrifuge-status = Status
vg-virology-centrifuge-locked = <span class='warning'>You cannot add or remove vials while the centrifuge is active. Turn it Off first.</span>
vg-virology-centrifuge-full = <span class='warning'>There is no room for more vials.</span>
vg-virology-centrifuge-no-vial = <span class='warning'>You're not holding a vial!</span>
vg-virology-centrifuge-occupied = <span class='warning'>There is already a vial in that slot.</span>
vg-virology-centrifuge-poor-immunity = <span class='warning'>Impossible to acquire antibodies from this blood sample. It seems that it came from a donor with a poor immune system, either due to recent cloning or a radium overload.</span>
vg-virology-centrifuge-too-low = <span class='warning'>Impossible to create a vaccine from this blood sample. Antibody levels too low. Minimal level = 30%. The higher the concentration, the faster the vaccine is synthesized.</span>
vg-virology-centrifuge-hint = <span class='warning'>The time it takes to synthesize a vaccine can be drastically reduced if the blood sample is taken from a subject with higher antibody concentration. Try using spaceacillin to raise it to at least 50% before taking a sample.</span>
vg-virology-centrifuge-prints = {CAPITALIZE(THE($machine))} prints a growth dish.
vg-virology-centrifuge-isolating = isolating ({$target})
vg-virology-centrifuge-synthesizing = synthesizing vaccine ({$target})
vg-virology-centrifuge-no-blood = no blood detected
vg-virology-centrifuge-vaccine = vaccine ({$antigens})
vg-virology-centrifuge-blood-pathogen = blood (pathogen detected)
vg-virology-centrifuge-blood-clean = blood (no pathogen detected)
vg-virology-centrifuge-isolate = Isolate {$name}
vg-virology-centrifuge-vaccine-low = Vaccine (antibody density too low)
vg-virology-centrifuge-vaccine-button = Vaccine: {$antigen} (Expected Duration: {$duration})
vg-virology-centrifuge-seconds = {$n} seconds
vg-virology-centrifuge-minutes = {$n} minutes
vg-virology-centrifuge-one-minute = one minute
vg-virology-centrifuge-unbalanced = WARNING: Load severely unbalanced. Throttling performance for safety.
vg-virology-centrifuge-lock = Vial Chamber Lock:
vg-virology-centrifuge-secured = Secured
vg-virology-centrifuge-unlocked = Unlocked
vg-virology-centrifuge-power-usage = Power Usage:
vg-virology-centrifuge-high = High
vg-virology-centrifuge-low = Low
vg-virology-centrifuge-rpm = Current RPM:
vg-virology-centrifuge-warnings = Do not operate without appropriate training.
    Operating with imbalanced loads for long durations of time can result in wear of centrifuge mechanism.
    Do not attempt to bypass centrifuge chamber locking mechanism while device is active.
    Do not activate device if centrifuge chamber locking mechanism fails to engage.

vg-virology-analyser-busy = <span class='warning'>{CAPITALIZE(THE($user))} is currently busy using this analyzer.</span>
vg-virology-analyser-has-dish = <span class='warning'>There is already a dish in there. Alt+Click or perform the analysis to retrieve it first.</span>
vg-virology-analyser-lid = <span class='warning'>You must open the dish's lid before it can be analysed. Be sure to wear proper protection first (at least a sterile mask and latex gloves).</span>
vg-virology-analyser-empty = <span class='notice'>Place an open growth dish first to analyse its pathogen.</span>
vg-virology-analyser-insufficient = Pathogen growth insufficient. Minimal required growth: {$growth}%.
vg-virology-analyser-hint-food = <span class='notice'>Add some virus food to the dish and incubate.</span>
vg-virology-analyser-hint-parts = <span class='notice'>Replacing the machine's scanning modules with better parts will lower the growth requirement.</span>
vg-virology-analyser-added = Added new pathogen to database.
vg-virology-analyser-eject = Eject dish
vg-virology-analyser-print = Print last analysis
vg-virology-analyser-prints = {CAPITALIZE(THE($machine))} prints a sheet of paper.

vg-virology-scanner-sterility = <span class='{$class}'>Scanning {THE($item)}...sterility level = {$sterility}%</span>
vg-virology-scanner-dish-open = <span class='danger'>However, since its lid has been openned, unprotected contact with the dish can result in infection.</span>

vg-virology-splicer-title = disease splicer
vg-virology-splicer-has-dish = <span class='warning'>A virus containment dish is already inside {THE($machine)}.</span>
vg-virology-splicer-swipe-others = <span class='notice'>{CAPITALIZE(THE($user))} swipes {THE($disk)} against {THE($machine)}.</span>
vg-virology-splicer-swipe-self = <span class='notice'>You swipe {THE($disk)} against {THE($machine)}, copying the data into the machine's buffer.</span>
vg-virology-splicer-updated = Updated pathogen database with new spliced entry.
vg-virology-splicer-memory = {$name} (Stage {$stage})
vg-virology-splicer-unknown-strand = Unknown DNA strand
vg-virology-splicer-splicing = Splicing
vg-virology-splicer-splicing-wait = Please wait until the splicing is complete.
vg-virology-splicer-scanning = Scanning
vg-virology-splicer-scanning-wait = Please wait until the scan is complete.
vg-virology-splicer-burning = Burning
vg-virology-splicer-burning-wait = Please wait until the data is written to disk.
vg-virology-splicer-buffer = Buffer
vg-virology-splicer-contents = Contents:
vg-virology-splicer-erase = Erase
vg-virology-splicer-burn = Save to data storage disk
vg-virology-splicer-splice = Splice into containment dish
vg-virology-splicer-dish-heading = Containment dish
vg-virology-splicer-dish = Dish:
vg-virology-splicer-error = Error:
vg-virology-splicer-error-no-dish = No dish inserted.
vg-virology-splicer-error-no-virus = No virus found in the containment dish.
vg-virology-splicer-error-not-analysed = The containment dish has no analysis data. It has to be analysed before the pathogen's genes can be manipulated.
vg-virology-splicer-error-growth = Dish growth insufficient for gene manipulation. Incubate the dish with some virus food until reaching at least 50% growth.
vg-virology-splicer-choose = Choose a symptom to isolate its gene data. This will destroy the dish, so be sure to have a backup.
vg-virology-splicer-stage = Stage {$stage}:
vg-virology-splicer-extract = Extract {$name}

vg-virology-disk-named = {$name} GNA disk (Stage: {$stage})
vg-virology-disk-unknown = unknown GNA disk (Stage: {$stage})
vg-virology-disk-strength = [color=#0000cc]Strength: {$value}[/color]
vg-virology-disk-occurrence = [color=#0000cc]Occurrence: {$value}[/color]
