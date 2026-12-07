vg-eftpos-reference-name = Reference: {$name}
vg-eftpos-reference = [bold]{$name} reference[/bold]

    Access code: {$code}

    {"["}bold]Do not lose or misplace this code.[/bold]
vg-eftpos-stamp = This paper has been stamped by the EFTPOS device.
vg-eftpos-parcel-name = small parcel - 'EFTPOS access code'
vg-eftpos-chimes = {CAPITALIZE(THE($machine))} chimes.
vg-eftpos-buzzes = {CAPITALIZE(THE($machine))} buzzes.
vg-eftpos-no-linked = <span class='warning'>Unable to connect to linked account.</span>
vg-eftpos-no-account = <span class='warning'>No account connected to send transactions to.</span>
vg-eftpos-link-failed = <span class='warning'>Unable to link accounts.</span>
vg-eftpos-bad-code = <span class='warning'>Incorrect code entered.</span>
vg-eftpos-invalid-code = <span class='warning'>That is not a valid code!</span>
vg-eftpos-bad-amount = <span class='warning'>That is not a valid amount!</span>
vg-eftpos-code-reset = <span class='info'>Access code reset to 0.</span>
vg-eftpos-present-id = <span class='warning'>Hold an ID card, or wear one, to pay.</span>

vg-pos-total = Your total is {$total}.  Please insert credit chips or swipe your ID.
vg-pos-total-now = Your total is now {$total}.  Please insert more credit chips or swipe your ID.
vg-pos-login = The machine beeps, and logs {THE($user)} in.
vg-pos-login-self = The machine beeps, and logs you in.
vg-pos-printing = The machine beeps, and begins printing a receipt
vg-pos-buzzes = The machine buzzes.
vg-pos-buzzes-flash = The machine buzzes, and flashes "{$text}" on the screen.
vg-pos-flash-funds = NOT ENOUGH FUNDS
vg-pos-flash-disabled = ACCOUNT DISABLED
vg-pos-flash-merchant-disabled = MERCHANT ACCOUNT DISABLED
vg-pos-flash-bad-pin = BAD ACCOUNT/PIN COMBO
vg-pos-flash-security = SECURITY EXCEPTION
vg-pos-flash-no-account = NO LINKED ACCOUNT
vg-pos-flash-error = CARD CAPTURE ERROR
vg-pos-already-logged-in = <span class='warning'>{$name} is already logged in.  You cannot use this machine until they log out.</span>
vg-pos-link-failed = <span class='warning'>Unable to link new account.</span>
vg-pos-change-name = change
vg-pos-change-desc = A box of change.
vg-pos-receipt-name = Receipt #{$id}-{$sale}
vg-pos-receipt-name-cashier = Receipt #{$id}-{$sale} (Cashier Copy)
vg-pos-receipt-header = [bold]POINT OF SALE #{$id}[/bold]
    Paying to: {$account}
    Cashier: {$cashier}
    {$time}, {$date}

    {"["}bold]Item - Amount - Unit Price - Line Total[/bold]
vg-pos-receipt-line = {$name} - {$units} - {$price} - {$total}
vg-pos-receipt-footer = [italic]SUBTOTAL: {$subtotal}[/italic]
    TAXES: {$taxes}
    {"["}bold]TOTAL: {$total}[/bold]
