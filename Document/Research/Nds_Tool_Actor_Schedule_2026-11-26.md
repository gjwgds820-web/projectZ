# Original hunting tool / actor order (corrected revision9)

Programmer research,2026-11-26. ROM SHA256:2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234. No ROM payload distributed.

## Correction and proof scope

The prior24-case trace incorrectly supplied a selected pointer by equating selector IDs with loadout family IDs. That input was wrong and its preactor identity conclusion is withdrawn. The new oracle executes the actual selector2119B58 and original pointer table before the scheduler: **88 cases /12080 original ARM instructions PASS** (count may change when the report is rerun). Two loadout orders, eleven selector IDs and both active/blocked flags are covered.

`verify_nds_tool_actor_schedule.py` runs selector2119B58, selected-tool dispatcher21198D4, and global scheduler2120C38..2120E44. Original vtable pointers are used. Individual controller Update bodies, actor32 manager, UI FSM and graphics remain traced/controlled callback boundaries. The food oracle separately executes the real actor32 manager and sprite SDK order. No whole-hardware or Unity PASS is claimed.

## Distinct selector and loadout mappings

| Selector ID | Global pointer | Actual Update | Role and order |
|---|---|---|---|
|1|+54|2116F68|Hand/cursor, after loadout loop at2120E40|
|3|+5C|2125824|Gun, postactor loadout2|
|4|+E0|2118418|Rope grip, preactor at2119944|
|5|+70|2126244|Wire, postactor loadout3|
|6|+28|2116A5C|Food, postactor loadout4|
|7|+A8|211811C|Auxiliary pointer controller, preactor at2119958|
|8|+24|212485C|Bomb, postactor loadout7|
|9|+1C|212B030|Decoy, postactor loadout5|
|10|+CC|2127E40|Mine, postactor loadout8|
|11|+C0|2127658|Light, postactor loadout6|
|12|+FC|2128CB8|Trap, postactor loadout9|

Rope drawing uses global+74/Update21174B4 through loadout1. It is a **different object and function** from grip+E0/2118418. The grip constructor2118298 stores vtable212D350; its Update2118418 invokes generic FSM at2118424. The drawing constructor2117364 stores212D260; its Update invokes its own FSM at21174BC.

Selected Bomb8 does not invoke a preactor update; there is no duplicate Bomb counter tick from this selection. The preactor branch compares selector4/7, not family4/7.

## Global sequence

Input/selection manager+38 runs first. For active selector4/7 it invokes the above grip/auxiliary controller. Then actor32 manager2064FC8 runs at2120C70; each creature executes actor FSM then its main-sprite SDK advance then culling. The loadout array atglobal+2C is traversed in actual array order,12 bytes each, type at+4. Each family Update runs after all actors. Global+D0 nonzero with+94zero gates all loadout families except4(Food), and also gates the final Hand/cursor update. Optional selected-trap2120E24 branch is outside current trace cases.

| Family | Offset | Constructor | Vtable | Update |
|---|---|---|---|---|
|1 Rope draw|74|2117364|212D260|21174B4|
|2 Gun|5C|212565C|212DD08|2125824|
|3 Wire|70|2126014|212DDA0|2126244|
|4 Food|28|2116900|212D1D0|2116A5C|
|5 Decoy|1C|212AF2C|212E100|212B030|
|6 Light|C0|212758C|212DE38|2127658|
|7 Bomb|24|21245A4|212DCD0|212485C|
|8 Mine|CC|2127B94|212DEA0|2127E40|
|9 Trap|FC|2128B14|212DED8|2128CB8|

Names were crosschecked with the existing verified loadout family table, then concrete behavior: Gun2125B84/2125ED8 emits46, Bomb Update calls21249F8, Mine Update calls2127FDC, Food2116A80 reads portions+D4 and active+D8, Wire2126244 processes segment sprites. Hand is not a loadout family: constructor2116EB4/vtable212D208/Update2116F68; its FSM21170E8..211710C emits22/33 from READY.

## Bomb/Mine placement within one family update

Bomb Update212485C calls generic FSM20435A8 at2124864, then active slots21249F8 at2124878. Allocation21251C8 sets new slot+F4=2 at2125224, active count++, counter0; caller2125628 is inside its generic FSM transition. Mine Update2127E40 similarly invokes generic FSM then slots2127FDC. Allocation21285F4 sets slot+F4=2 at212865C; caller2128AE0 is inside its transition. Therefore a placement accepted by that generic transition is already visible to its same-family slot pass. Allocating after the slot pass would delay setup one extra family update. These caller facts are static, separate from the bounded global callback trace.


## New-entry timer boundaries (static, not full scheduler trace)

Light table212DE48 state1 transition212780C contains both pulse increment2127824..782C and TTL decrement21278AC..78B4. Entry21278D8 initializes; update2127968 is no-op. Thus new Light entry does not run transition1 again in the same update. Decoy table212E110 state1 transition212B208 increments preview counter at212B214..B21C; entry212B394 and no-op update212B434 establish the same rule.

Wire generic state0 transition2126E1C contains its two-slot switch. Completion2127430..743C writes counter600 and slotstate5, then branches21274D8 to next slot. The existing-state5 countdown branch21274C4..74D4 is not revisited for that slot in the same update. A newly completed wire first decrements on the next family update.
