# vg13 code/game/objects/items/devices/PDA/: PDA.dm, apps/general.dm, apps/messenger.dm
vg-pda-name = PDA-{$owner} ({$job})
vg-pda-rejects-id = {CAPITALIZE(THE($pda))} rejects the ID.
vg-pda-card-scanned = Card scanned.
vg-pda-no-id = There is no ID in the PDA!
vg-pda-insert-cash = You insert {$amount} {$amount ->
    [one] credit
   *[other] credits
} into the PDA.
vg-pda-paper-scanned = Paper scanned.

vg-pda-alarm-confirm = The PDA confirms your {$seconds} second timer.
vg-pda-alarm-finished = Timer for {$seconds} seconds has finished.

vg-pda-invalid-value = The PDA's screen flashes, 'Invalid value.'
vg-pda-withdraw-limit = The PDA's screen flashes, 'Maximum single withdrawl limit reached, defaulting to 10,000.'
vg-pda-to-physical-wallet = Funds were transferred into your physical wallet!
vg-pda-money-transfer = [bold]Money transfer from {$source} ({$amount}$).[/bold]

vg-pda-softly-beeps = The PDA softly beeps.
vg-pda-message-wait = ERROR: Please wait a while before sending another message.
vg-pda-message-to = To {$name}:
vg-pda-message-from = From {$name} ({$job}):
vg-pda-message-received = [bold]Message from {$name} ({$job}),[/bold] "{$message}"
vg-pda-message-sent = Message for {$pda} has been sent.
vg-pda-transfer-canceled = The PDA's screen flashes, 'Error, transaction canceled'
vg-pda-transfer-complete = The PDA's screen flashes, 'Transaction complete!'
vg-pda-transfer-complete-no-id = The PDA's screen flashes, 'Transaction complete! The recipient will earn the funds once he enters his ID in his PDA.'
vg-pda-transfer-received = [bold]Money transfer from {$name} ({$amount}$)[/bold]
vg-pda-transfer-received-no-id = [bold]Money transfer from {$name} ({$amount}$)[/bold] Insert your ID in the PDA to receive the funds.
vg-pda-transfer-note = Money transfer from {$name} ({$amount}$)
vg-pda-transactions-received = [bold]Transactions successfully received![/bold]

# PDA/cart/
vg-pda-cartridge-insert = You insert {THE($cartridge)} into {THE($pda)}.
