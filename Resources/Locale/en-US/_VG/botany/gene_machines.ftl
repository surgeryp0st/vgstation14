## vg13 seed_machines.dm: the lysis-isolation centrifuge, bioballistic delivery system and flora data disks

vg-gene-phytochemistry = phytochemistry
vg-gene-morphology = morphology
vg-gene-bioluminescence = bioluminescence
vg-gene-ecology = ecology
vg-gene-ecophysiology = ecophysiology
vg-gene-metabolism = metabolism
vg-gene-development = development
vg-gene-xenophysiology = xenophysiology

vg-gene-machine-seed-loaded = There is already a seed loaded.
vg-gene-machine-seed-incompatible = That seed is not compatible with our genetics technology.
vg-gene-machine-disk-loaded = There is already a data disk loaded.
vg-gene-machine-disk-full = That disk already has gene data loaded.
vg-gene-machine-disk-empty = That disk does not have any gene data loaded.
vg-gene-machine-load = You load {THE($item)} into {THE($machine)}.
vg-gene-machine-spit = {CAPITALIZE(THE($machine))} beeps and spits out {THE($item)}.
vg-gene-machine-happy = {CAPITALIZE(THE($machine))} pings happily.
vg-gene-machine-unhappy = {CAPITALIZE(THE($machine))} pings unhappily, flashing a red warning light.
vg-gene-machine-variety = {$plant} (variety #{$uid})

vg-gene-machine-ui-scanning = Scanning...
vg-gene-machine-ui-buffer = Buffered Genetic Data
vg-gene-machine-ui-source = Source:
vg-gene-machine-ui-locus = Locus:
vg-gene-machine-ui-extract = Extract
vg-gene-machine-ui-eject-disk = Eject Loaded Disk
vg-gene-machine-ui-eject-disk-short = Eject Disk
vg-gene-machine-ui-clear = Clear Genetic Buffer
vg-gene-machine-ui-no-disk = No disk inserted.
vg-gene-machine-ui-no-disk-loaded = No disk loaded.
vg-gene-machine-ui-no-data = No data buffered.
vg-gene-machine-ui-material = Loaded Material
vg-gene-machine-ui-packet = Packet loaded:
vg-gene-machine-ui-process = Process Genome
vg-gene-machine-ui-eject-packet = Eject Packet
vg-gene-machine-ui-no-seeds = No seeds loaded.
vg-gene-machine-ui-target = Target:
vg-gene-machine-ui-apply = Apply Gene Mods
vg-gene-machine-ui-eject-target = Eject Target
vg-gene-machine-ui-no-target = No target seed packet loaded
vg-gene-machine-ui-method = Payload Delivery Method:
vg-gene-machine-ui-splice = SPLICE
vg-gene-machine-ui-purge = PURGE
vg-gene-machine-ui-multisplice = Multi-Splice:

vg-flora-disk-name-gene = {$name} ({$gene}, #{$uid})
vg-flora-disk-desc-gene = {$desc} The label reads 'gene {$gene}, sampled from {$plant}'.
vg-flora-disk-examine = It holds genes sampled from {$source}.
vg-flora-disk-wipe-verb = Wipe disk data
vg-flora-disk-wiped = You wipe the disk data.

## vg13 floral_somatoray.dm
vg-somatoray-mode = <span class='warning'>{CAPITALIZE(THE($ray))} is now set to modify {$gene} traits.</span>
vg-somatoray-mode-emagged = <span class='warning'>You try to change {THE($ray)}'s mode but it doesn't seem to cooperate.</span>
vg-somatoray-examine = It's set to modify {$gene} traits.
vg-somatoray-examine-emagged = It seems to have its safety features de-activated.
vg-somatoray-cant-aim = <span class='warning'>You can't aim at {THE($target)} from here.</span>
vg-somatoray-plant-writhes = <span class='warning'>{CAPITALIZE(THE($target))} writhes in pain as their vacuoles boil.</span>
vg-somatoray-plant-nourished = <span class='notice'>The radiation stimulates your cells and you feel well nourrished.</span>
vg-somatoray-harmless = <span class='notice'>The radiation beam dissipates harmlessly through your body.</span>
vg-somatoray-singes = <span class='warning'>The radiation beam singes you!</span>
