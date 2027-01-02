# Step 1 of milestone 4: the Core and the second floor, the design

**State on 2026-12-31: the owner approved this design and Y1 to Y5 as recommended, with three corrections.** They are in this text: more mana than fits is no reason to refuse a save (section 5), a floor 2 that kills every party (sections 3 and 7), and side branches as an open point for step 4 (Y3). Section 12 says what turned out while building. **Step 1 is finished:** Review 9 said yes, and the owner merged it on 2027-01-01 as `9c521c9a`.

- **Belongs to:** [the plan of milestone 4](milestone-4-architecture-plan-2026-12-31.md), pull request A.
- **Base:** `2e93411e`, on `main` at `929d3ca8`.
- **Model:** Opus 5.6 High, recommended and used for this design. Kind of task: High-Risk, because the step changes the save and the one place that decides how much mana fits. If Opus 5.6 is not available, the work pauses and the owner is asked.
- **Balance is left out.** Every value is a starting value in a data file.

## 1. What the player gets

- **The Core grows.** Core 2 and Core 3 are research projects. Each one lets more mana fit and earns more per minute.
- **The second floor opens in the real game.** The player researches the permit, buys the floor, builds it and opens it. Until now this worked only in previews.
- **Side branches open in the real game,** also through research.
- **Visitors choose their level and their goal together.** A strong visitor who comes because of floor 2 also wants to go to floor 2.
- **A party decides with the reports of earlier visitors whether it goes deeper,** and compares them with its own level.

The way through the new research:

1. Adventurer Activity Analysis (exists already).
2. Then Architecture Fundamentals, and separately Core 2.
3. After Fundamentals: the permit for floor 2, and Basic Branching.
4. After Core 2, and when floor 2 is built: Core 3.

## 2. Values with an approved source

**Research.** Source: register A5.01 to A5.03 and the Architecture workbook, approved as starting values. All five use the one General slot and are claimed by hand.

| Project | Mana | Minutes | Needs |
| --- | ---: | ---: | --- |
| Architecture Fundamentals (`ac_000`) | 35 | 5 | Analysis |
| Permit for floor 2 (`ac_100`) | 150 | 25 | Fundamentals. Floor 1 built and open |
| Basic Branching (`ac_300`) | 60 | 10 | Fundamentals |
| Core 2 | 100 | 15 | Analysis. Floor 1 built |
| Core 3 | 250 | 30 | Core 2. Floor 2 built, it may be closed |

Together: 595 mana and 85 minutes. The conditions count when the research starts. Closing a floor later stops nothing.

**Core and floor**

| Value | Approved |
| --- | --- |
| Mana that fits at Core 1, 2, 3 | 1,000, 1,500, 2,200 |
| Income of the Core per minute | 2, 4, 6 |
| Every open floor | 1 more per minute, as today |
| Heat, and 15 percent while away | Unchanged |
| Closing a floor | Never takes a Core level away |
| Claiming a Core level | Gives no free mana |
| Floor 2 | 14 x 14 tiles, 80 floor space, 450 mana. Rooms and hallways cost extra |
| Before buying a floor | The game shows price and conditions. The exact size only after buying |
| `ac_200` and `ct_100` | Never offered |

**Visitors**

| Value | Approved | Source |
| --- | --- | --- |
| Goals | 20 percent first floor, 50 target floor, 30 deepest floor, before suitability counts | DL-GAME-037 |
| Several target floors | The 50 percent are split equally between them. With one open floor there is no target | DL-GAME-037, workbook |
| How strongly a goal pulls deeper | 0, 0.75, 0.5 | Phase 6 |
| A goal is a wish and no promise | Condition and danger can end the visit earlier. A good offer can lead a party deeper than it wanted | DL-GAME-037, Phase 6 |
| Which reports a party knows | Those from the moment it came in | Phase 6 |
| A floor without reports | Unknown: danger 0, full uncertainty | Decision 3 of 2026-12-31, Phase 6 |
| How sure a report is | Changes only the uncertainty, not the danger itself | Phase 6 |
| Reward of a floor | The reported loot value, full at 12 | Phase 6 |
| Warning of a missing party | Belongs to the first floor only | Step 3 of milestone 3 |

## 3. How it works

### One Core level

- **The level follows from the claimed research.** Nothing claimed is Core 1. Core 2 claimed is Core 2. Core 3 counts only together with Core 2. The highest monster level already follows from its research in the same way.
- **So the save needs no new entry for it.** Claimed research is saved already, and two entries can never disagree.
- **One table in one data file** holds price, limit and income for each level. The two fixed numbers of today go away: `ManaCapacity` in `structural_economy.json` and `MvpBaselineCoreLevel` in `passive_online_mana.json`.
- **A new level counts from the moment of the claim.** Research that finishes while the player is away still waits for the claim, so the level never changes during an absence.
- **The limit never falls.** What was paid or refunded before stays valid.
- Section 10 lists every place that adds, spends, returns, limits or shows mana. All of them ask for the same level.

### Research

- The five projects join the existing list of research. This list learns two new conditions: "floor N is built" and "floor N is open".
- The rules for buying floor 2 and for side branches exist and already ask for `ac_100` and `ac_300`. They stay as they are.
- The test unlock stays possible, but only in previews.

### Level and goal together

1. The level is drawn as today, over all open floors and all three goals.
2. Then the goal is drawn, with the share that each goal has **for this level**. Example: with a strong floor 2, most visitors of a high level come for floor 2, and those of a low level for floor 1.
3. The goal and its floor stay with the party until it leaves.

With one or two open floors, the levels that come are the same as today. Only the goal now fits the level. The rule is already written for up to five floors.

### Going one floor deeper

The approved calculation of Phase 6 stays: first "do we survive this?", then "is it worth it?". Only the danger is new:

- **Danger** = levels that the next floor sounds stronger than the party, divided by 5. At least 0, at most 1. (Y1 and Y2)
- The old value 9 no longer applies in the real game. It ignored monster levels, so a well defended floor 2 always looked deadly.
- An older way of playing in the code still reads the value 9. While building I check whether it can be removed there too.

What this gives, calculated on paper with the approved weights. The party wants to go to floor 2, carries loot of value 4, and the reports are sure and name loot of value 6. All kinds of behavior are equally common.

| Floor 2 sounds | Healthy party goes down | At 70 percent health | At half health |
| --- | ---: | ---: | ---: |
| Unknown | 100 % | 74 % | 11 % |
| Not stronger than the party | 100 % | 100 % | 85 % |
| 2 levels stronger | 100 % | 69 % | 7 % |
| 3 levels stronger | 97 % | 23 % | 0 % |
| 4 levels stronger | 78 % | 2 % | 0 % |
| 5 or more levels stronger | 35 % | 0 % | 0 % |

This table only explains the rule. It is not measured in the game and tunes nothing.

### When floor 2 kills every party

Nobody returns from floor 2, so nobody tells about it. This is what follows from the approved rules:

- **Floor 2 stays unknown.** To the next party it does not sound dangerous, only uncertain. So parties keep going down.
- **The warning stays on the first floor.** Outside, one knows only that a party went in and is missing. As soon as a later party has ended too, floor 1 sounds like the highest level of the missing party plus 3, with 55 percent certainty.
- **The warning changes who comes.** Floor 1 is on the way to floor 2, so its warning counts for both. Weak visitors stay away more often, stronger ones come more often.
- **The warning ends** when a party returns, also one that only saw floor 1. If the next party is lost again, a new warning follows.
- **It ends for good with the first survivor of floor 2.** Fleeing is enough. The survivor tells what the party met there, and from then on parties compare it with their own level.

So this is a circle that only a survivor of floor 2 can break. The rules do not promise when that happens. A test counts it (section 7).

### What visitors know about a closed floor (F1 of Review 7)

Today a report forgets things of a floor that was closed in the meantime, because the game compares only with open floors. From now on it compares with **all built floors**. A thing is forgotten only when it is really gone. What changed while the floor was closed counts half, as approved in W4. A closed floor still attracts nobody.

## 4. Values that no approved text covers

Approved by the owner on 2026-12-31 as starting values.

| | Question | Approved | Why |
| --- | --- | --- | --- |
| Y1 | Which level does a party compare with the danger of the next floor? | **The average level of the members who are still alive** | One strong member should not lead weak ones to their death. Fallen members already lower the condition of the party |
| Y2 | From how many levels above the party does a floor count as fully dangerous? | **5 levels,** rising evenly from 0 | The same 5 is approved for choosing who comes. So coming and going deeper follow one rule |
| Y3 | Does the choice for a side branch also use the reports? | **Not in step 1.** It keeps today's rule | The reports know the floor of a thing, but not its branch. It is no dead end: an unknown branch can still be entered. **Open point for the design of step 4:** side branches still use the old danger value 3, which ignores monster levels. That design proposes whether they should use the reports too |
| Y4 | What does the new test button finish? | **Every running research,** also one in the Blueprint slot. You still claim by hand | You test the real claim. A second button would not help |
| Y5 | What does preview 1 start with, and what does the mana button fill? | **A real new dungeon: 300 mana and no finished research. The mana button fills up to the limit of the Core** | You play the real way to floor 2. With today's 1,000 mana you could not see the bigger store |

## 5. The save format

**It changes by a small part. The version goes from 6 to 7.** An older dungeon is recognised and kept, and a new one is offered. Every step needs a new dungeon anyway.

New for each party inside:

1. **Its goal and the floor of that goal.** The goal can no longer be calculated again later, because it depends on reports that change.
2. **What it heard about each deeper floor when it came in:** danger, reward, and how sure each is. The plan names only the depth. This second part is needed, because the approved rule uses the reports from the arrival and the game stores only the newest ones.

**The game refuses a save** with an unknown goal, a goal floor that does not fit the goal, a danger or reward outside 0 to 20, a certainty outside 0 to 1, a value without a certainty or the other way round, or a wrong number of floors.

**More mana than fits at the Core level is no reason to refuse a save.** The dungeon opens and earns nothing until the mana is below the limit, as today after an absence. Nothing above the limit is taken away. The same holds while playing: income, visits and refunds add nothing, and buying works as always.

**Size of the fullest possible save,** calculated by hand from the lengths of the entries:

| | Before | New | After | Limit | Used |
| --- | ---: | ---: | ---: | ---: | ---: |
| One party | 276,859 | 36 | 276,895 | 557,056 | 49.7 % |
| The whole save, two parties | 6,173,430 | 72 | **6,173,502** | 6,815,744 | **90.6 %** |

- The 36 bytes: goal 4, its floor 4, number of deeper floors 4, and 24 for the one deeper floor.
- The five new research names fit into the space already counted for finished research: about 1,300 of 2,048 bytes.
- **No limit has to rise.** The existing size test is extended and must come to the same numbers.
- The old knowledge about floors (`FloorKnowledgeRecord`) is no longer filled in the real game. Its place in the save stays empty until the new format of step 2.

## 6. The preview

**Preview 1** comes when everything in this design is built. You start with one floor and can try:

- Core 2 and 3, the bigger mana store and the higher income
- Fundamentals, the permit, buying, building and opening floor 2
- a side branch
- parties that go down to floor 2 or go home
- closing floor 2, and opening it again with the reports still there

It has the mana button, the new button "Finish research (test)" and the existing button for known reports. The new button uses the same way as research time while away, so the save stays valid. Before the preview, the test dungeon is prepared and the desktop shortcut is set.

After it: one independent review, before the merge.

## 7. Tests

- **Core:** limit and income at all three levels, online, away, with Heat, and with one and two open floors. Every place of section 10 at a full store, just below it, and right after a claim. Closing floor 2 takes nothing away.
- **Research:** price, time and every condition of all five, each missing condition with its reason, and the whole way in a new dungeon without the test unlock. `ac_200` and `ct_100` never appear.
- **Level and goal:** the shares of the goals for each level. The same visit always gives the same party. One, two and five floors in the calculation.
- **Going deeper:** no reports, only loot reported, equal level, 1 to 6 levels above, a member that falls, reports that change while a party is inside.
- **Who reaches which floor:** counts parties of different levels on both floors, with an unknown, an equal and a much stronger floor 2. It fails only if nobody can reach a floor. It tunes nothing.
- **How long floor 2 stays unknown:** a dungeon whose reports change from visit to visit, as in the game. It counts how many visits pass until the first survivor of floor 2 reports, once for a strong and once for a very strong floor 2. It reports the numbers and tunes nothing.
- **More mana than fits:** such a dungeon opens, earns nothing online, away, from visits and from refunds, loses nothing, can buy, and earns again below the limit.
- **F1:** close floor 2 while a party that was there is still inside. The party returns, the floor opens again, and the reports are still there. Also with a thing that was sold and one that was changed in the meantime.
- **Save:** every refusal of section 5, the fullest save, closing and reopening at every point of a visit compared with a twin that never stops, and a real dungeon of format 6 as test data.
- **Preview button:** finishes both slots, survives closing and reopening, and does not exist in the real game.

## 8. Dead ends

**None found on paper.** The real check follows with the tests.

- The highest price in this step is floor 2 with 450 mana. 1,000 fit from the start.
- Core 3 needs floor 2, and floor 2 needs only Core 1. So nothing waits for itself.
- Mana kept for healing can block a purchase. The player can put a monster into storage for free, or sell it.
- A healthy party can go down even to a floor that sounds far too strong. So no floor becomes unreachable through its reports alone.

## 9. Texts that differ, and which one counts

| Text | Counts now |
| --- | --- |
| Phase 6: the goal of a party is drawn on its own | Level and goal together (DL-GAME-037) |
| Phase 6: danger is full at the value 9 | The reports, compared with the level of the party (decision 3 of 2026-12-31) |
| Phase 6: any change of a floor makes the knowledge about it useless | Only the changed thing counts half (W4, step 3 of milestone 3) |
| The plan: only the chosen depth is new in the save | Also what the party heard when it came in (section 5) |

## 10. For building: every place that touches mana

| What | Where |
| --- | --- |
| **Adds,** up to the limit | Income while playing: `CanonicalPassiveManaService`. Income while away: `CanonicalOfflinePassiveManaService`, `SettleAbsence` in `FineDetachedForeground.Running`. A visit: `ActiveManaRules` |
| **Returns,** up to the limit | Refunds: `StructuralEconomyService`, `StructuralRenovationEconomy`, `AddWithinCapacity` in `StructuralEconomyConfiguration` |
| **Spends** | Research: `PlayerResearchActionHandler`. Floor: `FloorConstructionService.PreparePayment`. Rooms, hallways and contents: `FineNativeBootstrap`, `FineNativeRoomContent`, `FineRoomEditor`, `MonsterDraft`. Levels, classes and forms: `NativePlay`. Healing and trap repair: `Restore` in `FineDetachedForeground` |
| **Checks** the limit | Payments in a save: `DetachedCompleteSaveContract`. Starting mana, always against Core 1: `NativeCanonicalSaveCreator`, `ContentAcquisitionEconomyConfiguration`. Older ways of saving: `DetachedCanonicalWriteAuthority` |
| **Shows** the limit | `GameRoot`, `ProductionDungeonNative` |
| **Test button** | `RefillPreviewMana` in `GameRoot.Native` |

**One exception, which stays (owner, 2027-01-01, after Review 9):** the check of payments in a save uses the limit of the highest Core, not of the dungeon's own Core. It refuses nothing healthy. A damaged dungeon at Core 1 with one single payment between 1,000 and 2,200 mana passes it.

`ManaSystem` and `StructureSimulation` are older places with their own numbers. Whether they still run in the real game is checked first while building. A test then searches the code, so that no place keeps its own limit.

## 11. What the owner decided on 2026-12-31

1. Y1 to Y5 in section 4, as recommended.
2. Step 1 may be built with this design and the three corrections named at the top.

## 12. What turned out while building

- **The older way of playing** (`RunSimulationService.Execution`, `LivingDungeonForeground`) still reads the danger value 9 and draws the goal on its own. Many tests of Phase 6 check exactly that. It stays as it is. The dungeon that the player plays uses only the new rules.
- **The goal is a wish, not a command.** That is the approved calculation of Phase 6. A party that came for the first floor can still go down, mostly when floor 2 is unknown.
- **Floor 2 counts as built** for Core 3 as soon as it is bought. It does not have to be open.
- **The mana display** now shows the limit as well.
- **The old list of finished test research** is gone from the preview. Tests that need research set it themselves.
- **The button "Finish research (test)"** is hidden while you build. With four test buttons, a second row covered a part of the map there.
- **All research uses one place,** so only one project can run at a time. The button finishes that one.

**How long a deadly floor 2 stays unknown.** One dungeon of each kind, two Goblins on floor 2, and the reports change from visit to visit. These are single counts, not averages, and they tune nothing.

| Goblins on floor 2 | First survivor tells after | Went down | Did not return |
| --- | ---: | ---: | ---: |
| Strong: level 10 | visit 2 | 2 | 1 |
| Very strong: level 20 | visit 7 | 6 | 5 |

**Tests on 2027-01-01.** Unity lists 5,854 tests. 5,848 passed in their last run, 3 are skipped on purpose because they need another setup, and 3 long plays run only in EditMode. None is missing, and no dead end was found. Runs, commits, departures from this design and gaps in the tests stand in the [packet for Review 9](native-root-format/Review-9-Packet-2027-01-01.md).

**The owner's trial of preview 1 on 2027-01-01:** it passes, without changes. It was first recorded as a preview trial only. After Review 9 the owner counted it as the UAT for this step.
