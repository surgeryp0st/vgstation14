# vg13 vending port tools

1. `python3 Tools/_VG/vending/vg_parse.py ../vgstation13 <out>/vg_vending.json`: vg13's vending machines
   (code/game/machinery/vending.dm, list vars inherited) and the name and description of every item they stock.
2. `python3 Tools/_VG/vending/match.py <out>/vg_vending.json <out>/match.json`: first pass of vg13 item to SS14
   entity, by normalized name (`hit`, `multi` for several candidates, `miss`). Run from the repo root.

3. `python3 Tools/_VG/vending/gen_vending.py [../vgstation13]`: writes the stock, prices, premium items, ads and
   slogans of the machines in its `MACHINES` table, and the cups and cans they need. Stock is matched through its
   `HAND` table, then `Tools/_VG/items/items.yml`, then the port's naming (`VgFood...`, `VgDrink...`); what has no
   port entity is listed at the end and left out. A machine joins by an entry in `MACHINES` and its `pack:` pointing
   at the generated inventory (`# VG` in vending_machines.yml, or a new entity in
   `Resources/Prototypes/_VG/Entities/Structures/Machines/vending.yml`), or by `NEW_MACHINES` for a new entity with
   vg13's sprite. Clothing with no SS14 counterpart, and vg13's clothing boxes, come from
   `Tools/_VG/clothing/gen_clothing.py` (see its README).
