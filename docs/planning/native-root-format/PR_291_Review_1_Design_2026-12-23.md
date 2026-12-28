# PR 291 Review 1: design of limits, save format and building while occupied

2026-12-23. Independent design review, read only. Nothing was changed, pushed or commented on.

## 1. Short summary

**Verdict: approved with corrections.** The main idea is sound. Each party keeps the floor plan it entered with, damage is subtracted instead of set, and explored areas are stored compactly.

- **Step 5 can start now.** No correction has to be made before it.
- **Step 8 must wait for nine corrections to the design (section 3).** Most are rules that are missing or not exact. A few statements in the design are wrong when compared with the code.
- **D2: take option A**, the compact form. Option B does not work even on its own terms (section 6).
- **Your point 8: yes.** The private copies can be removed after sharing, and it belongs in step 8. In today's game, movement, fights and loot stay the same. Three details must be handled, or play would change (section 4).
- **Your point 9: yes.** Once the retreat plan exists, both the exploration list and the party map can go (section 5).

The most important corrections in plain words:

1. The design says a closed floor heals "as today". Today it does not heal. An existing test says so.
2. If a monster on a floor the party has not reached yet is upgraded, the running dungeon could stop with an error when the party meets it. The rule that refuses such upgrades must cover this case exactly.
3. If you move or store a trap while a party is inside, the party can no longer be hit by it. But its members would still stop for one second at every step across the old spot. Under the design as written, the room could also never count as cleared.

**One limit of this review:** I read code and raw results. I did not run Unity or the game.

## 2. What was reviewed

| Item | Value |
| --- | --- |
| Repository, branch, PR | `gdg3417/Dungeon-Lord`, `claude/phase8-native-activation-2`, draft #291 |
| Head | `bec2f092ba17c86d23a071fdda7f596b15cbbca1`, confirmed on GitHub |
| Measured code | `19a2b1a5e78fe03924cc622676a033a23928f6b2`. The two later commits change four document files only, confirmed by comparison |
| Trial evidence | All ten files in `step-4-trial`, read only |
| Task class | Ambiguous or High-Risk (save format) |
| Recommended model | Opus 5.6 High. Fallback: Fable 5.2 High |
| Effective model | Opus 5.6 (`claude-opus-5-6`), no substitution |
| Effective effort | **Not confirmed as High.** This session shows me only a number, 8, without a scale. I read it as below High |

Line numbers below refer to `FineDetachedForeground.cs` unless another file is named.

## 3. Corrections

### 3.1 Overview

| No. | Correction | When |
| --- | --- | --- |
| C1 | Closed floors: correct the healing statement and complete the rules | Before step 8, built in step 9 |
| C2 | Damage and condition of a monster: complete the rule | Before step 8 |
| C3 | Upgrades while a party is inside: state the exact condition | Before step 8 |
| C4 | Traps that were moved or stored: room clearing, the one second stop, moves inside one tile | Before step 8 |
| C5 | Trap notes: they do not end with the floor. Keep only the counter | Before step 8 |
| C6 | Compact form: add the missing rules for exactly one byte form | Before step 8 |
| C7 | Remove private copies after sharing (point 8) | Before step 8 |
| C8 | Drop map and exploration list when the retreat plan exists (point 9) | Before step 8 |
| C9 | Limits: "everything else" is a measured value, not a maximum | Before step 8 |
| C10 | Tests that the trial did not contain | With steps 8 and 9 |
| C11 | Small errors in the documents | Later, with the next document change |
| C12 | Decide whether a party locks the whole dungeon or each floor on arrival | Later, with the five-floor design |

**Before step 5: none.** Step 5 is about time away and does not use this design.

"Before step 8" means the design text is corrected first and step 8 builds the corrected version. No second design review is needed if C1 to C9 are taken over as written. The code review after step 8 checks them.

### 3.2 Details

**C1. Closed floors (packet point 2).** The counters are necessary but not enough.

- Design 4.5 says a closed floor "heals and repairs as soon as it is empty, as today". This is wrong. Healing and trap repair skip every floor that is not open (`MonsterContinuity.cs` 349, `TrapRestorationRules.cs` 48). `CombatC2Tests` 158 checks exactly this: "Inactive floor preserves HP while funding arrives". **Keep today's rule and correct the text.** Healing a closed floor would spend the player's mana on a floor nobody visits.
- The list of occupied floors in `Restore` (2851) must come from the parties' own plans. If it comes from the current plan, a closed floor with a party in it is not seen as occupied.
- A closed floor must still be marked as "maintained" although nothing heals there. Otherwise a party that goes down to it stops the dungeon with `maintenance_required` (`Land`, 2765).
- Reopening must keep the old counters. Today, opening a floor adds new counters at zero.
- The use of floor numbers is safe: closing always closes the chosen floor and all deeper ones (`FloorLifecycleAuthority.ApplyDetachedActivation`), so open floors are always the first ones. Write this down as a condition.

**C2. Damage with two floor plans (packet point 1).** Subtracting is the right rule, and two parties at once are handled. These parts are missing from the text:

- **Health on arrival.** When a party reaches its second floor, which health does a monster have? The trial used the present health if the monster is still owned, else the health at admission. The design does not say this. Take over the trial's rule.
- **Level.** The level in a fight must come from the party's admission. Today's code reads the shared record (2345) and would fail for a retired monster.
- **Needs revival.** State the full rule: it becomes true at zero health, and it stays true if it was already true.
- **Healing after a move.** After a hit, the code marks the party's floor as changed (2428). If the monster now stands on another, empty floor, that floor must be marked instead. Otherwise it is not healed until something else changes, such as mana income. With a full mana store that is only when a party leaves a floor, and a new party can meet the monster unhealed. Mark the floor where the monster stands now. If it is in storage, mark none.

| Case | Result with C2 |
| --- | --- |
| Moved | Hit counts on the real monster at its new place |
| Stored | Hit counts. No healing in storage, as today |
| Retired | Nobody is charged. The party fights on with the condition from its admission |
| Upgraded | Refused as in C3 |
| Healed during the fight | Hit is subtracted from the healed value. The party's copy stays hurt |
| Met by two parties | Both hits count, never below zero |

Purchased items always get a new number, so a replaced monster cannot be charged for the old one.

**C3. Upgrades (packet point 6).** "A monster that a party may still damage" is not exact enough. The current rule also cannot be copied, because it skips monsters that were dead when the party entered. In native play such a monster can be revived before the party arrives.

What goes wrong without it: a party enters, you upgrade a monster on floor 2, and the party goes down and meets it. The monster can then have more health than its old level allows, while the fight still uses the old level. `FineActualCombat.cs` 118 refuses that with `fine.combat.invalid_health`, and the dungeon stops.

**Exact rule.** Refuse the upgrade of a monster if an unfinished party that is not retreating has it in its own plan, and one of these is true:

1. it still stands on the floor where the party is now, or
2. it belongs to a floor of that plan that the party has not reached, whether it is alive or dead at the moment.

The upgrade is allowed again when the party's copy is defeated, or the party leaves that floor, retreats or finishes.

**C4. Traps that were moved or stored.**

- **Room clearing.** The design fixes monsters ("this party's own copies are down") but still asks the shared record whether a trap is ready. A trap that was moved or stored is ready but can never hit this party, so the room could never be cleared. Rule: a trap counts as used if this party triggered it, if it is not ready, or if it no longer stands at the place in the party's plan.
- **One second stop.** A step on a trap holds the member for one second before the game checks whether the trap can fire (`FineTrapContacts.Reach`, timing value 1000). If it cannot fire, this is not remembered (313 to 319), so the next step stops the member again. For a trap that was moved or stored, that looks like adventurers stopping for no reason. Rule: if the trap is gone from its place, there is no stop. This also happens today with traps that an earlier party used up. Whether that is wanted is a play question for the comparison in step 11.
- **Moves inside one tile (packet point 7).** The table in 4.3 says a moved trap no longer fires. For a move inside one tile that is not true. The game compares tiles (`CapturedTrap.Identity`), so the trap still fires at its old spot for the old party. That fits D1 and can stay, but the text and a test must say so.
- What visitors remember is also acceptable as it is. The shared knowledge holds only a reward, a danger and a confidence value for each floor. It holds no positions, so a move of a few cells makes nothing in it false.

**C5. Trap notes (packet point 3).** Nothing in the game needs them. Reports and Heat use `ReachedAssignments`. The rule "once for each party and floor" uses its own list. Outside tests, the notes are only counted and saved. The order of several traps at one moment needs the counter, as the design says.

- The design says a note stays "until the party leaves the floor". That is wrong. `FineMotion.Land` (299) copies all notes to the next floor, so they stay until the visit ends.
- Because of that, keeping the notes with an effect still grows with every floor a party passes. This is small with two floors, but not with 100.
- **Recommendation: keep no notes in the save, only the counter.** The separate list of used traps then goes away too. If the author wants to keep notes with an effect, drop them on arrival at the next floor.
- The counter must count every resolved trap, also those without effect. Otherwise two traps at the same moment get the same number and the clock refuses the second.
- The design explains all 342 notes without effect as "already used by this party". The trial counted everything except hits, so some may have been traps that were not ready. The solution covers both.

**C6. Compact form (packet point 4).** The idea is strict and works. My check of the code confirms that openings only go east or north, so two rectangles are enough. These rules are missing for exactly one byte form:

- Order of the bits: row by row from the bottom, from left to right, lowest bit first, as in the trial.
- Order of members by name. A member with nothing stored is left out, never written as empty. Today a member with empty lists can exist or not exist, and both mean the same.
- The placement addresses must be sorted and free of duplicates. Compiling sorts them, so a wrong order would not be noticed today.
- Check width and height against the bounds of the floor in the party's plan before reserving memory.

**Does it carry over to about 100 floors?** The form does. The number does not automatically: 621 bytes for each set is for floors of at most 14 by 14 tiles. Bounds for deeper floors are not decided. A floor of 28 by 28 tiles would need about four times as much. The design is right that the monster conditions and the repeated copies of the dungeon are the larger problem then.

**C9. Limits (packet point 5).** I recalculated the totals: 96,941, 396,875, 70,858, 3,265,882 and 3,865,750 bytes are correct. The assumptions of 60 and 80 tiles, 45 corridor tiles, 36 active items on one floor, 72 in total, 154 items, five members and 29 sets are right or on the safe side. The new `PrimaryFloorBytes` of 163,840 is justified.

One entry is not a theoretical maximum. "Everything else", 19,456 bytes, is an older measurement from smaller floors. In this trial that part reached **18,980 bytes, 98% of the allowance**, with only 49 items. It contains up to six copies of every monster sighting, so more monsters in sight would exceed it. With option A this is harmless because 70% of the limit is free. The test must still calculate this part from the rules, or state clearly that it is measured and leave room. C7 makes it much smaller.

**C10. Tests that are needed.** The trial shows that saving and reopening gives the same dungeon. It does not show that the damage rule is right:

- The random building test compares the dungeon with a twin that follows the same rules. A wrong rule would be equally wrong in both.
- The test "a party keeps its floor" compares only the number of known cells, the number of places and the floor, for 14 seconds. It does not compare health, loot or the result.
- The "19 parties" contain repeats. The later runs replay the same parties. I count 12 different ones.

Required: exact health for every row of the C2 table; a full visit with and without changes that ends with the same loot, health and result; closing and reopening a floor with a party inside and with a party on its way down; an upgrade of a dead monster on the next floor; a moved and a stored trap; a very long stay.

**C11. Documents.**

- Section 5.2 "largest in play" names 124,356 and 7,422 bytes. The raw data has 140,574 (at 248 s) and 10,574.
- The review packet has two wrong paths. The registry is under `Docs/`, the editor design lock is under `docs/`.
- `FineDetachedForeground.cs`, 2325: an old "place is empty" report can replace a newer sighting. This cannot happen today because monsters do not walk before a retreat. The approved design lets them walk later. Then an "empty" report may only cancel a sighting of the same place.

**C12. Whole dungeon or floor by floor.** The design fixes the plan "on every floor" at entry. This follows D1 and Decisions 57 and 63 and is right for step 8. `Code-Review-Fixes-2026-12-22.md`, section 5, keeps open whether a party should lock each floor only on arrival. For 100 floors that choice matters more for the size than the maps do. Step 8 does not block it, because one more save version is needed before release anyway.

## 4. Owner point 8: private copies

**Answer: yes, remove them, in step 8 (C7).**

**Why it is safe.** The party shares only when all living members can see each other in a chain (2247). At that moment every living member knows everything in the shared map. Every later question reads private and shared knowledge together, so a private copy of a shared fact adds nothing.

| Case | Result |
| --- | --- |
| Separated member | No change. While one member is separated, nobody shares. The member keeps the old shared map and its own new facts |
| Member dies | No change. Its shared facts stay with the party. Facts it had not shared are lost, as the approved design requires |
| Only one member left | No change. It no longer shares, but reads both parts |
| Retreat | No change, if rule 2 below is followed |
| `ObserveDefenders` | It takes the private sighting even if the shared one is newer (2325). Today this has no effect on play, because monsters stand still until a retreat. Only a counter of exchanges can differ. Once monsters walk, the old behavior would be a real fault |

I also compared both versions in a small model of these rules, written for this review, with 20,000 random cases. With standing monsters, what each member knows was always the same. With walking monsters it differed in about 40% of the cases, because of the old sighting rule. The model is not the game's code and does not replace a test in Unity.

**Rules for step 8:**

1. After a complete exchange, empty all private lists. Between exchanges, add only what the shared map does not already have. The reader refuses a private cell, opening or corpse that is also shared, and a private monster sighting that is not newer than the shared one.
2. When a retreat begins, call `ObservePrivate` for **every** survivor, also for one without private facts. Otherwise that member's later steps would be written into the shared retreat map (`FineWithdrawal.ProofFor`, 310), and the others would know them without having been told. That would change play.
3. `ObserveDefenders` takes the newest sighting, as fights already do (`TryKnownDefender`, 2176).

**Why now.** The format changes in step 8 anyway, and doing it later would make saves unreadable once more. It also follows the approved text "No replicated permanent maps". The copies are not permanent, since they end with the floor, but they are repeated without need.

**What it saves.** Right after an exchange, 9 sets remain instead of 29. For the largest floor that is at most 5,589 instead of 18,009 bytes. Monster sightings fall from up to six copies to one. The fixed upper bound stays at 18,009 bytes, because separated members can still know different things. The game also copies these lists at every event, so less work is likely. I did not measure that.

**What must stay:** the list of places where each member stood (`Explored`). It is not a copy of the map. Each member uses its own list to choose where to go next.

## 5. Owner point 9: after a retreat has started

**Answer: neither is needed once the retreat plan exists (C8).** A retreat is never cancelled. I followed every place that reads these lists. After that moment none of them affects play.

| Data | Drop it? | Reason |
| --- | --- | --- |
| `Explored`, `ExplorationTargets` | Yes | Only used to choose new places |
| Shared cells `Known` | Yes | The way back uses rooms and openings, not cells |
| Shared openings, corpses | Yes, after copying | `FineWithdrawal` takes them over when it is created |
| Shared monster sightings | Yes | No sightings and no fights during a retreat |
| All private lists | Yes, after copying | `ObservePrivate` takes over openings and corpses |
| Loot being collected, loot taken, rooms, side branches, floor decisions | **No** | Needed for the result of the visit |
| Movement, retreat plan, admission data, the party's floor plan | **No** | Needed until the party is out |

**The right moment** is directly after `Withdrawal.Begin()` (2031), not when the retreat is ordered. Between the two, the lists are still needed for copying.

**One more change is needed.** `RecordTraversedOpenings` (1968) keeps writing into the private lists during a retreat, and nothing reads them. It must stop, or the lists fill up again.

`FineWithdrawal` itself also keeps one small map of rooms and openings for each member. It is small and ends with the retreat. It can stay.

## 6. Decision D2

**My view: option A.**

- Option B raises only the limit in bytes. Reading a save also allows at most 5,392 entries in one list. On a full floor 2, a party can in theory have stood in 9,060 places. Such a save would still be refused. The most seen in play was 1,893. The design does not mention this. Option B would need a second limit raised as well.
- Option B leaves 24% of the record limit and 8% of the whole save free in the theoretical case. Option A leaves 70% and 22%.
- Step 8 changes the format in any case. Option B would mean another change later.
- The cost is 2 to 3 hours by the author's estimate. C7 and C8 fit into the same change. I have no measured basis for their time.

Option A alone is not enough. The trap notes (C5) must go in the same step.

## 7. Answers to the seven packet points

| Point | Answer |
| --- | --- |
| 1. Damage with two plans | Right idea, not complete. C2 |
| 2. Closing a floor | Counters are not enough, and the healing statement is wrong. C1 |
| 3. Trap notes | Nothing needs them. Keep the counter. C5 |
| 4. Compact form | Sound. Four rules missing. The size for 100 floors depends on their bounds. C6 |
| 5. Limits | Confirmed, except "everything else". C9 |
| 6. Upgrades | Not exact enough. C3 |
| 7. Moves inside one tile | Acceptable for what visitors remember. The trap statement must be corrected. C4 |

**Open point in 4.4, the world view:** showing the party on its own old floor with a short text fits Decisions 57 and 62. You should judge it in the preview after step 9, because a floor that does not show your change right after saving can be confusing.

## 8. What I did not check

- I did not compile or run the game, its tests or the trial patch.
- The renovation services (design section 7) were not reviewed line by line. The trial built both full floors with two of them.
- No long play, no Windows build, no speed measurement.
- This review does not say that PR 291 is ready to merge.

## 9. Evidence files read

`1223-132232-trial-occupied.txt`, `1223-132433-trial-full.txt`, `1223-132522-trial-full.txt`, `1223-132810-trial-full2.txt`, `1223-133335-trial-occupied2.txt`, `1223-133548-trial-full3.txt`, `trial.patch`, `TrialCore.cs.txt`, `TrialTests.cs.txt`, `README.txt`. The sizes from play in design sections 3.1 and 3.2 match them. The differences I found are in C10 and C11.
