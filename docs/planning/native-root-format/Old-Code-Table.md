# What happens to the old code

Date: 2026-12-25. Written in step 11 of activation PR 2. "Old" means the save writer, the clock and the visits of the current game (save version 23). "Native" means the new system.

**Done on 2026-12-27 (step 13):** the game no longer starts the old system. Rule 1 below is proven by `NothingReachesTheOldSaveOrTheOldClock` and `EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown`. The old start remains for its own tests, under product names with `B3B2 Smoke`, in the Editor and in development builds. It goes together with the old code, after the merge.

## The rule

1. **At the switch-over (step 13)** the old writer and the old clock lose every way in. An automatic test proves it: with the native system on, no action, no timer, no pause and no closing reaches them.
2. **An old save is recognised and refused, never opened for writing and never changed.** What the player is offered instead is decision D3.
3. **After the merge** a small pull request of its own deletes what nothing uses any more. It is not part of PR 2, because a deletion of this size would hide the real changes in the review.

"Used by native play" was found by searching the names of every type of a file in the 55 native files (about 21,500 lines). A file without such a use can still be needed by a shared file. So the last table is a list of candidates, not a list of files that may simply be deleted.

## Stays: native play uses it

| File | Lines | Used for |
| --- | --- | --- |
| `SaveService` (three parts) | 1,826 | Settings and rules. Every way to read, write or delete a save refuses in native play (`BeginNativePlay`) |
| `GameRoot.Foreground`, `GameRoot.Recovery` | 371 | Parts of the game object. Their old timers do not run in native play |
| `DetachedCanonicalSaveSession` | 852 | Copies of the state of a dungeon |
| `DetachedCompleteSaveContract` | 848 | Checks a complete save |
| `DetachedCanonicalSpatialMutation` | 733 | Building rules, shared |
| `DetachedCanonicalWriteAuthority` (two parts) and `LivingDungeonForeground` | 1,682 | Opens the native save, checks it, and calculates when the next party comes. **The old way of writing in the same files is not used** |
| `DetachedSpatialMigrationTransaction` | 1,509 | Only the small file interface in it is used |
| `DetachedSpatialMigrationPreparation` | 907 | Only the contract of the settings in it is used |
| `LivingDungeonScheduling`, `LivingDungeonContracts`, `LivingDungeonForegroundConfig`, `LivingDungeonOutcomeConsequences` | partly | Intervals, settings and results of a visit |
| `RunStartCapture`, `RunSimulationService`, `CombatC0Kernel`, `CombatC0QualificationConfig` | partly | Start values and rules of a fight |
| `TransactionalDungeonDraftCommit` | 114 | Reasons and messages of a draft |
| `TimeProvenance`, `SimulationClock`, `TimeService`, `RecoveryRuntimeInputs`, `RecoveryEpisode` | partly | Time |
| `NativeCanonicalSaveCreator`, `RawSavePayloadClassifier`, `SaveSpatialMigrationLimits`, `ExactCompleteSaveAtomicPersistence`, `WindowsSpatialMigrationFileSystem`, `SpatialMigrationContractPrimitives`, `SpatialMigrationRecoveryEvidenceProbe`, `Gd66MigrationReasonRegistry` | whole or partly | New saves, recognising an old one, limits, writing files, reasons |

## Stays only to recognise and refuse an old save

`SaveMigration`, `RawSavePayloadClassifier` and the reading half of `DetachedCompleteSaveContract`. They read the version of a save. They write nothing.

## Not used by native play: candidates for the later deletion

| Files | Lines | Needed today by | Proposal |
| --- | --- | --- | --- |
| The ten steps from an old save version to the next (`SchemaSevenToEightUpgrade` to `SchemaFifteenToSixteenUpgrade`, `SchemaSixteenRecoveryActivation`) | 667 | Only `DetachedSpatialSaveLoadCoordinator` | Delete together with it |
| `DetachedSpatialSaveLoadCoordinator` | 733 | Only `SaveService` | Delete |
| `RoomContentPositionMigrationProfiles` | 742 | Loading and two older steps | Delete |
| `SpatialMigrationDescriptor`, `SpatialMigrationJournalContracts`, `SpatialMigrationSidecarPaths`, `DetachedSpatialMigrationSidecarContracts` | 830 | The old change of a save | Delete after the file interface has moved out of `DetachedSpatialMigrationTransaction` |
| `DetachedWholeSaveCandidate`, `RecoveryContextIdentity`, `DetachedCanonicalProductionSemanticValidation` | 566 | Shared checks too | Check one by one |
| `LivingDungeonForegroundReconciliation`, `LivingDungeonLifetimeAssurance`, `DurableSettlementHistory`, `CanonicalTimeTransition`, `RecoveryEntryObservation`, `ActivePlaySaveScheduler` | 454 | The old clock and the old end of a visit | Delete |
| `CombatC0Config`, `CombatC0Evidence`, `CombatC0ExecutionState`, `CombatC0Geometry`, `CombatStartCapture`, `RunExecution` (two parts) | 1,135 | Fights of the current game, and the rules of mana from fights, which native play shares | Check one by one. The result types stay |
| `LegacyNarrowHallRepair` | 264 | Only `SaveService` | Delete. It repairs a fault of old saves |

About 5,400 lines are candidates.

## Tests

[Test-Migration-Table.md](Test-Migration-Table.md) says for every test file what happens to it. Tests of deleted code go in the same later pull request, never before.
