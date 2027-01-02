# Renovation and building while adventurers are inside: design

Step 4 of activation PR 2. This is a written design with a throwaway trial. **Nothing in this document is built.** Steps 8 and 9 build it.

**Version 2.** [Review 1](PR_291_Review_1_Design_2026-12-23.md) approved this design with corrections. C1 to C9 and C11 are worked in below. Each was checked in the code and none was disputed. The owner chose D2, option A, on 2026-12-23. C10 is in section 9, C12 stays open (section 4.7).

## 1. Summary

| Question | Answer |
| --- | --- |
| Do completely full floors of 60 and 80 tiles work? | Yes. The trial built both with the existing layout rules and the native geometry, filled them and let parties walk through both |
| Does renovation change the limits? | Yes. On the full 80 tile floor one party already used 69% of its limit in play. The rule is at most 50% |
| Does renovation change the save format? | Not by itself. Building while occupied does: a party must keep its own floor plan |
| Can adventurers stay inside while the player builds? | Yes. It worked in the trial. Estimate for the real work: 4 to 6 hours, as planned. The stop rule of D1 is not reached |
| Do compact explored areas help? | Yes, together with one more change: the record must stop keeping notes about traps (section 3.1). The largest party record in play then falls from 225,453 to about 41,600 bytes |
| D2, decided by the owner | Option A, compact explored areas, in one format change with the party's floor plan, the trap notes, and the removal of private copies and of the map during a retreat (sections 5.4 and 5.5) |

## 2. How it was measured

- The trial was a patch of about 70 lines on commit `19a2b1a5`, with two files that hold only trial code. It was never committed and has been removed. A copy is in the private evidence folder.
- It used the production writers, the production limits and a real record store in the folder of an isolated test product.
- Floor 1, 60 of 60 tiles: entrance, basic room, large chamber, terminal, 4 corridor tiles, one side branch.
- Floor 2, 80 of 80 tiles: entrance, two large chambers, terminal, 10 corridor tiles, one side branch. A second version has one large chamber and two rectangles.
- Parties of up to five entered at every opportunity. Mana was unlimited, so that everything could be placed. The dungeon was saved every four seconds of dungeon time.

What the trial does not show: upgrades and retirement while a party is inside, closing a floor, removing a room, the editor screen, a Windows build, and dungeons that have been played for many hours.

## 3. Sizes

### 3.1 One party

Largest party records on full floors, 49 items were placed. The numbers come from five runs. They name 19 parties, but the later runs repeat the same ones, so 12 are different. The table shows the last run of each layout, with 5 and 3 parties.

| Part of one record | Two large chambers on floor 2 | One chamber, two rectangles |
| --- | ---: | ---: |
| Whole record today | 174,079 B, 53% | **225,453 B, 69%** |
| Longest time that one party was inside | 168 s | 264 s |
| The same record with compact areas | 54,591 B | 92,983 B |
| **With compact areas and without idle trap notes** (without all notes it is slightly smaller) | **41,595 B, 13%** | **33,532 B, 10%** |

The first run, with 34 items, had 168,286 B (51%). Each row shows the largest value over all parties, so the rows of one column can come from different parties.

**Finding: trap notes without effect.** When a body steps over a trap that cannot fire, the movement part adds an outcome with the cells it touched: `AlreadyActivated` when this party has used the trap, another reason when the trap was not ready. It has no effect, but it stays in the record until the visit ends: `FineMotion.Land` copies all notes to the next floor. One party collected 351 trap notes in 236 seconds. Only 9 of them had an effect. The other 342 took 59,451 bytes. **This part has no upper limit**, so a party that stays long enough passes any limit. It exists in the native system today. It is not reachable in the normal game. Raising the limit alone does not solve it.

**Change for step 8 (C5):** the save keeps no trap notes, only one counter. Nothing in the game reads the notes: reports and Heat use `ReachedAssignments`, and "once for each party and floor" has its own list. The separate list of used triggers for the notes goes away too. **The counter counts every resolved trap, also those without effect.** The clock orders several trap events at one moment by it (`FineForegroundClock.SelectExpeditionMotion`) and refuses the second event if two get the same number. The movement part then has an upper bound for the first time, also for 100 floors.

Theoretical maximum of one record. "Theoretical" means that every member has seen every cell and stood in every place, with 154 items. Nobody has seen that in play.

| Part | Today's form, 80 tiles | New form |
| --- | ---: | ---: |
| Explored areas | 317,943 | 18,009 |
| Condition of up to 154 monsters | 34,188 | 34,188 |
| Movement and traps, without idle notes | 20,480 | 20,480 |
| Everything else, **measured, not a maximum** (C9) | 19,456 | 19,456 |
| The party's own floor plan, up to 72 items | 4,808 | 4,808 |
| **Total** | **396,875 (121% of today's limit)** | **96,941 (30%)** |

The areas of 317,943 bytes were written by the production code for a party that knows the full floor. The new form uses the hard upper bound of section 5.3. The filled floor 2 needed 9,671 bytes.

**"Everything else" (C9).** 19,456 bytes is an older measurement from smaller floors. In this trial that part reached 18,980 bytes (98% of it) with 49 items. It holds up to six copies of each monster sighting, so more monsters in sight would exceed it. With option A about 70% of the limit is free, so this is no danger, but the number is not a proof. Step 8 calculates this part from the rules in `FineRootLimitDerivationTests` (sightings: at most one shared and one newer private one for each member and monster, section 5.4). Any part that stays measured is marked as measured there and counted twice.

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

- **64 tile limit** (`MaximumCanonicalMaterializedTiles`): it is a limit for one footprint, and for the sum of all corridor tiles of all floors together. With a required route in one line, one side branch for each floor and corridors of 1 to 6 tiles, the most is 20 tiles on floor 1 and 25 on floor 2, together 45. **It stays 64.** It must grow before a third floor (confirmed by the owner on 2026-12-31 for step 2 of milestone 4).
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
| Moves a trap to another tile, or stores it | The trap no longer fires for this party (`TrapApparatusState.Authorize`: absent or moved). Inside one tile it still fires at the old spot |
| Moves, stores or replaces a monster | The party still meets it at the old place |
| Retires a monster for good | The party still meets it. Its damage is not charged to anyone (`LivingDungeonForegroundReconciliation.Apply`) |
| Moves or stores a loot node | The party can still collect it. This is the plan at its admission |
| Adds something | The party does not see it |
| Upgrades a monster that a party may still meet | Refused with `combat.monsterology.captured_obligation`. The exact rule is below |

**Built on 2026-12-24** (step 8, part 2). One thing is left for step 9: the picture. The screen shows the present floor, also while an older party still walks on its own. Step 8 adds a text that says so, and draws a monster that was moved or stored where the party still meets it. Without renovation, only placed items can differ. With renovation a party could seem to walk through a wall, so step 9 has to show the old floor.

#### Damage and condition of a monster (C2)

Today native combat sets the monster's health and demands that nobody else has changed it. With two plans that is wrong. The full rule, which follows the current game:

1. **Damage is a debit.** The damage of the hit is subtracted from the shared record, never below zero. A monster that no longer exists is skipped.
2. **Health on arrival.** When a party reaches a floor, its copy of a monster starts with the present health if the dungeon still owns the monster, else with the health at the party's admission. This is what the trial did.
3. **Level.** The level in a fight comes from the party's admission, never from the shared record.
4. **Needs revival.** It becomes true at zero health. If it was already true, it stays true.
5. **Healing after a hit.** The condition counter rises for the floor where the monster stands **now**, not for the party's floor. If the monster is in storage, no counter rises. Otherwise a monster that was moved to an empty floor would stay hurt until something else changes.

| Case | Result |
| --- | --- |
| Moved | The hit counts on the real monster at its new place |
| Stored | The hit counts. No healing in storage, as today |
| Retired | Nobody is charged. The party fights on with the condition from its admission |
| Upgraded | Refused, see below |
| Healed during the fight | The hit is subtracted from the healed value. The party's copy stays hurt |
| Met by two parties | Both hits count, never below zero |

A bought item always gets a new number, so a replacement cannot be charged for the old monster.

#### Upgrades while a party is inside (C3)

Without a rule the running dungeon stops: a party enters, a monster on floor 2 is upgraded, the party goes down, and the monster has more health than the level of the admission allows (`fine.combat.invalid_health`). The rule of the current game cannot be copied as it is, because it skips monsters that were dead when the party entered. In native play such a monster can be revived before the party arrives.

**Exact rule.** The upgrade of a monster is refused with `combat.monsterology.captured_obligation` if an unfinished party that is not retreating has it in its own plan, and

1. it still stands on the floor where that party is now, or
2. it belongs to a floor of that plan that the party has not reached, alive or dead.

It is allowed again when the party's copy is defeated, or the party leaves that floor, retreats or finishes.

**This rule moves to step 7,** where upgrades are built (see section 4.8).

#### Traps that were moved or stored (C4)

- **A room is clear** when this party's own copies of its monsters are down and all its traps are used. A trap counts as used if this party triggered it, if it is not ready, or if it no longer stands at the place in the party's plan.
- **No stop at an empty place.** Today every contact holds the member for one second before the game checks whether the trap can fire (`FineTrapContacts.Reach`). If the trap is gone from the place in the party's plan, there is no stop.
- **A move inside one tile is not a move for the old party.** The game compares tiles (`CapturedTrap.Identity`), so the trap still fires at its old spot for that party. This fits D1 and stays. A test shows it.
- Traps that an earlier party has used up also stop each member for a second at every step. That happens today and is listed in the comparison of fights and visits. The owner sees it in step 11.

**One monster can be in two places.** If a monster moves to the other floor while a party still fights it at the old place, a second party can meet it at the new place. Both debits count. The current game has the same effect.

### 4.4 Renovation of the building itself

The plan covers rooms and corridors too, because it is compiled from the party's admission runtime. The old party walks on the old floor until it leaves. Rooms, doors and corridors that no longer exist need no special case.

The world view must show the party on **its** floor. Decision 62 hides the party while the editor is open. **Open point for step 9:** after saving, the view shows the new floor while the old party still walks on the old one. Proposal: show the party's floor plan while it is inside, with a short text that says the change is for the next visitors.

### 4.5 Closing a floor

- Closing affects the next party. A party already inside goes on, and still goes down to the closed floor. The current game does this too.
- Today the number of compiled floors must equal the number of open floors, in memory and in the save (`RestoreOccupiedRoot`). With a party on a closed floor this no longer holds.
- **Rule:** the counters for vacancy, condition and maintenance belong to every floor that has been built and opened once, open or closed. The current plan lists only open floors. A party's `FloorOrdinal` refers to its own plan.
- **A closed floor does not heal and does not repair, as today** (corrected, C1). Healing and trap repair skip every floor that is not open (`MonsterContinuity.RecoveryOrder`, `TrapRestorationRules.Restore`), and `CombatC2Tests` checks it: "Inactive floor preserves HP while funding arrives". Healing it would spend the player's mana on a floor nobody visits.
- **Which floors are occupied** comes from the parties' own plans, not from the current plan. Otherwise a closed floor with a party in it is not seen as occupied (`Restore`).
- **A closed floor is still marked as maintained** at each maintenance, although nothing heals there. Otherwise a party that goes down to it stops the dungeon with `maintenance_required` (`Land`).
- **Reopening keeps the old counters.** Today opening adds new counters at zero.
- **Condition:** open floors are always the first ones, because closing always closes the chosen floor and all deeper ones (`FloorLifecycleAuthority.ApplyDetachedActivation`). The floor numbers in the plans depend on this. A test guards it.
- A finished party keeps only its result and has no plan. Closing does not touch it.
- Floor 1 can never be closed (`floor.lifecycle.first_floor_required`).

This part was read in the code, not tried.

### 4.6 What adventurers remember after a redesign

- **The party inside** remembers only its own floor. It never mixes old and new, because both come from its own plan. It already forgets the cells of a floor when it goes to the next one.
- **Shared knowledge** of earlier visitors counts only while the fingerprint of the floor's layout and content is the same (`FloorKnowledgeApplicability`). After a redesign the next party explores again. A party that entered before the change teaches nothing about the new floor.
- Opening or closing a floor does not change the fingerprint, so its knowledge is still valid after reopening.
- **Point for the reviewer:** the fingerprint works with tiles. Moving an item by a few cells inside one tile keeps the old knowledge. That is so today. I propose no change.

### 4.7 Open for five floors: lock the whole dungeon or each floor (C12)

**Decided on 2026-12-31:** a floor is fixed for a party when the party sets out for it. It is built in step 2 of [milestone 4](../milestone-4-architecture-plan-2026-12-31.md). The text below is from before.

This design fixes a party's plan for every floor at entry. That follows D1 and Decisions 57 and 63 and is right for two floors. Whether a party should lock each floor only when it arrives there stays **open for the five-floor design** ([Code-Review-Fixes](Code-Review-Fixes-2026-12-22.md), section 5). For many floors this decides more about the size than the maps do. Step 8 does not block it, because one more root version is needed before public release anyway.

### 4.8 What step 7 needs from this design

Step 7 adds upgrades before a party has its own plan. I checked the case "a monster on the empty floor 2 is upgraded while a party is on floor 1":

- **It would not stop the dungeon in step 7.** Until step 8, a fight takes level and health from the same shared record, so both are new. The error of C3 needs two different sources and can only appear with step 8.
- **It would still be wrong.** The party would meet a stronger monster than at its entry, against D1 and against the current game, which refuses the upgrade.
- **Decision: the full rule of C3 moves to step 7.** Until step 8 every party uses the shared plan, so the rule reads that one. Step 8 changes only which plan it asks. The player sees one clear text in both steps.
- On the floor where a party is, `RequireNativeVacantEdit` refuses every change until step 8.
- The upgrade must raise the condition counter of the monster's floor. Otherwise the new health is not filled up before the next party comes.

## 5. Compact explored areas (D2, option A)

### 5.1 Encoding

| What | Today | New |
| --- | --- | --- |
| A set of cells | 8 bytes for each cell | A rectangle around the cells and one bit for each cell in it |
| Openings between cells | 16 bytes each | Two such rectangles: openings to the east and to the north, each named by its first cell |
| Places where a member stood | The member's name and 8 bytes for each place | One rectangle for each member |

A rectangle is 8 bytes (width, height, left, bottom, two bytes each). An empty set is one zero width.

**Strict reading:** exactly one byte form for each set (completed by C6).

- The rectangle must be as small as possible and unused bits must be zero.
- **Order of the bits:** row by row from the bottom, in a row from left to right, lowest bit of each byte first.
- **Order of the members:** by name. A member with nothing stored is left out and never written as empty. Today a member with empty lists can exist or not, and both mean the same.
- **Placement addresses** are sorted and have no duplicates. Compiling sorts them, so today a wrong order would not be noticed.
- **Width and height are checked** against the bounds of the floor in the party's plan before memory is reserved.
- The existing check that capturing again gives the same bytes stays.

**Identity:** `NativeExecutionIdentity` is made from the decoded sets in their fixed order, not from the encoded bytes. So the new form changes no result of play.

### 5.2 Measured

In the trial every party's areas were encoded and decoded again after each save. All were equal.

| Areas only | Today | Compact |
| --- | ---: | ---: |
| Largest in play, floor 2 (at 248 s) | 140,574 | 10,574 |
| Floor 1 completely known by all five | 231,631 | 4,555 |
| Floor 2 completely known by all five, two chambers | 317,943 | 9,671 |
| Floor 2 completely known by all five, three rooms | 316,123 | 7,016 |

### 5.3 For about 100 floors with one party on each

- The size depends only on the floor that the party is on, not on the number of floors. A floor of 14 by 14 tiles costs at most 621 bytes for each set, and a party of five has at most 29 sets: **about 18 KB for each party**, whatever it has seen. That is a hard upper bound **for floors of at most 14 by 14 tiles**. The bounds of deeper floors are not decided. A floor of 28 by 28 tiles would need about four times as much for each set.
- 100 parties: at most about 1.8 MB for areas. Today's form would need up to about 32 MB.
- The areas are then no longer the largest part. In play, the largest whole record was 41,595 bytes. 100 such parties need about 4.2 MB, as much as the whole save may have today. In theory it is 9.7 MB.
- **So this encoding can stay for 100 floors. The whole save limit (4 MiB), the 32 party references and the repeated copies of the admission dungeon cannot.** They belong to the root version for the split by floor, which the registry requires before public release anyway.

### 5.4 No private copies after an exchange (C7, point 8 of Review 1)

A party shares what it knows when all living members can see each other in a chain. After that a private copy of a shared fact adds nothing, because every later question reads private and shared knowledge together. This also follows the approved text "No replicated permanent maps".

1. After a complete exchange all private lists are emptied. Between exchanges only facts are added that the shared map does not have. The reader refuses a private cell, opening or corpse that is also shared, and a private monster sighting that is not newer than the shared one.
2. When a retreat begins, `ObservePrivate` is called for **every** survivor, also for one without private facts. Otherwise that member's later steps would be written into the shared retreat map (`FineWithdrawal.ProofFor`), and the others would know them without having been told.
3. `ObserveDefenders` takes the newest sighting, as fights already do (`TryKnownDefender`). **An "empty place" report cancels only a sighting of that same place.** Today an old report can replace a newer sighting. That has no effect while monsters stand still, but it would be a fault once they walk ([design](Monster-Movement-Design-2026-12-23.md)).

`Explored`, the places where each member stood, **stays**. It is not a copy of the map. Each member uses its own list to choose where to go next.

Right after an exchange 9 sets remain instead of 29. The upper bound of 18,009 bytes stays, because separated members can know different things.

### 5.5 No map after a retreat has started (C8, point 9 of Review 1)

A retreat is never cancelled, and nothing that affects play reads the map after the retreat plan exists.

| Data | Directly after `Withdrawal.Begin()` |
| --- | --- |
| `Explored`, `ExplorationTargets`, shared cells, shared monster sightings | Dropped |
| Shared openings and corpses, all private lists | Dropped. The retreat plan has taken over what it needs |
| Loot being collected, loot taken, rooms, side branches, floor decisions | Stay. The result of the visit needs them |
| Movement, retreat plan, admission data, the party's floor plan | Stay until the party is out |

The moment is directly after `Withdrawal.Begin()`, not when the retreat is ordered: between the two the lists are copied. `RecordTraversedOpenings` stops writing during a retreat, or the lists would fill up again. The reader refuses a retreating party that still has these lists.

## 6. The one format change of step 8

| Part | Change |
| --- | --- |
| Party record | Areas in the compact form, plus the placement addresses |
| Manifest | Counters for every floor that has been opened, not only for open floors |
| Trap notes | Not saved. One counter for all resolved traps |
| Private lists | Only facts that are not shared (5.4) |
| Retreating party | No map, no exploration lists, no sightings (5.5) |
| Monsters that walk | What the [movement design](Monster-Movement-Design-2026-12-23.md) needs is part of this same change |
| Record version, executable id | New values. An older native save is refused with its bytes kept |
| `fine_store_limits.json` | New limits from section 3.3 |

No player has a native save, so nothing is converted. Preview saves stop working at this point. The start sheet says so.

**Built on 2026-12-24** (step 8, part 1). Differences from the text above, all small:

- The counters of the manifest needed no new field. The list already has room for every opened floor, and the reader accepts it.
- The place of a monster on its way back is stored in the condition record, next to the condition and not inside it. So the copy that each party keeps from its admission does not grow.
- A sighting stores only what was seen: the place, the time, the health and the direction. The shape of the monster comes from the floor.
- Notes about traps stay in memory for the developer view. They are not saved, and nothing depends on them.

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
| A monster is charged twice or healed for free | The rules of C2, with a test that names the exact health for each case |
| A party's result changes because the private copies or the map are gone | The same visits with the old and the new lists in one test: same steps, health, loot and result |
| A saved party and its reopened copy differ | A twin that never saves must stay equal, with random building steps. The trial did this |
| A damaged record is accepted | Strict reading, and a test for each field |
| Long play finds a larger record | Stop rule of step 8: more than half of a limit in play. A test with a party that stays for a very long time |

## 9. Results of the trial for D1

| Test | Result |
| --- | --- |
| Random building while parties are inside | Passed. 107 steps, 8 parties, 33 changes, 32 of them while a party was inside, 8 during a fight, on both floors. 9 moves, 10 placements, 14 items stored. None was refused |
| Comparison with a twin that never saves | Always equal. The other copy was saved and reopened after every step |
| A party keeps its floor | Passed. All content was removed while the party was inside. What the party sees stayed the same, also after reopening. The next party gets the new plan |

Not tried: upgrades, retirement and replacements while occupied, changes of rooms while occupied, and closing a floor.

**What the trial does not prove (C10).** The twin follows the same rules, so a wrong rule would be equally wrong in both. "A party keeps its floor" compares only the number of known cells and places and the floor, for 14 seconds.

| Required test | Step |
| --- | --- |
| Exact health for every row of the C2 table | 8 |
| A full visit with and without changes by the player ends with the same loot, health and result | 8 |
| Upgrade of a dead monster on the next floor is refused | 7, again in 8 with the party's own plan |
| A trap that was moved to another tile, moved inside its tile, and stored: firing, no stop, room clear | 8 |
| A very long stay stays below half of every limit | 8 |
| Closing and reopening a floor with a party inside | 9 |
| Closing and reopening a floor with a party on its way down | 9 |
| Reader refuses each form that C6, 5.4 and 5.5 forbid | 8 |

**Estimate for the real work of D1: 4 to 6 hours**, of which about half is tests. The trial needed changes at 53 places in five files. Not included: compact areas (2 to 3 hours), the trap notes (about half an hour), sections 5.4 and 5.5 (1 to 1.5 hours), and closing a floor (step 9, 1 to 1.5 hours, already in its estimate).

## 10. Alternatives that were not chosen

The owner chose option A for D2 on 2026-12-23.

- **Copy the whole floor plan into each party's record.** Simpler to read, but larger, and it stores facts twice.
- **Forbid building while a floor is occupied.** The owner rejected it (D1).
- **Only raise the party limit to 512 KiB (D2, option B).** 396,875 bytes in theory are 76% of the higher limit, and a whole save could reach 92%. In play, 225,453 bytes are 43%. It works only if the trap notes are fixed too. **It also fails a second limit:** a reader allows at most 5,392 entries in one list, and a party can in theory have stood in 9,060 places on a full floor 2. The most seen in play was 1,893. The format changes anyway because of D1, so this saves only the 2 to 3 hours for the encoding, and that change would come later and make existing saves unreadable.
- **Compress the record** (for example with deflate). The bytes can depend on the library version, so equal dungeons might not give equal saves.
