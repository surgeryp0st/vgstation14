# vg13 /datum/construction (code/datums/helper_datums/construction_datum.dm, code/modules/mecha/mecha_construction_chassis.dm).
vg-build-part = { $user } has connected { $used } to { $holder }.
vg-build-part-self = You connect { $used } to { $holder }.
vg-build-unlit-welder = You tap { THE($holder) } with your unlit welder. { $sound }.
vg-build-no-fuel = <span class='warning'>You don't have enough fuel!</span>
vg-build-stack-more = You start adding { $used } to { THE($holder) }. It still needs { $amount } { $name }.
vg-build-item-more = You add { INDEFINITE($name) } { $name } to { THE($holder) }. It still needs { $amount } { $name }{ $amount ->
    [1] {""}
   *[other] s
}.
vg-build-examine-parts = It still needs: { $parts }.
vg-build-examine-next = It needs { $amount ->
    [0] a { $what }
   *[other] { $amount } × { $what }
} next.
