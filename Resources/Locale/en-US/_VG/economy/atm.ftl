vg-atm-silicon = <span class='warning'>Artificial unit recognized. Artificial units do not currently receive monetary compensation, as per Nanotrasen regulation #1005.</span>
vg-atm-access-granted = <span class='notice'>Access granted. Welcome user '{$owner}.'</span>
vg-atm-wrong-pin-tries = <span class='warning'>Incorrect pin/account combination entered, {$left} attempts remaining.</span>
vg-atm-wrong-pin = <span class='warning'>incorrect pin/account combination entered.</span>
vg-atm-deposit = <span class='info'>You insert {$amount} {$amount ->
    [one] credit
   *[other] credits
} into the ATM.</span>
vg-atm-account-disabled = <span class='info'>Account disabled.</span>
vg-atm-account-enabled = <span class='info'>Account enabled.</span>
vg-atm-not-enough = <span class='warning'>You don't have enough funds to do that!</span>
vg-atm-bad-amount = <span class='warning'>That is not a valid amount.</span>
vg-atm-withdraw-limit = <span class='notice'>The ATM's screen flashes, 'Maximum single withdrawl limit reached, defaulting to {$max}.'</span>
vg-atm-to-virtual-wallet = <span class='notice'>Funds were transferred into your virtual wallet!</span>
vg-atm-to-physical-wallet = <span class='notice'>Funds were transferred into your physical wallet!</span>
vg-atm-need-id-to = <span class='notice'>You must insert your ID card before you can transfer funds to it.</span>
vg-atm-need-id-from = <span class='notice'>You must insert your ID card before you can transfer funds from its virtual wallet.</span>
vg-atm-transfer-done = <span class='info'>Funds transfer successful.</span>
vg-atm-transfer-failed = <span class='warning'>Funds transfer failed.</span>
vg-atm-print-error = <span class='notice'>The {$atm} flashes an error on its display.</span>
vg-atm-statement-name = Account balance: {$owner}
vg-atm-statement =
    {"["}bold]NT Automated Teller Account Statement[/bold]

    {"["}italic]Account holder:[/italic] {$owner}
    {"["}italic]Account number:[/italic] {$number}
    {"["}italic]Balance:[/italic] {$balance}
    {"["}italic]Date and time:[/italic] {$time}, {$date}

    {"["}italic]Service terminal ID:[/italic] {$terminal}
vg-atm-stamp = Automatic Teller Machine
vg-atm-card-slot = card
