# PR 292, Review 5: the clean-up after PR 291

Date: 2026-12-28. Independent and read only. I did not build this PR and did not supervise it. I changed nothing in the code, on GitHub or on the PC.

## 1. Result

**May PR #292 be marked ready and merged? Yes.** Nothing has to be corrected first.

- Nothing changes for a player.
- Nothing that a release build needs is gone. The release build of exactly this code succeeded and started twice.
- Play in the Editor cannot reach the folder of the real game.
- **Deleted tests:** no rule about mana, Heat, building, monsters, traps, loot or time away lost its protection. **Research has one small gap, and three technical checks lost their direct test (D1).** The code itself is right, only the tests are thinner.

| No. | Finding | Seriousness | Before the merge? |
| --- | --- | --- | --- |
| **D1** | Four rules that the present game still uses have no direct test any more | Low | No. Add four small tests in the next PR that touches the code |
| **D2** | The game in your `Games` folder is from before the deletion | Low, affects only you | No. Build it again after the merge |
| **D3** | Leftovers of the deleted H2 test program: three lines that name a deleted class, and a Python tool that cannot work any more | Low | No |
| **D4** | Play in the Editor was never started by hand | Low, missing proof | No. One start after the merge |
| **D5** | Some statements of the packet have no result in the evidence folder, or are not quite exact | Low, documents | No |
| **D6** | Important native tests compare with the old visit code that stays. Remember this before the rest is deleted | Note for later | No |

## 2. What was reviewed, and how

| Item | Value |
| --- | --- |
| PR and branch | Draft PR #292, `claude/after-native-activation`, head `70cdb298b1b17e444d82753ece2d364a034cf6db` |
| Code | `80b321d1` to `84723586`: 315 files, 570 lines added, 47,471 removed. The two later commits change four documents only |
| Main | Still `80b321d1`, so the branch is up to date and can be merged |
| Read | The packet, `AGENTS.md` and the linked rules, every runtime difference, the build step, the Editor folder, all changed tests, the names of all deleted tests, and the contents of the replacement tests for the main rules |
| Results | All 33 run folders from `1227-190231` to `1228-002327`, read only |
| Run by me | `check_soak_manifest.py`: passed. The Python tool tests that work without Windows: 108 of 108 passed |
| Model | Claude Opus 5.6 (`claude-opus-5-6`). You selected Opus 5.6 at High for Review 4. **I can see the model, but no effort level is shown to me, so I cannot confirm High.** No fallback and no substitution that I know of |
| Task class | Ambiguous or High-Risk, because code around the save is deleted |

I cannot start Unity here. Everything about Unity comes from reading the code and from the result files.

## 3. The seven questions of the packet

| Question | Answer |
| --- | --- |
| 1. Does anything change for a player? | **No.** See section 4 |
| 2. Is something deleted that is still needed, also in a release build? | **No.** See section 5. D3 can wait |
| 3. Is the build step for the real game right? Can a test or tool start that program or reach the player's save? | **Yes, it is right. No, nothing starts it.** See section 6. D2 can wait |
| 4. Is Play in the Unity Editor safe? | **Yes.** See section 7. D4 can wait |
| 5. Did a test go that still protects a rule of the present game? | **Yes, with corrections that can wait.** Four direct tests, D1. See section 8 |
| 6. R4 to R8 of Review 4: done right? | **Yes.** See section 9 |
| 7. May it be marked ready and merged? | **Yes** |

## 4. Does anything change for a player?

**No.**

- In `GameRoot`, `SaveService` and the screens, every condition that remains is the one that native play already took. In a release build the old start could not be reached before this PR either.
- The save format, its version, the limits and the game data are unchanged. One data file is gone. It held the positions for upgrading very old saves.
- The only button that disappeared (repair of an old narrow hall) needed a state that only the deleted old loader could set.
- The Windows program from before the deletion and the new code played the same save for the same time. The results say: "Windows build and Editor agree" on 47 of 47 and 48 of 48 parts. I read both result files.

## 5. Is something gone that a release build needs?

**No.**

- The release build `1227-212450-build-game` finished with 0 errors, without a preview marker and not as a development build.
- **I compared the recorded fingerprints of all 1,748 project files with `84723586`. All are the same.** So this build really is the code under review.
- It was started twice under a test name. The log shows a normal start of the native dungeon, a normal end and no error.
- No scene or setting points to a deleted file any more.

### D3. Leftovers of the H2 test program

`ExactCompleteSaveAtomicPersistence.cs` (lines 47 to 67) still names the deleted class `H2PlayerQualification` in three places. They are only compiled with a special marker that nothing sets any more, so no build is affected. The tool `qualify_h2_preparation.py` still calls the deleted build step and cannot work. **Low. Remove both with the next clean-up.**

## 6. The build step for the real game (R1)

**It is right.** It uses the real name and the real save name, makes a release build, needs an empty folder and puts the name of the project back afterwards, also after an error. It only builds. I found no test and no tool that starts the result. An automatic start of the real game is refused by the game itself.

### D2. Your copy of the real game

The program in `Games\Dungeon Lord` was built at `08c29443`, before the deletion. It plays the same, but it is not the final code. This run also has no record of its files. **Low. After the merge, let Claude Code build it again from the merged code, before your first start.** The folder must be empty for that.

## 7. Can Play in the Editor ever reach the real folder?

**No, I found no way.**

- Under the real name, Play uses the name "Dungeon Lord Editor" and a folder of that name beside the real one. Upper and lower case and spaces in the name make no difference.
- The start, the save, "Start a new dungeon" and the older copies all get this one folder. The old way that takes the normal folder is not used by the game any more.
- An automatic run under the real name does not get the Editor folder. It is refused.
- The game keeps no settings outside this folder.

**Not the same as Play:** tests that somebody starts by hand in the Test Runner window of Unity use the normal folder. They write only files with names of their own and never `dungeon_save.json`. The tests of the native screens refuse to run under the real name. This was so before this PR.

### D4. One start by hand

The rule is tested as a calculation, and I read every place that uses it. Nobody has pressed Play yet. **Low. After the merge, press Play once and check that a folder "Dungeon Lord Editor" appears beside "Dungeon Lord".**

## 8. The deleted tests

I counted them with my own script: **1,098 test methods, the same number as in the packet.** I searched the test code at `84723586` for the rule behind each group. Every test named here is in the final results and passed.

| Group of deleted tests | Native or shared test that covers the rule now | Missing? |
| --- | --- | --- |
| **Mana** while playing | `H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom`, `ApprovedOneFloorMvpRatesResolvePerHeatTier`, the other `PassiveOnlineManaTests` | No |
| **Time away** | `H1FineTimeAwayIsCreditedExactlyOnce`, `H1FineACrashAtAnyStepOfTheNextSaveCreditsTheAbsenceOnce`, `H1FineManyQuickPausesCreditTheSameAsOneAbsence`, `H1FineAClockThatWasFarAheadBlocksNothing`, `H1FineAnAbsenceHealsRepairsAndContinuesResearch`, the other `OfflinePassiveManaTests` | No |
| **Heat** | `H1FineEachHeatTierChangesManaAndVisitorsAsInTheCurrentGame`, `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame` (300 visits), `RunSimulationTests`. The deleted `RunHeatBoundaryCalculation` was used by its own tests only | No |
| **Research** | `ResearchIsStartedContinuedAndClaimed`, `H1FineResearchThatIsRefusedChangesNothing`, `H1FineResearchDuringAnAbsenceFollowsTheCurrentRule`, `FineDetachedForegroundEarnsPaidResearchOnlyOnCompleteTick`, `PlayerResearch...Tests` | **One case, D1 a** |
| **Building** | `H1FineRoomsAreAddedMovedTurnedAndRemovedAtTodaysPrices`, `H1FineRoomsBuiltAtRandomLoseNothing`, `H1FineARemovedRoomGivesItsShareBackOnce`, `H1FineTheSecondFloorClosesAndOpensAgain`, `H1FineBuildingThatClosesAWayIsRefusedUntilTheWayIsClear`, and the shared tests of prices, rooms and floors | **Two checks, D1 b and c** |
| **How much fits into a room** | `CategoryCapacityCannotBeBorrowedAndPhysicalAccessDoesNotCrossWalls`, two checks on the native screens. The rule for changing a room into a smaller one belongs to the old game | No |
| **Monsters** | `H1FineLevelsAndRefundsFollowTheCurrentRules`, `H1FineDamageIsChargedToTheMonsterWhereverItIs`, `H1FineAMonsterThatAPartyMayStillMeetIsNotRaised`, `MonsterIsBoughtWithLevelsUpgradedAndRetired`, `CombatC2Tests` | No |
| **Fights** | `FineActualCombatTests`, `CombatC0KernelTests`, `H1FineAVisitEndsWhenAFightReachesItsRoundLimit`, `H1FineAMonsterThatNobodyCanReachIsPassedWithoutCredit` | No |
| **Traps** | `EveryKindOfTrapCanBePlaced`, `H1FineAUsedTrapDoesNothingAndTheResultTellsWhy`, `H1FineATrapThatIsGoneHoldsNobodyUp`, `H1FineATrapOnTheClosedFloorChangesWhileAPartyIsInside`, `FineExecutionTests` | No |
| **Loot** | `H1FineLootOnTheWayIsTakenAndAnUntouchedTrapDoesNotMatter`, `FineDetachedForegroundCollectsReusableNodeAtActualArrivalWithoutTraps`, `FineDetachedForegroundWipeDoesNotEarnRouteOrKnowledgeCredit` | No |
| **Visitors, visits, two parties** | `H1FineTheScreenSaysWhyNobodyComes`, `H1FineVisitorsWhoStayedAwayComeBackWithoutAnEdit`, `H1FineOneMonsterInThePlansOfTwoParties`, `H1FineForgedSavesOfConcurrentPartiesAreRefused`, `H1FineAVisitEndsTheSameWhateverThePlayerBuildsMeanwhile` | No |
| **Side branches** | `H1FineAPartyDecidesWhetherItEntersASideBranch`, `H1FineASideBranchCanGoWhileAPartyIsInIt` | No |
| **Old save writer and old clock** | `H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave`, `H1FineTimedSaveErrorAtEveryStepReportsWhatIsOnDiskAndTheNextSaveWorks`, `H1FinePlayerActionIsDoneNotDoneOrUnknownAsTheDiskSays`, `FineRecordStoreTests` | **One check of the reading, D1 d** |
| **Upgrading old saves** | The game does not do this any more. That an old save is kept and refused: `H1FineASaveOfAnOlderVersionIsKeptAndNothingTakesItsPlace`, `ObsoleteSchemaRefusalPreservesOriginalBytes` | No |
| **Screens, fingers and mouse** | `LookingAroundChangesNothing` (tap, two fingers, one finger, wheel), `EveryScreenWorksOnEverySize`, `NewDungeonIsBuiltFilledVisitedLeftAndReopened`, `TooLittleManaIsShownBeforePlacingAndWhenRefused` | No |
| **Detailed replay** | Not in the present game, by your decision of 2026-12-22 | Not needed |
| **7 look-at tests for the new screen** | Named in the test table. They wait for the new screen | Known |

### D1. Four direct tests are missing

The test table says that every deleted test checked the old game. **That is not quite right.** Some of them tested code that the present game still uses.

| | What has no direct test now | Why it is only low |
| --- | --- | --- |
| **a** | **Research: the save fails exactly when research starts or is claimed.** Nothing may be paid or given twice | Every action of the player goes through the same steps for saving. The failed and the unknown save are tested there with a room purchase. Research only brings its own rule |
| **b** | **The last check of a dungeon** (`DetachedCanonicalProductionSemanticValidation`): an unknown floor or room, a hallway type that is not allowed here, an entrance of the wrong kind | Double, missing, overlapping and misplaced parts are still tested. The other cases cannot come from the game, only from a damaged save, and that is already refused by its fingerprint |
| **c** | **New hallway names:** a name that is already in use is refused. Also: missing or double records of the numbering | The normal case is tested, and 150 random building steps lost or doubled nothing |
| **d** | **The shared text reader** (`ContractJson`): broken characters, very deep nesting, the exact size limits | A double field, a wrong number form and extra text are still tested. Damaged saves are refused earlier by their fingerprint |

**I read the code of these places. The rules are still there and unchanged.** What is missing is the alarm if somebody breaks them later. **Four small tests, best in the next PR that touches this code. No player would meet this, so it does not block the merge.**

### The tests that were changed

- **Not made weaker.** Tests of shared rules now start from a dungeon that is written down, instead of one that a deleted upgrade made. What they check is the same.
- `EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown` became stricter. The start test now requires that the old clock is never made.
- In a first run 1,348 of 1,352 of these tests passed at once, 1 was skipped and 3 had to be adapted. All 3 expected the old start or an old state. That is right.

### D6. For the next clean-up

`H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame` proves the native visit by comparing it with the old visit code. **If that old code is deleted one day, first write down its results as fixed numbers.** Otherwise the best proof for Heat, loot and deaths goes with it.

## 9. R4 to R8 of Review 4

| Point | Answer |
| --- | --- |
| **R4** | **Done.** The comment now says that Unity's text differs for 961 to 968 of 3,999 numbers. The test of the old number text is deleted, as agreed |
| **R5** | **Done.** 31 of the 33 run folders have `inputs.json` and `files.sha256`. The first two are older than the change |
| **R6** | **Done.** The list now also finds `File.Open`, `FileStream`, `StreamWriter` and `FileInfo` |
| **R7** | **Done.** The result file names a Windows program, not a development build. 1 of 1 passed, not skipped |
| **R8** | **Done.** The corrections are in the packet of Review 4 |
| R2, R3 | Not part of this PR. Both are on the list for the first public release, with the right content |

## 10. The test results

| Check | Result |
| --- | --- |
| Edit mode | 2,116 tests: 2,115 passed, 1 skipped as named |
| Play mode | 3,181 tests: 3,179 passed, 2 skipped as named |
| Is a test missing? | **No.** All 2,258 test methods in the code have a result. Three long tests run only in edit mode, as planned |
| Which code | `e1ebc242` for the first part, then the files of `84723586`. The recorded fingerprints show that only one test file differs: three lines that say why a test failed |
| Failed first | 2, both passed when repeated, and both failures are kept. One is "Access is denied" from Windows. **The cause of the other one is not proven.** Its class passed 57 of 57 afterwards. It tests the export of game data in the Editor, not the game |
| Did not start | Two groups, because the author's list was too long. No test ran in them. Both ran later with a shorter list |

**I accept these parts as the combined regression assessment for `84723586`.** The official runner does not have to run the whole suite again. This is my assessment as the independent reviewer. It is not your play test and not your decision to merge.

### D5. Small points in the packet

- **Tool tests, 228 of 228:** the logs in the evidence folder are from before this PR. I could run 108 of them here, all passed. The others need Windows. The tools themselves did not change.
- **The comparison of the 24 starting dungeons:** the run that wrote them passed, but the files are not in the evidence folder. I could not check it. The 1,348 tests that passed with the new starting dungeon support it.
- **"The names of all deleted tests are in the test table":** for whole files it names the file and the number, not each test. The number is right.
- The tool looked at the preview too, but no preview program was built after the deletion. The next preview build will show it.

**Low. Correct them with the next change of the documents.**

## 11. What happens next

1. You decide about the merge. You can tell Claude Code to mark PR #292 ready and merge it.
2. After the merge Claude Code builds the real game again (D2), and you start it for the first time.
3. Press Play once in the Editor (D4).
4. D1, D3 and D5 go into the next PR that touches these places. D6 is a note for the later clean-up.
