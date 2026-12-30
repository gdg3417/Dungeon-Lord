# Review 7: milestone 3, steps 2 and 3 (classes, levels up to 20, visitors that follow reports)

For one independent reviewer. This is the second of three pull requests of milestone 3. The review decides whether the owner may mark it ready and merge it.

**Before you start, please confirm that you run at High effort, and say where you read it.** The class of work is High-Risk, because the save format changes twice.

## The questions

1. **Is the save safe?** Record version 5 holds classes, payments, help, waiting times, achievement counts, latest visits, reports, missing parties, and level and elite status of visitors. Can a healthy dungeon write something that it refuses to read? Can a damaged or impossible entry be read? Do the limits hold for the largest dungeon?
2. **Is an older dungeon treated rightly?** It must be recognised, kept byte for byte, and a new one offered. A damaged save must not be mistaken for an old one.
3. **Is a fight the same after closing and reopening?** With help, waiting times, used abilities, a raised shield and an elite, and after every round.
4. **Are prices and refunds right?** Classes, the return fee, the two payments of Crossbowman and Boneguard, several levels at once, 80 percent back when selling, and a save that fails in the middle.
5. **Do changes refuse at the right moment?** A class or a level may not change while a party can still meet the living monster, and the panel says why.
6. **Do the visitors follow the approved text and W1 to W8?** Only what a returning party reached may count. When does a loss become known, and when does the warning end? Can it happen that nobody comes?
7. **Do the abilities do what the designs say?** The Shaman's help, Precision Shot, Shield Brace, and what "prevented" and the two achievements count.
8. **Is the recovery research right?** Full healing uses only mana that is not held back. The discounts apply to healing, standing up and trap repair.
9. **Are the tools of previews missing from a release build?** Refill mana, picture size, known dungeon, picture check, and the research that is finished from the start.
10. **Tests.** Did a changed test lose its meaning? See "Tests that were changed". Is the reset of Unity's test runner sound?
11. **Were the points of the two design checks built?** Ten points in the last section of the design of step 2, eight in section 11 of the design of step 3.
12. **May it be marked ready and merged?**

Please answer each question with yes, yes with corrections (list them, and say if each must be done before the merge), or no (with the reason).

**Not a question of this review: balance.** The owner decided on 2026-12-30 that all values stay and that balance is its own milestone after everything is built. Please report a value only if it differs from its approved source, or if it leads to a dead end in which a player cannot continue at all.

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/monster-classes`, [#294](https://github.com/gdg3417/Dungeon-Lord/pull/294) |
| Start | `0e772ef9116bf5629d5a09d3bf6040bb7ce735d9` (merge of PR #293) |
| Code to review | `40b6c7a4ff8332ff70c5a4054fd4d049afffe3de`. The game itself was last changed in `38e11277`. After it only three test files and documents changed. Commits after `40b6c7a4` change documents only |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: High-Risk |
| Approved basis | [Plan](../milestone-3-monsterology-plan-2026-12-28.md), [design of step 2](../step-2-monster-classes-design-2026-12-28.md), [design of step 3](../step-3-levels-and-visitors-design-2026-12-29.md), [decision log](../decisions/gameplay-decision-log.md#2026-12-28-milestone-3-monsterology-and-combat-progression) |
| Save format | `FineRecordKind.Version` from 3 to 5. No upgrade of older dungeons, by decision of the owner |
| Evidence | Outside the repository, in `PR-monster-classes` of the author's evidence folder. Every run folder below has `inputs.json` (commit, changed files, fingerprint) and `files.sha256`, and test runs also `results.xml` |

## The commits

29 commits. Those with code:

| Commit | What | Read |
| --- | --- | --- |
| `030e77ae` | Values, reach and targets of the eight classes. Test groups in the repository. The border test of the pictures (E3) | Data, `Tools/Testing` |
| `f421eb67` | **Save format 4**, older dungeons recognised | **All code** |
| `3c912a16`, `56090b09` | Research, purchase, panel and pictures of the classes | Prices, refusal, panel |
| `5c39a363`, `3f38d3d2`, `b18021b9` | The Shaman's help, achievements, latest visit | `FineActualCombat.cs` |
| `d396d320` | The owner's new rule for the Shaman | The choice between help and attack |
| `2c21fa1e` | Tests only: E2, D1 b, c and d | The tests |
| `4ae11745` | Levels up to 20, Crossbowman, Boneguard, two abilities | **All code** |
| `daf00dbc` | One row of the shop on narrow screens | |
| `ea039c07` | **Save format 5**: levels of visitors, reports, missing parties, elites | **All code** |
| `dfa47835` | Room for the preview buttons. The test runner is reset before each test | The two test files |
| `38e11277` | Research for recovery | `MonsterContinuity.cs`, `TrapRestorationRules.cs` |

`e680fc7d`, `38e15ebb`, `c504ead4`, `ff87a977`, `e857b454`, `aae0dbd8` and `40b6c7a4` change tests, partly with documents. The other commits change documents only.

124 text files changed, without documents, pictures and `.meta` files: 6,486 lines more and 419 less.

## Reading order

Paths are below `Assets/_Project/Scripts/Gameplay` unless another folder is named.

| Part | Files | What to look for |
| --- | --- | --- |
| All values | `Resources/monster_progression.json` (format 6), `Resources/research_projects.json`, `MonsterProgressionRules.cs` | The approved sources stand in section 2 of each design |
| The fight | `RunSimulation/FineActualCombat.cs`, `ActualLevelCombatRules.cs` | What is removed when a round closes. The mark -1 for "once in a fight". Rounding of "prevented". Elite status in the bindings |
| Who comes | `RunSimulation/VisitorRules.cs` | The formula of the recruitment workbook. Everything comes from the number of the visit, never from the random numbers of a fight |
| What is told | `DungeonSpatial/DungeonReports.cs`, `FineDetachedForeground.Reports.cs` | `After` holds the whole order of section 3: the old warning ends, things are forgotten and told, a loss becomes known |
| Saving and reading | `FineDetachedForeground.OccupiedRoot.cs`, `FineDetachedForeground.cs`, `MonsterContinuity.cs`, `MonsterInvestment.cs`, `fine_store_limits.json` | Every refusal of the tables in section 3.1 (step 2) and section 4 (step 3) |
| Older dungeons | `FineNativeBootstrap.cs` (`PriorOf`) | Only the document, its receipt and the manifest are read |
| Buying | `FineRoomEditor.cs`, `FineNativeRoomContent.cs`, `NativePlay.cs`, `FineDetachedForeground.Monsters.cs` | `MayStillMeet`, held back mana, research that is missing |
| Recovery | `MonsterContinuity.cs`, `TrapRestorationRules.cs`, `ResearchProjectCatalog.cs` | The order: stand up first, then heal fully with free mana |
| Screen | `Scripts/UI/ProductionDungeonMonsterology.cs`, `ProductionDungeonNativeFloors.cs`, `ProductionDungeonNative.cs`, `DungeonFloorWorldLive.cs` | Uses only what the game tells it. The floor panel shows only what somebody told |
| Previews only | `AddPreviewTools`, `ChangePreviewReports`, `SetPreviewReports`, `native_preview.json` | Compiled only for the Editor and for previews |

## The trials and decisions of the owner

The owner tried previews for fun and clarity. The trials do not replace this review.

1. **Preview 2a** (all eight classes): "Everything worked as you said in the play test".
2. **Preview 2b** (the Shaman's help, achievements, latest visit): everything works and makes sense. Then the owner decided how the Shaman plays: first help every friend once, then attack, help again when it has worn off. Help lasts several rounds and can be tuned.
3. **Preview 3b** (steps 2 and 3 complete), on 2026-12-30: "game seems to be working as intended and I understand what is happening and can see it". Nothing was named as unclear.

Previews 2c (the new rule for the Shaman) and 3a (levels and the two advanced classes) got no answer of their own. Everything in them is also in preview 3b.

**Decisions:** V1 to V8 and W1 to W10 are approved as starting values. No way back to the plain form for now. "Change when free" is not built. All values stay, and balance is its own milestone ([2026-12-30](../decisions/gameplay-decision-log.md#2026-12-30-the-trial-of-preview-3b-and-balance-as-its-own-milestone)).

**The independent checks** of both designs were finished before the format was built. The texts of the checks are with the owner. The designs show where each point stands.

## The largest possible save

Counted by `FineRootLimitDerivationTests` with the real writers, from `1229-214014-p3-rest-play`:

| Part | Worst case | Limit | Used |
| --- | --- | --- | --- |
| Dungeon record | 229,581 | 475,136 | 48.3% |
| Monster record, with the reports | 172,386 | 360,448 | 47.8% |
| One party inside | 274,579 | 557,056 | 49.3% |
| Document: bytes, values, list entries | 774,287 / 32,185 / 15,635 | 1,572,864 / 65,536 / 32,768 | 49.2 / 49.1 / 47.7% |
| Visit results (nothing added) | 40,586 | 81,920 | 49.5% |
| **Whole save** | **6,168,870** | 6,815,744 | **90.5%** |

## Tests

**The answer of `test_groups.py ran`** for the inventory `1229-213847-inventory-p3` and the runs of the next table: every test has run and passed, except these.

- Three tests are skipped as planned: two that must not run on Windows and one that needs a Windows program of its own.
- Three long plays run only in EditMode. They are listed as left out in PlayMode.
- The tool also names six cases as "has not run". They ran. Unity numbers cases with equal text in its list ("GeneratedTestCase2"), but not in its results. The number of passed cases fits: 5 of 5 for `BrokenBytesAreRefused`, and 4 of 4 in each mode for `StructuralEconomyPresentationTransactionAmountsUseAtMostOneDecimal`.

**The final runs.** All of them have the game code of `38e11277`:

| Run | Commit | What | Passed | Failed |
| --- | --- | --- | --- | --- |
| `1229-202219-e-native-5-p2` | `38e11277` | Native group 5, EditMode | 119 | 0 |
| `1229-203813-e-native-4-p2`, `1229-205316-e-native-3-p2`, `1229-210741-e-native-2-p2` | `b6bc656b` | Native groups 4, 3 and 2, EditMode | 28, 17 and 31 | 0 |
| `1229-212308-e-native-1-p2` | `b6bc656b` | Native group 1, EditMode | 21 | 1 |
| `1229-215434-p3-fix-pin` | becomes `aae0dbd8` | The failed one again | 1 | 0 |
| `1229-214014-p3-rest-play` | `b6bc656b` | Everything in no other group, PlayMode | 2,977 | 1 |
| `1229-214719-p3-rest-edit` | `b6bc656b` | The same, EditMode | 2,008 | 1 |
| `1229-215402-p3-fix-play` | becomes `aae0dbd8` | The failed one again, PlayMode | 1 | 0 |
| `1229-235802-p3-fix-edit` | `aae0dbd8` | The same, EditMode | 1 | 0 |
| `1229-234014-p3-screens` | `aae0dbd8` | The whole game with its screen, EditMode | 55 | 1 |
| `1230-020922-p3-fix-hint` | becomes `40b6c7a4` | The failed one again | 1 | 0 |
| `1229-235818-e-realtime-p3`, `1230-003456-p-realtime-p3` | `aae0dbd8` | Real clock, both modes | 40 each | 0 |
| `1230-000432-e-fifteen-p3`, `1230-001953-e-long-p3` | `aae0dbd8` | 15 minutes of play, and two long plays | 1 and 2 | 0 |
| `1230-004113-p-native-1-p3` to `1230-013759-p-native-5-p3` | `aae0dbd8` | Native groups 1 to 5, PlayMode | 38, 20, 39, 59 and 187 | 0 |

"Becomes" means that the run used the working copy that was committed afterwards. `inputs.json` names the changed files. The groups were not repeated after the corrections, because these change only the failed tests.

**The wide runs before**, on earlier states of the branch:

| State | What | Result |
| --- | --- | --- |
| Step 2, part 1 (`1228-202648` to `1228-214828`) | Quick group in both modes, five native groups in EditMode | 1,899, 2,834 and 216 passed, 0 failed |
| Step 2, part 2 (`1229-095806` to `1229-110215`) | The same | 1,912, 2,875 and 215 passed, 1 failed in each of the three |
| Step 2, part 3 (`1229-115802` to `1229-125504`) | Quick group in both modes, screens, native group 1 | 1,918 with 1 failed, 2,895, 53 and 22 passed |
| Step 2, part 4 (`1229-131929` to `1229-140313`) | Quick group in both modes, screens | 1,940, 2,904 and 54 passed, 0 failed |
| Step 2, complete (`1229-143000` to `1229-160019`) | Quick group in both modes, screens, five native groups | 1,941, 2,904, 54 and 215 passed, 1 failed in the native groups |
| Step 3, part 1 (`1229-171252` to `1229-184115`) | The same | 1,980, 2,948 with 1 failed, 53 with 2 failed, 216 passed |
| Step 3, part 2 (`1229-190937`, `1229-192212`) | Quick group in both modes | 1,999 with 2 failed, 2,972 with 1 failed |
| Step 3, part 2 (`1229-193412-p2-screens`) | Screens | **Does not count**, see below |

**Failed first, and why**

| Run | What | Cause | Now |
| --- | --- | --- | --- |
| `1229-212308-e-native-1-p2`, `1229-150413-e-native-1-part5`, `1229-100644-e-native-1-format4` | The pinned text of a save (`H1FineHistoryAndFinishedExpeditions...`) | Changed three times on purpose. First the new fields: without them and with the old number the old text came back. Then the latest visit was filled in: only this entry differs. Then visitors of other levels: eight numbers differ, and with all visitors at level 1 and no elites the old text came back exactly (`1229-214626-text-proof-levels-1`) | Pinned again each time |
| `1229-214014-p3-rest-play`, `1229-214719-p3-rest-edit` | `TheGameOnlyStartsTheNativeDungeonWithANewSave` | It compares the finished research of a preview with the data and did not know the seven recovery projects | Corrected, passed in both modes |
| `1229-234014-p3-screens` | `TheScreenSaysWhatToDoWithoutManaAndWithoutVisitors` | It waited 60 seconds for the hint about mana. If some mana comes in meanwhile, the hint needs a visit first | Waits up to 240 seconds. Passed after 96 |
| **`1229-193412-p2-screens`** | 7 of 56 | **The run does not count.** A test that fails while it waits leaves its position in Unity's test runner. The next test then began in the middle, and some "passed" after 4 seconds. The author found it because the times were too short. In the four earlier runs of all screens the times of ten long tests are normal | The runner is reset before each test, and a test that does not reach its end fails (`dfa47835`, shown by `1229-195607-zz-order`) |
| The same | `EveryScreenWorksOnEverySize` | **A real fault in previews:** the third test button lay under the bar at the bottom of a small screen | Corrected in `dfa47835` |
| `1229-200352-p3-screens-seven` | `MonsterIsDraggedToItsNewPlace` | It moves the real mouse of the PC, which was in use | Passed in `1229-234014-p3-screens` with the PC unused |
| `1229-172741-e-screens-3a` | `EveryScreenWorksOnEverySize`, two cases | **One real fault of the layout:** with longer texts, "+10" lay on the list below. The other case did not come back in two repeats. The game pauses when another window is in front, which would explain it. That is not proven | Corrected in `daf00dbc` |
| `1229-120157-rest-part3-EditMode` | `WindowsLockedDestinationReplacementFailsThenSucceedsAfterRelease` | Windows refused access for a moment. Neither the test nor its code differs from `main`. **Cause not proven** | Passed twice when repeated (`1229-125427`, `1229-125443`) and in every later run |
| `1229-190829-p2-rules` to `1229-192023-p2-visitors2` | `TheWeightsAreThoseOfTheWorkbook` | The new test mixed two columns of the workbook while it was written. On 2026-12-30 the author looked up all its expected numbers again: they stand in the sheets Candidates, Results and Companions of the approved recruitment workbook | `1229-192129-p2-visitors3` |
| `1229-191913`, `1229-192023` | `H1FineADungeonIsToldAsItWasMetAndALossIsKnownLater` | Wrong assumptions of the new test about which party falls | The same |
| `1229-171252-rest-p1-PlayMode`, `1229-192212-p2-rest-play`, `1229-094931-derive`, `1229-095001-derive` | Limits of the save | The guard noticed the changes, as it should. Two limits were over half full while step 2 was built | Calculated again |
| `1229-095806`, `1229-100146`, `1229-190937` | `InactiveNativeSuccessorHasNoNewProductionCaller` | It counts known places in the code | One more place each time, with its reason |
| `1229-164902` to `1229-165722` | 15 cases for levels, abilities and the panel | Wrong assumptions of the new tests | Each passed before `4ae11745` |
| `1229-131057` to `1229-131336`, `1229-141853`, `1229-142420` | 7, 7 and 5 cases for the Shaman | The same. One led to a clearer rule: a Shaman that may still help itself is not helped by another | Passed before `3f38d3d2` and `d396d320` |
| `1229-113041` to `1229-113328` | Screen tests that did not know the classes, and the new one | The same | `1229-113430`, `1229-114828` |
| `1229-095253`, `1229-095344`, `1229-095532`, `1229-095618`, `1228-194534`, `1228-194017`, `1229-195713` | New tests for classes, help, targets, picture borders and recovery | The same. One was rounding in the last digit | Corrected while they were written |
| `1229-192738`, `1229-192814` | The new screen test for reports, and the one for the Zombie | The same. The second ran after the failed first one and passed unchanged in the next run | `1229-192814-p2-scene2`, `1229-192935-p2-way` |

Runs without a result: stopped by the author because the code was about to change (`1229-131036`, `1229-140800`), stopped because the filter of the new group was wrong (`1228-194636`, repeated as `1228-202648`; a test of the tool covers it now), not started (`1228-202638`), and compile errors of the author (`1229-112702`, `1229-112832`, `1229-112929`, `1229-131751`). Runs named `inventory`, `inv`, `author`, `format4`, `s3`, `preview` and `release-check`, and `1229-140244`, are no tests: they list tests, export data or build a program. Runs named `prepare`, `waiting`, `help-effect`, `levels`, `text-dump`, `photograph` and `skills` measure, take pictures or prepare a test dungeon. Their tests are not in the repository.

**Added after Review 7 (F2):** the measuring run `1229-233940-p3-levels-2` failed eight times with `fine.root.occupied_invalid`, because the measuring file had put the class payments of the Crossbowman and the Boneguard into its hand-made dungeon in the wrong order (the lower class first instead of by name), and the check before saving rightly refuses that (`MonsterInvestment.TryPaidAmounts`). The game always sorts them when a class is bought (`MonsterProgressionRules`). Proof: the next run, `1230-015323-p3-levels-3`, had the same game code and saved this dungeon. The measuring file differs only in the order of these two pairs of payments, and in reading the active class from the new place. Both versions are rebuilt, their fingerprints match `files.sha256` of the two runs, and they are now in the evidence folder (`measuring-file`). The packet should have named this run. The other measuring runs without a result had mistakes of the measuring file too (`1229-215524`: the Zombie research was missing, `1230-015323`: it read the monsters in a wrong way) or were ended because they took too long (`1230-015418`).

**Tests that were changed**

- **Numbers that follow approved data:** the highest level is 20 and not 5 (`MonsterProgressionRulesTests`), new limits of the save (`FineCodecTests`, `FineRecordStoreTests`, `FineRootLimitDerivationTests`), the pinned text of a save.
- **`RejectsMalformedPolicyValues`:** three cases with a whole file of their own became many cases that each change one value of the real file. The three old ones are among them.
- **A monster that may not fight yet** is now the Bugbear and not the Boneguard, which can fight now (`ActualLevelCombatTests`, `ActualLevelArithmeticTests`, `MonsterProgressionRulesTests`).
- **Highest level without research:** three visit tests bought a monster at the highest level. They now buy it at level 5, the limit without research.
- **Lists of known places:** `ProductionSpatialContentLoadingTests`, `NativeSwitchSceneTests` (the new preview button may save), `DungeonVisualCatalogTests` (every class needs a picture).
- **Test dungeons of formats 3 and 4** are in the repository as zip files. The new game must offer a new dungeon and leave them unchanged.

## Other checks

| Check | Result |
| --- | --- |
| Pictures and symbols in the built preview | 2a: 352, 2b: 331, 2c: 333, 3a: 341, 3b: 347 compared. **None wrong.** In 3b 18 more were covered too much to be compared |
| Window of preview 3b | Opened and closed without a fault, in the shape of a PC and of a phone (`window-check-3b`) |
| Speed (E4) | All ten limits met with preview 2a, 59.5 frames per second, longest still picture 83 ms (`speed-2a`). **Not repeated for step 3** |
| Release build of `40b6c7a4` | Compiles (`1230-021139-release-check-3b`). None of the preview commands and buttons is in its code. The settings file, its number `KnownReports` and the texts of the buttons are in it, and nothing there uses them. It was not started |
| Way to strong visitors | A real dungeon that starts unknown reaches visitors of level 6, 11 and 20 (`H1FineAStrongerDungeonDrawsStrongerVisitorsUpToTheHighestLevel`) |
| Test groups | 8 tests of the tool pass. `check` finds no test without a group (`1229-213847-inventory-p3`) |

## Known limits

- **Balance is not tuned.** In 20 measured visits for each line, a known dungeon got visitors about four to six levels above its monsters up to level 10, and all monsters fell in about four of five visits. A visit cost mana at levels 1 and 5. The [table](../step-3-levels-and-visitors-design-2026-12-29.md#measured-whole-visits-2026-12-30) is the starting point for the later milestone. The author knows of no dead end, but did not search for one with a test of its own.
- **Whole save at 90.5 percent** of its limit in the worst case. Five floors need a save that is split by floor. That is planned already.
- **Two open floors** exist only in previews and tests. A party of high level can stay on the first floor although the second one attracted it. Architecture has to save the chosen depth with the party.
- **Waiting for a class change** can be long on the second floor, up to never in the busiest measured play. On the first floor the longest wait was 8 seconds. The proposal "Change when free" waits for Architecture.
- **Three differences from Workshop 5** are accepted by the owner for now: section 10 of the design of step 3.
- **Damage in a single record of an older dungeon** is not found. The dungeon is only put aside, so nothing is lost by it.
- **The latest visit** of a monster shows no research progress (M5.04). The count stands at the research.
- Nobody has tried it on a phone. The phone shape was checked in a window and in the Editor.
- The panel of a monster shows only a part of the class list at once on a PC. The new screen comes later.
- All tests ran in the quick runner of the author, not in the official runner.
- **The real game** still has the state of PR #293. It is built again after the merge. Its present dungeon will then be kept, and a new one offered.
- `qualification_planned_stop.py` still needs the deleted H2 tool (E6, next clean-up). D6 stays a note.
