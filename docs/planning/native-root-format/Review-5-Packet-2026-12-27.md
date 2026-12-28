# Review 5: the clean-up after PR #291

For one independent reviewer. This is a small pull request that mostly deletes. It decides whether the owner may mark it ready and merge it.

**Before you start, please confirm that you run at High effort, and say where you read it.**

## The questions

1. **Does anything change for a player?** The answer should be no: not the play, not the save, not a text, not a limit.
2. **Is something deleted that is still needed?** Also in a release build, which the Editor tests do not compile.
3. **Is the build step for the real game right (R1)?** Can a test or a tool start that program or reach the player's save?
4. **Is Play in the Unity Editor safe?** It must never open the save of the real game.
5. **The deleted tests.** Did a test go that still protects a rule of the present game?
6. **R4 to R8 of Review 4.** Are they done right?
7. **May it be marked ready and merged?**

Please answer each question with yes, yes with corrections (list them, and say if each must be done before the merge), or no (with the reason).

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/after-native-activation`, #292 |
| Start | `80b321d1` (merge of PR #291) |
| Code to review | `84723586`. Later commits change documents only |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: Ambiguous or High-Risk, because it deletes code around the save |

## The commits

| Commit | What | Read |
| --- | --- | --- |
| `08c29443` | R1. `NativePreviewBuild.BuildGame`: a release build with the real name | All, 40 lines |
| `87bd8287` | Play in the Editor under the name "Dungeon Lord Editor", with its own save | All, short |
| `4bb72cc9` | The deletion | See below |
| `675d2814` | Three tests adapted to the deleted start | All, short |
| `84723586` | A test of the content export says why it failed | 3 lines |
| `e1ebc242` and later | Documents, and four entries less in `Docs/testing/soak-dependencies.json` | [Old-Code-Table.md](Old-Code-Table.md), first part |

## How to read the deletion

302 files, 47,425 lines less. 37,288 of them are tests. Of the 9,540 other lines most are whole files. **These files are changed and not deleted, so please read them line by line:**

| File | What to look for |
| --- | --- |
| `Core/GameRoot.cs`, `GameRoot.Recovery.cs`, `GameRoot.Native.cs`, `GameRoot.Foreground.cs` | The old start is gone. Is every condition that remains the one that native play took before? |
| `Services/SaveService.cs` and its parts | Every way to write is still locked in native play (`RefuseInNativePlay`) |
| `DungeonSpatial/DetachedSpatialSaveLoadCoordinator.cs` | From 733 to 299 lines. Only tests use it now |
| `DungeonSpatial/DetachedSpatialMigrationTransaction.cs`, `DetachedSpatialMigrationPreparation.cs`, `DetachedCompleteSaveContract.cs`, `SpatialMigrationSidecarPaths.cs` | Native play uses the file system and the reading that stay in them |
| `UI/BootstrapOverlay.cs` | The button for the narrow hall is gone. It could not appear any more |
| `Scenes/Bootstrap.unity`, `ProductionSpatialContentBuildGate.cs` | One data file less (`room_content_position_migration_profiles.json`) |

Small helpful commands:

```
git diff --stat 80b321d1 84723586 -- Assets/_Project/Scripts
git diff --diff-filter=M 80b321d1 84723586 -- Assets/_Project/Scripts
```

**How it was found:** a tool compiled the game as a release, as a preview and for the Editor, and looked for code that nothing calls, until nothing more was found. The author then read the whole difference of `GameRoot`, `SaveService` and `BootstrapOverlay`.

## Proof that nothing changes for a player

| Proof | Result |
| --- | --- |
| The Windows program from before the deletion (code of PR #291) saved a dungeon and played on for 600 seconds. The new code opened a copy of that save and played on for the same time | The same bytes: 47 of 47 parts with both floors full, 48 of 48 parts with the typical dungeon |
| The new dungeons that the tests start with, written before and after (24 files) | The same, except two old fields. They hold the number and the fingerprint of the change of an old save, which only the tests write. The real game leaves both empty. One old floor in three of the files is gone, because the deleted old upgrade made it |
| The save format, its version and every limit | Not changed |

## Tests

The final run of the regular suite, on the code of this pull request (`e1ebc242`, and `84723586` from the repeat onwards; the only difference is the text of two checks in one test).

| Part | Tests | Passed | Skipped as planned | Failed at the end |
| --- | --- | --- | --- | --- |
| Edit mode | 2,116 | 2,115 | 1 | 0 |
| Play mode | 3,181 | 3,179 | 2 | 0 |
| **Together** | **5,297** | **5,294** | **3** | **0** |

- In the first try two edit mode tests failed. Both passed when repeated on their own, see the next table. The first result is kept.
- The three skipped ones: `CurrentNonWindowsRuntimeFailsClosed` in both modes (only for other systems than Windows), and the test of R7 in play mode, which passed inside a Windows program.
- The inventory of this commit has 5,300 tests. Three long tests are left out of play mode on purpose. They ran and passed in edit mode.
- PR #291 had 8,307 tests. All 3,007 that are missing now were checked by a script: each belongs to a deleted test or to a case of the deleted data file.
- **Release build of the final code:** no errors. It was started twice under a test name, in a window, and closed with the X. Both times it saved, opened its save again, ended after 0.6 seconds and wrote no error into its log.
- **Tool tests:** 228 of 228. `check_soak_manifest.py`: passed. **Corrected on 2026-12-28 (D5):** the logs of the 228 tool tests are from before this pull request. The tools did not change in it. The reviewer ran the 108 tests that need no Windows again, and all passed.
- Most tests ran in the quick runner of the author, not in the official runner. No test needs the official runner any more.

**Failed first**

| What | Cause | Now |
| --- | --- | --- |
| 3 of 1,352 tests around the deletion | The tests still expected the old start (`BootstrapSceneContainsOnlyExplicitProductionAssignments`, `Resolve_CanonicalDuplicateRooms...`, `RecoveryBootstrapAllowsMissingStarterSelection`) | Adapted in `675d2814`, 3 of 3 |
| `check_soak_manifest.py`: 4 messages | Its list named four deleted tests | The list is shorter, the check passes |
| `WindowsNonReplacingMoveRejectsExistingDestinationAndReleasesSourceHandle`, "Access is denied" | Another program held the file for a moment while the PC was in use. The same test and file as on 2026-12-23. The game tries again in such a case, this test does not. The file code did not change | Passed. Recorded in the [checklist](Requirement-Checklist.md) |
| `ProductionSpatialContentRecoveryTests.CompleteInstalledNewSet_IsKeptWhenStagingIsCorrupt`, one case | Not known: the publishing of the content in the Editor was refused, and the test did not say why. Probably the same kind of refusal. The game does not contain this code | The test now says why (`84723586`). Its class passed, 57 of 57 |
| Two test groups did not start | The author's test list was too long for the command line. No test ran | Started again with a shorter list |

**R7:** `WindowsStandalonePreflightAndNativeFilesystemQualification` ran inside a Windows program with a test name and passed (1 of 1, not skipped). To avoid the network question of Windows it was a release build without a connection to the Editor. Two temporary files did that. They are kept with the result and are not in the repository.

**R5:** every run folder of the author's runner now has `inputs.json` (commit, tree, changed files, fingerprint) and `files.sha256` (every file).

## Known limits

- R2 and R3 are not solved. They are on the [list for the first public release](Requirement-Checklist.md#step-13-the-switch-over-2026-12-27).
- The author built the real game and did not start it. Its first start belongs to the owner. "Build" here means the state of `08c29443`, before the deletion.
- Play in the Editor was tested by tests, not by hand.
- What stays of the old code, and why, is in [Old-Code-Table.md](Old-Code-Table.md).
- The names of all deleted tests are in the [test table](Test-Migration-Table.md#deleted-with-the-old-code-2026-12-27). **Corrected on 2026-12-28 (D5):** for a whole deleted file the table gives the file and the number of its tests, not each name.
- **Added on 2026-12-28 (D5):** the 24 files of the comparison of the starting dungeons are not in the evidence folder, so the reviewer could not check that comparison.
