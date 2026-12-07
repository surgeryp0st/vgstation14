# vgstation13 health analyzer (scanners.dm healthanalyze()), in vg13's own HTML for the chat.
vg-analyzer-switch-mode = Switch mode
vg-analyzer-mode-on = The scanner will now show specific limb damage.
vg-analyzer-mode-off = The scanner will no longer show specific limb damage.
vg-analyzer-prior = <span class='bnotice'>Accessing Prior Scan Result</span>
vg-analyzer-others = <span class='notice'>{ $user } analyzes { $target }'s vitals.</span>
vg-analyzer-floor-others = <span class='warning'>{ $user } analyzes the floor's vitals!</span>
vg-analyzer-floor-self = <span class='warning'>You analyze the floor's vitals!</span>
vg-analyzer-floor = <span class='notice'>Analyzing Results for the floor:<br>Overall Status: Healthy</span><br>Key: <span class='notice'>Suffocation</span>/<font color='green'>Toxin</font>/<font color='#FFA500'>Burns</font>/<span class='red'>Brute</span><br>Damage Specifics: <span class='notice'>0</span> - <font color='green'>0</font> - <font color='#FFA500'>0</font> - <span class='red'>0</span><br><span class='{ $temperatureClass }'>Body Temperature: ???&deg;C (???&deg;F)</span><br><span class='notice'>Localized Damage, Brute/Burn:</span><br><span class='notice'>No limb damage detected.</span><br>Blood Level Unknown: ???% ???cl<br>Subject's pulse: ??? BPM
vg-analyzer-dead-jim = <span class='game say'><b>The { $analyzer } beeps</b>, "It's dead, Jim."</span>
vg-analyzer-glows = <span class='notice'>The { $analyzer } glows { $colour }! You wonder what that would mean.</span>
vg-analyzer-no-pathogen-item = <span class='notice'>No pathogen detected on the { $analyzer }.</span>
vg-analyzer-pathogen-item-known = <span class='warning'>Warning: { $name } detected on the { $analyzer }. Antigen: { $antigen }</span>
vg-analyzer-pathogen-item-unknown = <span class='warning'>Warning: Unknown { $form } detected on the { $analyzer }.</span>

vg-analyzer-results = <span class='notice'>Analyzing Results for { $target }:<br>Overall Status: { $status }</span>
vg-analyzer-status-dead = Dead
vg-analyzer-status-healthy = { $percent }% Healthy
vg-analyzer-key = <br>Key: <span class='notice'>Suffocation</span>/<font color='green'>Toxin</font>/<font color='#FFA500'>Burns</font>/<span class='red'>Brute</span>
vg-analyzer-specifics = <br>Damage Specifics: <span class='notice'>{ $oxygen }</span> - <font color='green'>{ $toxin }</font> - <font color='#FFA500'>{ $burn }</font> - <span class='red'>{ $brute }</span>
vg-analyzer-temperature = <br><span class='{ $class }'>Body Temperature: { $celsius }&deg;C ({ $fahrenheit }&deg;F)</span>
vg-analyzer-time-of-death = <br><span class='notice'>Time of Death: { $time }</span>
vg-analyzer-localized = <br><span class='notice'>Localized Damage, Brute/Burn:</span>
vg-analyzer-limb = <br>{ $limb }: <span class='red'>{ $brute }</span>/<font color='#FFA500'>{ $burn }</font>
vg-analyzer-limb-bleeding = <span class='danger'>[BLEEDING]</span>
vg-analyzer-limb-wood = <span class='bnotice'>[WOOD DETECTED?]</span>
vg-analyzer-limb-metal = <span class='bnotice'>[METAL DETECTED?]</span>
vg-analyzer-no-limb-damage = <br><span class='notice'>No limb damage detected.</span>
vg-analyzer-no-pathogen = <br><span class='notice'>No pathogen detected in subject's blood.</span>
vg-analyzer-pathogen-known = <br><span class='warning'>{ $name } detected in subject's blood. Strength: { $strength }. Antigen: { $antigen }</span>
vg-analyzer-pathogen-unknown = <br><span class='warning'>Unknown { $form } detected in subject's blood. Strength: { $strength }</span>
vg-analyzer-clone = <br><span class='warning'>Genetic decomposition detected.</span>
vg-analyzer-braindead = <br><span class='warning'>No brain activity has been detected. Subject is braindead.</span>
vg-analyzer-brain-severe = <br><span class='warning'>Severe brain damage detected. Potential mental retardation.</span>
vg-analyzer-brain-significant = <br><span class='warning'>Significant brain damage detected. Potential Concussion.</span>
vg-analyzer-fractures = <br><span class='warning'>Bone fractures detected.</span>
vg-analyzer-internal-bleeding = <br><span class='danger'>Internal bleeding detected.</span>
vg-analyzer-blood-normal = <br><span class='notice'>Blood Level Normal: { $percent }% ({ $volume }cl)</span>
vg-analyzer-blood-low = <br><span class='warning'>Warning: Blood Level Low: { $percent }% { $volume }cl</span>
vg-analyzer-blood-serious = <br><span class='danger'>Danger: Blood Level Serious: { $percent }% { $volume }cl</span>
vg-analyzer-blood-critical = <br><span class='danger'>Danger: Blood Level Critical: { $percent }% { $volume }cl</span>
vg-analyzer-blood-fatal = <br><span class='danger'>Danger: Blood Level Fatal: { $percent }% { $volume }cl</span>
vg-analyzer-pulse = <br><span class='notice'>Subject's pulse: <font color='{ $colour }'>{ $pulse } BPM</font></span>
vg-analyzer-revive-no = <br><span class='danger'>No brainwaves detected. Subject cannot be revived.</span>
vg-analyzer-revive-ghost = <br><span class='notice'>Faint brainwaves detected. Subject may be revivable.</span>
vg-analyzer-revive-body = <br><span class='notice'>Faint brainwaves detected. Subject can be revived.</span>

vg-pulse-thready-hand = extremely weak and fast, patient's artery feels like a thread
