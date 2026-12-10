# vg13 girders and walls (girders.dm, walls.dm, walls_reinforced.dm). Each message is what others see; -self is the
# user's own.

vg-girder-name = girder
vg-girder-name-reinforced = reinforced girder
vg-girder-name-displaced = displaced girder
vg-girder-name-reinforced-displaced = displaced reinforced girder

vg-girder-disassemble-start = {CAPITALIZE(THE($user))} starts disassembling {THE($target)}.
vg-girder-disassemble-start-self = You start disassembling {THE($target)}.
vg-girder-disassemble = {CAPITALIZE(THE($user))} dissasembles {THE($target)}.
vg-girder-disassemble-self = You dissasemble {THE($target)}.
vg-girder-cant-secure = You can't secure {THE($target)} to { $space ->
    [true] space
   *[false] this
}!
vg-girder-secure-start = {CAPITALIZE(THE($user))} starts securing {THE($target)}.
vg-girder-secure-start-self = You start securing {THE($target)}.
vg-girder-secure = {CAPITALIZE(THE($user))} secures {THE($target)}.
vg-girder-secure-self = You secure {THE($target)}.
vg-girder-unsecure-start = {CAPITALIZE(THE($user))} starts unsecuring {THE($target)}.
vg-girder-unsecure-start-self = You start unsecuring {THE($target)}.
vg-girder-unsecure = {CAPITALIZE(THE($user))} unsecures {THE($target)}.
vg-girder-unsecure-self = You unsecure {THE($target)}.
vg-girder-struts-unsecure-start = {CAPITALIZE(THE($user))} starts unsecuring {THE($target)}'s internal support struts.
vg-girder-struts-unsecure-start-self = You start unsecuring {THE($target)}'s internal support struts.
vg-girder-struts-unsecure = {CAPITALIZE(THE($user))} unsecures {THE($target)}'s internal support struts.
vg-girder-struts-unsecure-self = You unsecure {THE($target)}'s internal support struts.
vg-girder-struts-secure-start = {CAPITALIZE(THE($user))} starts securing {THE($target)}'s internal support struts.
vg-girder-struts-secure-start-self = You start securing {THE($target)}'s internal support struts.
vg-girder-struts-secure = {CAPITALIZE(THE($user))} secures {THE($target)}'s internal support struts.
vg-girder-struts-secure-self = You secure {THE($target)}'s internal support struts.
vg-girder-struts-remove-start = {CAPITALIZE(THE($user))} starts removing {THE($target)}'s internal support struts.
vg-girder-struts-remove-start-self = You start removing {THE($target)}'s internal support struts.
vg-girder-struts-remove = {CAPITALIZE(THE($user))} removes {THE($target)}'s internal support struts.
vg-girder-struts-remove-self = You remove {THE($target)}'s internal support struts.
vg-girder-struts-more-rods = You need more rods to finish the support struts.
vg-girder-struts-insert-start = {CAPITALIZE(THE($user))} starts inserting internal support struts into {THE($target)}.
vg-girder-struts-insert-start-self = You start inserting internal support struts into {THE($target)}.
vg-girder-struts-insert = {CAPITALIZE(THE($user))} inserts internal support struts into {THE($target)}.
vg-girder-struts-insert-self = You insert internal support struts into {THE($target)}.
vg-girder-dislodge-start = {CAPITALIZE(THE($user))} starts dislodging {THE($target)}.
vg-girder-dislodge-start-self = You start dislodging {THE($target)}.
vg-girder-dislodge = {CAPITALIZE(THE($user))} dislodges {THE($target)}.
vg-girder-dislodge-self = You dislodge {THE($target)}.
vg-girder-plating-start = {CAPITALIZE(THE($user))} starts installing plating to {THE($target)}.
vg-girder-plating-start-self = You start installing plating to {THE($target)}.
vg-girder-plating = {CAPITALIZE(THE($user))} finishes installing plating to {THE($target)}.
vg-girder-plating-self = You finish installing plating to {THE($target)}.
vg-girder-reinforced-plating-start = {CAPITALIZE(THE($user))} starts installing reinforced plating to {THE($target)}.
vg-girder-reinforced-plating-start-self = You start installing reinforced plating to {THE($target)}.
vg-girder-reinforced-plating = {CAPITALIZE(THE($user))} finishes installing reinforced plating to {THE($target)}.
vg-girder-reinforced-plating-self = You finish installing reinforced plating to {THE($target)}.

vg-wall-slice-start = {CAPITALIZE(THE($user))} begins slicing through {THE($target)}'s outer plating.
vg-wall-slice-start-self = You begin slicing through {THE($target)}'s outer plating.
vg-wall-slice = {CAPITALIZE(THE($user))} slices through {THE($target)}'s outer plating.
vg-wall-slice-self = You slice through {THE($target)}'s outer plating.

vg-rwall-cut-grille = {CAPITALIZE(THE($user))} cuts out {THE($target)}'s outer grille.
vg-rwall-cut-grille-self = You cut out {THE($target)}'s outer grille, exposing the external cover.
vg-rwall-unsecure-cover-start = {CAPITALIZE(THE($user))} begins unsecuring {THE($target)}'s external cover.
vg-rwall-unsecure-cover-start-self = You begin unsecuring {THE($target)}'s external cover.
vg-rwall-unsecure-cover = {CAPITALIZE(THE($user))} unsecures {THE($target)}'s external cover.
vg-rwall-unsecure-cover-self = You unsecure {THE($target)}'s external cover.
vg-rwall-mend-grille-start = {CAPITALIZE(THE($user))} begins mending the damage on {THE($target)}'s outer grille.
vg-rwall-mend-grille-start-self = You begin mending the damage on {THE($target)}'s outer grille.
vg-rwall-mend-grille = {CAPITALIZE(THE($user))} mends the damage on {THE($target)}'s outer grille.
vg-rwall-mend-grille-self = You mend the damage on {THE($target)}'s outer grille.
vg-rwall-slice-cover-start = {CAPITALIZE(THE($user))} begins slicing through {THE($target)}'s external cover.
vg-rwall-slice-cover-start-self = You begin slicing through {THE($target)}'s external cover.
vg-rwall-slice-cover = {CAPITALIZE(THE($user))} weakens {THE($target)}'s external cover.
vg-rwall-slice-cover-self = You finish weakening {THE($target)}'s external cover.
vg-rwall-secure-cover-start = {CAPITALIZE(THE($user))} begins securing {THE($target)}'s external cover.
vg-rwall-secure-cover-start-self = You begin securing {THE($target)}'s external cover.
vg-rwall-secure-cover = {CAPITALIZE(THE($user))} secures {THE($target)}'s external cover.
vg-rwall-secure-cover-self = You secure {THE($target)}'s external cover.
vg-rwall-pry-cover-start = {CAPITALIZE(THE($user))} starts prying off {THE($target)}'s external cover.
vg-rwall-pry-cover-start-self = You struggle to pry off {THE($target)}'s external cover.
vg-rwall-pry-cover = {CAPITALIZE(THE($user))} pries off {THE($target)}'s external cover.
vg-rwall-pry-cover-self = You pry off {THE($target)}'s external cover.
vg-rwall-fix-cover-start = {CAPITALIZE(THE($user))} begins fixing the welding damage on {THE($target)}'s external cover.
vg-rwall-fix-cover-start-self = You begin fixing the welding damage on {THE($target)}'s external cover.
vg-rwall-fix-cover = {CAPITALIZE(THE($user))} fixes the welding damage on {THE($target)}'s external cover.
vg-rwall-fix-cover-self = You fix the welding damage on {THE($target)}'s external cover.
vg-rwall-loosen-rods-start = {CAPITALIZE(THE($user))} starts loosening the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-loosen-rods-start-self = You start loosening the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-loosen-rods = {CAPITALIZE(THE($user))} loosens the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-loosen-rods-self = You loosen the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-install-cover-start = {CAPITALIZE(THE($user))} starts installing an external cover to {THE($target)}.
vg-rwall-install-cover-start-self = You start installing an external cover to {THE($target)}.
vg-rwall-install-cover = {CAPITALIZE(THE($user))} finishes installing an external cover to {THE($target)}.
vg-rwall-install-cover-self = You finish installing an external cover to {THE($target)}.
vg-rwall-slice-rods-start = {CAPITALIZE(THE($user))} begins slicing through {THE($target)}'s external support rods.
vg-rwall-slice-rods-start-self = You begin slicing through {THE($target)}'s external support rods.
vg-rwall-slice-rods = {CAPITALIZE(THE($user))} slices through {THE($target)}'s external support rods.
vg-rwall-slice-rods-self = You slice through {THE($target)}'s external support rods, exposing its internal cover.
vg-rwall-tighten-rods-start = {CAPITALIZE(THE($user))} starts tightening the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-tighten-rods-start-self = You start tightening the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-tighten-rods = {CAPITALIZE(THE($user))} tightens the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-tighten-rods-self = You tighten the bolts anchoring {THE($target)}'s external support rods.
vg-rwall-pry-inner-start = {CAPITALIZE(THE($user))} starts prying off {THE($target)}'s internal cover.
vg-rwall-pry-inner-start-self = You struggle to pry off {THE($target)}'s internal cover.
vg-rwall-pry-inner = {CAPITALIZE(THE($user))} pries off {THE($target)}'s internal cover.
vg-rwall-pry-inner-self = You pry off {THE($target)}'s internal cover.
vg-rwall-mend-rods-start = {CAPITALIZE(THE($user))} begins mending {THE($target)}'s external support rods.
vg-rwall-mend-rods-start-self = You begin mending {THE($target)}'s external support rods.
vg-rwall-mend-rods = {CAPITALIZE(THE($user))} mends {THE($target)}'s external support rods.
vg-rwall-mend-rods-self = You mend {THE($target)}'s external support rods.

vg-rwall-examine-1 = It has no outer grille
vg-rwall-examine-2 = It has no outer grille and the external reinforced cover is exposed
vg-rwall-examine-3 = It has no outer grille and the external reinforced cover has been welded into
vg-rwall-examine-4 = It has no outer grille or external reinforced cover and the external support rods are exposed
vg-rwall-examine-5 = It has no outer grille or external reinforced cover and the external support rods are loose
vg-rwall-examine-6 = It has no outer grille, external reinforced cover or external support rods and the inner reinforced cover is exposed

# vg13 tables and racks (tables_racks.dm, table_rack_parts.dm).
vg-table-already = <span class='warning'>There is already a table here!</span>
vg-table-cant-build = <span class='warning'>You can't build there!</span>
vg-table-parts-more-rods = <span class='warning'>You need at least four rods to do this.</span>
vg-table-parts-reinforce = <span class='notice'>You reinforce the {$target}.</span>
vg-table-parts-glass = <span class='notice'>You add glass panes to {THE($target)}.</span>
vg-table-parts-grass = <span class='notice'>{CAPITALIZE(THE($user))} adds grass to the wooden table parts.</span>
vg-table-disassemble-start = <span class='notice'>Now disassembling table...</span>
vg-table-weaken-start = <span class='notice'>Now weakening the reinforced table.</span>
vg-table-strengthen-start = <span class='notice'>Now strenghening the reinforced table.</span>
vg-table-weaken = <span class='notice'>Table weakened.</span>
vg-table-strengthen = <span class='notice'>Table strengthened.</span>

# vg13 windows, grilles and rods (window.dm, grille.dm, misc.dm).
vg-window-fasten = {CAPITALIZE(THE($user))} fastens {THE($target)}.
vg-window-fasten-self = You fasten {THE($target)}.
vg-window-unfasten = {CAPITALIZE(THE($user))} unfastens {THE($target)}.
vg-window-unfasten-self = You unfasten {THE($target)}.
vg-window-frame-unfasten = {CAPITALIZE(THE($user))} unfastens {THE($target)} from its frame.
vg-window-frame-unfasten-self = You unfasten {THE($target)} from its frame.
vg-window-frame-fasten = {CAPITALIZE(THE($user))} fastens {THE($target)} to its frame.
vg-window-frame-fasten-self = You fasten {THE($target)} to its frame.
vg-window-frame-pry-out = {CAPITALIZE(THE($user))} pries {THE($target)} from its frame.
vg-window-frame-pry-out-self = You pry {THE($target)} from its frame.
vg-window-frame-pry-in = {CAPITALIZE(THE($user))} pries {THE($target)} into its frame.
vg-window-frame-pry-in-self = You pry {THE($target)} into its frame.
vg-window-floor-unfasten = {CAPITALIZE(THE($user))} unfastens {THE($target)}'s frame from the floor.
vg-window-floor-unfasten-self = You unfasten {THE($target)}'s frame from the floor.
vg-window-floor-fasten = {CAPITALIZE(THE($user))} fastens {THE($target)}'s frame to the floor.
vg-window-floor-fasten-self = You fasten {THE($target)}'s frame to the floor.
vg-window-disassemble-start = {CAPITALIZE(THE($user))} starts disassembling {THE($target)}.
vg-window-disassemble-start-self = You start disassembling {THE($target)}.
vg-window-disassemble = {CAPITALIZE(THE($user))} disassembles {THE($target)}.
vg-window-disassemble-self = You disassemble {THE($target)}.
vg-grille-fasten = {CAPITALIZE(THE($user))} fastens the grille to the floor.
vg-grille-fasten-self = You fasten the grille to the floor.
vg-grille-unfasten = {CAPITALIZE(THE($user))} unfastens the grille from the floor.
vg-grille-unfasten-self = You unfasten the grille from the floor.
vg-grille-stand-in-front = <span class='warning'>You need to stand properly in front of the grille to place windows on it.</span>
vg-rods-need-two = <span class='notice'>You need at least two rods to do this.</span>
vg-rods-grille-start = <span class='notice'>Assembling grille...</span>
vg-rods-grille = <span class='notice'>You assembled a grille!</span>
vg-rods-weld = <span class='warning'>{CAPITALIZE(THE($target))} is shaped into metal by {THE($user)} with the welding tool.</span>
vg-rods-weld-self = <span class='warning'>You shape {THE($target)} into metal with the welding tool.</span>
