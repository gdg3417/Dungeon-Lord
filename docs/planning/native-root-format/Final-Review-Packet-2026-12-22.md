# Final review packet: Phase 8 native activation PR 1

For the last independent review before the owner decides on the merge. [PR #290](https://github.com/gdg3417/Dungeon-Lord/pull/290) stays a draft until then. Everything needed is in the repository.

## 1. What to review

| | |
| --- | --- |
| Base | `5f26b1a443cc087414a2132007896cb4caeaaf73`, still the head of `main` |
| Code head | `a0df25f8ceeb6c317988a7ef3bfc1d2bdf312133`, already checked by the reviewer |
| Commit of the final tests | `d15bd1bc22119021b4ad44ee008e180674cf43a4` |
| After the code head | Documents only. `Assets`, `Packages` and `ProjectSettings` are identical in the code head, the tested commit and every later commit |
| Size at the code head | 156 files. Game code without the generated file: 48 files, 4,641 lines added, 2,162 removed |

**What the PR does.** It adds the native save format, timed saves and the running dungeon. All of it is inactive and not connected to the game. Players stay on schema 23.

**Already reviewed.** `fcf48a9f` with the [first packet](Review-Packet-2026-12-22.md), `d0e68d1a`, and `a0df25f8`. No code changed after that. New since then: the owner's decision on the scope of the two PRs, the test results, and this packet.

## 2. Final test results

Unity 6000.3.2f1, one Windows PC, 2026-12-22, all on `d15bd1bc`. By the owner's decision the full suite replaces the separate impacted stage.

| Run | Result | Time |
| --- | --- | --- |
| Compile and discovery | Passed. 3,208 EditMode and 4,660 PlayMode tests found, three of each are soak tests | 2 min |
| Full regular suite, EditMode | 3,203 passed, **1 failed**, 1 expected skip | 1 h 39 min |
| The failed test, run again alone, nothing changed | 1 of 1 passed | 2 min |
| Full regular suite, PlayMode | 4,647 passed, 10 expected skips | 43 min |
| Soak tier, EditMode | 3 of 3 passed | 31 min |
| Windows file test, in a Windows player | 1 of 1 passed | 3 min |

Every regular test therefore has a pass on this commit, except the expected skips. One of the ten PlayMode skips is the Windows file test, which ran in the player instead.

### The one failure

- **Test:** `ProductionSpatialContentRecoveryTests.JournaledInterruptions_RecoverTheExactDeterministicCompleteSet`, the case `AfterJournalFlush`.
- **What happened:** its first step, publishing a fresh set of content files into a Windows temp folder, reported no success. The test stopped there, before the part it is meant to test.
- **Likely cause, not proved:** Windows briefly blocked a file. The folder is deleted and made again for every test. The test does not record the error, so the cause cannot be shown.
- **Why it is not linked to this PR:** the publishing tool, its test and the content it reads are identical to `main`. No test of the running dungeon had started. The test passed in all nine earlier runs on record.
- **Why only this test ran again:** nothing changed, so the other passes still apply. The failed campaign keeps its result.

### The soak tests

| Test | Result |
| --- | --- |
| 15 minutes of the running dungeon on its real threads | Played all 900 seconds without a stop. 159 automatic saves, 36 player actions, the slowest 401 ms. Files and save size level off after about six minutes. Managed memory 733 MB at the start and 732 MB at the end; memory outside it stays at 1,224 MB |
| 800 seconds of play, saved every second | The document stays at or under 84,564 bytes, all records together at or under 228,237 bytes |
| Full layout, storage and run history at their caps | Saves, reopens and continues exactly. Every record is at most 34% of its limit |

The largest expedition record was 49,001 bytes in the first test and 45,966 bytes in the second, 15% of the limit. Both require less than half.

### Ten slowest regular tests

| Seconds | Mode | Test |
| ---: | --- | --- |
| 1,804 | EditMode | `LivingDungeonTwoFloorEditorProductionProfile` |
| 388 | EditMode | `LivingDungeonSingleFloorEditorProductionProfile` |
| 250 | EditMode | `ForegroundPerformanceSustainedProduction68Runs` |
| 189 | EditMode | `AutomaticProductionPartyCanChooseASurvivingFloorOneExitWithTwoCapturedFloors` |
| 189 | PlayMode | The same test |
| 118 | EditMode | `SyntheticTaggedFloorScaleRetainsEngineOrderingAndReconstruction(100,5)` |
| 117 | PlayMode | The same test |
| 93 | EditMode | `LivingDungeonTwoFloorFocusedFourRuns` |
| 87 | PlayMode | `PhaseThreeLifecycle_EmitExactCompleteSaveMeasurements` |
| 87 | EditMode | `H1FineTimedSavesEveryTwoFiveOrTenSecondsGiveTheSameDungeon("full",90)` |

**Unit, SIT, UAT.** Unit and SIT are covered above. UAT does not apply: nothing a player can reach uses the native path. It belongs to PR 2.

## 3. Points for the reviewer

1. **The failure above.** Is one passing rerun enough for this test?
2. **Soak membership.** Three cases in `Docs/testing/soak-dependencies.json`. The full-layout case took 307 seconds this time, close to the 300-second rule.
3. **The points of the [first packet](Review-Packet-2026-12-22.md), section 4,** if any is still open. They include deviations D-1 to D-3 and the four manifest fields.
4. **The scope decision.** [Section 11 of the checklist](Requirement-Checklist.md#11-required-in-activation-pr-2-before-activation) lists what PR 2 must deliver before activation. Is anything missing?

## 4. What this PR does not prove

- Real game screens, pause and quit, and time away with the native system. Nothing connects them yet.
- That a Windows build writes the same save bytes as the Editor.
- Play speed after the review fixes. The [early measurement](Timed-Save-Early-Measurement-2026-12-22.md) met every target on `88d630ad`, before them.
- Five floors, phones, IL2CPP and low-end PCs.

All of these are in PR 2 or later. None affects players now, because the native path is inactive.

## 5. Known release blockers

- The save is not split by floor yet. That needs one more format version.
- A game update or balance change would stop existing native saves from opening.

## 6. Follow-ups outside this PR

- The failed test should record why publishing did not succeed.
- Follow-ups for the testing tools, kept in the private working record: they concern test selection by name, clean-up after a failed run, and campaigns that end with their session.

## 7. What is left before the merge

1. This final review.
2. The owner's approval to mark the PR ready, and the owner's merge.
3. The clean-up of this PR's leftovers. The list is with the owner for approval.
