#!/usr/bin/env python3
"""Sets ported machines' boards to vg13's component_parts: SS14's generic Manipulator stack goes, each vg13 part kind
becomes a tag requirement (any rating of that kind fits). Idempotent."""
import os, re, glob

ROOT = os.path.join(os.path.dirname(__file__), "..", "..", "..")
PROTOS = os.path.join(ROOT, "Resources", "Prototypes")

M, S, L, B, C, SC = "VgManipulator", "VgScanningModule", "VgMicroLaser", "VgMatterBin", "VgCapacitor", "VgConsoleScreen"
INCUBATOR = {C: 2, B: 1}
CHEM_DISPENSER = {S: 2, M: 2, L: 3, SC: 1}
CHEM_MASTER = {M: 1, S: 2, L: 2, SC: 2}
BOARDS = {
    # vg13 kitchen
    "VgGibberMachineCircuitboard": {B: 2, C: 2, S: 2, M: 4, L: 4},
    "MicrowaveMachineCircuitboard": {L: 1, S: 1, SC: 1},
    "VgFoodProcessorMachineCircuitboard": {S: 1, M: 2},
    "SmartFridgeCircuitboard": {M: 2, B: 4, S: 1, SC: 2},
    "VgMinifridgeCircuitboard": {M: 1, B: 2, S: 1, SC: 1},
    "VgConfectionatorMachineCircuitboard": {L: 1, S: 1, B: 1},
    "VgOvenMachineCircuitboard": {C: 2, L: 3, SC: 1},
    "ReagentGrinderMachineCircuitboard": {B: 2, L: 1, S: 1},
    "VgCondiMasterMachineCircuitboard": CHEM_MASTER,
    "VgBrewerMachineCircuitboard": CHEM_DISPENSER,
    "VgCondimentDispenserMachineCircuitboard": CHEM_DISPENSER,
    # vg13 botany and ranching
    "VgEggIncubatorMachineCircuitboard": INCUBATOR,
    "VgBoxClonerMachineCircuitboard": INCUBATOR,
    "HydroponicsTrayMachineCircuitboard": {B: 2, S: 1, C: 1, SC: 1},
    "SeedExtractorMachineCircuitboard": {M: 2, B: 1, L: 1, S: 1, SC: 1},
    "VgBotanyExtractorMachineCircuitboard": {S: 2, M: 1, L: 2, SC: 2, B: 1},
    "VgBotanyEditorMachineCircuitboard": {S: 2, M: 1, L: 2, SC: 1},
    "BiogeneratorMachineCircuitboard": {M: 2, B: 2, L: 3, S: 2, SC: 2},
    # vg13 medical and chemistry
    "VgSleeperMachineCircuitboard": {S: 1, M: 2},
    "VgCryoCellMachineCircuitboard": {S: 2, M: 3, SC: 1},
    "VgBodyScannerMachineCircuitboard": {S: 3},
    "VgDefibRechargerCircuitboard": {B: 2, M: 2, L: 1, SC: 1},
    "VgChemHeaterMachineCircuitboard": {L: 1, C: 1},
    "VgChemCoolerMachineCircuitboard": {S: 1, C: 1},
    "ChemDispenserMachineCircuitboard": CHEM_DISPENSER,
    "BoozeDispenserMachineCircuitboard": CHEM_DISPENSER,
    "SodaDispenserMachineCircuitboard": CHEM_DISPENSER,
    "ChemMasterMachineCircuitboard": CHEM_MASTER,
}


def edit(text, board, parts, upstream):
    m = re.search(rf"^  id: {board}\n", text, re.M)
    if not m:
        return text, False
    end = re.search(r"^- type:", text[m.end():], re.M)
    end = m.end() + (end.start() if end else len(text) - m.end())
    block = text[m.end():end]
    mb = re.search(r"^( *)- type: MachineBoard\n", block, re.M)
    if not mb:
        raise SystemExit(f"{board}: no MachineBoard")
    ind = mb.group(1) + "  "
    # The MachineBoard component runs until the next "- type:" at its indent.
    nxt = re.search(rf"^{mb.group(1)}- type:", block[mb.end():], re.M)
    cend = mb.end() + (nxt.start() if nxt else len(block) - mb.end())
    # Trailing blank and column-0 comment lines belong to what follows.
    body = block[mb.end():cend].split("\n")
    tail = []
    while body and (body[-1].strip() == "" or body[-1].startswith("#")):
        tail.insert(0, body.pop())
    cend -= len("\n".join(tail))
    comp = block[mb.end():cend]
    if "VgManipulator:" in comp or "VgMatterBin:" in comp or "VgScanningModule:" in comp or "VgCapacitor:" in comp or "VgMicroLaser:" in comp:
        return text, True
    comp = re.sub(rf"^{ind}  Manipulator: \d+.*\n", "", comp, flags=re.M)
    mark = "  # VG: vg13 component_parts" if upstream else ""
    entries = "".join(f"{ind}  {tag}:{mark}\n{ind}    amount: {n}\n{ind}    defaultPrototype: {tag}\n" for tag, n in parts.items())
    if re.search(rf"^{ind}tagRequirements:\n", comp, re.M):
        comp = re.sub(rf"^({ind}tagRequirements:\n)", lambda x: x.group(1) + entries, comp, count=1, flags=re.M)
    else:
        comp = comp.rstrip("\n") + f"\n{ind}tagRequirements:\n" + entries
    # A stackRequirements left empty is dropped.
    comp = re.sub(rf"^{ind}stackRequirements:\n(?!{ind}  )", "", comp, flags=re.M)
    block = block[:mb.end()] + comp + block[cend:]
    return text[:m.end()] + block + text[end:], True


def main():
    done = set()
    for f in glob.glob(os.path.join(PROTOS, "**", "*.yml"), recursive=True):
        text = open(f, encoding="utf-8").read()
        upstream = not os.path.relpath(f, PROTOS).startswith("_VG")
        new = text
        for board, parts in BOARDS.items():
            if board in done:
                continue
            new, found = edit(new, board, parts, upstream)
            if found:
                done.add(board)
        if new != text:
            open(f, "w", encoding="utf-8", newline="").write(new)
    missing = set(BOARDS) - done
    if missing:
        raise SystemExit(f"boards not found: {missing}")


if __name__ == "__main__":
    main()
