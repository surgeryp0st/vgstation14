# vg13 generate_ion_law() (code/modules/events/ion_storm.dm): the law fragments, how they're joined, and the whole law.
vg-ion-fragment-1 = {$bio} must {$bioAct}
vg-ion-fragment-2 = {$bioDesc} {$bio} must {$bioAct}
vg-ion-fragment-3 = {$bio} are {$bioDesc}
vg-ion-fragment-4 = {$bio} are {$bioDesc} and {$bioDesc2}
vg-ion-fragment-5 = {$bioDesc} {$bio} are {$bioDesc2} and must {$bioAct}
vg-ion-fragment-6 = {$player} must {$bioAct}
vg-ion-fragment-7 = {$player} is {$bioDesc}
vg-ion-fragment-8 = {$player} is {$bioDesc} and {$bioDesc2}
vg-ion-fragment-9 = {$player} is {$bioDesc} and must {$bioAct}
vg-ion-fragment-10 = {$mach} must {$machAct}
vg-ion-fragment-11 = {$mach} are {$machDesc}
vg-ion-fragment-12 = {$machDesc} {$mach} must {$machAct}
vg-ion-fragment-13 = {$mach} are {$machDesc} and {$machDesc2}
vg-ion-fragment-14 = {$machDesc} {$mach} are {$machDesc2} and must {$machAct}
vg-ion-fragment-15 = {$area} is {$areaDesc}
vg-ion-fragment-16 = {$area} is {$areaDesc} for {$bio}
vg-ion-fragment-17 = {$bio} must not enter {$area}
vg-ion-fragment-18 = {$bio} must always be in {$area}
vg-ion-fragment-19 = {$area}'s {$mach} must {$machAct}
vg-ion-fragment-20 = {$obj} must be relocated to {$area}
vg-ion-fragment-21 = no {$obj} must be located within {$area}
vg-ion-fragment-22 = {$area} needs {$machDesc} {$mach}
vg-ion-fragment-23 = {$obj} must {$objAct}
vg-ion-fragment-24 = {$objDesc} {$obj} are {$objDesc2} and must {$objAct}
vg-ion-fragment-25 = {$bio} must wear {$objWear} when in sight of {$mach}
vg-ion-fragment-26 = {$bio} must wear {$objWear} in {$area}
vg-ion-fragment-27 = {$obj} must {$objAct} while wearing {$objDesc} {$objWear}
vg-ion-fragment-28 = {$bio} wearing {$objWear} must {$bioAct}

vg-ion-body-1 = {$a} and {$b}, otherwise {$c}.
vg-ion-body-2 = {$a} and {$b}.
vg-ion-body-3 = {$a}, otherwise {$b}.
vg-ion-body-4 = {$a}, therefore {$b}.
vg-ion-body-5 = {$a}, however {$b}.
vg-ion-body-6 = {$a}, given that {$b}, although {$c}.

vg-ion-law = {$prefix} {$body} {$suffix}
vg-ion-default-player = Major Tom

# vg13 command alerts (helper_datums/command_alerts.dm)
vg-ion-alert-sender = Anomaly Alert
vg-ion-alert-large = It has come to our attention that the station passed through an ion storm.  Please monitor all electronic equipment for malfunctions.
vg-ion-alert-malicious = Abnormal ion activity detected. Please check all AI-controlled equipment for errors. Additional data has been downloaded and printed out at all communications consoles.

# vg13 loic_remote (game/objects/items/devices/ioncannon_remote.dm)
vg-loic-ready = It is ready to fire.
vg-loic-cooldown = The Low Orbit Ion Cannon can fire again in {$time}.
vg-loic-still-cooldown = The Low Orbit Ion Cannon is still on cooldown.
vg-loic-confirm = A cryptic message appears on the screen: "Activate the Low Orbit Ion-Cannon?". Use it again to confirm.
vg-loic-no-station = The remote can't establish a connection. You need to be on the station.
vg-loic-fired = {CAPITALIZE(THE($remote))}'s screen flashes green for a moment.
vg-loic-report-name = '{$command} Update.'
vg-loic-report = Station Time: [bold]{$time}[/bold]

    Malicious Interference with standard AI-Subsystems detected.

    Signal traced to [bold]{$place}[/bold]. Investigation recommended.
vg-loic-report-unknown-place = an unknown location
vg-loic-command = Central Command
