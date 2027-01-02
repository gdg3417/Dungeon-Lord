# Code review of 2026-12-22: findings, fixes and what PR 2 must deliver

The independent review looked at `fcf48a9f`. Its verdict was "ready after listed fixes". The owner decided to make these fixes before native integration (A4) starts. On the same day A4 moved to activation PR 2. Each finding was confirmed in the code first; none was disputed.

The native path is still inactive. No byte format changed, and schema 23 is untouched.

## 1. Fixed now

Commit `cd32b804`, unless given. "Proved" means that the test was also run with only the fixes switched off, in a throwaway copy, and failed there for the expected reason.

| Finding | What could go wrong | Fix | Test | Proved |
| --- | --- | --- | --- | --- |
| F1 | Until its first save, the running dungeon and the room editor could both write the save | Starting the dungeon ends the session's right to write before the dungeon's first step. A second start is refused | `H1FineStartingTheDungeonEndsEveryOtherWriterAtOnce` | Yes |
| F2 | A stalled disk stopped play, the save then ended unknown, and Retry never worked again or left the action unanswered | Retry settles what is on disk first, whatever stopped play | `H1FineAHangThatEndsInAnUnknownSaveIsSettledByRetry`, with the save landed and not landed | Yes |
| F3 | An unexpected error ended the dungeon thread for good, and waiting clicks were never answered | Play stops with a message, everyone who waits gets an answer, and Retry works. An action whose save is on disk is answered as done before anything else runs | `H1FineAnUnexpectedErrorAnswersEveryoneAndRetryWorks`: before the save, in a preview, and after the save | Yes |
| F4 | Failed saves filled the record folder until every save was refused | When there is no room, everything that no save needs is deleted first. This also works when the folder already holds more files than its limit. Unknown files stay | `FineRecordStoreTests.FailedSavesNeverFillTheStore`, `AStoreOverItsFileLimitRecoversWhenTheExtraFilesAreUnusedRecords` | Yes |
| F5 | One record that could not be read blocked every save | It is replaced from memory, like a damaged one. If another program holds the file, the save fails and is tried again, as before | `FineRecordStoreTests.ARecordThatCannotBeReadIsReplacedFromMemory`, `H1FineTimedSaveReplacesAnUnreadableRecordAndWaitsForALockedOne` | Yes |
| F6 | No long test used the real threads | A 15-minute soak test plays the running dungeon in real time with the production settings, builds, lets parties in and pauses. The long-play test prints its sizes over time | `H1FineTheRunningDungeonPlaysFifteenMinutesOnItsThreadsAndLevelsOff`, `H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded` | Results in section 4 |
| F13 | A refused click cancelled an automatic save and cost a full interval | The automatic save starts again at once | `H1FineARefusedActionDoesNotDelayTheAutomaticSave` | Yes |
| F15 | The worst-case test left out the expedition record, which could outgrow its limit | The limit is 320 KiB (owner decision, `d0e68d1a`). See section 3 | `FineRootLimitDerivationTests.TheNativeLimitsAdmitEveryStateUpToTheRecordCap`, `H1FineASaveWithMorePlacesThanReadingAllowsNeverReplacesAGoodOne` | Yes, with the old limit |
| F16 | The guard did not watch the deletion of a native save. A one-second wait was fixed in code. Two statements in the packet were wrong | `DeleteFineFolderSet` and `ResumeFineFolderSetDeletion` are pinned. The wait is `ThreadEndWaitMilliseconds` in `timed_save.json`. The packet is corrected | `InactiveNativeSuccessorHasNoNewProductionCaller`, `TimedSaveSettingsTests` | |

**One consequence of F3.** An action is now answered as done a moment before the picture shows it. `PlayerAction.Shown` says when the picture has caught up. PR 2 should wait for it before it redraws the room.

**One limit of F1 is gone.** The first version of this record said that code must not open a save twice. Since N3 the code refuses it.

## 2. Recorded, not built now

**Required in activation PR 2, before activation**

| Finding | What must be delivered |
| --- | --- |
| F7 | The time the player was away is settled before `BeginLive` and on resume. Otherwise the first timed save erases it |
| F8 | Every player action goes through the running dungeon, or the other way gets the same retries and results |
| F9 | Closing after play has stopped finishes a waiting save and tries one more |
| F10 | The reset rules can remove a creation file that has no save and no receipt |
| F11 | Every refusal has player text in the language file, with one general message for unknown codes |

**The owner decides at the play test**

- F12. Adventurers freeze while an action is saved, then jump ahead.

**Before the five-floor work**

- F14. Measure and remove repeated checks in each save.

## 3. F15: the expedition record outgrew its limit

**Finding.** One record holds one party in the dungeon. In the worst case it was larger than its limit of 139,264 bytes. Saves would then have been refused while that party was inside. After 30 seconds of unsaved play the dungeon would have stopped, and Retry would not have helped. No save would have been damaged.

**Owner decision, 2026-12-22 (option 3).** The limit is now 320 KiB (327,680 bytes). The next save format version stores explored cells compactly (section 5). No other limit and no byte format changed.

**Measured** in a throwaway copy of `cd32b804`: every party of long automatic play, sampled once per second. Sizes are the record's content without its small frame.

| Dungeon | Parties | Median of each party's largest size | Largest |
| --- | ---: | ---: | ---: |
| Typical, two basic rooms | 508 | 34,920 B | 45,922 B |
| Fullest two floors, storage at the cap | 145 | 90,207 B | **120,947 B** |
| Large second room, storage full of monsters | 120 | 99,193 B | **120,449 B** |

A finished party kept at most 2,312 bytes. Step 10 measured less because it looked at one moment of a few saves, not at a party that has explored a whole floor.

**The worst case, as the test calculates it.** Each party of up to five remembers every fine map cell it has seen, once for the party and once for each member. It also remembers every place each member stood. The test counts the largest floor that native commands can build (1,300 cells) and rounds the measured parts up.

| Part | Largest parts seen in play | Theoretical maximum |
| --- | ---: | ---: |
| Cells the party and five members know | 62,400 | 62,400 |
| Places where members stood | 21,084 (753 places) | 184,160 (all 5,755 places, longest run number) |
| Condition of up to 154 monsters | 34,188 | 34,188 |
| Movement and traps (measured 19,765) | 20,480 | 20,480 |
| Everything else (measured 18,455) | 19,456 | 19,456 |
| **Total** | **157,608 (48% of the limit)** | **320,684 (98%)** |

These totals replace the estimates of 153,000 and 292,000 bytes in the first version of this section. It counted "everything else" about 2,000 bytes too low, the floor 25 cells too small, and shorter run numbers.

**A measured part, not a proved ceiling.** Trap hits are added to the movement part for as long as a party is inside, so that part has no fixed maximum.

**A whole save.** With two parties at the theoretical maximum and every other record at its full limit, the records of one save take 3,647,832 bytes, 87% of the 4 MiB closure limit. The same test checks it.

**More places than reading allows.** Reading a save allows 5,392 places for one party, and 5,755 are possible in theory. Such a save is refused while it is still in memory, because every save is reloaded from its own bytes before anything is written. The test writes and reopens a save with exactly 5,392 places, then adds one: the save is refused and no file changes. The good save stays, but no new one can be written while that party is inside. Play reached 753 places.

## 4. Test results

Unity 6000.3.2f1, one Windows PC, 2026-12-22. The qualified runs used `be2a6c77`, whose `Assets`, `Packages` and `ProjectSettings` are identical to the code commit `cd32b804`.

| Run | Result |
| --- | --- |
| Compile and discovery | Passed |
| New and changed tests, the timed-save and record-store tests, and the guards, EditMode | 31 of 31 passed |
| The same, PlayMode | 63 of 63 passed |
| Long-play tests, once each in EditMode, in a throwaway copy of `cd32b804` | 2 of 2 passed. An early check, not the soak tier |

The record-store tests, the settings tests and the guards exist only in PlayMode. By the owner's decision the full suite was not run again. It runs at the merge candidate.

**The running dungeon on its threads, 15 minutes of real time.** It played all 900 seconds and never stopped. It wrote 159 automatic saves, made way for actions 16 times, and finished 33 player actions, the slowest in 431 ms. 39 parties finished, and the save opened again.

| Minute | Save document | Record files | Memory in use after clean-up |
| ---: | ---: | ---: | ---: |
| 1 | 19 KB | 12 | 730.5 MB |
| 3 | 43 KB | 28 | 732.0 MB |
| 5 | 77 KB | 45 | 733.2 MB |
| 7 | 87 KB | 50 | 733.0 MB |
| 10 | 85 KB | 47 | 732.6 MB |
| 12 | 84 KB | 49 | 733.2 MB |
| 14 | 84 KB | 47 | 734.8 MB |

Sizes level off after about six minutes, when the history of ten runs is full. The memory is the Editor's managed memory with everything loaded. Memory outside it was not measured in this run, because the test printed 0 for it. Since `d0e68d1a` it asks Windows for a real value. `TheMemoryOutsideManagedIsARealValue` checks that a block of 256 MB shows up in it.

**Saved every second for 800 seconds of play.** The document grows to 84 KB at second 160 and then stays between 82 and 84 KB. The records stay between 124 and 194 KB in the printed samples and reach 228 KB at most.

**After the F15 decision**, on `6b5bd4ab`, whose `Assets`, `Packages` and `ProjectSettings` are identical to the code commit `d0e68d1a`: the limit tests, the two new tests, and the full-layout, stored-items and folder-set tests. EditMode 10 of 10 and PlayMode 13 of 13 passed. By the owner's decision the full suite and the two long-play tests were not run again.

## 5. For the next save format version and the five-floor design

**Compact explored cells (P2, owner decision).** The next format version stores the cells and places that a party remembers compactly, for example as one bit per cell. With the measured parts, the worst case of a record falls to roughly 75,000 bytes. **Size that design for about 100 floors with about one party on each floor**, so for about 100 live parties in one save. The present limits and the closure limit assume two.

**Decided on 2026-12-31:** a floor is fixed for a party when the party sets out for it. It is built in step 2 of [milestone 4](../milestone-4-architecture-plan-2026-12-31.md). The text below is from before.

**Open question: what a party locks when it enters.** To be decided with the five-floor design. The current behavior does not change until then.

- **Today:** a party is bound to the whole dungeon as it was when the party entered. Its record therefore holds the condition of every monster in the dungeon, which grows with floors times parties.
- **Proposal to decide:** lock each floor for a party when the party reaches it.
- **This would amend [Phase 7 Decisions 57 and 63](../phase-7a0-graphical-dungeon-editor-design-lock.md#decision-57---editing-while-runs-are-active)**, under which an active run stays bound to the dungeon at its start.
- **It needs rules for:** changing, closing or removing a floor ahead of a party; a party's chosen target floor; and replay.

## 6. Second check of the reviewer, on `d0e68d1a`

Verdict: work may continue to A4. The items below were fixed first, in commit `a0df25f8`. Each finding was confirmed in the code. Every test was also run with only the fixes switched off, in a throwaway copy, and failed there.

| Finding | What could go wrong | Fix | Test |
| --- | --- | --- | --- |
| N1 | A click or preview that waited when Retry was pressed was never answered | It is answered before Retry starts: the click as refused, the preview as stopped | `H1FineRetryAfterAHangAnswersEveryoneWhoWaited` |
| N2 | Another program swapped the save file and put it back. Retry then called an action done that was never saved | The writer forgets a finished save as its last attempt | `H1FineASwappedAndRestoredSaveNeverMakesAnUnsavedActionDone` |
| N3 | A save could be opened a second time while its dungeon ran, or while a hung disk kept the old saver alive | The store session knows that a dungeon runs on it. Opening, creating and deleting are refused until both threads have ended, and the lock on the save is not released before that. The answer comes at once, with text in the language file (`fine.store.dungeon_running`, `fine.store.in_use`) | `H1FineARunningDungeonsSaveCannotBeOpenedCreatedOrDeleted`, `H1FineASaveStaysClosedUntilAHungSaverHasEnded` |
| Missing test | Cleaning a full folder right after opening could have deleted records that the opened save needs | No change was needed | `H1FineCleaningAFullFolderKeepsEveryRecordOfASaveJustOpened`, for a single action and for the running dungeon |
| N6 | The long-play tests did not look at the expedition record | Both require the largest one to stay under half its limit. They run next at the merge candidate | `H1FineASaveWithMorePlacesThanReadingAllowsNeverReplacesAGoodOne` checks the measurement itself |

**Found while testing N3:** when a hung save ended after the dungeon was closed, the status of the closed dungeon went back to "paused". It now stays closed.

**For A4, in activation PR 2**

- **N4.** After Done, a screen waits for `PlayerAction.Shown` before it redraws and before it opens the next draft. It stops waiting when the dungeon is no longer running.
- **N5.** A4 treats an error from `BeginLive` like a save that does not open.

**Results**, on `d93012b2`, whose `Assets`, `Packages` and `ProjectSettings` are identical to the code commit `a0df25f8`: the new and changed tests, the timed-save, record-store and session-lock tests, the guards and the language-file test. EditMode 37 of 37 and PlayMode 70 of 70 passed. The full suite and the long-play tests were not run.

**Found while planning A4: player actions that native play cannot do yet.** The running dungeon can build the first room, edit room and corridor contents, build, lay out and open the second floor, and let a party in. It has no action for:

- starting, changing or claiming research. Today's way refuses a native save. The second floor needs a finished research project, so a new native save could not reach it. The tests set that research directly;
- upgrading monsters;
- moving, adding or removing rooms and corridors after they are built, with undo;
- closing a floor again.

**Owner decision, 2026-12-22:** all of these must work in the native system before it is switched on, and they are required in activation PR 2. Players must not lose anything they can do today. The full list for PR 2 is in [section 11 of the checklist](Requirement-Checklist.md#11-required-in-activation-pr-2-before-activation).
