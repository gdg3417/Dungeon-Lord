# Code review of 2026-12-22: findings, fixes and what PR 2 must deliver

The independent review looked at `fcf48a9f`. Its verdict was "ready after listed fixes". The owner decided to make these fixes before native integration (A4) starts. Each finding was confirmed in the code first; none was disputed.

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
| F15 | The worst-case test left out the expedition record | **Stopped for the owner.** See section 3 | None yet | |
| F16 | The guard did not watch the deletion of a native save. A one-second wait was fixed in code. Two statements in the packet were wrong | `DeleteFineFolderSet` and `ResumeFineFolderSetDeletion` are pinned. The wait is `ThreadEndWaitMilliseconds` in `timed_save.json`. The packet is corrected | `InactiveNativeSuccessorHasNoNewProductionCaller`, `TimedSaveSettingsTests` | |

**One consequence of F3.** An action is now answered as done a moment before the picture shows it. `PlayerAction.Shown` says when the picture has caught up. PR 2 should wait for it before it redraws the room.

**One limit of F1.** The lease of the session that started the dungeon ends. Code that opens the same save again while the dungeon runs would get a new one. Nothing does that, and the running dungeon would notice at its next save and stop. A4 must not open a save twice.

## 2. Recorded, not built now

**Required in activation PR 2, before activation**

| Finding | What must be delivered |
| --- | --- |
| F7 | The time the player was away is settled before `BeginLive` and on resume. Otherwise the first timed save erases it. If A4 starts the running dungeon, it is done there |
| F8 | Every player action goes through the running dungeon, or the other way gets the same retries and results |
| F9 | Closing after play has stopped finishes a waiting save and tries one more |
| F10 | The reset rules can remove a creation file that has no save and no receipt |
| F11 | Every refusal has player text in the language file, with one general message for unknown codes |

**The owner decides at the play test**

- F12. Adventurers freeze while an action is saved, then jump ahead.

**Before the five-floor work**

- F14. Measure and remove repeated checks in each save.

## 3. F15: the expedition record does not fit its limit

**Finding.** One record holds one party in the dungeon. In the worst case it is larger than its limit of 139,264 bytes. The limit is not changed and no test is added until the owner decides.

**Measured** in a throwaway copy of `cd32b804`: every party of long automatic play, sampled once per second. Sizes are the record's content without its small frame.

| Dungeon | Parties | Median of each party's largest size | Largest |
| --- | ---: | ---: | ---: |
| Typical, two basic rooms | 508 | 34,920 B (25%) | 45,922 B (33%) |
| Fullest two floors, storage at the cap | 145 | 90,207 B (65%) | **120,947 B (87%)** |
| Large second room, storage full of monsters | 120 | 99,193 B (71%) | **120,449 B (86%)** |

Step 10 measured 32% because it looked at one moment of a few saves, not at a party that has explored a whole floor.

**Where the bytes are.** Each party of up to five remembers every fine map cell it has seen, once for the party and once for each member, at 8 bytes a cell. It also remembers every place each member stood, at about 28 bytes. The largest floor that native commands build has 1,275 cells.

| Part | Reached in play | Largest possible |
| --- | ---: | ---: |
| Cells the party knows | 10,200 | 10,200 |
| Cells each of five members knows | 51,000 | 51,000 |
| Places where members stood | 21,000 (753 places) | about 160,000 (every place, every member) |
| Condition of up to 154 monsters | 34,300 | 34,300 |
| Movement, traps and bodies | 19,800 | 19,800 |
| Everything else in the largest record | 16,500 | 16,500 |
| **Total** | **about 153,000 (110%)** | **about 292,000 (210%)** |

The middle column adds the largest value of each part. No single run reached all of them together, but the fullest dungeon with monsters in storage comes close to it.

**What would happen.** Saves are refused while such a party is inside. After 30 seconds of unsaved play the dungeon stops with a message, and Retry does not help. No save is damaged.

**Options**

1. **Raise the limit to 320 KiB** (327,680 bytes). The middle total is 47% of it, which keeps the rule of at most half. Even the largest possible total fits, at 89%. It needs one configured value, the missing test and a short check. There is no format change. (In the last column a party would also remember about 5,700 places, slightly more than the 5,392 entries that reading a save allows. Play reached 753.)
2. **Store the cells as a bitmap.** That brings the largest possible record to roughly 75,000 bytes, and makes saves faster. It changes the byte format, so it needs new pinned values and a review.
3. **Both:** option 1 now, and option 2 with the next format version. One is needed before release anyway, to split the save by floor.

**Recommended: option 3.**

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

Sizes level off after about six minutes, when the history of ten runs is full. The memory is the Editor's managed memory with everything loaded. Memory outside it was not measured: the value the test prints for it is always 0.

**Saved every second for 800 seconds of play.** The document grows to 84 KB at second 160 and then stays between 82 and 84 KB. The records stay between 124 and 194 KB in the printed samples and reach 228 KB at most.
