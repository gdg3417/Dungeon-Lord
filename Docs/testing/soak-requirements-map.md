# Soak requirements map

This record supports the two-tier policy in the [qualification supervisor](qualification-supervisor.md#two-tier-regression-and-soak-qualification) and the dependency declarations in [`soak-dependencies.json`](soak-dependencies.json). It says what the native soak cases prove and which regular tests prove the same at small scale. Independent review decides applicability and soak membership.

*Rewritten 2026-12-22.* Saving at every event, the recorded inputs, their limit and the root threshold were removed by owner decision. The earlier version of this map covered them (commit `88d630ad`). [The removal record](../../docs/planning/native-root-format/Removed-Per-Event-Saving-2026-12-22.md) says what each earlier soak case proved and where it is proved now. Original campaign verdicts for PR #286 (`e28d119e`, `473620bd` and the superseded discoveries) are unchanged and stay as recorded.

## 1. Requirement sources

- The native registry, sections "Verified complete-state persistence root" and "Timed saves" ([registry](../planning/decisions/phase-8-fine-native-registry.md)).
- The [timed-save design](../../docs/planning/native-root-format/Timed-Save-Design-2026-12-22.md) and its independent check.
- The owner decision of 2026-12-21 on stored items.

Soak test names below are the PlayMode-visible names (`DungeonBuilder.M0.Tests.EditMode.H1F4RecoveryIntegrationTests.<Method>`). In the EditMode runner the same methods run as `DungeonBuilder.M0.EditorTools.Tests.H1F4RecoveryContract.<Method>`.

## 2. Requirement to proof

Soak cases are marked **S**, regular cases **R**. The production limits profile is used in every row.

| ID | Requirement | Proven by |
| --- | --- | --- |
| R1 | Saves stay bounded however long play lasts. Admission is never paused | **S** `H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded`: the document and all records stay under their limits for at least 800 seconds of play, saved every second |
| R2 | Every state an expedition can be in is saved and restored: collecting, combat, landed, maintenance, pending transfer, transfer due, waiting for vacancy | **S** `H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded` (each at least three times); **R** `H1FineNativeConcurrentColdReopenAndWaitingLanding` |
| R3 | A save opens as exactly the dungeon that was saved | **S** all three cases; **R** every native test that saves |
| R4 | Play that is saved and reopened equals play that was never saved, also with full run history | **S** the two cases that play on one thread; **R** `H1FineTimedSavesEveryTwoFiveOrTenSecondsGiveTheSameDungeon` |
| R5 | Size is bounded by content caps, not by refusal and retry | **S** `H1FineFullLayoutStorageAndRunHistoryAtTheirCapsSaveReopenAndContinueExactly`; **R** `H1FineFullLayoutWithStorageFilledToTheRecordCapSavesReopensAndContinuesExactly` and the two storage-only cases |
| R6 | Interruption at every step of a save | **R** `H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave`, `H1FineTimedSaveErrorAtEveryStepReportsWhatIsOnDiskAndTheNextSaveWorks` |
| R7 | The running dungeon, with its real threads and the production settings, keeps up with real time, never stops, and does not grow in memory or files | **S** `H1FineTheRunningDungeonPlaysFifteenMinutesOnItsThreadsAndLevelsOff`; **R** `H1FineThreadedPlayWithSavesAndActionsEqualsTheSamePlayOnOneThread` |

## 3. Coverage statements for review

- **No PlayMode-only behavior loses its only coverage.** The soak cases are removed from the PlayMode and regular selections by category and run unchanged in the EditMode runner. They call no player-only API. Independent review confirms this at each change of soak membership.
- **Long regular timeouts.** Four regular cases outside the native tests carry a timeout of 900,000 ms or more. They are listed with reasons in `reviewed_regular_long_timeouts` of `soak-dependencies.json`. Three of them (the 68-run profiles) are flagged for reclassification review.
- **Threads.** One soak case (R7, added after the code review) plays on the real threads in real time. The others play on one thread. The regular `H1FineThreadedPlayWithSavesAndActionsEqualsTheSamePlayOnOneThread` proves that threads change no result.
