# vg13's supply consoles and shuttle (code/game/machinery/computer/cargo.dm, controllers/subsystem/supply_shuttle.dm).
vg-supply-need-id = Please wear an ID for authentication.
vg-supply-no-account = A valid bank account does not exist for the {$card}. Please try a different card.
vg-supply-rejected = Your credentials were rejected by the current permissions protocol.
vg-supply-security = Security violation when attempting to authenticate with bank account.
vg-supply-afford-some = You can only afford {$count} {$count ->
    [one] crate
   *[other] crates
}.
vg-supply-afford-none = You cannot afford any crates.
vg-supply-need-reason = Why do you want this crate, and where or to whom should it be sent?
vg-supply-cooldown = {$console}'s monitor flashes, "Please wait until another requisition form may be printed."
vg-supply-department-broke = The department account does not have enough funds for this request.
vg-supply-orderer-broke = {$name} does not have enough funds for this request.
vg-supply-forbidden = For safety reasons the automated supply shuttle cannot transport sapient organisms, classified nuclear weaponry or homing beacons.
vg-supply-moving = The supply shuttle is already moving.
vg-supply-no-shuttle = You aren't able to establish contact with central command, so the shuttle won't move.
vg-supply-emagged = Special supplies unlocked.
vg-supply-random = Any {$count} of:
vg-supply-one-of = One of: {$items}

vg-largecrate-need-crowbar = You need a crowbar to pry this open!
vg-largecrate-pry-others = {$user} pries {$crate} open.
vg-largecrate-pry-self = You pry open {$crate}.

vg-stackopacks-need-cutter = You need some wirecutters to remove the coil first!
vg-stackopacks-open = You remove the protective coil.

# vg13's recharge packs (code/game/machinery/vending.dm MouseDropTo).
vg-vendomat-anchor = You need to anchor the vending machine before you can refill it.
vg-vendomat-wrong = This recharge pack isn't meant for this kind of vending machines.
vg-vendomat-start = You start refilling the vending machine with the recharge pack's materials.
vg-vendomat-done = You finish refilling the vending machine.

# vg13's Central Command orders (code/datums/centcomm_orders).
vg-centcomm-new = New Central Command request available!
vg-centcomm-fulfilled = Central Command request fulfilled!

# vg13's cargo forwarding (code/datums/cargo_forwarding.dm).
vg-forward-done = {$name} forwarded successfully!
vg-forward-failed = {$name} forwarded unsuccessfully! {$reason}. Reward docked.
vg-forward-unfinished = Some forwarded crates aren't ready: crate or stamped, weighed manifest missing from the shuttle. Send it anyway?
vg-weigher-add = You add {THE($paper)} to {THE($machine)}.
vg-weigher-remove = You remove {THE($paper)} from {THE($machine)}.
vg-weigher-print = {CAPITALIZE(THE($machine))} prints out the weighed {$paper}.
vg-weigher-has-manifest = There is a manifest currently inserted.
vg-weigher-slot = There is a slot available for a manifest to be inserted.
vg-supply-printed-request = Printed request #{$id}.

# vg13's merch computer (code/game/machinery/computer/store.dm).
vg-merch-busy = Currently processing another transaction.
vg-merch-fail-checkout = You fail to check out the {$item}.
vg-merch-done = Transaction complete! Enjoy your {$item}.
vg-merch-cant-charge = Unable to charge your account.
vg-merch-sold-out = That item is sold out.
vg-merch-unavailable = That item is not available to you.
vg-merch-need-pin = Your account needs its PIN: type it in above the store.
