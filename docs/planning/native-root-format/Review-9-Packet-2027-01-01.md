# Review 9: milestone 4, pull request A (the Core and the second floor)

**Result: yes.** The owner merged PR #297 on 2027-01-01 as `9c521c9a`, and counts the trial of preview 1 as the UAT for this step. The text below is the packet as the reviewer got it, except for this part.

| Open question of the author | Answer |
| --- | --- |
| A. The check of payments in a save | It stays as it is. [Section 10 of the design](../step-1-core-and-second-floor-design-2026-12-31.md#10-for-building-every-place-that-touches-mana) says so now |
| B. The gaps in the tests | None had to be closed before the merge. Gaps 2 and 3 are closed at the [start of step 2](../milestone-4-architecture-plan-2026-12-31.md#step-2-floors-3-to-5) |
| C. The old, empty list of floor knowledge | Yes, it may stay in the save until the new format of step 2 |
| D. The older code that the dungeon of the player does not use | Yes, it may stay. It goes in a clean-up of its own |

For one independent reviewer. This is the only review of pull request A. It helps the owner decide whether to mark it ready and merge it.

**Before you start, please confirm that you run at High effort, and say where you read it.** The class of work is High-Risk, because the save format changes, and with it the one place that decides how much mana fits.

## The questions

1. **Is the save safe?** Format 7 adds the goal of each party, the floor of that goal, and what the party had heard of each deeper floor. Can a healthy dungeon write something that it refuses to read? Can a damaged or impossible entry be read? Do the limits hold for the largest dungeon?
2. **Is an older dungeon treated rightly?** Formats 3 to 6 must be recognised, kept byte for byte, and a new dungeon offered.
3. **Does every place use the same Core level?** Income while playing and while away, visits, refunds, purchases, the display and the preview button. Is a price or a refund anywhere still read at Core 1 when the dungeon has Core 2 or 3?
4. **Is mana above the limit kept?** Nothing refused, nothing taken away, nothing added, until it is below the limit (correction 1 of the owner). Please look at departures 1 and 2.
5. **Are the five research projects right?** Price, time, every condition, and what the screen says is missing.
6. **Do level and goal belong together** as DL-GAME-037 says, also with five floors?
7. **Does a party go deeper as approved?** The danger it heard of when it came in, against the average level of its living members (Y1), full at 5 levels above (Y2), and a floor without reports as unknown.
8. **Is a visit the same after closing and reopening,** when the reports have changed since the party came in?
9. **Is F1 of Review 7 closed?** What visitors know about a closed floor must stay known.
10. **Do the preview tools stay out of the real game?**
11. **Tests.** Did a changed test lose its meaning? Are the gaps below acceptable, or must one be closed before the merge?
12. **May it be marked ready and merged?**

Please answer each question with yes, yes with corrections (list them, and say if each must be done before the merge), or no (with the reason).

**Not a question of this review: balance.** It is its own milestone after everything is built (owner, 2026-12-30). Please report a value only if it differs from its approved source, or if it leads to a dead end in which a player cannot continue at all.

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/architecture-core-and-second-floor`, [#297](https://github.com/gdg3417/Dungeon-Lord/pull/297) |
| Start (`main`) | `59fbdb7b4167b11e9a4d7d5ce9bd1c5a0795d3e9` (merge of PR #296) |
| Approved design, without code | `303b6a5ac15e4b6a3a5867d6209ddd7195f40d96` |
| **Code to review** | **`7bac16a3751306f1158d5a896f09dce10f365288`**. Every later commit changes documents only. Check: `git diff 7bac16a3 HEAD -- Assets Packages ProjectSettings Tools` is empty |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: High-Risk |
| Approved basis | [Design of step 1](../step-1-core-and-second-floor-design-2026-12-31.md) with Y1 to Y5 and three corrections, [plan](../milestone-4-architecture-plan-2026-12-31.md), [decision log](../decisions/gameplay-decision-log.md#2026-12-31-milestone-4-architecture-and-five-floor-progression) |
| Save format | `FineRecordKind.Version` from 6 to 7. No upgrade of older dungeons, as in every step before |
| Evidence | Outside the repository, in `PR-architecture` of the author's evidence folder. Every run folder has `inputs.json` (commit, changed files, fingerprint) and `files.sha256`, and test runs also `results.xml` |

## What changed since the approved design

| Commit | What | Read |
| --- | --- | --- |
| `4f8d9362` | Part 1: Core 2 and 3, five research projects, the new button, the limit in the display | **All code** |
| `2b41c618` | Part 2: level and goal together, going deeper by reports, closed floors, **save format 7** | **All code** |
| `b55ecc95` | Section 12 of the design | Document |
| `1df00cfc` | Two older tests use the new mana limits | The tests |
| `e9dce4d7` | One older test no longer expects the old knowledge about floors | The test |
| `b9092544` | The fixed save text | The test |
| `7bac16a3` | The new button is hidden while building, and its test is corrected | `ProductionDungeonNative.cs`, four lines, and the test |
| `51e2026a` and later | Documents, and this packet | Documents |

Between `303b6a5a` and `7bac16a3`, 57 text files below `Assets` changed, without `.meta` files and the packed test dungeon: 1,231 lines more and 235 less. Before `303b6a5a` the branch changed documents only.

## Reading order

Paths are below `Assets/_Project/Scripts/Gameplay` unless another folder is named.

| Part | Files | What to look for |
| --- | --- | --- |
| The Core table | `Resources/structural_economy.json`, `Scripts/Economy/StructuralEconomyConfiguration.cs` (`At`, `CoreLevelsValid`) | A level counts only together with every one before it. The loaded object stands at level 1, and `At` gives the one of a dungeon |
| Who uses the level | `Scripts/Economy/CanonicalPassiveManaService.cs`, `CanonicalOfflinePassiveManaService.cs`, `StructuralEconomyService.cs`, `Scripts/Services/SaveService.cs`, `DungeonSpatial/FineNativeBootstrap.cs`, `FineNativeRoomContent.cs`, `TransactionalDungeonDraftCommit.cs`, `DetachedCanonicalWriteAuthority.cs` | Question 3. Section 10 of the design lists every place |
| Research | `Resources/research_projects.json` (format 4), `Resources/ResearchTiming`, `DungeonSpatial/ResearchProjectCatalog.cs` | `builtFloor` and `openFloor` |
| Level and goal | `RunSimulation/VisitorRules.cs` (`Goals`, `GoalShares`, `Choose`) | The goal is drawn for the level of the member that was chosen first |
| Going deeper | `RunSimulation/FloorTransitionPerceptionResolver.cs`, `FloorTransitionDecision.cs`, `FineDetachedForeground.ResolveCompletion` | `Heard` of the party, not the reports of now |
| Closed floors | `DungeonSpatial/FineDetachedForeground.Reports.cs` (`ThingsNow`, `ThingsOnClosedFloors`) | A thing is forgotten only when it is really gone |
| Saving and reading | `DungeonSpatial/FineDetachedForeground.OccupiedRoot.cs` (`WriteHeard`, `ReadHeard`, `WriteRootExpedition` and its reader) | Every refusal of section 5 of the design |
| Preview only | `Scripts/Core/GameRoot.Native.cs`, `Scripts/UI/ProductionDungeonNative.cs` | Question 10 |

## Where the code departs from the design, and why

| | Departure | Why |
| --- | --- | --- |
| 1 | **The check of payments in a save uses the limit of the highest Core, not of the dungeon's own Core** (`FinalManaCapacity` in `DetachedCompleteSaveContract.cs`). Section 10 wants the same level everywhere | I did not write down a reason while building. It refuses nothing healthy. But it is looser: a damaged dungeon at Core 1 with one single payment between 1,000 and 2,200 mana passes this check. See open question A |
| 2 | **The rule for too much mana moved.** The owner named the behavior of `FineDetachedForeground.Running.cs`. Its exception is gone there, and the two mana services now accept such a store themselves and add nothing. `StructuralEconomyService` no longer cuts the store down to the limit when something is bought or changed | The old exception covered only time away. Income while playing refused the same store, and a change would have taken the surplus away. Now one rule holds everywhere. The older way of playing uses the same services, so it behaves like this too |
| 3 | **The danger value 9 and the old draw of the goal still exist** in the older way of playing (`RunSimulationService.Execution`, `LivingDungeonForeground`). The design wanted to check whether they can go | Many tests of Phase 6 check exactly that. The dungeon that the player plays does not use them |
| 4 | **`ManaSystem` and `StructureSimulation` are still in the code.** The design asked only for a check | Checked: `GameRoot` never creates `_structureSimulationPass`, so its calls do nothing. Not removed, because that is a clean-up of its own |
| 5 | **The button "Finish research (test)" is hidden while building** | With four test buttons a second row covered a part of the map. A screen test found it. Only in previews |
| 6 | **The display shows the limit,** for example "300 / 1,000" | Without it the player cannot see what a Core level gives |
| 7 | **`RefillMana` is gone from `native_preview.json`** | The mana button now fills up to the limit of the Core (Y5) |

**Follows from approved rules, but may surprise:** a goal is a wish, so a party that came for the first floor can go down. All research of this step uses one place, so only one project runs at a time.

**A limit of a test button:** "Known dungeon (test)" writes reports for open floors only, as before. Pressed while floor 2 is closed, it replaces what was known of floor 2. Real visitors do not do that.

## Tests

**The final run of each group.** E is EditMode, P is PlayMode.

| Run | Commit | Group | Passed | Skipped | Failed |
| --- | --- | --- | ---: | ---: | ---: |
| `0101-150943-P-rest-s1` | `2b41c618` | Everything in no other group, P | 3,045 | 2 | 0 |
| `0101-151609-E-rest-s1` | `2b41c618` | The same, E | 2,068 | 1 | 3, see below |
| `0101-152313-E-native-3-s1` | `b55ecc95` | Native group 3, E | 27 | 0 | 0 |
| `0101-153934-P-native-3-s1` | `1df00cfc` | Native group 3, P | 49 | 0 | 0 |
| `0101-155502-E-native-4-s1` | `1df00cfc` | Native group 4, E | 33 | 0 | 0 |
| `0101-161100-P-native-4-s1` | `1df00cfc` | Native group 4, P | 64 | 0 | 0 |
| `0101-162636-E-native-5-s1` | `1df00cfc` | Native group 5, E | 117 | 0 | 2, see below |
| `0101-164301-P-native-5-s1` | `1df00cfc` | Native group 5, P | 184 | 0 | 3, see below |
| `0101-173210-E-realtime-s1` | `7bac16a3` | Real clock, E | 40 | 0 | 0 |
| `0101-173828-P-realtime-s1` | `7bac16a3` | Real clock, P | 40 | 0 | 0 |
| `0101-174518-E-fifteen-s1` | `7bac16a3` | 15 minutes of play, E | 1 | 0 | 0 |
| `0101-180038-E-long-s1` | `7bac16a3` | Two long plays, E | 2 | 0 | 0 |
| `0101-181538-E-screens-s1` | `7bac16a3` | The whole game with its screen, E | 59 | 0 | 0 |
| `0101-183354-E-native-1-s1` | `7bac16a3` | Native group 1, E | 22 | 0 | 0 |
| `0101-184901-P-native-1-s1` | `7bac16a3` | Native group 1, P | 38 | 0 | 0 |
| `0101-190219-E-native-2-s1` | `7bac16a3` | Native group 2, E | 31 | 0 | 0 |
| `0101-191637-P-native-2-s1` | `7bac16a3` | Native group 2, P | 20 | 0 | 0 |

**Repeated after a correction.** These four runs started before their commit, so `inputs.json` names the commit before it and lists the changed files.

| Run | Started on | With the content of | Passed |
| --- | --- | --- | ---: |
| `0101-153832-fix-s1`, E | `b55ecc95` | `1df00cfc` | 4, among them the 3 of E rest |
| `0101-165755-fix2-s1`, E | `1df00cfc` | `e9dce4d7` | 2, both of E native 5 |
| `0101-170033-fix3-s1`, P | `e9dce4d7` | `b9092544` | 1, the fixed save text |
| `0101-172947-fix4-s1`, P | `b9092544` | `7bac16a3` | 42: the other 2 of P native 5, and all of `ProductionSpatialContentLoadingTests` |

**In sum:** Unity lists 2,406 tests in EditMode and 3,448 in PlayMode (`0101-193340-inventory-s1`), 5,854 together. **5,848 passed in their last run, 3 are skipped as planned, 0 are left failed.** The 3 skipped are two that must not run on Windows and one that needs a Windows program of its own. The last 3 of the list are long plays that run only in EditMode. Six cases appear as "has not run", as in Reviews 7 and 8. They ran: Unity numbers cases with equal text in its list, but not in its results.

**Not repeated on the last commit:** the eight groups that ran on `2b41c618`, `b55ecc95` and `1df00cfc`. After `2b41c618` the code of the game changed in four lines only, which hide a preview button. The other changes are in tests. All screen tests and the check for preview tools ran again with these four lines.

**Failed first, and why**

| Run | What | Cause | Now |
| --- | --- | --- | --- |
| `0101-151609-E-rest-s1` | `MonsterologyDraftPublishesLevelInvestmentAndRefundExactlyOnce` (2 cases) | It damages a save with a payment of 1,001 mana. That now fits the highest Core, see departure 1 | 2,201 mana |
| `0101-151609-E-rest-s1` | `RecoveryRejectsForeignPassiveRateOrCapacityBeforeGrant(True)` | It sets the first limit to 2,000. A table in which Core 2 holds less than Core 1 is now refused as a whole | 1,200 mana |
| `0101-162636-E-native-5-s1`, `0101-164301-P-native-5-s1` | `FineDetachedForegroundDeliberateExitDistinguishesBypassedThreats` (2 cases, both modes) | It expected the old knowledge about floors, which stays empty now | It expects the empty list |
| `0101-164301-P-native-5-s1` | `H1FineHistoryAndFinishedExpeditionsAreStoredOnceAndTheCanonicalTextIsPinned` | The same cause. Old and new text were written out and compared (`0101-165922-pin-old`, `0101-165832-pin-new`): two records of `sharedFloorKnowledge` became none, nothing else | The new text is fixed |
| `0101-170127-E-screens-s1` | `MonsterIsDraggedToItsNewPlace` | **A real fault, only in previews:** the test buttons covered a part of the map | Departure 5 |
| `0101-170127-E-screens-s1`, `0101-172425`, `0101-172551` and `0101-172811-screens-look` | `APreviewFinishesItsRunningResearchAndTheCoreGrows` | My new test was wrong: no monster, two projects at once, buttons on the wrong screen | Corrected, passed in `0101-172855-screens-look4` and in the whole group |

Small runs while building (`1231-144217` to `0101-150854`) are kept as well. Their failures were faults of new tests, and one list of allowed places that had to name the new button.

**Stages:** Unit and SIT apply and were run as listed. UAT applies, because players see this step. It is not done: the owner's trial below is not formal UAT.

**Other checks**

- **Largest save,** counted by `FineRootLimitDerivationTests`: one party 276,895 of 557,056 bytes (49.7 percent), the whole save 6,173,502 of 6,815,744 (90.6 percent). Both are the numbers of section 5 of the design. No limit was raised.
- **How many go down** of 1,000 healthy parties that want to: unknown 99.8 percent, equal level 100, 3 levels above 96.2, 4 levels 76.4, 5 levels 32.1. The design calculated 100, 100, 97, 78 and 35.
- **Who reaches floor 2,** 16 visits each: unknown 14, equal 14, much stronger 8. Nobody was lost.
- **A floor 2 that kills every party:** with level 10 Goblins the first survivor told after visit 2, with level 20 Goblins after visit 7 (6 parties went down, 5 were lost). One dungeon each.
- **Tests of the Python tools:** passed.
- **Dead ends:** none found.

## Tests that were changed

| Test | Change | Reason |
| --- | --- | --- |
| `OfflinePassiveManaTests.InvalidWalletFailsWithoutMutation` | The case with 1,000.01 mana is gone | It demanded the opposite of correction 1. `H1FineMoreManaThanTheCoreHoldsIsKept` checks the new rule |
| `PassiveOnlineManaTests` | Five cases with a wrong Core entry are gone | The two entries are gone. `StructuralEconomyTests` refuses seven kinds of wrong Core table instead |
| `ProductionSpatialContentLoadingTests` | The preview unlocks nothing, and one more button may use the dungeon | Y5 and the new button |
| `NativePreviewSceneTests` | The set-up gives each test the research that the preview no longer unlocks | Y5 |
| `H1F4RecoveryIntegrationTests`, two tests about what parties learn | They read the reports instead of the old knowledge about floors | Section 5 of the design |
| `VisitorRulesTests`, `FineRootLimitDerivationTests`, `StructuralEconomyTests`, `NativeSwitchSceneTests`, test bench | New entries | The goal, format 7, the Core table and the button |
| `H1FineADungeonOfTheFormatBeforeIsKeptAndANewOneStarts` | One more case | A real dungeon of format 6, made with the code of `303b6a5a` |
| The ones of the table "Failed first" | See there | |

## What section 7 of the design promised and the tests do not fully show

1. **The button for two running projects at once.** The code handles both places. But no project of the game uses the second place, so only one was tested. The comment above `APreviewFinishesItsRunningResearchAndTheCoreGrows` still says "both".
2. **Every mana place at every Core level.** Income while playing is tested at all three levels: empty, just below, at and above the limit. Time away, visits and refunds are tested above the limit of Core 1, but not at a full store of Core 2 or 3.
3. **A member that falls before the next floor.** The formula is tested with an average of 6.5. No test lets a member fall in play and then checks the average.
4. **The words for a missing floor.** The conditions are tested, and that a refusal has a text. No test reads "Floor 2 must be built" on the screen.
5. **Damaged entries.** `H1FineAnImpossibleGoalOrReportIsNeverSaved` puts 18 impossible entries into a party and saves. The reader refuses them during saving. No test damages a finished file for these entries.
6. **Speed** was not measured for this step. The plan puts it into step 2. The real-time groups and the 15 minute test passed.

## The preview

| Preview | State | Result |
| --- | --- | --- |
| Preview 1 | Built from `7bac16a3`, 0 errors | Picture check (`picture-check/step-1`): 108 compared, 0 wrong, 12 hidden. **The owner tried it on 2027-01-01, starting from an empty save folder: "I tried preview 1 and it passes. I have no changes."** |

This was the owner's preview trial. **It is not formal UAT and not an approval to merge,** and it does not replace this review.

## Open questions of the author

- **A. Should the check of payments (departure 1) use the dungeon's own Core level?** My recommendation: yes, as the design says, if you see no healthy dungeon that it would refuse. It is a small change, and the test would go back to 1,001 mana.
- **B. Which of the six gaps must be closed before the merge?** My recommendation: 2 and 3, because they touch mana and the new decision. The others can wait, and 1 can only be tested with an invented project.
- **C. Is it acceptable that the old knowledge about floors stays in the save as an empty list until the new format of step 2?** My recommendation: yes. Removing it now would change the format twice.
- **D. May the unreachable older code (departures 3 and 4) stay?** My recommendation: yes, and remove it in a clean-up of its own.

## Known and accepted

- **A floor 2 that kills every party stays unknown** until somebody survives it. That follows from the approved rules and is described in section 3 of the design.
- **Side branches still use the old danger value 3,** which ignores monster levels (Y3). The design of step 4 proposes whether they should use the reports too.
- **A party keeps the whole dungeon as it was at its entry.** Fixing one floor at a time comes with step 2.
