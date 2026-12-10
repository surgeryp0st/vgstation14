# vg13 code/modules/research: rdconsole.dm, destructive_analyzer.dm, fabricators.dm, rdmachines.dm, server.dm
vg-rd-console-sync-failed = {CAPITALIZE(THE($console))} says, "Unable to process synchronization"
vg-rd-console-disk-loaded = A disk is already loaded into the machine.
vg-rd-console-disk-added = You add the disk to the machine!
vg-rd-console-emagged = You disable the security protocols
vg-rd-console-unauthorized = Unauthorized Access.
vg-rd-console-sync-off = You must connect to the network first!
vg-rd-machine-busy = The {$machine} is busy. Please wait for completion of previous operation.
vg-rd-machine-unlinked = {CAPITALIZE(THE($machine))} must be linked to an R&D console first!
vg-rd-analyzer-no-origin = This doesn't seem to have a tech origin!
vg-rd-analyzer-cannot = You cannot deconstruct this item!
vg-rd-analyzer-added = You add the {$item} to the machine!
vg-rd-analyzer-removed = You remove the {$item} from the {$machine}.
vg-rd-analyzer-busy = The destructive analyzer is busy at the moment.
vg-rd-analyzer-empty = The destructive analyzer appears to be empty.
vg-rd-server-control-denied = You do not have the required access level
vg-rd-fabricator-full = {CAPITALIZE(THE($machine))}'s material bin is full. Please remove material before adding more.
vg-rd-fabricator-added = You add {$amount} {$amount ->
    [one] sheet
   *[other] sheets
  } to the {$machine}.
vg-rd-fabricator-no-materials = The {$machine} beeps, "Not enough materials to complete item."
vg-rd-fabricator-done = {CAPITALIZE(THE($machine))} beeps: "Successfully completed {THE($item)}."
