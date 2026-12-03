## vg13 implants

vg-implant-broken = [color=#ff0000]The implant seems broken. It won't work.[/color]
vg-implant-no-limb = [color=#ff0000]You can't implant that organ.[/color]
vg-implant-yourself = yourself

vg-implant-fizzles = [color=#ff0000]{ CAPITALIZE(THE($implant)) } fizzles and sparks![/color]
vg-implant-melted-name = melted { $name }
vg-implant-melted-desc = Charred circuit in melted plastic case.
vg-implant-melting = [color=#ff0000]You feel something melting inside { $where }![/color]
vg-implant-melting-limb = your { $limb }
vg-implant-melting-you = you
vg-implant-melted-unknown-name = melted implant
vg-implant-melted-unknown-desc = Charred circuit in melted plastic case. Wonder what that used to be...
vg-implant-denatures = [color=#ff0000]{ CAPITALIZE(THE($implant)) } releases a dying hiss as it denatures![/color]
vg-implant-denatured-name = denatured implant
vg-implant-denatured-desc = A dead, hollow implant. Wonder what it used to be...

vg-implant-choose-emote-title = { CAPITALIZE($implant) }: activation emote
vg-implant-choose-emote-prompt = Emote:
vg-implant-howto = The implanted { $implant } can be activated by using the { $emote } emote, [bold]say *{ $emote }[/bold] to attempt to activate.
vg-implanter-status-loaded = [color=green]{ $implantName }[/color]
vg-implanter-status-empty = [color=gray]Empty[/color]

## Cases, pad, implanters

vg-implant-case-broken = [color=#ff0000]You can't load a broken implant back into a case.[/color]
vg-implant-case-loaded = It is loaded with a { $implant }.
vg-implant-case-full = [color=#ff0000]{ CAPITALIZE(THE($case)) } is full.[/color]
vg-implant-case-injected = You inject { $amount } units of the solution. { CAPITALIZE(THE($syringe)) } now contains { $left } units.
vg-implanter-compressed-full = [color=#ff0000]Something is already scanned inside the implant![/color]
vg-implanter-compressed-empty = Please scan an object with the implanter first.

vg-implant-pad-header = [bold]Implant Mini-Computer:[/bold]
vg-implant-pad-no-case = Please insert an implant casing!
vg-implant-pad-empty-case = The implant casing is empty.

## Types

vg-implant-loyalty-implanted = You feel a surge of loyalty towards Nanotrasen.
vg-implant-freedom-howto = The implanted freedom implant can be activated by using the { $emote } emote, [bold]say *{ $emote }[/bold] to attempt to activate.
vg-implant-freedom-click = You feel a faint click.
vg-implant-uplink-howto = The implanted uplink implant can be activated by using the { $emote } emote, [bold]say *{ $emote }[/bold] to attempt to activate.
vg-implant-adrenalin-howto = The implanted freedom implant can be activated by using the pale emote, [bold]say *pale[/bold] to attempt to activate.
vg-implant-adrenalin-surge = You feel a sudden surge of energy!
vg-implant-compressed-howto = The implanted compressed matter implant can be activated by using the { $emote } emote, [bold]say *{ $emote }[/bold] to attempt to activate.
vg-implant-compressed-uncompresses = The air glows as { THE($item) } uncompresses.
vg-implant-explosive-phrase-title = Explosive implant
vg-implant-explosive-phrase-prompt = Choose activation phrase:
vg-implant-explosive-howto = The implanted explosive implant in { $host } can be activated by saying something containing the phrase ''{ $phrase }'', [bold]say { $phrase }[/bold] to attempt to activate.
vg-implant-beeps-limb = [color=#ff0000]Something beeps inside { $host }'s { $limb }![/color]
vg-implant-beeps-host = [color=#ff0000]Something beeps inside { $host }![/color]
vg-implant-chem-beep = You hear a faint *beep*.
vg-implant-chem-click = You hear a faint click from your chest.
vg-implant-death-alarm = { $name } has died in { $place }!
vg-implant-death-alarm-broken = { $name } has died-zzzzt in-in-in...
vg-implant-death-alarm-name = { $name }'s death alarm
vg-implant-pax-implanted = [color=#ff0000]You feel your desire to harm anyone slowly drift away...[/color]
vg-implant-pax-suppressed = [color=#ff0000]Your rage bubbles, { THE($implant) } inside you is being suppressed![/color]
vg-implant-pax-active = [color=#ff0000]Your rage cools, { THE($implant) } inside you is active![/color]
vg-implant-holy-implanted = You hear the soothing millennia-old Gregorian chants of the clergy.

## vg13 emotes you can set implants off with

vg-emote-blink = blinks.
vg-emote-blink-r = blinks rapidly.
vg-emote-eyebrow = raises an eyebrow.
vg-emote-chuckle = chuckles.
vg-emote-twitch-s = twitches.
vg-emote-frown = frowns.
vg-emote-nod = nods.
vg-emote-blush = blushes.
vg-emote-giggle = giggles.
vg-emote-grin = grins.
vg-emote-groan = groans!
vg-emote-shrug = shrugs.
vg-emote-smile = smiles.
vg-emote-pale = goes pale for a second.
vg-emote-sniff = sniffs.
vg-emote-whimper = whimpers.
vg-emote-wink = winks.
vg-emote-sigh = sighs.

## Implant pad data (vg13 get_data())

vg-implant-data-none = No information available
vg-implant-data-loyalty =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Nanotrasen Employee Management Implant
    {"["}bold]Life:[/bold] Ten years.
    {"["}bold]Important Notes:[/bold] Personnel injected with this device tend to be much more loyal to the company.
    {"["}bold]Implant Details:[/bold]
    {"["}bold]Function:[/bold] Contains a small pod of nanobots that manipulate the host's mental functions.
    {"["}bold]Special Features:[/bold] Will prevent and cure light forms of brainwashing.
    {"["}bold]Integrity:[/bold] Implant will last so long as the nanobots are inside the bloodstream.
vg-implant-data-tracking =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Tracking Beacon
    {"["}bold]Life:[/bold] 10 minutes after death of host
    {"["}bold]Important Notes:[/bold] None
    {"["}bold]Implant Details:[/bold]
    {"["}bold]Function:[/bold] Continuously transmits low power signal. Useful for tracking.
    {"["}bold]Special Features:[/bold]
    {"["}italic]Neuro-Safe[/italic]- Specialized shell absorbs excess voltages self-destructing the chip if a malfunction occurs thereby securing safety of subject. The implant will melt and disintegrate into bio-safe elements.
    {"["}bold]Integrity:[/bold] Gradient creates slight risk of being overcharged and frying the circuitry. As a result neurotoxins can cause massive damage.
    Implant Specifics:
vg-implant-data-freedom =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Freedom Beacon
    {"["}bold]Life:[/bold] optimum 5 uses
    {"["}bold]Important Notes:[/bold] [color=#ff0000]Illegal[/color]
    {"["}bold]Implant Details:[/bold]
    {"["}bold]Function:[/bold] Transmits a specialized cluster of signals to override handcuff locking mechanisms
    {"["}bold]Special Features:[/bold]
    {"["}italic]Neuro-Scan[/italic]- Analyzes certain shadow signals in the nervous system
    {"["}bold]Integrity:[/bold] The battery is extremely weak and commonly after injection its life can drive down to only 1 use.
    No Implant Specifics
vg-implant-data-explosive =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Robust Corp RX-78 Intimidation Class Implant
    {"["}bold]Life:[/bold] Activates upon codephrase or detected death.
    {"["}bold]Important Notes:[/bold] Explodes
    {"["}bold]Implant Details:[/bold]
    {"["}bold]Function:[/bold] Contains a compact, electrically detonated explosive that detonates upon receiving a specially encoded signal or upon host death.
    {"["}bold]Special Features:[/bold] Explodes
    {"["}bold]Integrity:[/bold] Implant will occasionally be degraded by the body's immune system and thus will occasionally malfunction.
vg-implant-data-chem =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Robust Corp MJ-420 Prisoner Management Implant
    {"["}bold]Life:[/bold] Deactivates upon death but remains within the body.
    {"["}bold]Important Notes: Due to the system functioning off of nutrients in the implanted subject's body, the subject will suffer from an increased appetite.[/bold]
    {"["}bold]Implant Details:[/bold]
    {"["}bold]Function:[/bold] Contains a small capsule that can contain various chemicals. Upon receiving a specially encoded signal the implant releases the chemicals directly into the blood stream.
    {"["}bold]Special Features:[/bold]
    {"["}italic]Micro-Capsule[/italic]- Can be loaded with any sort of chemical agent via the common syringe and can hold 50 units.
    Can only be loaded while still in its original case.
    {"["}bold]Integrity:[/bold] Implant will last so long as the subject is alive. However, if the subject suffers from malnutrition, the implant may become unstable and either pre-maturely inject the subject or simply break.
vg-implant-data-death-alarm =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Nanotrasen "Profit Margin" Class Employee Lifesign Sensor
    {"["}bold]Life:[/bold] Activates upon death.
    {"["}bold]Important Notes:[/bold] Alerts crew to crewmember death.
    {"["}bold]Implant Details:[/bold]
    {"["}bold]Function:[/bold] Contains a compact radio signaler that triggers when the host's lifesigns cease.
    {"["}bold]Special Features:[/bold] Alerts crew to crewmember death.
    {"["}bold]Integrity:[/bold] Implant will occasionally be degraded by the body's immune system and thus will occasionally malfunction.
vg-implant-data-compressed = { vg-implant-data-death-alarm }
vg-implant-data-pax =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Pax Implant
    {"["}bold]Manufacturer:[/bold] Ouroboros Medical
    {"["}bold]Effect:[/bold] Makes the host incapable of committing violent acts.
    {"["}bold]Important Notes:[/bold] Effect accomplished by paralyzing parts of the brain. This effect is neutralized by 15u or greater of Methylin.
    {"["}bold]Life:[/bold] Sustained as long as it remains within a host. Survives on the host's nutrition. Dies upon removal.
vg-implant-data-holy =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Holy Dogmatic Interference Implant
    {"["}bold]Life:[/bold] Anywhere from ten days to ten years depending on the strain placed upon the implant by the subject.
    {"["}bold]Important Notes:[/bold] This device was commissioned by Nanotrasen after it proved able to distract occult practitioners, making them unable to practice their dark arts.
    {"["}bold]Implant Details:[/bold]
    {"["}bold]Function:[/bold] Submits its subject to the chants of a thousand chaplains.
    {"["}bold]Special Features:[/bold] Prevents cultists from using their runes and talismans, or from being the target of some of their peers' rituals.
    {"["}bold]Integrity:[/bold] Implant anchors itself against the subject's bones to prevent blood pressure induced ejections.
vg-implant-data-adrenalin =
    {"["}bold]Implant Specifications:[/bold]
    {"["}bold]Name:[/bold] Cybersun Industries Adrenalin Implant
    {"["}bold]Life:[/bold] Five days.
    {"["}bold]Important Notes:[/bold] [color=#ff0000]Illegal[/color]
    {"["}bold]Implant Details:[/bold] Subjects injected with implant can activate a massive injection of adrenalin.
    {"["}bold]Function:[/bold] Contains nanobots to stimulate body to mass-produce Adrenalin.
    {"["}bold]Special Features:[/bold] Will prevent and cure most forms of brainwashing.
    {"["}bold]Integrity:[/bold] Implant can only be used three times before the nanobots are depleted.
