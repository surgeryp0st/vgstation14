# vg13 vending port tools

1. `python3 Tools/_VG/vending/vg_parse.py ../vgstation13 <out>/vg_vending.json`: vg13's vending machines
   (code/game/machinery/vending.dm, list vars inherited) and the name and description of every item they stock.
2. `python3 Tools/_VG/vending/match.py <out>/vg_vending.json <out>/match.json`: first pass of vg13 item to SS14
   entity, by normalized name (`hit`, `multi` for several candidates, `miss`). Run from the repo root.

Next: a hand-checked mapping file, the vg13 items SS14 lacks ported as entities, then the generator for the
machines (sprites from icons/obj/vending.dmi, stock, prices, premium, ads and slogans) and the map migration.
