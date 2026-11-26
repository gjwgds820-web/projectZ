# Native wire contact and session subtype verification

Programmer investigation, 2026-11-26. Supplied ROM SHA256 `2092998ee80d6646c7115ef8f008f955e72e1860c718dc8d7cbc3b8cea9f2234`.

## Geometry and slot order

Original contact `0x02126C4C..26D44` scans two slots in index order and tests only phase5 slots. Bounds initializer `0x021268C4..26928` stores signed endpoint min/max without thickness or padding. Contact first requires strict overlap between the wire bounds and the animal rectangle `(x-width/2, y-height)..(x+width/2, y)`. Equality on any rejected boundary is not contact.

The animal's position is its horizontal baseline. Width and height are supplied by the current sprite animation cell's NCER getters (`0x02112064..2088`: W getter0x02047260, H getter0x0204722C), shifted left12. There is no fixed species width/height in this caller.

For Magnet subtype2/3, width and height are right-shifted once **inside each active-slot iteration**. The mutable original registers are not restored after a first-slot miss. Thus two active Magnet slots test half size then quarter size; an inactive first slot does not halve. The predicate returns the first contacting index or -1.

After the Q12 broadphase, both wire endpoints and horizontal animal baseline endpoints are arithmetic-right-shifted12, then passed to `0x02065F50..66080`. This is the original signed 32-bit segment predicate, including its integer quotient comparison, collinear/degenerate dot-product branch and overflow. It is not replaced with an epsilon, capsule distance, or mathematically different geometry library. Some degenerate inputs have the original nonstandard behavior, intentionally preserved.

Production helper: `Client/Assets/ProjectZ/MapEdit/Runtime/NdsWireContact.cs`.

- `Slot(startXQ12,startYQ12,endXQ12,endYQ12,active,magnet)` stores one slot.
- `FindFirstContact(actorXQ12,actorYQ12,widthQ12,heightQ12,slot0,slot1)` returns -1/0/1.
- `IntersectsNativeSegments(...)` exposes the exact integer kernel for independent comparisons.
- Original runtime has one common wire subtype. The helper can represent per-slot booleans for testing, but a mixed-type production loadout is **not native-equivalent**. Production must supply the selected session subtype consistently.
- World X/Z conversion and 3D animal footprint dimensions are explicit ProjectZ presentation adapters. They are not claimed to equal the original current NCER cell dimensions.

## Executable geometry evidence

`Document/Tools/verify_nds_wire_contact.py` runs original bounds setup, full contact function, segment predicate, and **actual signed software division0x0202A9F4**, with no mathematical replacement for that division. Fixture RAM supplies position/slot/NCER dimensions. It checks 1,042 signed division cases, exports 4,761 segment cases and 8,184 contact cases, executing **1,295,586 original ARM instructions**. Inputs include fractional Q12 edges, signed coordinates, inactive slots, all six subtypes, two-slot ordering, zero width/length, endpoint/parallel/collinear inputs and large integer cross products.

`Document/Tools/validate_nds_wire_contact.py` compiles the actual production helper and `NdsWireContactStandaloneValidation.cs`: **12,948 C# assertions pass** against those original vectors and empty-slot invariants.

Artifacts:
- `Document/Validation/Nds_Wire_Contact_2026-11-26.json`
- `Document/Validation/NdsWireContact_Standalone_Validation.txt`

Helper SHA256: `b3264806f28e52e58026791107f8ae3e8208ae4380cfbf6896d050451bcf7c17`.

## One wire subtype is selected for a hunting session

The original session resource setup iterates five saved `(family,subtype)` entries (8 bytes each), `0x0211D724..D8F8`. The family duplicate gate `0x0211D73C..D780` skips a later entry if that family is already registered. Accepted entries store family at +4 and subtype at +8 in the resource table (`0x0211D8CC`, `0x0211D8DC`). Thus it does not create resources for two distinct wire subtypes at once.

The hunt initializer `0x0211F318..F330` constructs **one** wire controller. Wire initialization `0x0212607C` obtains family3's selected subtype via `0x0211F004`, and `0x021260E0` stores it at controller+0x3C. This store repeats only while initializing the two slots' sprite objects. A scan of the controller code `0x02126014..27530` finds no other immediate store to that subtype field. Stroke start, stroke completion and replacement do not update it.

The family getter searches the resource table for the first matching family and returns +8; an explicit global special-family override is handled separately at `0x0211F060..F070`. Both contact and effect use the same controller subtype. The effect path `0x0211209C..20C8` reads it through `0x02126C1C`, then dispatches Normal/Magnet/Spark. No per-slot subtype field is consulted.

Therefore a ProjectZ wire selection should be fixed for that hunting session, with both slots, replacement, range, inventory and contact effects using it. Selecting another subtype during the session, or treating existing slots as different types, is a gameplay difference rather than a 3D visualization adaptation.

`verify_nds_wire_loadout.py` executes the actual duplicate-family gate for 3,438 normal cases plus six explicit-special-family cases, and the native subtype getter for72 cases. The initializer call/store addresses are static guards. Total **125,667 original ARM instructions**. Output: `Document/Validation/Nds_Wire_Loadout_2026-11-26.json`. It does not claim full inventory UI or asset-loading emulation.

## Validation limits

These helpers/oracles establish native numeric behavior. They do not establish whole Unity input flow, animation-specific footprint parity, placement map validity, normal-wire navigation response, or repeated effect state transitions. Those require the production integration and independent planner's play tests. No score is assigned here.
## Equipped family mapping and integration caution

| Equipped family | ProjectZ tool group | Hunt initialization |
| --- | --- | --- |
| 0 | Empty | skipped |
| 1 | Rope: enclosure, rope mark and pulling | `0x02117480` / `0x0211838C` |
| 2 | Guns | `0x021256CC` |
| 3 | Wires | `0x0212607C` |
| 4 | Food | `0x021169A8` |
| 5 | Decoys | `0x0212AFD0` |
| 6 | Lights | `0x02127618` |
| 7 | Bombs | `0x0212464C` |
| 8 | Mines | `0x02127C3C` |
| 9 | CaptureTrap / DigiPrison | `0x02128BD4` |

These are equipped-item families from the initialization dispatch `0x0211F278..F400`, **not** animal resistance indices. The duplicate-family gate applies to Rope and Gun as well. Before-hunt UI replacement of an already chosen family is a reasonable presentation decision, but its exact original click UX is not established by the setup deduplication trace alone.

The pure contact predicate does not validate the existing 3D navigation barrier. At investigation time, production `BlocksMovement` still used a capsule-like pre-contact barrier for every wire type. That can prevent an animal from reaching the newly accurate native baseline intersection. Original Normal dispatch calls response-vector helper `0x02126D48` after contact; Magnet/Spark dispatch into their reaction states. A universal pre-contact capsule barrier is not established by this source. This concern was sent to the root and gear programmer for integration correction, and must not be hidden by the numeric helper PASS.
## Normal-wire response and state behavior

Normal contact calls `0x02126D48`. Given wire start A, end B and the proposed actor point P, `0x02065D88` forms `V=B-A`, `U=P-A`, then `V cross (V cross U)` through the original Q12 vector cross SDK `0x02002990`. It normalizes that vector with SDK `0x02002A74`, then negates it. The returned direction points away from the line. This is not reflection of an incoming velocity. A point exactly on the line, or a zero-length wire, yields zero direction; no arbitrary fallback normal is added.

The caller `0x021118AC..190C` shifts the direction left5 (32 native pixels) and adds it to the **current** sprite position to overwrite actor destination+0x48/+0x4C. It does not instantly move the sprite. State8 is retained; HP<=0 also retains the current state. Otherwise it requests state3 (fast movement). The movement programmer additionally traced the contact path returning before the proposed position is committed at `0x02111A6C`: the contact attempt cancels that move. Magnet/Spark contact follows its own response branches rather than a universal pre-contact capsule wall.

Production helper `NdsWireResponse.cs` exposes:

- `GetRepelDirectionQ12(startX,startY,endX,endY,pointX,pointY,out dx,out dy)`.
- `GetRetreatDestinationQ12(currentX,currentY,dx,dy,out targetX,out targetY)`.
- `ShouldEnterFastState(nativeState,hp)`.

Do not normalize the result again with Unity floating-point math. The helper preserves signed Q12 cross-product rounding, the SDK's divide/square-root normalization precision, and original signed wrapping/high-word behavior.

`verify_nds_wire_response.py` executes the original response plus cross/normalize SDK for3,294 vectors, then the original destination/state gate for576 cases (state1/2/3/5/8/11/13/19, HP-1/0/1/240, zero direction, fractional/overflow values). The destination write is executed; state3 dispatch is observed at its call boundary rather than running its whole entry routine. Total785,514 original ARM instructions. Only DS hardware divide/sqrt peripheral results are modeled with integer operations; native SDK helper returns are not stubbed.

`validate_nds_wire_response.py` compiles production `NdsWireResponse.cs` and checks **8,316 assertions PASS** against those original vectors/branches. Output: `Document/Validation/Nds_Wire_Response_2026-11-26.json`, `Document/Validation/NdsWireResponse_Standalone_Validation.txt`. Helper SHA256 `81542b71d7e09bd37b00a5c2b01372b77ce6c9b5a6edc328d19f501bdfc37dbc`.

The pure helper and original branch execution do not by themselves establish the production Agent movement hook, capsule-barrier removal, repeated tool reaction transitions, rope-manager synchronization or full Unity player-input behavior. These are separately owned integration/play tests.