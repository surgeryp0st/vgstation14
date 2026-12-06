## vg13 dna_modifier.dm: the DNA modifier, its console, data disks and DNA injectors.

vg-dna-scanner-eject-verb = Eject occupant
vg-dna-scanner-enter-verb = Enter DNA modifier
vg-dna-scanner-no-means = <span class='warning'>You do not have the means to do this!</span>
vg-dna-scanner-occupied = <span class='notice'>{ $scanner } is already occupied!</span>
vg-dna-scanner-climbs-in = { $user } climbs into { $scanner }.
vg-dna-scanner-places = { $user } places { $target } into { $scanner }.
vg-dna-scanner-too-big = <span class='warning'>{ $item } is too big to fit.</span>
vg-dna-scanner-beaker-loaded = <span class='warning'>A beaker is already loaded into the machine.</span>
vg-dna-scanner-adds-beaker = { $user } adds { $item } to { $scanner }!
vg-dna-scanner-you-add-beaker = You add { $item } to { $scanner }!
vg-dna-scanner-locked-say = Can't eject occupants while { $scanner } is locked.

vg-dna-console-insert-disk = You insert { $disk }.
vg-dna-console-no-dna = <span class='notice'>The organism inside does not have DNA.</span>
vg-dna-console-disk-read-only = <span class='warning'>The disk's write-protect tab is set to read-only.</span>

vg-data-disk-named = data disk - '{ $name }'
vg-data-disk-demo-name = God Emperor of Mankind
vg-data-disk-flip = You flip the write-protect tab to { $protected ->
    [true] protected
   *[false] unprotected
}.
vg-data-disk-examine = The write-protect tab is set to { $protected ->
    [true] protected
   *[false] unprotected
}.

vg-dna-injector-no-dexterity = <span class='warning'>You don't have the dexterity to do this!</span>
vg-dna-injector-trying = <span class='danger'>{ $user } is trying to inject { $target } with { $injector }!</span>
vg-dna-injector-injected = <span class='danger'>{ $target } has been injected with { $injector } by { $user }.</span>
vg-dna-injector-didnt-work = <span class='warning'>Apparently, the DNA injector didn't work...</span>

## The console window (nano/templates/dna_modifier.tmpl).

vg-dna-console-title = DNA Modifier Console
vg-dna-console-status = Status
vg-dna-console-unoccupied = Cell Unoccupied
vg-dna-console-conscious = Conscious
vg-dna-console-unconscious = Unconscious
vg-dna-console-dead = DEAD
vg-dna-console-ruined = The occupant's DNA structure is ruined beyond recognition, please insert a subject with an intact DNA structure.
vg-dna-console-health = Health:
vg-dna-console-radiation = Radiation:
vg-dna-console-unique-enzymes = Unique Enzymes:
vg-dna-console-unknown = Unknown
vg-dna-console-operations = Operations
vg-dna-console-modify-ui = Modify U.I.
vg-dna-console-modify-se = Modify S.E.
vg-dna-console-buffers = Transfer Buffers
vg-dna-console-rejuvenators = Rejuvenators
vg-dna-console-modify-ui-heading = Modify Unique Identifier
vg-dna-console-modify-se-heading = Modify Structural Enzymes
vg-dna-console-place-subject = Please place a valid subject into the DNA modifier.
vg-dna-console-target = Target:
vg-dna-console-irradiate-block = Irradiate Block
vg-dna-console-backup = Label auto-backup:
vg-dna-console-backup-no-disk = DISABLED - No disk!
vg-dna-console-backup-read-only = DISABLED - Disk is read-only!
vg-dna-console-edit-label = Block { $block } label:
vg-dna-console-new-label = New Label
vg-dna-console-set-label = Set
vg-dna-console-cancel = Cancel
vg-dna-console-buffers-heading = Transfer Buffers
vg-dna-console-buffer = Buffer { $number }
vg-dna-console-load-data = Load Data:
vg-dna-console-subject-ui = Subject U.I.
vg-dna-console-subject-ui-ue = Subject U.I. + U.E.
vg-dna-console-subject-se = Subject S.E.
vg-dna-console-from-disk = From Disk
vg-dna-console-label = Label:
vg-dna-console-subject = Subject:
vg-dna-console-stored-data = Stored Data:
vg-dna-console-unique-identifiers = Unique Identifiers
vg-dna-console-structural-enzymes = Structural Enzymes
vg-dna-console-plus-ue = {" "}+ Unique Enzymes
vg-dna-console-buffer-empty = This buffer is empty.
vg-dna-console-options = Options:
vg-dna-console-clear = Clear
vg-dna-console-injector = Injector
vg-dna-console-block-injector = Block Injector
vg-dna-console-transfer = Transfer
vg-dna-console-save-disk = Save To Disk
vg-dna-console-select-block = Select Block:
vg-dna-console-create = Create
vg-dna-console-data-disk = Data Disk
vg-dna-console-no-label = No Label
vg-dna-console-disk-empty = No DNA stored in disk.
vg-dna-console-copy-labels = Copy SE labels:
vg-dna-console-copy-to-disk = Copy to Disk
vg-dna-console-copy-from-disk = Copy from Disk
vg-dna-console-no-disk = No disk inserted.
vg-dna-console-wipe-disk = Wipe Disk
vg-dna-console-eject-disk = Eject Disk
vg-dna-console-inject = Inject:
vg-dna-console-beaker = Beaker:
vg-dna-console-units = { $amount } units remaining
vg-dna-console-beaker-empty = Beaker is empty
vg-dna-console-no-beaker = No beaker loaded
vg-dna-console-eject-beaker = Eject Beaker
vg-dna-console-emitter = Radiation Emitter Settings
vg-dna-console-intensity = Intensity:
vg-dna-console-duration = Duration:
vg-dna-console-pulse = Pulse Radiation
vg-dna-console-occupant = Occupant:
vg-dna-console-eject-occupant = Eject Occupant
vg-dna-console-door-lock = Door Lock:
vg-dna-console-engaged = Engaged
vg-dna-console-disengaged = Disengaged
vg-dna-console-irradiating = Irradiating Subject
vg-dna-console-irradiating-for = For { $seconds } seconds.

vg-dna-scrambler-self = <span class='danger'>{ $user } injects { $user } with { $scrambler }!</span>
vg-dna-scrambler-injects = <span class='danger'>{ $user } injects { $target } with { $scrambler }.</span>
vg-dna-scrambler-fail = <span class='warning'>You fail to inject { $target }.</span>
