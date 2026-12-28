# Review 4: final review before the merge

For an independent reviewer. The review covers everything after `5437041b`, the last state that Review 3 and its check (section 11) saw. It decides whether draft PR #291 may be marked ready and merged by the owner.

**Before you start, please confirm that you run at High effort, and say where you read it.**

## The questions

1. **K6.** Is a whole save of other rules always kept, byte for byte, until the player has a new dungeon? Can a damaged save be taken for such a one?
2. **The switch-over.** Does the normal game start only the native dungeon, with everything the preview had for players, and nothing of the test unlock?
3. **The old writer.** Is the proof that nothing reaches the old save or the old clock right and complete?
4. **Everything else.** Are N1, N2, N3, K8 and the readable messages right? Did a correction break something?
5. **The tests.** Are the results enough for the merge? Is anything missing that is not named here?
6. **May PR #291 be marked ready and merged?**

Please answer each question with yes, yes with corrections (list them, and say if each must be done before the merge), or no (with the reason).

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/phase8-native-activation-2`, #291 |
| Reviewed before | Review 1 to 3, and the check of the corrections of Review 3 (section 11), up to `5437041b` |
| Start of this review | `5437041b` |
| Code to review | `6ce1dffbf91e6e15a4b1b4b75ba0d39e4da8bd0e`. Later commits change documents only. The code of the game itself is the one of `cae6cd029c573858b0772f10e100f2ea683fe3c6`: the three commits after it change test files only |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: Ambiguous or High-Risk |

`git diff 5437041b 6ce1dffb -- Assets Tools` has 41 files, about 1,710 lines added and 190 removed (without `.meta` files). More than half are tests.

The files, by folder: [Core](../../../Assets/_Project/Scripts/Core/), [Gameplay/DungeonSpatial](../../../Assets/_Project/Scripts/Gameplay/DungeonSpatial/), [Services](../../../Assets/_Project/Scripts/Services/), [UI](../../../Assets/_Project/Scripts/UI/), [screen tests](../../../Assets/_Project/Editor/DungeonSpatial/Tests/), [other tests](../../../Assets/_Project/Tests/EditMode/). `H1F4...X.cs` stands for `H1F4RecoveryIntegrationTests.X.cs`.

## Rules of the owner that changed on 2026-12-27

They are in the [decision log](../decisions/gameplay-decision-log.md), entries 16 and 17. Three of them matter for this review:

- The owner's own saves do not matter during development. They are no longer compared by hash. The game must still save reliably for later players.
- Very rare problems with a save or a drive are not worked on now. They are on the [list for the first public release](Requirement-Checklist.md#step-13-the-switch-over-2026-12-27).
- The play tests of steps 12 and 13 are skipped, because nothing new for the player changed.

## The commits

| Commit | What |
| --- | --- |
| `d983f2f7` | N1. A room that Undo removed is forgotten, and its numbers are left out |
| `08a70e6f` | N2, N3. No text about a button that is missing. A change of the window does not disturb the last save |
| `2fd4d30d` | K6. See S1 |
| `cc90ba16` | K8. The general screen test says what it covers, and the messages about the save have buttons for a finger |
| `df1b84eb` | A check in Windows that ends the program by force while a building change is saved |
| `0a41b270` | The messages about the save can be read, and a test measures the contrast of every text |
| `cae6cd02` | The switch-over. See S2 and S3 |
| `5fbd64f7` | Three old save tests use the renamed field of the old clock. Test only, see F1 |
| `543123e3` | One test of the old save accepts both spellings of one number. Test only, see F2 |
| `6ce1dffb` | The time limits of 13 new tests are 10 minutes instead of 15 to 30. Tests only, see F7 |
| `c8f7d0dd`, `3e7aa2f5` | Documents: decisions, section 11 of Review 3 |

## S1. K6: a whole save of other rules

- **Code:** `FineSaveCopies.cs` (`SelectedOfOtherRules`, `IsSaveOfOtherRules`, `SetOtherRulesAside`), `FineNativeBootstrap.cs` (`IsWholeUnderOtherRules`), `FineAcceptedInputReceipt.cs` and `FineForegroundReference.cs` (reading a receipt and a reference of any rules), `NativePlay.cs` (`Trouble.KeepsSave`), `ProductionDungeonNativeTrouble.cs` (text and question).
- **How it is recognised:** the document, its receipt and every record must fit together, and only the hash of the rules differs. Anything that does not fit is a damaged save and is refused as before.
- **How it is kept:** only after the player confirmed. Every file is copied to `<save>.old-N` and read back, the document last. Only then the old files are deleted, in the order of a normal deletion.
- **Tests:** `H1F4...SaveCopies.cs`: `H1FineAWholeSaveOfOtherRules...`, `H1FinePuttingAnotherVersionsSaveAwayCanEndAnywhere` (every step can be the last one), `H1FineADamagedSaveOfOtherRulesIsNotAWholeOne`. On the screen: `ASaveOfOtherRulesIsToldKeptAndANewDungeonStarts`. In the Windows program the folder was compared before and after by a script: 89 of 90 files were kept with the same content, and the one that is not kept is the empty lock file. *Corrected after Review 4 (R8): the evidence folder holds only the list from before. The list from after was not saved, so this number cannot be checked again. The automatic tests prove the same.*
- **What to check:** can the game end at any point and leave neither a whole old save nor a whole kept one? Can something be deleted that was not copied?
- **Known limits:** it recognises only the present form of the records. The kept folders are never deleted by the game.

## S2. The switch-over

- **Code:** `GameRoot.Native.cs` (`StartsNative`, `TryNativeSaveConfig`), `GameRoot.cs`, `GameRoot.Recovery.cs`, `NativeQuit.cs` (before: `NativePreviewQuit.cs`), `NativePlay.cs` (`IsAllowed`), `build_config.json` (`nativeFileName`, `endAfterSavedSeconds`), `NativePreviewBuild.cs`.
- **The normal game** plays only the native dungeon, with the new file `dungeon_save.json`. It has the 300 starting mana, the message during the last save, the question after a failed last save and the certain end of the program.
- **One floor and no side branches** until the Architecture milestone: `TheNormalGameHasOneFloorAndNoSideBranches`, also past the screen. The test unlock is compiled only into the Editor and into previews (`DUNGEON_LORD_NATIVE_PREVIEW`).
- **Different from the plan:** the preview form of the build stays. The plan said that it goes in this step. The measurements of step 14 and later previews need it.
- **The old start stays for its own tests only:** product names with `B3B2 Smoke`, in the Editor and in development builds. So no old test had to be deleted or skipped. A release build does not contain it (looked up in the built program).
- **Going back:** the switch-over is one commit and can be reverted alone.
- **Checked in a Windows program** (built as "Dungeon Lord Switch Test"): new start, reopening, closing with the X (0.4 to 0.5 seconds), 10 forced ends (*corrected after Review 4, R8: 9 logs of them are kept*), "Start a new dungeon", a save of other rules, a damaged save, a last save that Windows refuses.

## S3. The proof that the old writer cannot be reached

`NativeSwitchSceneTests.cs` and `ProductionSpatialContentLoadingTests.cs`:

1. **`NothingReachesTheOldSaveOrTheOldClock`.** Files with the names of the old save lie in the same folder and are locked for everybody. The dungeon is played, paused and resumed. Then 277 methods of the old save service and of the game are called. No byte changes, and the old clock never exists.
2. **`EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown`.** A list of all places in the code that begin the old writer or the old clock. A new place fails the test.
3. **`TheGameOnlyStartsTheNativeDungeonWithANewSave`.**
4. **The last lock:** the old service refuses at every place where it touches a file (`RefuseInNativePlay`), and in native play the old clock cannot be made.

**Limits of the proof:** the 277 methods are called with simple values, and 65 of them refuse with an exception. Methods that start, replace or end the native dungeon are left out by name (`NativeWays`), because they would end the test. The proof runs in the Editor. The Windows check with an old save beside the new one covers the program.

**What the proof found:** two private methods that could still reach the old files (`ArchiveCorruptSave` and `CompleteSuccessfulBoot`). Both are closed.

## S4. The owner's real save

No build and no test used the normal product name. The folder was compared for the last time after the switch-over and had not changed (108 files). Since 2026-12-27 these checks have ended, by the owner's decision. After the merge the first start of the real game is the owner's.

## S5. Tests

Every test of the project ran on the final code, except the ones under "Left out". The inventory on `543123e3` (the same tests as on `6ce1dffb`) holds 3,420 tests in edit mode and 4,887 in play mode, and the names that ran were compared with it.

| Group | Runner | On | Result |
| --- | --- | --- | --- |
| New system and its screens, edit mode | own quick runner | `5fbd64f7`, screens on `543123e3` | 405 and 48. All passed, one of them after a correction (F2) |
| New system, play mode | own quick runner | `543123e3` | 553 of 553 |
| Everything else, edit mode | own quick runner | `cae6cd02` | 2,795 tests: 2,788 passed at the first try, 1 is skipped on Windows, 6 failed first (F1, F3) and pass now |
| Everything else, play mode | own quick runner | `5fbd64f7`, `543123e3` | 4,166 tests: 4,164 passed, 2 are skipped on Windows |
| Tests in real time | own quick runner, free PC | `543123e3` | 40 of 40 in each mode |
| Old screens of the game, edit mode | official | `543123e3` | 124 of 124 |
| Old screens of the game, play mode | official, 7 of them quick runner | `543123e3` | 122 of 122, 115 of them only at the second try (F4) |
| Three play mode tests that need the official runner | official | `cae6cd02` | 3 of 3 |
| Three long tests, edit mode | own quick runner | two on `cae6cd02`, one on `543123e3` | 3 of 3 |
| Speed of visits on one and two floors in the old system (`LivingDungeonTwoFloorProductionProfileSceneTests`) | official, free PC | `6ce1dffb` | 5 of 5 |
| Python tool tests | Python | `cae6cd02` | 228 of 228 (5 failed first, F5) |

**Which commit counts.** After `cae6cd02` only test files changed, and no code of the game. So a result on `cae6cd02`, `5fbd64f7` or `543123e3` also holds for `6ce1dffb`. The corrected tests ran again. The 13 tests with a new time limit ran again on `6ce1dffb`: 14 of 14 cases, and 5 of 5 on the screen.

**Own quick runner or official runner.** The policy asks for the regular regression before a merge. Here it ran in parts with the author's own quick runner: the same project, the same Editor, exact lists of names, and every result kept. The official runner (inventories, and 124 + 3 + 115 + 3 + 5 tests) was used for the tests that need its folders. The whole suite in the official runner takes about 3 hours more. **Please say whether the parts are enough** ([build promotion policy](../build-promotion-policy.md), section 2, point 5). The repository has no automatic checks on GitHub.

**A long regular test.** `H1FineTheFullestFloorFitsWhatTheLimitsCount` takes 380 to 385 seconds. The policy asks for a review of its place when a regular test takes more than 300 seconds. Proposal: it stays a regular test, because it guards the limits of the save.

**Speed on a Windows program with the final code of the game**

| Limit | Allowed | Both floors full, 90 seconds | The owner's kind of dungeon, 30 minutes |
| --- | --- | --- | --- |
| Frames per second | at least 55 | 59.5 | 59.6 |
| Longest still picture, ms | at most 200 | 66.7 | 133 |
| Longest still picture during a save, ms | at most 150 | 16.7 | 50.0 |
| Usual wait after a building change, ms | at most 1,100 (full), at most 700 (typical) | 516 | 507 |
| Longest wait after any change, ms | at most 1,500 | 559 | 896 |
| Opening, ms | at most 10,000 | 7,047 | 6,879 |
| Everything saved after closing, ms | at most 1,500 | 338 | 313 |
| Program gone after closing, ms | at most 5,000 | 999 | 558 |
| Memory in use, MB | at most 1,000 | 724 | 725 |
| Usual load, percent of one core | at most 100 | 40.6 | 48.4 |
| Memory growth in 30 minutes, MB | at most 50 | not measured | -5.1 |

**K9: the same bytes in the Editor and in the Windows program**

| Dungeon | Result |
| --- | --- |
| Both floors full, 600 seconds of play | the same bytes in all 47 parts of the save |
| The owner's kind of dungeon, 600 seconds of play | the same bytes in all 48 parts of the save |

The Windows program closes its save and plays on from it for 600 seconds of game time. The Editor does the same with a copy of that save. Then the fingerprint (SHA-256) of the main document and of every record is compared.

### Left out

| What | Why |
| --- | --- |
| The three long tests in play mode | The policy runs long tests in edit mode only. In play mode they refuse to start |
| `CurrentNonWindowsRuntimeFailsClosed` (both modes) and `WindowsStandalonePreflightAndNativeFilesystemQualification` (play mode) | They skip themselves here: the first is for other systems than Windows, the second runs only inside a Windows program. After the merge it ran there and passed, 1 of 1 (see [Review-5-Packet-2026-12-27.md](Review-5-Packet-2026-12-27.md), R7) |
| 7 old screen tests | Nothing replaces them for the new system yet, see the [test table](Test-Migration-Table.md). They ran and passed on the old start |
| IL2CPP and phones | Not installed. On the list for the phone version |
| The whole suite in the official runner | It ran in parts with the quick runner, see above |

### Failed first

Every first result is kept in the evidence folder.

| | What failed | Cause | Now |
| --- | --- | --- | --- |
| F1 | 3 tests of `PhaseFourOfflineSaveLifecycle` | A fault from the switch-over: they set a field of the old clock by its old name. The runs of step 13 did not contain them | Corrected in the test, `5fbd64f7`. 3 of 3 |
| F2 | `TheCurrentGameKeepsItsBytes` | Unity wrote the last digit of one number differently than on the days before (`457.63424281433096` and `...097`). Both read back as the same number. The code of the day before fails today in the same way. **Why Unity does so is not known.** It concerns only the save of the old game. The new save writes numbers in its own form | Corrected in the test, `543123e3`: it accepts both spellings of this one number and compares everything else byte by byte. Passed in both modes |
| F3 | 3 export tests, edit mode | Mistake of the author: they need the folders of the official runner | Official runner, 3 of 3 |
| F4 | 115 of 122 tests of `PhaseSevenA4ProductionShellPlayModeTests` | The same mistake. They stopped before they checked anything | Official runner, 115 of 115 |
| F5 | 5 tool tests, with 9 messages (*corrected after Review 4, R8: the packet said 9 tests*) | Mistake of the author: they ran at the same time as a Unity campaign that changes the project settings for a while | Alone, all passed |
| F6 | The long speed run, first try | Not a failure: stopped after 28.9 of 37 minutes, because somebody used the PC | Started again from the beginning |
| F7 | The project check of long tests (`check_soak_manifest.py`) | 13 new tests, added since step 6, had a time limit of 15 minutes or more without a reviewed reason. They take 1 to 144 seconds. Found only now, because no other test runs this check | Limits lowered to 10 minutes, `6ce1dffb`. The check passes |
| F8 | 5 speed tests of the old system | The mistake of F3 and F4 once more: they need the folders of the official runner and stopped before they measured anything | Official runner, 5 of 5 |

**Please look at F2 closely.** It is the only place where a check became wider. Is it right to accept both spellings in the save of the old game?

*Added after Review 4 (R4): it is wider than one number. Unity's own text does not give back 961 to 968 of 3,999 test numbers exactly, and the count differs a little from day to day. That is a property of that text. The new save does not use it. `TheCurrentGameKeepsItsBytes` was deleted together with the old game's writer.*

### Checks in Windows before the switch-over

- **Forced ends while a building change is saved** (`check_native_crashes.py`, on the code of `df1b84eb`): 120 ends, 88 of them in the middle of writing a file. At the next start the change was completely there (41) or completely missing (79). All 21 changes that had been reported as saved were there. No mana and no item was lost or doubled.
- **The normal game under a test name:** see S2.

## Found by the author, and corrected

- **Messages about the save could not be read:** dark text on a dark background, contrast 1.0 to 1. That was so for a save that does not open (since step 6) and for the messages while closing (since step 11b). The tests looked at the words and the buttons, not at the color. The new test failed 84 times before the correction.
- **The buttons of these messages were too small for a finger** (33 instead of 48).
- **Two lists of known places were out of date since step 11b,** and the runs of that round did not contain these tests: `InactiveNativeSuccessorHasNoNewProductionCaller` and `EveryOtherWayToWriteANumberIsKnown`. Both places are harmless.

## Known and accepted

- **When the save and both older copies are damaged, the player can only choose "Try again"** and is stuck. The owner accepts this for now. It must be solved before the first public release.
- **A power cut was not tested.** The forced ends stop the program, not Windows.
- **The balance is unchanged** and waits for later milestones.
- **F12, the pause after a building change** (0.5 to 0.8 seconds), is accepted for two floors on a PC.
- **Waiting for the new screen:** L26, L27, L30, editing on an upright tablet with large letters, and 7 old screen tests.
- **Before five floors:** the save format version that splits the save by floor (C12).
- **After the merge:** a small pull request deletes the old code ([list](Old-Code-Table.md)).
- **Not compared:** IL2CPP, phones and other platforms.
- **Before the owner's first start after the merge:** a build with the normal name must be made. The preview build refuses that name, and the menu of the project makes a development build, which opens a network port. A small build step for the owner is proposed as the first work after the merge. It is not part of this PR.

## Evidence

On the reference PC, in the folder `PR-activation-2`: `runs/1227-*` (each quick run with its results and log), `step-13` (Windows checks), `step-14` (official runs, speed, tool tests).
