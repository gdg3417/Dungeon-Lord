# Milestone 3: Monsterology and combat progression, the approved plan

Approved by the owner on 2026-12-28 with four decisions and five corrections. The binding short form is in the [decision log](decisions/gameplay-decision-log.md#2026-12-28-milestone-3-monsterology-and-combat-progression). The corrections are already part of this text.

Base: `main` at `3dcde6a4dae017d24ba2a397177a0cf6c97a5e8c`, after PR #292.

**Finished on 2026-12-31.** All four steps are merged: pull request A is [#293](https://github.com/gdg3417/Dungeon-Lord/pull/293), B is [#294](https://github.com/gdg3417/Dungeon-Lord/pull/294) and C is [#295](https://github.com/gdg3417/Dungeon-Lord/pull/295), merged as `929d3ca8`. The points that stay open stand [below](#the-open-points-of-review-8).

## The four playable steps

| Step | What the player gets | Save format | Pull request |
| --- | --- | --- | --- |
| 1 | New still pictures for monsters, traps, loot and adventurers, fights that can be followed, the Zombie | No change | A |
| 2 | Goblin Archer, Spearman, Rogue and Shaman, Skeleton Warrior and Archer, Zombie Ravager and Bulwark, first helper ability, achievements | **Changes.** [Design](step-2-monster-classes-design-2026-12-28.md) | B |
| 3 | Levels up to 20, stronger and elite visitors through reports, Crossbowman with Precision Shot, Boneguard with Shield Brace, recovery research | One small change, for the reports, and for level and elite status of visitors. [Design](step-3-levels-and-visitors-design-2026-12-29.md) | B |
| 4 | Hobgoblin, Tactician, Bugbear, Crusher, Wight, Sentinel, Reaper, Ghoul, and the two optional bosses with Rallying Order and Dread Presence | One small change, only for a running fight. **Corrected on 2026-12-30:** this said "No further change planned". [Design](step-4-forms-and-bosses-design-2026-12-30.md) | C |

Every step changes the rules of play, so each one needs a new dungeon. The game refuses a save of other rules, keeps the old files and offers a new dungeon (K6).

**Reviews.** A: one review before the merge. B: a check of the save format before it is built, and one full review before the merge. C: one review before the merge. The owner tries a preview before the review. That trial is about fun and clarity. It does not replace the review.

**Model.** Steps 1 and 4 are Complex, steps 2 and 3 are High-Risk. Recommended: Opus 5.6 High. If Opus 5.6 is not available, the work pauses and the owner is asked. There is no automatic change of model.

## Where the smaller approved parts come

| Approved part | Step |
| --- | --- |
| Hiring directly at a level, at the same total price | Exists for levels 1 to 5. The Zombie gets it in step 1. Levels above 5 follow with their research in step 3 |
| Hiring directly in an advanced form, at the same total price | Step 4, together with the forms. A hired monster starts in its baseline class (DL-GAME-029) |
| The latest fight result of one monster (M5.04) | Step 2: damage dealt, received and prevented, abilities used, and why it did not attack. If nothing is recorded, the screen says so |
| The next research with its real requirements (M5.05) | Step 1 for the Zombie. Step 2 for classes with achievement counters. Step 4 for "any two of", which the Hobgoblin needs first. Steps 3 and 4 add their branches to the same list |
| Elite visitors | Step 3, together with visitor levels. The factor 2.5 for the mana of an elite death is approved. How often an elite comes is open. Only the old Spec 04 names 1 percent. The [design of step 3](step-3-levels-and-visitors-design-2026-12-29.md) proposes it |

## Mana

No step changes a price or an income. Balance waits, because not all parts that create or use mana exist yet, and there are no live players. A normal dungeon that runs out of mana is known. It blocks no step and no merge.

- **Changed by the owner on 2026-12-30:** balance is its own milestone, after everything is built. So mana is not measured again at the end of step 4. Only a dead end, in which a player cannot continue at all, is reported. The numbers of step 11 and the [20 visits of step 3](step-3-levels-and-visitors-design-2026-12-29.md#measured-whole-visits-2026-12-30) are the starting point.
- A preview starts with enough mana and has a simple way to refill it. This exists only in preview builds and never in a release build.

## Research times

| Part | Projects | Time |
| --- | --- | --- |
| Goblinoid tree | 10 | 173 minutes |
| Undead tree | 11 | 196 minutes |
| Level limits 10, 15 and 20 | 3 | 100 minutes |
| **Projects of the Monsterology workbook** | 24 | **469 minutes, about 8 hours** |
| Improved Recovery | 1 | 20 minutes |
| Recovery Efficiency I to III and Trap Restoration Efficiency I to III | 6 | 360 minutes |
| **Upkeep projects** | 7 | **380 minutes, about 6 hours** |
| **Together, one after another in the one General slot** | 31 | **849 minutes, about 14 hours** |

The approved times do not change. Monsterology Fundamentals (20 mana, 3 minutes) is left out.

## Families

Both families stay open and free until Core exists. One data setting says which families a new dungeon owns. The Core milestone replaces that setting with the starter choice, the reveal at Core 4 and the paid project at Core 6. Rightful ownership is kept then, as already approved.

## Visitors by reports (step 3)

- An unknown dungeon attracts mostly levels 1 to 3.
- Survivors report the strongest monster, the traps and the loot that they saw. Later parties fit that report.
- A party that never returns makes the dungeon look dangerous. Nobody learns why.
- More reports make rare high levels more likely.
- **Ordinary building does not erase the reputation.** Only what really changed becomes less certain.

## What the format change of step 2 must hold

**Changed by the owner on 2026-12-28.** Step 2 stores only what steps 2, 3 and 4 clearly need. Another format change later costs no player anything during development. The [design of step 2](step-2-monster-classes-design-2026-12-28.md) goes through this list. It leaves out the reports, the missing parties and the reputation of step 3, because their exact content is not decided yet. The list stays here as the overview of what is needed at some point.

`FloorKnowledgeRecord` holds one reward score, one danger score, one confidence and the last confirmed run. All of it hangs on one fingerprint of the whole floor, so any building change makes it worthless. A party without a survivor leaves nothing. That is not enough for step 3. The format check before step 2 must cover this list completely:

| Needed by | What must be stored |
| --- | --- |
| Step 2 | Class of a monster, every class payment, classes that rest, and which class is active |
| Step 4 | Form of a monster and every form payment. The history of its forward path |
| Step 2 | Achievement counters, and what makes each credit count only once |
| Step 2 | In a running fight: effects with their end, cooldowns, abilities already used, damage prevented |
| Step 2 | The latest fight result of each monster (M5.04) |
| Step 3 | Reports: which part was seen (strongest monster, traps, loot, how deep), in which state that part was, how sure the report is, by whom and when. Each fact hangs on the part it describes and not on the whole floor |
| Step 3 | Parties that never returned: that they were known to have left, their strength, and from which moment they count as missing |
| Step 3 | Reputation of the dungeon as a whole, so that building does not erase it |
| Step 3 | Level and elite status of each visitor. **Corrected on 2026-12-29:** they are not saved today. The game calculates the members again from the number of the visit, so step 3 must save both together with the reports |
| Later sizes | Bodies that are not 2 by 2 feet: position, and the direction of a body that is not square |

The size limits of the save are calculated again for the worst case. A save of the format before must be recognised and offer a new dungeon. Today a new format version would only offer "Try again".

## Body sizes

All 23 monsters use a body of 2 by 2 feet and the same room space for now. Goblin classes are 3.5 feet tall, all others 6 feet. Height matters only for shots. The size stays tunable for each monster in the data: width, depth, height, room space, and separately the size of its picture.

Test-only monsters of 1 by 2, 3 by 3 and 5 by 5 feet show whether placing, turning, walking, fighting, doorways, drawing and saving work, or refuse clearly when a body does not fit. If a size is written in two places of the data, a check refuses files that disagree. If a size needs a bigger change, the limit is named here and not built now.

**Result of step 1.** Bodies of 1 by 2, 3 by 3 and 5 by 5 feet can be placed, turned, saved and reopened, and they walk and fight in real visits. The sizes stand in one place (`fine_geometry.csv`). The export refuses rows that disagree. These limits stay:

- A doorway and a hallway are 5 feet wide. A body that is wider in both directions stays in its room. Monsters do that anyway, so this matters only for a later monster that leaves its room.
- A body that is not square keeps its direction while it walks. The player chooses the direction when placing it. Turning during a walk would be a bigger change.
- **The first body that is not square needs a decision of the owner:** how its picture looks when the monster is placed turned by 90 degrees. No such monster exists yet, and nothing is built for it. Until then the picture stays upright and fits into the turned space, so it would become smaller.
- A body that does not fit into a room is refused with a clear message.

## Pictures

- **Source:** the owner's checkpoint `Dungeon_Lord_Visual_Workstream_Master_Checkpoint_2026-12-28_v1.0.zip`, SHA-256 `c2aa13531feedfda7b639209224b19060107565a35ff3db29e02072cec8d334b`. The newer checkpoint v1.1 (named below with the adventurers) holds the same pictures of monsters, traps and loot, compared file by file on 2026-12-28. From step 2 on it is the source for all new pictures. Only the cut-out pictures in use come into the repository. All 23 monsters, 3 traps and 3 loot nodes are approved by the owner.
- **Art only.** Pictures change no rules, sizes, stats or IDs. Missing art shows a replacement picture and never blocks a step.
- **Proportions.** The same rule draws a monster at rest and during a visit: true proportions and feet on the ground. The body used by the rules does not change. A Bugbear can look bigger than a Goblin through its relative size.
- **A picture fits into its space** (owner, after the second trial). Every picture fits completely inside the space that the rules give its item, in width and in height. This holds for monsters, adventurers, traps and loot, and for every later body size. `Size` in `pictures.json` is how large a picture is drawn compared with the largest that fits, never above 1. People, Skeletons and Zombies have 1, the Goblin 0.76. A Goblin class of step 2 uses the value of the Goblin, and the Bugbear a larger one. Previews have a button that tries 100, 110 and 120 percent; a release build has none.
- **Walls.** A body can stand directly at the edge of a room, and the wall is drawn a little inside that edge. So a figure there covers a part of the drawn wall, but it never reaches past the room.
- **Zoomed out.** Pictures are never enlarged. At or close to the view of the whole floor everything on the map changes together, and a marker of fixed size replaces each picture: circle for a monster, triangle for a trap, square for loot, each with its own color. Three values in `Presentation.asset` say when: `SymbolZoom` (1.1 times the view of the whole floor), `PictureReturnFactor` (against flickering) and `PictureTilePixels` (a floor whose tiles have at least 70 pixels keeps its pictures). One step of the mouse wheel from the whole floor shows pictures. The text setting plays no part, and looking at one room always shows pictures.
- **Outline.** A thin outline makes everything visible to the player: red for monsters, blue for adventurers, light for resting traps and loot. It is thinner around small figures. No rule reads a picture, so adventurers learn nothing.
- **Traps.** The triggered picture shows only briefly. After that a used trap clearly looks used and not ready. This matters most for the glowing Sigil.
- **Adventurers** have pictures since the owner's addition of 2026-12-28: a woman and a man for each of the five classes, all ten approved by the owner. Source: the checkpoint `Dungeon_Lord_Visual_Workstream_Master_Checkpoint_2026-12-28_v1.1.zip`, SHA-256 `35a6bb00f1873c1af4171c75ee7a98826e3d0cd80682a80d8f809e99eb47a0d1`, and in it `Dungeon_Lord_Adventurer_Sprites_Checkpoint_v1.1.zip`, SHA-256 `eae9025eb1e572855bf17cb2c7a9b082ad7dec75ab9e70b343f1bd2951615220`. The men are about 360 pixels high in the source and the women about 620. That is fine.
- **The look of an adventurer** is only a look. It comes from the fixed identity of the party member, which the save holds already. So it stays the same for the whole visit and after a restart. No rule, name, stat, save or random number of the simulation takes part.
- **Class and level** stand small above the figure, beside the health bar: the symbol on the left, the level on the right. Zoomed out, the levels and the full health bars go first. Then the symbol replaces the picture. A missing picture also shows the symbol.
- **Later animations** fit through the same two values per picture: the point of the feet and the relative size. No animation system is built now.

**Fights without animation:** an arrow above the figures from attacker to target in the color of the attacking side, a stronger outline for the attacker, a frame around the target, a number for damage, a shield when an attack does nothing, health bars, and a gray picture with a cross for a defeated monster. Abilities add their name and a ring in steps 2 to 4.

## The open points of Review 5

The [review](native-root-format/PR_292_Review_5_Clean-Up_2026-12-28.md) approved PR #292 with small points.

| Point | Where |
| --- | --- |
| D1 a: the save fails exactly when research starts or is claimed | Step 1 |
| D1 b, c, d: last check of a dungeon, new hallway names, the text reader | Step 2 |
| D2: build the real game again | After the merge of pull request A |
| D3: leftovers of the H2 test program | Step 1 |
| D4: press Play once in the Editor | With the tests of pull request A, by the developer |
| D5: corrections in the packet of Review 5 | Step 1 |
| D6: write down the results of the old visit code before it is ever deleted | Note for the later clean-up |

## The open points of Review 6

Review 6 of PR #293 asked for no code change. The owner put these points later (2026-12-28):

| Point | Where |
| --- | --- |
| E2: a test in which the save fails exactly while early research prepares the dungeon | Step 2 |
| E3: a test that measures the empty border of every picture in its pixels | Step 2, before the new monster pictures come |
| E4: run the speed check once with the new drawing | Done with preview 2a. Again as F4, see below |
| E6: `Tools/Presentation/qualification_planned_stop.py` still needs the deleted H2 tool | Done on 2026-12-31, see [below](#the-open-points-of-review-8) |

## The open points of Review 7

The [review](native-root-format/PR_294_Review_7_Classes_Levels_Visitors_2026-12-30.md) approved PR #294 at `40b6c7a4`, once F2 was explained. No code change was needed. F2 is explained in the [packet](native-root-format/Review-7-Packet-2026-12-30.md): the hand-made dungeon of a measurement was wrong, not the game. These points stay open:

| Point | Where |
| --- | --- |
| F1: `ThingsNow` holds only open floors. A party that returns from a floor that was closed in the meantime erases the reports of that floor. Things that still stand on a closed floor must stay known. With a test | Architecture, when it opens the second floor, together with the saved depth of a party |
| F3: one test that saves and reopens a complete dungeon in every round of a fight with a Shaman and a Boneguard, compared with a twin that never stops | **Closed** by Review 8. Built in step 4, also with both bosses |
| F4: run the speed check once, because it was last measured before levels, visitors and reports | **Closed** by Review 8. All ten limits were met with preview 4a |

## The open points of Review 8

Review 8 answered yes for PR #295 at `9c85fe1f`, and the owner merged it on 2026-12-31 as `929d3ca8`. F3 and F4 are closed. These points stay open:

| Point | Where |
| --- | --- |
| F1, from Review 7: the reports of a floor that was closed in the meantime | Architecture, as written above |
| R1: say why two test runs have no result | Done, in the [packet](native-root-format/Review-8-Packet-2026-12-30.md#tests) |
| R2: a pause right after another one can be missed, and then the time away is not credited | The phone version, in the [list for later versions](native-root-format/Requirement-Checklist.md#step-14-the-last-tests-2026-12-27) |
| E6, from Review 6: `qualification_planned_stop.py` | Done on 2026-12-31. The tool is removed, and old test records that name it stay valid |

## Approved texts that differ, and which one counts

| Topic | Earlier text | Counts now |
| --- | --- | --- |
| Starting mana | 40 | 300 |
| Damage | At least 1, resistance at most 65% together | Zero is possible, 65% for each damage type, 80% together (DL-GAME-040) |
| Mana from fights | 0.15 for each lost health point | Mana for each attack (DL-GAME-041), as built |
| Reach of archers and mages | 15 feet | 20 feet |
| Monsters that walk in their room | After the MVP | Built. They do not chase a party that leaves |
| Second family | Paid at claimed Core 6 | Both open until Core exists, then the approved rule |
