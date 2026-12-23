# Renovation and building while adventurers are inside: design

Step 4 of activation PR 2. This is a written design with a throwaway trial. **Nothing in this document is built.** Steps 8 and 9 build it after Review 1 and the owner's decision D2.

## 1. Summary

| Question | Answer |
| --- | --- |
| Do completely full floors of 60 and 80 tiles work? | Yes. The trial built both with the existing layout rules and the native geometry, filled them and let parties walk through both |
| Does renovation change the limits? | Yes. On the full 80 tile floor one party already used 69% of its limit in play. The rule is at most 50% |
| Does renovation change the save format? | Not by itself. Building while occupied does: a party must keep its own floor plan |
| Can adventurers stay inside while the player builds? | Yes. It worked in the trial. Estimate for the real work: 4 to 6 hours, as planned. The stop rule of D1 is not reached |
| Do compact explored areas help? | Yes, together with one more change: the record must stop keeping a note for every step over a used trap (section 3.1). The largest party record in play then falls from 225,453 to about 41,600 bytes |
| Recommendation for D2 | Option A, compact explored areas, in one format change with the party's floor plan and the trap notes |

## 2. How it was measured

- The trial was a patch of about 70 lines on commit `19a2b1a5`, with two files that hold only trial code. It was never committed and has been removed. A copy is in the private evidence folder.
- It used the production writers, the production limits and a real record store in the folder of an isolated test product.
- Floor 1, 60 of 60 tiles: entrance, basic room, large chamber, terminal, 4 corridor tiles, one side branch.
- Floor 2, 80 of 80 tiles: entrance, two large chambers, terminal, 10 corridor tiles, one side branch. A second version has one large chamber and two rectangles.
- Parties of up to five entered at every opportunity. Mana was unlimited, so that everything could be placed. The dungeon was saved every four seconds of dungeon time.

What the trial does not show: upgrades and retirement while a party is inside, closing a floor, removing a room, the editor screen, a Windows build, and dungeons that have been played for many hours.

## 3. Sizes

### 3.1 One party

Largest party records on full floors, 49 items were placed. The numbers come from five runs with 19 parties in total. The table shows the last run of each layout, with 5 and 3 parties.

| Part of one record | Two large chambers on floor 2 | One chamber, two rectangles |
| --- | ---: | ---: |
| Whole record today | 174,079 B, 53% | **225,453 B, 69%** |
| Longest time that one party was inside | 168 s | 264 s |
| The same record with compact areas | 54,591 B | 92,983 B |
| **With compact areas and without idle trap notes** | **41,595 B, 13%** | **33,532 B, 10%** |

The first run, with 34 items, had 168,286 B (51%). Each row shows the largest value over all parties, so the rows of one column can come from different parties.

**Finding: trap notes without effect.** When a body steps over a trap that this party has already used, `FineTrapContacts.Reach` adds an outcome `AlreadyActivated` with the cells it touched. It has no effect, but it stays in the record until the party leaves the floor. One party collected 351 trap notes in 236 seconds. Only 9 of them had an effect. The other 342 took 59,451 bytes. **This part has no upper limit**, so a party that stays long enough passes any limit. It exists in the native system today. It is not reachable in the normal game. Raising the limit alone does not solve it.

**Change for step 8:** keep only outcomes that did something, and one counter for all outcomes. The clock needs the counter: it orders several trap events at the same moment by it (`FineForegroundClock.SelectExpeditionMotion`). Outcomes with an effect are limited, because each trap works at most once for each party and floor. The movement part then has an upper bound for the first time.

Theoretical maximum of one record. "Theoretical" means that every member has seen every cell and stood in every place, with 154 items. Nobody has seen that in play.

| Part | Today's form, 80 tiles | New form |
| --- | ---: | ---: |
| Explored areas | 317,943 | 18,009 |
| Condition of up to 154 monsters | 34,188 | 34,188 |
| Movement and traps, without idle notes | 20,480 | 20,480 |
| Everything else, as derived before | 19,456 | 19,456 |
| The party's own floor plan, up to 72 items | 4,808 | 4,808 |
| **Total** | **396,875 (121% of today's limit)** | **96,941 (30%)** |

The areas of 317,943 bytes were written by the production code for a party that knows the full floor. The new form uses the hard upper bound of section 5.3. The filled floor 2 needed 9,671 bytes.

### 3.2 The other records on full floors

| Record | Largest | Limit | Used |
| --- | ---: | ---: | ---: |
| Primary | 22,305 | 196,608 | 11% |
| One floor of the primary | 20,303 | 131,072 | 15% |
| Primary history | 14,869 | 40,960 | 36% |
| Runtime | 1,520 | 81,920 | 2% |
| One floor of the runtime | 8,437 | 32,768 | 26% |
| Run history | 9,112 | 40,960 | 22% |
| Floor template | 5,609 | 16,384 | 34% |
| Floor page | 611 | 24,576 | 2% |
| Apparatus | 2,051 | 65,536 | 3% |
| Continuity | 3,447 | 131,072 | 3% |
| Whole save | 460,607 | 4,194,304 | 11% |
| Spatial records | 87 | 165 | 53% |

Building and writing one save took 241 to 346 ms at the median and 510 ms at most, in the Editor on the reference PC. Step 10 measures this in a Windows build.

### 3.3 Limits after the change

Rules as today: the worst case of each record is at most half of its limit, the theoretical maximum fits, and a whole save fits. The numbers assume 154 items, which is all that the cap of 165 spatial records allows.

| Limit | Today | New | Worst case in it |
| --- | ---: | ---: | --- |
| `ExpeditionBytes`, option A | 327,680 | **327,680, unchanged** | 96,941, 30% |
| `ExpeditionBytes`, option B | 327,680 | 524,288 | 396,875, 76% |
| `PrimaryFloorBytes` | 131,072 | **163,840** | 70,858, 43%. Today it would be 54%, over the half |
| `PrimaryBytes`, `RuntimeBytes`, `ContinuityBytes`, `ApparatusBytes` | | unchanged | 48%, 44%, 26%, 25%, as derived before. They depend only on the 154 items |
| All others | | unchanged | At most 36% in the trial |
| `ClosureBytes`, option A | 4,194,304 | **unchanged** | 3,265,882, 78% |
| `ClosureBytes`, option B | 4,194,304 | unchanged | 3,865,750, 92% |

`primary-floor` = 154 items of 341 bytes, up to 36 active items on one floor of 282 bytes, and 8 KiB for the floor itself. An empty floor with three rooms measured 5,540 bytes.

- **64 tile limit** (`MaximumCanonicalMaterializedTiles`): it is a limit for one footprint, and for the sum of all corridor tiles of all floors together. With a required route in one line, one side branch for each floor and corridors of 1 to 6 tiles, the most is 20 tiles on floor 1 and 25 on floor 2, together 45. **It stays 64.** It must grow before a third floor.
- **165 spatial records:** enough. The most rooms that fit are 3 on floor 1 and 4 on floor 2. Such a dungeon has about 46 records of structure and about 51 active items, so about 68 stay free for stored items. **It stays 165.**
- `FineRootLimitDerivationTests` pins all of these inputs. Step 8 changes it first, so that it fails until the new numbers are in.

## 4. Each party keeps its own floor plan (D1)

### 4.1 The rule

A party plays the dungeon as it was when the party entered, on every floor. A saved change applies to the next party. This is Phase 7A0 Decisions 57 and 63 and owner decision D1.

### 4.2 The change

Today one compiled plan (`visits`) serves all parties. A party's record already keeps the dungeon and the monsters' condition from its admission. Only the exact positions of placed items are missing.

1. `Expedition` holds its plan: the placement addresses, and the compiled floors made from them. Compiling is a pure function of the admission runtime, the monsters' condition and the addresses, so the save stores only the addresses.
2. Every place that asks "which floor plan" asks the party. The dungeon's current plan serves only admissions and the editor.
3. `RequireNativeVacantEdit` no longer refuses an occupied floor. A dungeon that is not at rest is still refused.
4. The record gets the addresses. In the trial they took 2,149 bytes for 34 items.

Parties whose plan is the same share one compiled copy in memory. Compare by content after reopening, never by object identity: the trial made exactly that mistake at first.

### 4.3 What happens to an item that the player changes while a party uses it

The current game already answers each case. Native play takes the same answer.

| The player | The party inside |
| --- | --- |
| Moves or stores a trap | The trap no longer fires for this party (`TrapApparatusState.Authorize`: absent or moved) |
| Moves, stores or replaces a monster | The party still meets it at the old place |
| Retires a monster for good | The party still meets it. Its damage is not charged to anyone (`LivingDungeonForegroundReconciliation.Apply`) |
| Moves or stores a loot node | The party can still collect it. This is the plan at its admission |
| Adds something | The party does not see it |
| Upgrades a monster that a party may still damage | Refused with `combat.monsterology.captured_obligation`, as today |

**Damage is a debit.** Today native combat sets the monster's health and demands that nobody else has changed it. With two plans that is wrong. The change subtracts the damage of the hit, never below zero, and skips a monster that no longer exists. This is the current game's rule.

**A room is clear** when this party's own copies of its monsters are down, not when the shared record says so. A trap that no longer exists counts as used.

**One monster can be in two places.** If a monster moves to the other floor while a party still fights it at the old place, a second party can meet it at the new place. Both debits count. The current game has the same effect.

### 4.4 Renovation of the building itself

The plan covers rooms and corridors too, because it is compiled from the party's admission runtime. The old party walks on the old floor until it leaves. Rooms, doors and corridors that no longer exist need no special case.

The world view must show the party on **its** floor. Decision 62 hides the party while the editor is open. **Open point for step 9:** after saving, the view shows the new floor while the old party still walks on the old one. Proposal: show the party's floor plan while it is inside, with a short text that says the change is for the next visitors.

### 4.5 Closing a floor

- Closing affects the next party. A party already inside goes on, and still goes down to the closed floor. The current game does this too.
- Today the number of compiled floors must equal the number of open floors, in memory and in the save (`RestoreOccupiedRoot`). With a party on a closed floor this no longer holds.
- **Rule:** the counters for vacancy, condition and maintenance belong to every floor that has been built and opened once, open or closed. The current plan lists only open floors. A party's `FloorOrdinal` refers to its own plan.
- A closed floor heals and repairs as soon as it is empty, as today.
- A finished party keeps only its result and has no plan. Closing does not touch it.
- Floor 1 can never be closed (`floor.lifecycle.first_floor_required`).

This part was read in the code, not tried.

### 4.6 What adventurers remember after a redesign

- **The party inside** remembers only its own floor. It never mixes old and new, because both come from its own plan. It already forgets the cells of a floor when it goes to the next one.
- **Shared knowledge** of earlier visitors counts only while the fingerprint of the floor's layout and content is the same (`FloorKnowledgeApplicability`). After a redesign the next party explores again. A party that entered before the change teaches nothing about the new floor.
- Opening or closing a floor does not change the fingerprint, so its knowledge is still valid after reopening.
- **Point for the reviewer:** the fingerprint works with tiles. Moving an item by a few cells inside one tile keeps the old knowledge. That is so today. I propose no change.

## 5. Compact explored areas (D2, option A)

### 5.1 Encoding

| What | Today | New |
| --- | --- | --- |
| A set of cells | 8 bytes for each cell | A rectangle around the cells and one bit for each cell in it |
| Openings between cells | 16 bytes each | Two such rectangles: openings to the east and to the north, each named by its first cell |
| Places where a member stood | The member's name and 8 bytes for each place | One rectangle for each member |

A rectangle is 8 bytes (width, height, left, bottom, two bytes each). An empty set is one zero width.

**Strict reading:** exactly one byte form for each set. The rectangle must be as small as possible, unused bits must be zero, sizes must be inside the floor's bounds, and the existing check that capturing again gives the same bytes stays.

**Identity:** `NativeExecutionIdentity` is made from the decoded sets in their fixed order, not from the encoded bytes. So the new form changes no result of play.

### 5.2 Measured

In the trial every party's areas were encoded and decoded again after each save. All were equal.

| Areas only | Today | Compact |
| --- | ---: | ---: |
| Largest in play, floor 2 (at 236 s) | 124,356 | 7,422 |
| Floor 1 completely known by all five | 231,631 | 4,555 |
| Floor 2 completely known by all five, two chambers | 317,943 | 9,671 |
| Floor 2 completely known by all five, three rooms | 316,123 | 7,016 |

### 5.3 For about 100 floors with one party on each

- The size depends only on the floor that the party is on, not on the number of floors. A floor of 14 by 14 tiles costs at most 621 bytes for each set, and a party of five has at most 29 sets: **about 18 KB for each party**, whatever it has seen. That is a hard upper bound.
- 100 parties: at most about 1.8 MB for areas. Today's form would need up to about 32 MB.
- The areas are then no longer the largest part. In play, the largest whole record was 41,595 bytes. 100 such parties need about 4.2 MB, as much as the whole save may have today. In theory it is 9.7 MB.
- **So this encoding can stay for 100 floors. The whole save limit (4 MiB), the 32 party references and the repeated copies of the admission dungeon cannot.** They belong to the root version for the split by floor, which the registry requires before public release anyway.

## 6. The one format change of step 8

| Part | Change |
| --- | --- |
| Party record | Areas in the compact form, plus the placement addresses |
| Manifest | Counters for every floor that has been opened, not only for open floors |
| Trap outcomes | Only those with an effect, and a counter for all |
| Record version, executable id | New values. An older native save is refused with its bytes kept |
| `fine_store_limits.json` | New limits from section 3.3 |

No player has a native save, so nothing is converted. Preview saves stop working at this point. The start sheet says so.

## 7. Renovation itself (step 9)

- **Reuse, do not rebuild.** The services of the current game work on a detached copy: `StructuralEditService`, `StructuralRouteRenovationService`, `StructuralRouteInsertionService`, `StructuralDeletionService`, `OptionalBranchStructuralEditService`, `CorridorRenovationConsequences` and `StructuralInvestment`. The trial used the first two for both full floors without changing them.
- **One new draft command** that holds an ordered list of building steps for one floor, like `FineFloorLayout` today. The first layout of floor 2 uses the same command, so it can hold several rooms at once.
- **Checked twice:** once by the layout rules of the current game, once by the fine geometry (doors, corridors, places where a body fits). A change that fails either is refused with a text.
- **Content of removed rooms** goes to storage with today's rules and prices. Content in a moved room moves with it, because native positions are relative to the room.
- **Corridor traps** keep their place only if their corridor still has the same lineage (`EdgeLineage`). Otherwise the player decides, as today.
- **Undo while drafting** drops the last command and calculates again. **The 30-second undo** stays on the developer screen (D4).
- **Several rooms on one floor** are already handled by movement, combat and the records. The one place that assumed a single room is the limit test.

## 8. What can go wrong

| Risk | Protection |
| --- | --- |
| A place in the code still uses the shared plan | In step 8 the shared plan gets a name that only admission and the editor may use, and a guard test counts its uses |
| A monster is charged twice or healed for free | The debit rule, with tests for a monster that is moved, stored, retired and met twice |
| A saved party and its reopened copy differ | A twin that never saves must stay equal, with random building steps. The trial did this |
| A damaged record is accepted | Strict reading, and a test for each field |
| Long play finds a larger record | Stop rule of step 8: more than half of a limit in play. A test with a party that stays for a very long time |

## 9. Results of the trial for D1

| Test | Result |
| --- | --- |
| Random building while parties are inside | Passed. 107 steps, 8 parties, 33 changes, 32 of them while a party was inside, 8 during a fight, on both floors. 9 moves, 10 placements, 14 items stored. None was refused |
| Comparison with a twin that never saves | Always equal. The other copy was saved and reopened after every step |
| A party keeps its floor | Passed. All content was removed while the party was inside. What the party sees stayed the same, also after reopening. The next party gets the new plan |

Not tried: upgrades, retirement and replacements while occupied, changes of rooms while occupied, and closing a floor. Steps 8 and 9 need tests for each.

**Estimate for the real work of D1: 4 to 6 hours**, of which about half is tests. The trial needed changes at 53 places in five files. Not included: compact areas (2 to 3 hours), the trap notes (about half an hour), and closing a floor (step 9, 1 to 1.5 hours, already in its estimate).

## 10. Alternatives that were not chosen

- **Copy the whole floor plan into each party's record.** Simpler to read, but larger, and it stores facts twice.
- **Forbid building while a floor is occupied.** The owner rejected it (D1).
- **Only raise the party limit to 512 KiB (D2, option B).** 396,875 bytes in theory are 76% of the higher limit, and a whole save could reach 92%. In play, 225,453 bytes are 43%. It works only if the trap notes are fixed too. The format changes anyway because of D1, so this saves only the 2 to 3 hours for the encoding, and that change would come later and make existing saves unreadable.
- **Compress the record** (for example with deflate). The bytes can depend on the library version, so equal dungeons might not give equal saves.
