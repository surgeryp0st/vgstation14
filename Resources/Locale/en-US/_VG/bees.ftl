vg-bee-species-bee = bee
vg-bee-species-bees = bees
vg-bee-species-chill = chill bug
vg-bee-species-chills = chill bugs
vg-bee-species-hornet = hornet
vg-bee-species-hornets = hornets

vg-bee-name-single = { $mood ->
    [homeless] homeless{" "}
    [angry] angry{" "}
    [crazy] crazy{" "}
   *[none] {""}
}{ $queen ->
    [true] queen {$bee}
   *[false] {$bee}
}
vg-bee-name-swarm = swarm of { $mood ->
    [homeless] homeless{" "}
    [angry] angry{" "}
    [crazy] crazy{" "}
   *[none] {""}
}{$bees}

vg-bee-buzz = { $sound ->
    [0] Buzzzz.
    [1] Hmmmmm.
   *[other] Bzzz.
}
vg-bee-toxin = The bees stop moving...
vg-bee-insecticide = The bees writhe in agony before falling to the floor, dead.
vg-bee-calm = The bees calm down!
vg-bee-lost = A swarm has lost its way.
vg-bee-chase-single = The { $queen ->
    [true] queen {$bee}
   *[false] {$bee}
} flies after {THE($target)}!
vg-bee-chase-swarm = The {$bees} swarm after {THE($target)}!
vg-bee-blocked-others = {CAPITALIZE(THE($target))}'s protection shields them from {THE($bees)}!
vg-bee-blocked-self = Your protection shields you from {THE($bees)}!
vg-bee-pierce-others = {CAPITALIZE(THE($bees))} are stinging {THE($target)} through their protection!
vg-bee-pierce-self = You have been stung by {THE($bees)} through your protection!
vg-bee-sting-others = {CAPITALIZE(THE($bees))} are stinging {THE($target)}!
vg-bee-sting-self = You have been stung by {THE($bees)}!

vg-apiary-examine-empty = There doesn't seem to be any {$bees} in it.
vg-apiary-examine-few = You can hear a few {$bees} buzzing inside.
vg-apiary-examine-crowded = [color=red]The {$bees} are over-crowded![/color]
vg-apiary-examine-buzzing = You hear a loud buzzing from the inside.
vg-apiary-examine-starving = [color=red]The {$bees} inside appear to be starving.[/color]
vg-apiary-examine-hungry = [color=orange]The {$bees} inside appear to be low on food reserves.[/color]
vg-apiary-examine-beezeez = The {$bees} are collecting the beezeez pellets.
vg-apiary-examine-toxic-1 = [color=orange]The {$bees} look a bit on edge, their diet might be toxic.[/color]
vg-apiary-examine-toxic-2 = [color=orange]The {$bees} are starting to act violent, the hive's toxicity is rising.[/color]
vg-apiary-examine-toxic-3 = [color=red]The {$bees} are violent and exhausted, the hive's toxicity is reaching critical levels.[/color]
vg-apiary-examine-honey-1 = Looks like there's a bit of {$reagent} in it.
vg-apiary-examine-honey-2 = There's a decent amount of {$reagent} dripping from it!
vg-apiary-examine-honey-3 = It's full of {$reagent}!

vg-apiary-no-honey = There's no honey to harvest yet!
vg-apiary-wild-hand = You don't think you can harvest that one by hand. Gotta break it apart.
vg-apiary-harvest-start-others = {CAPITALIZE(THE($user))} begins dismantling the apiary.
vg-apiary-harvest-start-self = You begin harvesting the honeycombs.
vg-apiary-angry = The {$bees} don't like that.
vg-apiary-harvested = You successfully harvest the honeycombs.
vg-apiary-harvested-none = You somehow didn't find a single honeycomb in there.
vg-apiary-analyzer = That's not a plant you dummy. You can get basic info about {THE($apiary)} by simply examining it.
vg-apiary-wild-queen = This type of bee hive isn't fit for domesticated bees.
vg-apiary-wild-beezeez = These bees don't want your candies, they want your blood!
vg-apiary-queen = You carefully insert the queen into {THE($apiary)}, she gets busy managing the hive.
vg-apiary-beezeez = You pour the BeezEez into {THE($apiary)}. A relaxed humming appears to pick up.
vg-apiary-beezeez-nobees = You pour the BeezEez into {THE($apiary)}. Now it just needs some bees.
vg-apiary-beezeez-empty = There is no BeezEez in {THE($packet)}.
vg-apiary-dismantle-start-others = {CAPITALIZE(THE($user))} begins dismantling the apiary.
vg-apiary-dismantle-start-self = You begin to dismantle the apiary.
vg-apiary-dismantled = You finish dismantling the apiary.
vg-apiary-dismantled-honey = You finish dismantling the apiary after harvesting the honeycombs that were inside.
vg-apiary-falls-apart = {CAPITALIZE(THE($apiary))} falls apart.
vg-apiary-net = You empty {$count} {$bees} into the apiary.
vg-apiary-net-full = There are too many {$bees} in the apiary already.
vg-apiary-kit-floor = You must build this kit on an empty and adjacent floor.
vg-apiary-kit-no-room = There is no room to build an apiary there!

vg-net-examine-empty = It has no bugs in it.
vg-net-examine = { $count ->
    [1] There's only 1 caught {$bee} in it!
   *[other] There's {$count} caught {$bee} in it!
}
vg-net-full = There are too many {$bees} inside the net already! You have to release some before you can catch more.
vg-net-other-species = You gotta empty the net of {$bees} before you can catch {$other} with it!
vg-net-catch-others = {CAPITALIZE(THE($user))} nets some {$bees}.
vg-net-catch-self = You net up some of the {$bees}.
vg-net-swing-others = {CAPITALIZE(THE($user))} swings at some {$bees}, they don't seem to like it.
vg-net-swing-self = You swing at some {$bees}, they don't seem to like it.
vg-net-too-angry = The {$bees} are too angry to let themselves get caught.
vg-net-nothing = There are no bugs in front of you!
vg-net-empty-already = There are no bees inside the net!
vg-net-empty = You empty the net.
vg-net-empty-angry = You empty the net. The {$bees} are furious!
