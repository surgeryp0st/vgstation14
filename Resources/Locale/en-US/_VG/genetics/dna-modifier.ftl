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

## The console's input() prompts (the window is Resources/_VG/NanoUI/dna_modifier.nano).

vg-dna-console-edit-label-title = Edit Label
vg-dna-console-new-label = New Label:
vg-dna-console-label-color = Tab Color (#rrggbb):
vg-dna-console-select-block-prompt = Select Block (1-{ $max }):

vg-dna-scrambler-self = <span class='danger'>{ $user } injects { $user } with { $scrambler }!</span>
vg-dna-scrambler-injects = <span class='danger'>{ $user } injects { $target } with { $scrambler }.</span>
vg-dna-scrambler-fail = <span class='warning'>You fail to inject { $target }.</span>
