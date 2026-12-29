# Review 6: milestone 3, step 1 (pictures, readable fights, the Zombie)

For one independent reviewer. This is the first of three pull requests of milestone 3. The review decides whether the owner may mark it ready and merge it.

**Before you start, please confirm that you run at High effort, and say where you read it.**

## The questions

1. **Do the pictures change only the drawing?** No rule, stat, save, ID or random number may depend on a picture, a look of an adventurer, a zoom or a size button. The visit must be the same with and without the shown attacks.
2. **Is the size rule kept everywhere?** Every picture of a monster, adventurer, trap and loot node must stay inside the space that the rules give it, in width and in height, with true proportions, also for later body sizes. Is there a way around it in the data or the code?
3. **Is the Zombie right?** Its research, price and body, the resistance of badly hurt Undead, and the refusal without research, also when a draft or an old request tries to buy it.
4. **Is the save safe?** The format has the same number. The fingerprint of the rules changed, so an older dungeon is refused and a new one is offered. Is starting research before the first visitor saved correctly? Can a failed save pay or give something twice (D1 a)?
5. **Are the tools for previews really missing from a release build?** Refill mana, picture size, picture check.
6. **Body sizes.** Do the test-only bodies prove what the plan says, and can the game itself never accept them? Are the limits in the plan complete?
7. **Tests.** Did an adapted test lose its meaning? See "Tests that were changed" below.
8. **D1 a, D3 and D5 of Review 5.** Are they done right?
9. **May it be marked ready and merged?**

Please answer each question with yes, yes with corrections (list them, and say if each must be done before the merge), or no (with the reason).

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/monsterology`, [#293](https://github.com/gdg3417/Dungeon-Lord/pull/293) |
| Start | `3dcde6a4dae017d24ba2a397177a0cf6c97a5e8c` (merge of PR #292) |
| Code to review | `23367058b63d3d980cae93ae2a8f454260e77ae6`. The game is the same as in `83502ca4`, because after it only one test changed. Later commits change documents only |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: Complex |
| Approved basis | [Plan](../milestone-3-monsterology-plan-2026-12-28.md) and [decision log](../decisions/gameplay-decision-log.md#2026-12-28-milestone-3-monsterology-and-combat-progression) |
| Save format | Not changed (`FineRecordKind.Version` is still 3). The rules changed, so a new dungeon is needed (K6) |
| Evidence | Outside the repository, in `PR-monsterology-A` of the author's evidence folder. Every run folder below has `inputs.json` (commit and changed files), `results.xml`, `unity.log` and `files.sha256` |

## The commits

| Commit | What | Read |
| --- | --- | --- |
| `2c98da5e` | Documents: plan, decisions, Review 5 | The plan |
| `0ea5579e` | The Zombie, body sizes, first pictures, shown attacks, D1 a, D3 | **All code. This is the only commit that changes rules** |
| `6a46cdaf` | Pictures of the adventurers, the drawing of outlines | `DungeonVisualCatalog.cs`, the look of an adventurer |
| `392d4f6a` | After the first trial: size, arrows, one limit for the zoom, the cause of the wrong symbols, the picture check | The material of the map, `DungeonPictureCheck.cs` |
| `83502ca4` | After the second trial: the size rule, symbols only for the whole floor | `DungeonFloorWorldFigures.cs` |
| `23367058` | One test learns the research of the Zombie before it buys one | The test |

71 text files changed, without pictures and `.meta` files: 3,088 lines more and 500 less. 343 of the deleted lines are the old H2 tool.

## Reading order

| Part | Files | What to look for |
| --- | --- | --- |
| Rules of the fight | `RunSimulation/ActualLevelCombatRules.cs`, `Resources/actual_level_combat.json` | `IsWounded`: the health before the attack decides. The limits of 65 and 80 percent still hold |
| Research and buying | `ResearchProjectCatalog.cs`, `FineNativeBootstrap.Timed.cs`, `FineRoomEditor.cs`, `FineNativeRoomContent.cs`, `PlayerResearchActionHandler.cs` | `Missing` is asked when offering, when drafting and when saving. Research can start as soon as the first room exists |
| Families | `research_projects.json` (`openFamilies`) | Both are open until Core exists |
| Body sizes | `CanonicalSaveSchemaVersions.cs`, `FineGeometryAuthoring.cs`, `fine_geometry.csv` | `TestManifestSha256` exists only in the Editor. A release accepts the approved sizes only |
| What the map is told | `FineDetachedForeground.Sights.cs`, `FineLiveDungeon.cs` | A list of the latest attacks, for showing only. Never saved and never read by play |
| Drawing | `DungeonFloorWorldFigures.cs`, `DungeonFloorWorldLive.cs`, `DungeonVisualCatalog.cs`, `PictureOutline.shader`, `pictures.json`, `Presentation.asset` | One function `Draw` for everything on the map |
| Previews only | `NativePreviewSettings.cs`, `NativePreviewPictureCheck.cs`, `DungeonPictureCheck.cs`, `AddPreviewTools` in `ProductionDungeonNative.cs`, `RefillPreviewMana` in `GameRoot.Native.cs` | Only compiled for the Editor and for previews |

## The two trials of the owner

The owner tried a preview twice, for fun and clarity. The trials do not replace this review.

1. **First trial.** Much more fun to watch, and the classes can be told apart. But the figures were too large to see who attacks whom, and symbols had wrong shapes. Ordered: about half the size, a size button for previews, different outline colors, arrows with a direction, one zoom limit for everything, and the real cause of the wrong symbols.
2. **Second trial.** The attacks are clear and the doorways are fine. Ordered: every picture fits completely into the space of its item, with one relative size for each figure and never above 1. Symbols only at or close to the view of the whole floor. A room that is looked at always shows pictures. The size button offers 100, 110 and 120 percent. The first body that is not square waits for a decision.

After the preview of the present state was ready (`Preview-Step-1e`, built from the code of `83502ca4`), the owner confirmed on 2026-12-28: "Sizes are right". So the size rule stays, with 100 percent as the size. The owner gave no other result for this preview.

**One consequence of the size rule that the owner should know:** a body can stand directly at the edge of a room, and the wall is drawn a little inside that edge. Before, a figure was moved away from the wall. That would now take it out of its space, so it covers a part of the drawn wall. It never reaches past the room.

## The cause of the wrong symbols

The map used the old default sprite material of Unity. It can show the picture of a neighbour after pictures were exchanged. The settings of each picture were right, only the screen was wrong. So the tests now compare the pixels. The map uses `Sprite-Unlit-Default` of the render pipeline.

| Program | Comparisons | Wrong | Folder in `picture-check` |
| --- | --- | --- | --- |
| The first preview | 264 | 116, in all 20 looks | `old` |
| After the correction, with four monsters in one room | 404 | 0 | `new-3` |
| **`83502ca4`, the present preview** | **362** | **0** | `new-1e-final` |

In the last run 46 more were covered too much by other figures to be compared. The first run after the size change could compare fewer of the smaller figures, so the check now takes a sharper photo (`new-1e`, `new-1e-sharp`).

## Tests

The whole suite was **not** run again on the last commit. The wide groups ran once and found the lists that did not know the Zombie. After that only affected groups ran again, as the owner ordered. The groups for the native dungeon that were still open ran on `83502ca4` and `23367058`.

**Two corrections after Review 6 (2026-12-28):**

- **Nine tests were missing from the later groups, and this packet did not say so.** They are the nine cases of `H1F4RecoveryIntegrationTests.MonsterSizes.cs`: other body sizes (three cases), a body that does not fit, sizes only for tests, the research of the Zombie, the threshold of its resistance, the same visit with and without shown attacks, and D1 a. The lists of the native groups were older than this file. The last results were from `1228-112732-new1b`, `1228-113105-new2` and `1228-113305-new3`, before `0ea5579e` and only in edit mode. The nine now ran once in both modes on the code of `23367058`, and all passed: see `1228-180017-e-sizes` and `1228-180314-p-sizes` below. They are now in the lists of the native groups 1 (edit mode) and 2 (play mode).
- **The wide groups did not run on exactly `0ea5579e`.** Eight files of the game, its data and its tests already had later work in them: the first preview button and its test. `inputs.json` of each run names them. This holds for all four runs of the next table.

Wide groups, before the pictures of the adventurers, on `0ea5579e` with later work in eight files:

| Run | What | Passed | Failed first |
| --- | --- | --- | --- |
| `1228-114323-e-rest-2` | Everything in edit mode that is not in a group below | 1,649 (1 skipped as planned) | 50 |
| `1228-114706-p-rest-2` | The same in play mode | 2,754 (2 skipped as planned) | 52 |
| `1228-115305-e-native-6` | Native dungeon, group 6 | 126 | 0 |
| `1228-115403-e-realtime` | Tests that wait for a real clock | 40 | 0 |

Repeats and later groups:

| Run | State | What | Passed |
| --- | --- | --- | --- |
| `1228-121628-fixed-counts` | `6a46cdaf` | The lists and numbers that failed, play mode | 198 |
| `1228-122047-e-again` | `6a46cdaf` | The 50 that failed, edit mode | 50 |
| `1228-122136-e-native-1`, `1228-123511-e-native-2` | `6a46cdaf` | Native dungeon, groups 1 and 2 | 13 and 31 |
| `1228-133842-p-realtime` | `392d4f6a` | Real clock, play mode | 40 |
| `1228-140346-guard-3` | Just before `83502ca4` | Lists of files, saves and clocks, release build without preview code | 98 |
| `1228-140958-draw-12` | `83502ca4` | All drawing: size rule, looks, symbols, outlines, arrows | 39 |
| `1228-140429-scene-4`, `1228-141023-scene-5` | Just before, and `83502ca4` | The game with its screen, the tests that these changes affect | 18 and 1 |
| `1228-141158-e-native-3`, `1228-142455-e-native-4` | `83502ca4` | Native dungeon, groups 3 and 4, edit mode | 17 and 28 |
| `1228-152114-e-native-5` | `83502ca4` | Native dungeon, group 5, edit mode | 117, and 1 failed first |
| `1228-154915-loot-and-probe` | `23367058` | The test that failed, repeated, and a temporary measurement that is not in the repository | 2 |
| `1228-143758-e-screens` | `83502ca4` | The whole game with its screen | 51 |
| `1228-145006-e-fifteen` | `83502ca4` | The dungeon that plays 15 minutes | 1 |
| `1228-150527-long-2` | `83502ca4` | The long plays | 2 |
| `1228-153528-p-native-1` | `83502ca4` | Native dungeon, group 1, play mode | 38 |
| `1228-154950-p-native-2` to `1228-163150-p-native-5` | `23367058` | Native dungeon, groups 2 to 5, play mode | 11, 39, 59 and 186 |
| `1228-180017-e-sizes` | `23367058` | The nine cases of `MonsterSizes.cs`, edit mode, after Review 6 | 9 |
| `1228-180314-p-sizes` | `23367058` | The same nine, play mode, after Review 6 | 9 |

The two runs after Review 6 started from `db092cac`. Only documents differ from `23367058`, and the fingerprint of the tested files is the same as in `1228-163150-p-native-5`.

`1228-140958-draw-12` and `1228-141023-scene-5` ran before the commit, on exactly the code of `83502ca4` (the fingerprint in `inputs.json` is the same). `1228-140346-guard-3` and `1228-140429-scene-4` are one small change older: after them the outline of traps and loot kept its full width, and two tests were changed.

**Failed first**

| Run | What | Cause | Now |
| --- | --- | --- | --- |
| `1228-112732-new1b`, `1228-113105-new2` | 4, then 1 of the new tests for body sizes and the Zombie | Mistakes in the new tests while they were written, and research was refused before the first visitor | Corrected, `1228-113305-new3`. Research can now start after the first room |
| `1228-113457-scene1` | `ZombieIsResearchedAndPlacedAndAPreviewRefillsItsMana` | The same refusal | `1228-113809-scene2` |
| `1228-114323-e-rest-2`, `1228-114706-p-rest-2` | 50 of 1,700 and 52 of 2,808 | Fixed lists that did not know the Zombie, and one number of references | Corrected. `1228-122047-e-again` (50 of 50), `1228-121628-fixed-counts` (198 of 198) |
| `1228-120306-fixed-counts` | `InputsAreOwnedAndNestedPolicyMutationCannotChangeRun` | The same kind of list | `1228-121628-fixed-counts` |
| `1228-120444-own-old-shader` | `PicturesOnTheMapAreTheirOwnAndAdventurersKeepTheirLook` | Mistake in the test: the loot was so small that it was already a symbol | Passed in `1228-120521`, still with the old shader. So the test was too weak to find the fault and was made stricter |
| `1228-120640-own-old-shader` | The stricter test, and `EveryOutlinedPictureIsDrawnWithItsOwnPicture` | On purpose: the proof that both find the fault of the old shader | `1228-120715-own-new-shader` |
| `1228-125409-draw-3` | 5 comparisons of colors | Mistake in the test | `1228-130747-draw-4` |
| `1228-130820-guard-1` | `EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown`, `EveryOtherWayToWriteANumberIsKnown` | Two lists did not know the new file of the picture check | `1228-130922-guard-2` |
| `1228-130954-scene-1` | A Skeleton touched the wall beside a doorway | Fault in the drawing of that time | `1228-131102-scene-2`. Replaced by the size rule |
| `1228-132608-e-screens` | `TheNormalGameHasOneFloorAndNoSideBranches` | **A real fault:** the size button asked for preview settings that the normal game in the Editor does not have. A release build has no such code | Corrected. The test now also checks that the buttons are missing |
| The same | `TheScreenSaysWhatToDoWithoutManaAndWithoutVisitors` | It ran after the test above and found no dungeon. It passed without a change once that was corrected. The author takes it for a consequence and has not proven it | `1228-140429-scene-4` |
| The same | `TooLittleManaIsShownBeforePlacingAndWhenRefused` | The test expected a button to buy the Zombie, which needs research first | Corrected, and it checks the locked entry |
| The same, and `1228-140429-scene-4` | `NothingReachesTheOldSaveOrTheOldClock` | The test calls every method and expects no saving. The new `RefillPreviewMana` saves the new dungeon on purpose. The old save was not touched | It is now in the group that may save. `1228-141023-scene-5` |
| `1228-135527-draw-8` | 6 cases of the new size test | An exact comparison of rounded numbers, and a clock that ran backwards in the test | `1228-135605-draw-9` |
| `1228-152114-e-native-5` | `H1FineBetterLootAlwaysBringsVisitorsBack` | The test buys every monster, and the Zombie needs its research first. The game refused rightly | The test learns the research first. `1228-154915-loot-and-probe`, and in play mode `1228-163150-p-native-5` |

Runs without a result:

- Compile errors of the author: `1228-112641`, `1228-125303`, `1228-125440`, `1228-135454`. A wrong name on the command line: `1228-120134`, `1228-121733`.
- `1228-132246`, `1228-132248` and `1228-140140` did not start, because another program of the author was still open.
- `1228-134947-e-native-3` was stopped by the author to change the code.
- Runs named `crowd` and `prep` only take pictures or prepare the test dungeon. `1228-130002-crowd-3` gave up because no fight began in time.

**Tests that were changed**

- Fixed lists and numbers that now know the Zombie (`CombatC0KernelTests`, `ContentAcquisitionEconomyTests`, `FineRootLimitDerivationTests`, `MvpDungeonPlacementScaffoldTests`).
- `H1FineBetterLootAlwaysBringsVisitorsBack` learns the Zombie before it buys one.
- `SaveNumberTests` and `ProductionSpatialContentLoadingTests` know the new files. The second one also checks that no preview tool is compiled into a release.
- `NothingReachesTheOldSaveOrTheOldClock` and `TooLittleManaIsShownBeforePlacingAndWhenRefused`, see above. The first one also accepts that a temporary file disappears while it looks.

**Other checks**

- **Release build of `83502ca4`:** no errors (`1228-141110-release-check`). The author searched the program for four names of the preview tools (both buttons, the change of the size, the picture check). None is in it, and all four are in the preview. It was not started. The real game is built again after the merge (D2).
- **Play in the Editor (D4):** done once by the author with a program (`1228-132103-d4-play`). Play started, refused the dungeon of the older rules with the friendly notice, and offered a new one. No file in the folder of the real game changed. The log does not name the folder that Play opened. That it is "Dungeon Lord Editor" follows from `NativePlay.PlaceInEditor` and its test. The folder exists since the morning of 2026-12-28.
- **Tools:** `check_soak_manifest.py` passed. 28 tests of three tools passed. The other tool tests did not run, because those tools did not change.
- All tests ran in the quick runner of the author, not in the official runner.

## Known limits

- The check of the zoom on a phone is a test in the Editor at 720 by 1280 with both text sizes, and photos at a phone size. Nobody has tried it on a phone.
- The author looked at photos that the Editor and the finished preview program make of the map. They also looked at the real window of the preview, in a wide shape (`window-check-2`) and a phone shape (`window-check-3`): symbols for the whole floor, and pictures for everything after one step of the mouse wheel. The larger text setting was checked by the test and by photos of the Editor, not in that window.
- One step closer than the whole floor, a figure in the wide window with open details is only about 16 pixels high. The side and the class symbol can be read, but not which monster it is. The owner wants pictures as long as possible. The limit is a value in `Presentation.asset` (`SymbolZoom`).
- In a crowd at a doorway, arrows, frames and numbers can still cover each other for a moment. Symbols, bars and levels of two adventurers who stand side by side touch each other.
- An adventurer is drawn inside a body of 2 by 2 feet and fills its height, but only about half to two thirds of its width, because the pictures are tall.
- Doorways are 5 feet wide, and a body that is not square does not turn while walking. Both are in the plan.
- `Tools/Presentation/qualification_planned_stop.py` still names the deleted H2 tool. So its planned stop refuses every plan. It served only the paused H2 work, and its own tests pass. The author left it, because D3 names one tool only. It is noted for the next clean-up (E6).
- Mana is not tuned, by decision of the owner.
- D1 b to d come in step 2. D2 comes after the merge. D6 stays a note.
