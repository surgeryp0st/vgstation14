# vg13 /obj/item/stack list_recipes() and /datum/stack_recipe build() (code/game/objects/items/stacks).
vg-stack-recipes-title = { $name } recipes
vg-stack-recipes-amount = Amount of { $name } available: { $amount }
vg-stack-recipes-sublist = { $title } ({ $cost } { $unit })
vg-stack-recipes-recipe = { $amount ->
    [1] { $title }
   *[other] { $amount }x { $title }s
} ({ $cost } { $unit })
vg-stack-recipes-not-enough = <span class='warning'>You haven't got enough { $unit } to build { $count ->
    [1] the { $title }
   *[other] { $count } { $title }s
}!</span>
vg-stack-recipes-one-per-turf = <span class='warning'>There is another { $title } here!</span>
vg-stack-recipes-on-floor = <span class='warning'>The { $title } must be constructed on solid floor!</span>
