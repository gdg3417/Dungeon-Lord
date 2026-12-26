# Review 2: connection of the game, and the design of walking monsters

For an independent reviewer. The review covers two parts:

- **Part A, code:** steps 3, 3b and 5 connect the game to the native dungeon, in a separate preview program only.
- **Part B, design only:** monsters that walk. No code of it exists in the repository. It is built in step 8.

**Before you start, please confirm that you run at High effort, and say where you read it.** In Review 1 the session showed only a number without a scale, so it could not be confirmed.

## The questions

- **Part A:** can a player lose progress, be locked out, get something twice, or freeze the game? Is the normal game still unable to reach the native system?
- **Part B:** is the design sound, does it follow the owner's decision, and is its effect on the save, the limits and the speed stated correctly?

Please answer for each part with approved, approved with corrections (list them), or not approved (with the reason).

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/phase8-native-activation-2`, #291 |
| Base | `main` at `41d8568b5b08ef1679b32aac503d97be4a9eae1b` |
| Code to review | `6b5951c8337ce5837bc11944f81c2969afefbb41`. Commits after it on the branch change documents only |
| Already reviewed | PR 1 (merged in the base). Review 1 covered the design of step 4 |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: Ambiguous or High-Risk |

Commits with code: `3bc4979c` and `a9efc747` (test repairs), `d941c986` and `1b02f9d8` (step 3), `19a2b1a5` (step 3b), `6b5951c8` (step 5). To see all of it: `git diff 41d8568b 6b5951c8 -- Assets`.

## Reading order

1. [Requirement-Checklist.md](Requirement-Checklist.md), section 11, with the progress notes of steps 3 and 5 at the end.
2. [Timed-Save-Design-2026-12-22.md](Timed-Save-Design-2026-12-22.md), sections 3 to 5: threads, saves, pause and the clock.
3. The code below.
4. [Test-Migration-Table.md](Test-Migration-Table.md).
5. For part B: [Monster-Movement-Design-2026-12-23.md](Monster-Movement-Design-2026-12-23.md), then [Fight-And-Visit-Comparison-2026-12-23.md](Fight-And-Visit-Comparison-2026-12-23.md), and sections 3 and 4 of [Renovation-And-Occupied-Building-Design-2026-12-23.md](Renovation-And-Occupied-Building-Design-2026-12-23.md).

## Part A: code by risk

Folder `Assets/_Project/Scripts/`.

| Topic | File |
| --- | --- |
| Time away: when it starts, when it is settled, which wall time a save carries | `Gameplay/DungeonSpatial/FineLiveDungeon.cs` (`awayFrom`, `ComeBack`, `NextWall`) |
| What an absence changes | `Gameplay/DungeonSpatial/FineDetachedForeground.Running.cs` (`SettleAbsence`), `DetachedCanonicalWriteAuthority.Recovery.cs` (`SettleResearchAbsence`, now shared with the normal game) |
| A dungeon without floors whose mana changed without a tick | `Gameplay/DungeonSpatial/FineNativeBootstrap.cs` (`ConfirmedPrimary`) |
| Closing after a stop | `FineLiveDungeon.cs` (`Close`, `Flush`, the retry branch of the loop) |
| Refused files and the short retry | `Gameplay/DungeonSpatial/WindowsSpatialMigrationFileSystem.cs` (`Patience`), shared with the normal game and off there |
| Opening, creating and closing for the game | `Gameplay/DungeonSpatial/NativePlay.cs`, `Core/GameRoot.Native.cs` |
| Several changes in one draft | `Gameplay/DungeonSpatial/FineRoomEditor.cs`, `DungeonDraftFormat` |
| Screens | `UI/ProductionDungeonNative.cs` |
| The guard that keeps the normal game away from native play | `NativePlay.cs` (`NormalProduct`, `NormalSaveFile`), test `ProductionSpatialContentLoadingTests.NativeStartIsOnlyPossibleInThePreview` |

### Points to check with care

1. **Exactly once.** Can any order of pause, save, failed save, stop, Retry, resume, crash and clock change credit an absence twice, or lose more than the approved rules allow?
2. **A save made during a pause** carries the time at which the pause began, not the later time of the save. Is this right in every branch, also when play had stopped before?
3. **A clock that moved back** gives nothing and blocks nothing. The saved wall time never moves back, so later absences count only from the highest time that was saved. Is this acceptable after a clock that was wrongly far ahead?
4. **The order** is mana, research, then healing and repair, as in the normal game. Is a copy adopted only when all of it worked?
5. **The retry for refused files** tries again only when the refused try has changed nothing. Is that true for every operation, above all replacing and writing?
6. **Another reason is replaced** by "Windows denied access" when a refusal was seen to the end during a failed open. Can this hide a damaged save?
7. **The normal game.** `SettleResearchAbsence` and the file system class are shared. Is its behavior unchanged?
8. **Closing after a stop** can wait up to `QuitWaitSeconds` (10 s). Can it save a state that should not be saved?

## Part B: points to check with care

1. The owner's rule: monsters walk to adventurers they have noticed, to start and continue a fight in their own room. They return to their post. They never leave the room and never chase a retreating party.
2. Is the condition for noticing exact and deterministic, also when two parties are inside?
3. Can a monster block a doorway or a party so that nobody can move any more?
4. The new saved data for each monster away from its post, and its share of the limit.
5. Does it fit with building while adventurers are inside, where a party keeps its own floor plan (Review 1, C1 to C9)?
6. The cost of the path search and the goal for it.

## Evidence

- Private evidence folder `PR-activation-2`: `monster-trial` (raw numbers, trial patch) and `runs` (test results). The owner can attach them.
- 200 affected tests pass on the step 5 code: 186 save and rule tests, 13 screen tests and the 15 minute play test. One more is skipped because it is only for other systems than Windows. While working, the guard test that counts the callers of native play had to be updated for the new message on the screen, several faults in the new tests were corrected, and one fault that this step had caused in the shared absence rule of the current game was found by a test and fixed. After the last small change (a wrong clock is reported once) only the tests that it can affect ran again. The full regular suite did not run. It belongs to step 14.

## What the author could not show

- Research during an absence in a real native save. Native play cannot start research before step 7. The shared rule itself is tested.
- Closing the Windows program with the X after play had stopped. The logic is tested. The real program is part of step 12.
- A PC that goes to sleep while the game is open and in front. By the approved rule that time is neither played nor credited.
- Walking monsters under long play. The trial had 24 visits for each setup.
