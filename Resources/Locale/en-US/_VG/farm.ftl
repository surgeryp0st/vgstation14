## vg13 farm_animals.dm, egg.dm, eggincubator.dm (VgFarmSystem)

vg-chicken-pomf = Pomf chicken
vg-chicken-not-hungry = {CAPITALIZE(THE($chicken))} doesn't seem hungry!
vg-chicken-feed-others = {CAPITALIZE(THE($user))} feeds {THE($food)} to {THE($chicken)}! It clucks happily.
vg-chicken-feed-self = You feed {THE($food)} to {THE($chicken)}! It clucks happily.
vg-chicken-lays = {CAPITALIZE(THE($chicken))} {$variant ->
    [0] lays an egg.
    [1] squats down and croons.
    [2] begins making a huge racket.
   *[3] begins clucking raucously.
}

vg-egg-target-full = {CAPITALIZE(THE($target))} is full!
vg-egg-crack-others = {CAPITALIZE(THE($user))} cracks open an egg into {THE($target)}.
vg-egg-crack-self = You crack open {THE($egg)} into {THE($target)}.{$full}
vg-egg-crack-full = {" "}It is now full.
vg-egg-dough = You make some dough.
vg-egg-squashed = {CAPITALIZE(THE($egg))} has been squashed.
vg-egg-hatches = {CAPITALIZE(THE($egg))} hatches with a quiet cracking sound.

vg-incubator-full = {CAPITALIZE(THE($incubator))} has no more space!
vg-incubator-enough = You get the feeling there are enough of those already.
vg-incubator-add-others = {CAPITALIZE(THE($user))} has added {THE($egg)} to {THE($incubator)}.
vg-incubator-add-self = You add {THE($egg)} to {THE($incubator)}.
vg-incubator-empty = {CAPITALIZE(THE($incubator))} is empty.
vg-incubator-slot = Slot {$slot}: {$grown}% grown.
vg-incubator-eject-verb = Eject slot {$slot}
vg-incubator-release = {CAPITALIZE(THE($egg))} is released from {THE($incubator)}.
