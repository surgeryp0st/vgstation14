# vg13's chat lines (code/game/procs/say.dm render_speech(), code/modules/mob/living/say.dm whisper(),
# code/datums/emotes.dm, code/game/verbs/ooc.dm, code/modules/admin/verbs/deadsay.dm), in vg13 HTML: VgChatFormat
# converts them to SS14 markup. <BubbleHeader>, <BubbleContent> and <Name> are SS14's speech-bubble markers.

vg-chat-say-wrap = <span class='game say'><span class='name'><BubbleHeader><Name>{$entityName}</Name></BubbleHeader></span> {$verb}, <span class='message'>"<BubbleContent>{$message}</BubbleContent>"</span></span>
vg-chat-say-bold-wrap = <span class='game say'><span class='name'><BubbleHeader><Name>{$entityName}</Name></BubbleHeader></span> {$verb}, <span class='message'><b>"<BubbleContent>{$message}</BubbleContent>"</b></span></span>

vg-chat-whisper-wrap = <span class='game say'><span class='name'><BubbleHeader><Name>{$entityName}</Name></BubbleHeader></span> whispers, <span class='message whisper'>"<BubbleContent>{$message}</BubbleContent>"</span></span>
vg-chat-whisper-radio-wrap = <span class='game say spoken_into_radio'><span class='name'><BubbleHeader><Name>{$entityName}</Name></BubbleHeader></span> whispers, <span class='message whisper'>"<BubbleContent>{$message}</BubbleContent>"</span></span>
vg-chat-whisper-unknown-wrap = <span class='game say'><span class='name'><BubbleHeader>Someone</BubbleHeader></span> whispers, <span class='message whisper'>"<BubbleContent>{$message}</BubbleContent>"</span></span>

vg-chat-emote-wrap = { PROPER($entity) ->
    *[false] <b>The {$entityName}</b> <bubblecontent>{$message}</bubblecontent>
     [true] <b>{CAPITALIZE($entityName)}</b> <bubblecontent>{$message}</bubblecontent>
    }

vg-chat-radio-wrap = {$icon}<span class='game say {$channelClass}'><span class='name'>{$name} [{$channel}] ({$job})</span> {$verb}, <span class='message'>"{$message}"</span></span>
vg-chat-radio-bold-wrap = {$icon}<span class='game say {$channelClass}'><span class='name'>{$name} [{$channel}] ({$job})</span> {$verb}, <span class='message'><b>"{$message}"</b></span></span>

# A radio speaker's job, as vg13's radio.dm names it.
vg-radio-job-no-id = No id
vg-radio-job-no-job = No job
vg-radio-job-ai = AI
vg-radio-job-cyborg = Cyborg
vg-radio-job-unknown = Unknown
vg-radio-job-machine = Machine
vg-radio-job-automated-announcement = Automated Announcement

vg-chat-looc-wrap = <font color='#6699CC'><span class='looc'><span class='prefix'>LOOC:</span> <em>{$entityName}:</em> <span class='message'>{$message}</span></span></font>
vg-chat-ooc-wrap = <span class='ooc'><span class='bold'>OOC: {$playerName}: {$message}</span></span>
vg-chat-ooc-patron-wrap = <span class='ooc'><span class='bold'>OOC: <font color='{$patronColor}'>{$playerName}</font>: {$message}</span></span>

vg-chat-dead-wrap = <span class='game deadsay'><span class='prefix'>DEAD:</span> <span class='name'><BubbleHeader>{$playerName}</BubbleHeader></span> says, <span class='message'>"<BubbleContent>{$message}</BubbleContent>"</span></span>
vg-chat-admin-dead-wrap = <span class='game deadsay'><span class='prefix'>DEAD:</span> <span class='name'>ADMIN(<BubbleHeader>{$userName}</BubbleHeader>)</span> says, <span class='message'>"<BubbleContent>{$message}</BubbleContent>"</span></span>

# code/game/procs/captain_announce.dm, command_alert(): an alert heading, then the announcement.
vg-chat-announcement-wrap = <h2 class='alert'>{$sender} Announcement</h2><br><span class='alert'>{$message}</span>
vg-chat-announcement-signed-wrap = <h2 class='alert'>{$sender} Announcement</h2><br><span class='alert'>{$message}</span><br><span class='alert'>-{$signature}</span>

# code/modules/admin/verbs/adminsay.dm
# code/modules/admin/admin.dm, message_admins().
vg-chat-admin-log = <span class="admin"><span class="prefix">ADMIN LOG:</span> <span class="message">{$message}</span></span>
vg-chat-admin-wrap = <span class='admin'><span class='prefix'>ADMIN:</span> <em>{$playerName}</em>: <span class='message'>{$message}</span></span>

vg-ui-options-chat-theme = Chat theme
vg-ui-options-chat-theme-dark = Dark (goonchat)
vg-ui-options-chat-theme-light = Light (goonchat)
vg-ui-options-chat-font-size = Chat text size
vg-ui-options-speech-bubbles = Show speech over heads
vg-ui-options-popups-to-chat = Also print popups in chat
vg-ui-options-show-popups = Show popups

# A popup copied into chat (VgPopupChatSystem): warnings in vg13's warning style, the rest plain.
vg-chat-popup = {$message}
vg-chat-popup-warning = <span class='warning'>{$message}</span>

# Joining the round. code/modules/mob/new_player/login.dm (the MOTD), code/modules/jobs/job_controller.dm (the
# greeting), code/modules/mob/new_player/new_player.dm, AnnounceArrival() (said on Common).
vg-chat-motd = <div class="motd">{$text}</div>
vg-job-greet = <b>You are the {$job}. Special circumstances may change this.</b>
vg-arrival-announcement = {$name}, {$job}, has arrived on the station.

# goonchat's options menu and ping readout.
vg-chat-options = Chat options
vg-chat-options-combine = Combine repeated lines
vg-chat-options-clear = Clear chat
vg-chat-options-save = Save log
vg-chat-options-theme-dark = Dark theme
vg-chat-options-theme-light = Light theme
vg-chat-ping = {$ms}ms

# Server-wide notices (votes, restarts): vg13 to_chat(world, "<span class='notice'><B>...</B></span>").
vg-chat-world-notice = <span class='notice'><b>{$message}</b></span>

vg-ui-options-drag-dead-zone = Click-drag dead zone
vg-ui-options-attack-animation = Attack animations
vg-ui-options-stumble = Stumble (a short pause after your first step, for precise moves on high ping)
vg-ui-options-step-prediction = Movement prediction (draw your own steps before the server confirms them)
vg-ui-options-attack-animation-item = Item
vg-ui-options-attack-animation-person = Person
vg-ui-options-attack-animation-none = None
