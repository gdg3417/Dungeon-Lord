# What happens to the old code

Written in step 11 of activation PR 2 (2026-12-25). "Old" means the save writer, the clock and the visits of the game before PR #291 (save version 23). "Native" means the new system.

## Done: the old code is deleted (2026-12-27)

After the merge of PR #291 the owner ordered: delete what nothing uses any more, together with its tests. Nothing may change for a player. What is still needed or unclear stays and is listed.

| | Lines less |
| --- | --- |
| Code of the game | 8,431 |
| Editor tools | 239 |
| Data | 870 |
| Tests | 37,288 (1,098 test methods, [list](Test-Migration-Table.md#deleted-with-the-old-code-2026-12-27)) |

**How it was found:** a tool compiled the game as a release, as a preview and for the Editor, and looked for code that nothing calls, again and again until it found nothing more. Every place that it cut by itself was compiled again. Tests count as users, except those that only test the old game.

### Gone

- The start of the old game, also in the Editor and in development builds. Every way to start the game starts the native dungeon now
- The upgrades of old saves (versions 7 to 16, `Schema...Upgrade`), the change of a save with its journal, and the data and code that found positions for it (`RoomContentPositionMigrationProfiles`)
- The repair of an old narrow hall (`LegacyNarrowHallRepair`) with its button
- The test programs and speed tools of the old game (`GameRoot.ForegroundSmoke`, `GameRoot.ForegroundProfile`, `GameRoot.TwoFloorQualification`, `H2PlayerQualification`, `CombatCheckpointDevelopmentSmoke`, `CombatC0B1GoldenCapture`)
- About 700 single functions and values in files that stay

### Stays, and why

| What | Lines | Why it stays |
| --- | --- | --- |
| The old save writer (`DetachedCanonicalWriteAuthority`) and what it needs (`DetachedCanonicalSaveSession`, `DetachedCompleteSaveContract`, `ExactCompleteSaveAtomicPersistence`) | about 2,700 | The native dungeon uses the reading and checking in the same files. The writing is used only by about 640 tests of rules that both systems share (prices, storage, floors, research). In the game every way to it is locked |
| The old loader (`DetachedSpatialSaveLoadCoordinator`), from 733 to 299 lines | 299 | About 154 tests of shared rules open their dungeon with it. It still raises versions 19 to 22, only for these tests |
| The old dungeon clock: `LivingDungeonForeground`, `LivingDungeonForegroundReconciliation`, `LivingDungeonLifetimeAssurance`, `DurableSettlementHistory`, `CanonicalTimeTransition`, `RecoveryEntryObservation`, parts of `TimeService`, `PumpForeground` and `PumpCanonicalRecovery` | about 1,300 | `LivingDungeonForeground` also calculates when the next party comes, and native play uses that. The rest hangs together with it and with the old writer |
| Old visits and fights on tiles (`RunSimulationService`, `CombatC0...`, `RunExecution`) | partly | Native play shares the start values, the rules of a fight, mana, loot and Heat. Tests of these rules run whole old visits |
| The detailed replay on the screen (`ProductionDungeonReplay`, `DungeonRunReplay`, `DungeonCombatReplay`, `DungeonFloorWorldReplay`) and other branches of the present screens for the old game (66 places ask "is this native?") | about 1,500 | A player never sees them. They are woven into the present screens, and the owner replaces these screens soon. Cutting them now would be risk and work for code that goes anyway. **Goes with the new screen** |
| `ForegroundQualificationMetrics` | 150 | Measuring points in shared files |
| `LootConfigValidator`, `ManaSystem`, `FineRegrouping`, `FineNavigation` | small | Only tests use them. They were not on the list, so they are only named here |
| `SaveMigration`, `RawSavePayloadClassifier` | partly | Recognise an old save, so that it is refused and never changed |
| Texts `save.migration.spatial.gd66.repair...` in the text table, and Python tools that name deleted tests | small | Harmless. The tools check old evidence, and changing the text table would change the packed game data |

**What it means:** the rest of the old writer can go when the tests of the shared rules build their dungeon with the native system. That is a piece of work of its own (about 640 tests) and brings nothing for a player. It is best done file by file, whenever a milestone changes these rules anyway.

---

The text below is the table as it was before the deletion.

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
