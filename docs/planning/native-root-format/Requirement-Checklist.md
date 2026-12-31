# Requirement checklist

Every required item and test from [revision 2](Root-Format-Design-Revision-2-2026-12-18.md), [revision 3](Root-Format-Design-Revision-3-2026-12-18.md), the [independent review](Root-Format-Design-Review-2026-12-18.md), the [check of revision 2](Root-Format-Design-Revision-2-Check-2026-12-18.md) and the owner decisions, with the code and test that satisfies it. Started 2026-12-21 because steps 4 and 5 had been reported complete with required items missing.

**Status values.** *Done*: implemented, and the named test covers it. *Pending*: due in a later step of this PR. *Deferred*: assigned to a later slice or PR by the approved design. A test counts as passed only where the pull request's results table lists its commit.

**Paths.** Code is in `Assets/_Project/Scripts/Gameplay/DungeonSpatial/`, tests in `Assets/_Project/Tests/EditMode/`, tools in `Tools/Presentation/`. Test classes are shortened:

| Short | File |
| --- | --- |
| Codec | `FineCodecTests.cs` |
| Runtime | `FineRuntimeCodecTests.cs` |
| Records | `FineRootRecordsTests.cs` |
| Store | `FineRecordStoreTests.cs` (in-memory file system) |
| Windows | `FineRecordStoreTests.cs`, class `FineRecordStoreWindowsTests` (real file system) |
| Set | `H1F4RecoveryIntegrationTests.FolderSet.cs` (real native saves) |
| H1 | the other `H1F4RecoveryIntegrationTests*.cs` files (real native saves) |
| Timed | `H1F4RecoveryIntegrationTests.TimedSaves.cs` (real native saves) |
| Tool | `test_fine_folder_set.py`, `test_development_storage.py` |

Saving at every event was removed on 2026-12-22. The tests named here are the current ones. [The removal record](Removed-Per-Event-Saving-2026-12-22.md) maps every earlier test to them.

## 1. Summary

Sections 2 to 7 list 98 items: 95 done, 1 pending, 2 deferred, none missing.

- **Pending.** The final independent review. The [final packet](Final-Review-Packet-2026-12-22.md) is ready.
- **Timed saves.** Section 10 lists their items separately, with their own status.
- **Deferred.** The codec check inside a Windows player (A5) and the supervisor's evidence copy. Both are in activation PR 2.
- **Scope, owner decision 2026-12-22.** Connecting the game (A4) and measuring it in a Windows build (A5) moved from this PR to activation PR 2. Section 11 lists what PR 2 must deliver before activation.
- **Done here, with a later part.** Splitting continuity and apparatus by floor (P2), the shared evidence probe and the wiring of the deletion (both activation PR 2).
- **Missing until 2026-12-21.** The rows that say "added 2026-12-21", "extended 2026-12-21" or "corrected 2026-12-21" were missing or incomplete when steps 4 and 5 were first reported complete. They are in `c4bc70f1`, `f4d21321` and the commit that adds this file.
- **How it was checked.** A script confirmed that every test and file named here exists. Whether each test really covers its requirement is the implementer's own reading, for the independent review to confirm.

## 2. Owner decisions

| Item | Source | Status | Code | Test or evidence |
| --- | --- | --- | --- | --- |
| Split the root now; segment the save primary before public release | Review decision 2 | Done; the later split is deferred to P2 | `FineRootRecords.cs`, `FinePrimarySegments.cs` | Registry, "Before public release" |
| Record store beside the save | Review decision 3 | Done | `FineRecordStore.cs` | Store and Set tests below |
| Active document stays at 1,376,846 bytes | Review decision 5 | Done | Unchanged `save_spatial_migration_limits.json` | H1 `H1FineLongPlaySavedEverySecondCarriesEveryExpeditionStateAndStaysBounded` (soak, passed on `d15bd1bc`) |
| Approved record, count, closure and file limits | Revision 2 decision 2 | Done | `fine_store_limits.json`, `FineStoreLimits.cs` | Codec `ProductionStoreLimitsLoadWithTheApprovedValues`, `StoreLimitsRefuseDeviations` |
| Stop if a record kind measures above half its limit | Revision 2 decision 2 | Done. Limits raised for stored items by owner decisions of 2026-12-21 and, for `primary`, 2026-12-22 | `fine_store_limits.json` | `FineRootLimitDerivationTests`; Stored cases (section 8); [derivation](List-Counts-And-Stored-Items-2026-12-21.md#6-derivation) |
| Folder-set wording in the retention decision and operations document | Review decision 6 | Done | Both documents | |
| Storage tooling change inside this PR, after PR #289 | Review decision 6 | Done | `development_storage.py` | Section 7 |
| An unopenable save cannot be deleted | Revision 2 decision 3 | Done | `DeleteFineFolderSet` in `DetachedCanonicalWriteAuthority.cs` | Set `H1FineFolderSetDeletionRequiresAValidSetAndTheLockAndResumesAtEveryCrashPoint` |
| Continuity and apparatus stay global, with reasons | Revision 3 decision, option B | Done | `FinePrimarySegments.DeclaredGlobal` | Set `H1FineRootKeepsOnlyDeclaredFloorListsGlobalAndCaptureRefusesAThirdFloor` |
| `fineRoomPlacements` ordered by floor, then assignment (schema 24 only) | Revision 3 decision, option R | Done | `FinePrimarySegments.Members` | Records `PrimarySegmentationRefusesFloorsOutOfEachMembersOrder` |
| Structure ids start with their floor's id | Revision 3 decision | Done | `StructuralInvestment.NativeFloorPrefixRefusal` | Records `StructuralInvestmentIdsMustStartWithTheirOwnFloorsId` |
| Two floors in both activation PRs | 2026-12-18 decision | Done | `NativeFloorCapacity` | Records `ARootManifestWithMoreThanTwoFloorsIsRefusedAndTwoAreRead` |
| Independent review of the implemented code | Decisions 1 and 4 | Done for the code: `fcf48a9f`, `d0e68d1a` and `a0df25f8`. The [final packet](Final-Review-Packet-2026-12-22.md) waits for the final review | | |

## 3. Codec

| Item | Source | Status | Code | Test or evidence |
| --- | --- | --- | --- | --- |
| Frame layout, strict header, codec version | Rev 2, 4.1 | Done | `FineCodec.cs` | Codec `GoldenFrameMatchesTheIndependentEncodingAndRoundTrips`, `HeaderMismatchesAreRefused` |
| Reference table equals the payload's references | Rev 2, 4.1 | Done | `FineCodecReader` | Codec `TheReferenceTableMustEqualThePayloadReferences` |
| Rule 1, aliasing | Rev 2, 4.2 | Done, with approved deviations D-1 and D-2 (see the pull request) | `FineCodecCapture` | Runtime `CaptureRefusesWhatTheCodecCannotRestoreExactly`; Records `OnlyAZeroLengthArrayMayBeSharedInACapture`, `ASharedEmptyArrayRestoresToTheSameEncodingAndASharedNonEmptyArrayIsRefused`, `ASharedObjectAcrossTheRecordsOfOneRuntimeIsRefused`, `LatestOutcomeThatIsTheLastHistoryEntryIsReconnectedAndAnyOtherIsWrittenInFull` |
| Rule 2, no normalization on decode | Rev 2, 4.2 | Done | `CheckCanonicalCorridor` | Runtime `CaptureRefusesWhatTheCodecCannotRestoreExactly` |
| Rule 3, exact types, no polymorphic positions | Rev 2, 4.2 | Done | `FineCodecCapture`, `FineCodecGenerator.cs` | Same test; the generator throws |
| Rule 4, enums and flags | Rev 2, 4.2 | Done | `FineCodecWriter.Enum`, `Flags` | Codec `PrimitiveDomainsAreStrict` |
| Rule 5, invalid strings refused; every string field records its source | Rev 2, 4.2 | Done | `FineCodecGenerator.StringSource` | Codec `CaptureRefusesValuesTheCodecCannotCarryExactly` |
| Rule 6, a bound for every collection field, checked before allocation | Rev 2, 4.2 | Done, with approved deviation D-3 (section 9) | `fine_codec_schema_v1.json`, `FineCodecBounds` | Runtime `ReaderBoundsAreEnforcedBeforeAllocation`; Set `H1FineAListOverTheConfiguredLimitIsRefusedAndRaisingTheLimitKeepsTheFormat` |
| Rule 7, the codec's own string length prefix | Rev 2, 4.2 | Done | `FineCodec.cs` | Codec `StringsUseTheCodecsOwnFourBytePrefixIncludingTheKind` |
| Dictionary and set keys strictly ascending | Rev 2, 4.2 | Done | `FineCodecReader.RequireAscending` | Codec `KeysMustBeOrdinalStrictlyAscending` |
| Schema table, generator, no drift | Rev 2, 4 | Done | `FineCodecGenerator.cs` | Runtime `GeneratedOutputsMatchTheGenerator` |
| Every runtime field encoded, declared absent or justified | Rev 2, 13.1 | Done | `FineExactRuntime.cs` | H1 `EveryRuntimeFieldIsSerializedCarriedOrJustified` |
| Rewards and `NativeExecutionIdentity` in the codec | Rev 2, 4.3 | Done | `FineRuntimeCodec.Rewards` | Runtime `RewardsRoundTripExactlyAndRefuseAnythingElse` |
| Forks through the codec; a root is captured from the causal coordinator, never from a fork (D8) | Rev 2, 12.1 | Done | `CopyRuntime`, `RecordExactRuntime` | H1 `NestedNullsAreRestoredExactlyByTheRootAndByEveryFork`, `ImportDropsHostOnlyMembersAndACoordinatorForkRefusesThem` |
| `FineExactRuntime` table retired, `Difference` kept (D9) | Rev 2, 4.5 | Done | `FineExactRuntime.cs` | H1 `OccupiedRootRuntimeRecordIsBitExactWhereTheCodecIsNot` |
| `link.xml` preserves the 54 runtime types | Rev 2, 4.5 | Done | `Assets/_Project/link.xml` | Runtime `GeneratedOutputsMatchTheGenerator` |
| Codec check inside a Windows player | Rev 2, 4.5 and 13.2 item 10 | Deferred to A5, in activation PR 2. It gates activation, not this PR's merge | | |

## 4. Root, records and segmentation

| Item | Source | Status | Code | Test or evidence |
| --- | --- | --- | --- | --- |
| Eleven record kinds | Rev 2, 4.4 | Done | `FineRecordKind` | Records `MainRootRecordsReassembleThePrimaryTheRuntimeAndTheCounters`, `AdmissionBasisSplitsIntoPagedRecordsAndReadsBackExactly`; Tool `test_format_constants_match_the_game` |
| Manifest fields and references | Rev 2, 6 | Done | `CaptureOccupiedRoot`, `ReadRootManifest` | H1 `H1FineForgedSavesOfConcurrentPartiesAreRefused` (each field corrupted once) |
| No page list in the manifest; primary and runtime reference the same pages | Rev 2, 6 | Done | `FineRootRecords.ReadMain` | Same test |
| Floor count from the page entries; two-floor capacity at capture and restore | Rev 2, 6; addendum | Done. Corrected 2026-12-21: floors without counters were not counted | `NativeFloorCapacity` | Records `ARootManifestWithMoreThanTwoFloorsIsRefusedAndTwoAreRead`; Set `H1FineRootKeepsOnlyDeclaredFloorListsGlobalAndCaptureRefusesAThirdFloor` |
| Primary stored as canonical bytes and reassembled byte for byte | Rev 2, 5.1 and 5.2 | Done | `FinePrimarySegments.cs` | Records `PrimarySegmentsReassembleExactlyAndHoldOneRunPerFloor` |
| Partition test on real two-floor captures | Rev 2, 5.3 | Done | Capture proves every split | Set `H1FineRootKeepsOnlyDeclaredFloorListsGlobalAndCaptureRefusesAThirdFloor` |
| Partition test on a synthetic five-floor state | Rev 2, 5.3 | Done 2026-12-21 | Capture proves the split | `H1FineFiveSyntheticFullFloorsSplitExactlyAndFitEveryRecordLimit` |
| Floor-key test for the primary | Rev 2, 5.3 | Done, added 2026-12-21 | `FinePrimarySegments.DeclaredGlobal` | Same Set test |
| Floor-key test for the runtime (C8) | Rev 3, 7.2 | Done, added 2026-12-21 | `FineRuntimeCodec.DeclaredGlobal` | Records `EveryFloorKeyedRuntimeListIsSplitByFloorOrDeclaredGlobal` |
| Floor order declared per member | Rev 3, 7.2 | Done. The declarations are tables in code, not columns of the JSON schema file | `FinePrimarySegments.Members` | Records `PrimaryReassemblesExactlyWhenFloorIndexOrderDiffersFromFloorIdOrder` |
| Page entries carry the floor's id and index | Rev 3, 7.2 | Done | `FineRootRecords.Pages` | Records `AdmissionBasisSplitsIntoPagedRecordsAndReadsBackExactly` |
| `StoreReferences` present, empty and a cleanup root | Rev 2, 5.4 | Done, added 2026-12-21 | `FineNativeBootstrap.StoreReferences` | Set `H1FineStoreReferencesIsPresentAndEmptyAndAnythingElseIsRefused` |
| Restoration checks, second independent decode, strict re-capture | Rev 2, 7.8 | Done | `RestoreOccupiedRoot` | H1 `H1FineForgedSavesOfConcurrentPartiesAreRefused` |
| Unknown kinds and versions refused; v1 refused without migration | Rev 2, 7.9 | Done | `ReadSegmentRoot` | Same test; Records `UnknownKindsVersionsAndMissingRecordsAreRefused`; H1 `H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom` (`fine.root.empty.v1` accepted) |
| Record over its limit refused with `fine.store.record_limit` | Rev 2, 9.2 | Done, added 2026-12-21 | `FineRootRecords.Body` | Set `H1FineASaveOverARecordLimitIsRefusedAndPlayContinues` |
| Counts checked against the configured caps | Rev 3, 6.2 | Done, added 2026-12-21 | `CaptureOccupiedRoot` | Set `H1FineRootKeepsOnlyDeclaredFloorListsGlobalAndCaptureRefusesAThirdFloor` |
| Source cap named for continuity and apparatus | Rev 3, 6.3 | Done | Validation cap of 165 records, unchanged | Measured: 222 B per monster and 106 B per trap (96 B was assumed) |

## 5. Store, publication, recovery and deletion

| Item | Source | Status | Code | Test or evidence |
| --- | --- | --- | --- | --- |
| Six authority conditions | Rev 2, 7.1 | Done | Registry, "Native root format v2" | The tests in this section |
| Publication order | Rev 3, 3.1, replaced by the timed-save design, 3.2 | Done | `FineTimedSaveWriter.cs` | Store `ASaveWritesEachRecordOnceUnderItsDigestAndRewritesOnlyChangedRecords`; section 10 |
| Durability probe before any write | Rev 2, 7.7 | Done. Checked when the writer is created | `TimedSaveWriter` | Store `AFileSystemWithoutTheStoreDurabilityModelIsRefusedBeforeWriting` |
| Head check before writing; exact cleanup (C1) | Rev 3, 3.1 | Done. Cleanup runs after the save | `TimedSaveWriter` | Store `AStaleHeadOrAReleasedLockLeavesTheStoreUntouched`, `CleanupDeletesOnlyExactTemporaryNamesAndUnusedDigestFiles` |
| Capacity check before any write | Rev 3, 3.1 | Done | Same | Store `AStoreOverItsFileLimitWritesAndDeletesNothing` |
| Cleanup never undoes a commit | Rev 2, 7.3 | Done | Same | Store `AFailedCleanupNeverUndoesAFinishedSaveAndTheNextSaveTriesAgain` |
| Temporary name, move, damaged record | Rev 2, 7.4; timed-save design, 3.2 (M3) | Done. A damaged record is replaced from memory, and quarantine was removed | `TimedSaveWriter` | Timed `H1FineTimedSaveReplacesADamagedRecordFromMemory` |
| Crash table, every stage cold-opened | Rev 3, 3.2 | Done | | Timed `H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave` |
| Every on-disk validation resolves records from disk (F5, C2) | Rev 3, 4 | Done | `FineNativeBootstrap.DiskClosure` | Set `H1FineASaveWhoseNewRecordCannotBeReadBackFailsAndKeepsTheOldSave`, `H1FineFolderSetCopyOpensExactlyAndAMixedSetIsRefused` |
| Session lock | Rev 3, 3.4 | Done | `FineStoreSession` | Set `H1FineStoreSessionLockGuardsOpenCreationAndEverySave`; Windows `SessionLockIsExclusiveAcrossHandlesAndReleasedOnDispose` |
| Records without their document are unresolved evidence | Rev 2, 7.6 | Done on the native paths. The shared probe is deferred to activation PR 2 (owner decision 2026-12-21) | `FineStoreEvidence` | Set `H1FineStoreEvidenceAndTheDeletionTombstoneRefuseOpenAndCreationPreservingEveryByte` |
| Deletion rules, order and resume (C3) | Rev 3, 5.1 | Done, inactive. Wiring to the game is deferred to activation PR 2 | `DeleteFineFolderSet` | Set `H1FineFolderSetDeletionRequiresAValidSetAndTheLockAndResumesAtEveryCrashPoint` |
| Contained directory operations | Rev 3, 5.2 | Done | `WindowsSpatialMigrationFileSystem.cs` | Windows `StoreDirectoryIsCreatedContainedAndDeletedOnlyWhenEmpty` |
| Residual power-loss risk recorded | Rev 2, 7.7 | Done | Registry, "Durability" | |
| P2 must amend condition 3 and the cleanup rule (C7) | Rev 3, 7.3 | Done as a recorded requirement for P2 | Registry, "Before public release" | |
| Boundary duration measured (C10) | Rev 3, 8 | Done, and replaced by the timed-save measurement | | [Step 10](Step-10-Measurements-2026-12-21.md), [timed saves](Timed-Save-Early-Measurement-2026-12-22.md) |

## 6. Required test lists

| Test | Source | Status | Test |
| --- | --- | --- | --- |
| Golden vectors: nulls, empty, -0.0, subnormals, decimal scale, non-BMP text | Rev 2, 13.1 | Done | Codec `GoldenFrameMatchesTheIndependentEncodingAndRoundTrips`; Runtime `RuntimeRoundTripIsExactAndReencodesIdentically`, `OutcomeRoundTripIsExactAndReencodesIdentically` |
| Strict refusals: trailing bytes, truncation, bad values | Rev 2, 13.1 | Done | Codec `EveryTruncationAndAnyTrailingByteIsRefused`, `PrimitiveDomainsAreStrict`; Runtime `EveryPayloadTruncationIsRefused` |
| Store refusals; unknown files ignored | Rev 2, 13.1 | Done | Store `DiskResolverRefusesMissingTruncatedWrongHashWrongKindAndOversizedRecords`, `CleanupDeletesOnlyExactTemporaryNamesAndUnusedDigestFiles` |
| Write set: an unchanged floor is not rewritten | Rev 2, 13.1 | Done | Store `ASaveWritesEachRecordOnceUnderItsDigestAndRewritesOnlyChangedRecords` |
| Write set: a finished expedition is not rewritten | Rev 2, 13.1 | Done, added 2026-12-21 | Set `H1FineHistoryAndFinishedExpeditionsAreStoredOnceAndTheCanonicalTextIsPinned` |
| History stored once and shared | Rev 2, 13.1 | Done, added 2026-12-21 | Same |
| Engine pin on the canonical text (D7) | Rev 2, 13.1 | Done, added 2026-12-21 | Same |
| Five-floor adverse guard against every limit | Rev 2, 13.1 | Done 2026-12-21 | `H1FineFiveSyntheticFullFloorsSplitExactlyAndFitEveryRecordLimit` |
| Synthetic 500-floor test | Rev 2, 9.6 | Done 2026-12-21. The difference is 1,680 B of page references, not the estimated 1 KiB | `H1FineOneChangedFloorWritesTheSameRecordsAtFiveHundredFloors` |
| Both inactive-successor guards | Rev 2, 13.1 | Done. One count rose from 1 to 2 for the inactive deletion, for the code review. On 2026-12-22 counts were lowered for removed code, and every way to start the running dungeon was pinned | H1 `ProductionAuthorityCannotReachTheInactiveNativeSuccessor`; `ProductionSpatialContentLoadingTests` `InactiveNativeSuccessorHasNoNewProductionCaller` |
| 13.2 item 1: cleanup against a root in flight | Rev 2; review 5.12 | Done | H1 `H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom`; Store `AStaleHeadOrAReleasedLockLeavesTheStoreUntouched` |
| 13.2 item 2: crash during a record write, then a retry | Same | Done | Store `AFailedSaveLeavesTemporaryFilesAndTheSameSaveSucceedsAgain` |
| 13.2 item 3: missing document with records | Same | Done | Set `H1FineStoreEvidenceAndTheDeletionTombstoneRefuseOpenAndCreationPreservingEveryByte` |
| 13.2 item 4: missing, truncated or altered record on a real save | Same | Done, extended 2026-12-21 | Set `H1FineFolderSetCopyOpensExactlyAndAMixedSetIsRefused` |
| 13.2 item 5: apparatus and continuity altered | Same | Done, added 2026-12-21 (every record kind the manifest references) | H1 `H1FineForgedSavesOfConcurrentPartiesAreRefused` |
| 13.2 item 6: segmentation, partition and floor keys | Same | Done | Section 4 |
| 13.2 item 7: junction, uppercase and near-digest names | Same | Done, junction added 2026-12-21 | Windows `AStoreDirectoryThatIsAJunctionIsRefusedAndItsTargetIsUntouched`; Store `StoreNamesAreRecognisedExactly` |
| 13.2 item 8: over a limit at capture | Same | Done, added 2026-12-21 | Set `H1FineASaveOverARecordLimitIsRefusedAndPlayContinues`; Store `ClosureIsDeterministicAndRefusesBeyondItsBoundsOrUnderTwoKinds` |
| 13.2 item 9: real Windows file system | Same | Done | The Windows class |
| 13.2 item 11: codec rules | Same | Done | Section 3 |
| Rev 3 items 1 to 4: stale temporary files, orphans, stale candidate, readback | Rev 3, 10 | Done | Store `AFailedSaveLeavesTemporaryFilesAndTheSameSaveSucceedsAgain`, `AStoreOverItsFileLimitWritesAndDeletesNothing`, `AStaleHeadOrAReleasedLockLeavesTheStoreUntouched`; Set `H1FineASaveWhoseNewRecordCannotBeReadBackFailsAndKeepsTheOldSave` |
| Rev 3 items 5 to 8: deletion, lock, directory operations | Rev 3, 10 | Done | Section 5 |
| Rev 3 item 9: quarantine tool | Rev 3, 10 | Superseded 2026-12-22: nothing is quarantined, so the tool command was removed | |
| Rev 3 item 12: receipt that does not pin the document | Rev 3, 10 | Done | Tool `test_a_document_without_a_receipt_that_pins_it_is_refused` |
| Soak manifest identifiers | Rev 2, 13.4 | Done | `check_soak_manifest.py` |
| Fresh soak tier | Rev 2, 13.4 | Done on `d15bd1bc`, 3 of 3 passed | [Final packet](Final-Review-Packet-2026-12-22.md) |

## 7. Folder set, tools and documents

| Item | Source | Status | Where | Test |
| --- | --- | --- | --- | --- |
| Definition | Rev 2, 10.1 | Done | Registry, "Folder set" | |
| Copy rule | Rev 2, 10.2 | Done, stricter. The allowance to copy while the game runs is not documented, because such a copy can be refused | UAT document | Set `H1FineFolderSetCopyOpensExactlyAndAMixedSetIsRefused` |
| Identity and offline verifier | Rev 2, 10.3 and 10.4; Rev 3, 9 | Done | `fine_folder_set.py` | Tool class `FolderSetTests` |
| Quarantine clearing | Rev 3, 5.3 | Superseded 2026-12-22, as above | | |
| Storage tool: protected owner set, one retirement unit, folder-set dependency | Rev 2, 10.5 | Done | `development_storage.py` | Tool `test_native_save_retires_only_as_its_whole_folder_set`, `test_incomplete_native_set_blocks_its_target`, `test_owner_save_folder_set_is_always_protected`, `test_native_dependency_is_pinned_by_its_folder_set_identity` |
| UAT rules for native saves | Rev 2, 10.5 | Done | UAT document | |
| Supervisor evidence copies the whole set | Rev 2, 10.5 | Done in activation PR 2, step 6. The supervisor checks every native save in its evidence as a whole set, and `fine_folder_set.py copy` copies a set and checks it before and after | `fine_folder_set.py`, `qualification_supervisor.py` | Tool classes `FolderSetTests`, `NativeSaveEvidenceTests` |
| Other scripts that name the save | Rev 2, 10.5 | Done. None copies or reads a native save | | |
| Registry and decision log | Rev 2, 12.2 | Done | Both documents | |

## 8. Step 10 and the stored-items decision (2026-12-21)

Results: [Step-10-Measurements-2026-12-21.md](Step-10-Measurements-2026-12-21.md). Tests are in `H1F4RecoveryIntegrationTests.StoredItems.cs` and `H1F4RecoveryIntegrationTests.SyntheticFloors.cs`.

| Owner condition | Status | Test or evidence |
| --- | --- | --- |
| Native list limit 256 and larger `primary`, `primary-floor` and `continuity` limits; schema 23 unchanged | Done | `ProductionStoreLimitsLoadWithTheApprovedValues`, `SaveSpatialMigrationLimitsTests` |
| Every record kind, the manifest and the 4 MiB total measured in the adverse save | Done | Measurements, section 1 |
| Fullest two-floor layout with storage at the 165-record cap; compacts, reopens and continues identically; items from rooms and corridors, with monsters and traps | Done | `H1FineFullLayoutWithStorageFilledToTheRecordCapSavesReopensAndContinuesExactly`, `H1FineStorageHoldingOnlyMonstersAtTheRecordCapSavesReopensAndContinuesExactly`, `H1FineStorageHoldingOnlyCorridorTrapsAtTheRecordCapSavesReopensAndContinuesExactly` |
| The same with full run history | Done. A Soak case, passed on `d15bd1bc` | `H1FineFullLayoutStorageAndRunHistoryAtTheirCapsSaveReopenAndContinueExactly` |
| `runtime` may rise to 160 KiB if it alone is above half | Not needed: 28% measured, 44% derived | Derivation |
| A test that fails when the record cap or the content rules change | Done | `TheNativeLimitsAdmitEveryStateUpToTheRecordCap` |
| Milestone 4 raises the record cap together with these limits | Recorded | Decision log, 2026-12-21; the test above enforces it |

**Defect fixed on the way.** After a root, a save with a running automatic visitor schedule refused all further time. That code was later removed. Test: `H1FineASavedDungeonWithARunningVisitorScheduleKeepsAcceptingTime`.

## 9. Deviation D-3: one shared list limit

Revision 2, sections 4.2 (rule 6) and 9.3, asks for a separate limit on every list field, taken from that field's own content cap. The owner accepted one shared limit of 128 entries on 2026-12-21, and raised it to a separate native limit of 256 later that day (see section 8).

- **Where it is set.** `MaximumListEntries` in `fine_store_limits.json`. The schema-23 limit of 128 (`MaximumRawArrayElements`) is separate and unchanged.
- **Not part of the save format.** Records hold each list's own count, never the limit. The limits file is not one of the inputs hashed into the recovery context. Raising the limit needs no new format version, and saves written before still open with the same bytes. Lowering it could refuse a save that was valid before.
- **No side effect on schema 23.** Schema-23 layout drafts hash their own limit, which this one no longer shares.
- **Total or per floor.** Lists that are split into floor records are still checked as a total across all floors when they are joined.
- **Test.** Set `H1FineAListOverTheConfiguredLimitIsRefusedAndRaisingTheLimitKeepsTheFormat`.
- **Counts.** [List-Counts-And-Stored-Items-2026-12-21.md](List-Counts-And-Stored-Items-2026-12-21.md) gives each list's largest count seen, its two-floor maximum and a five-floor projection. Work stops for the owner if a list other than stored items could exceed 128 entries at two floors, or any list 256 at five.

## 10. Timed saves (approved 2026-12-22)

Source: [the design](Timed-Save-Design-2026-12-22.md) and its [independent check](Timed-Save-Design-Check-2026-12-22.md).

| Item | Source | Status | Where | Test |
| --- | --- | --- | --- | --- |
| Design and rule text corrected for M1 to M9 | Check, 3 | Done | Design, native registry, Specs 17 and 28, decision log, development rules | |
| Release blocker: updates must not lock saves out | Owner, 2026-12-22 | Recorded | Registry, "Before public release"; decision log; design 9.2 | |
| Fallback contract with a full backup at open | M9, owner | Contract done. Built in PR 2, before activation | Design 9.1 | |
| Fallback file names known to the tools and the deletion | M9 | Done | `FineRecordStore.cs`, `FineAcceptedInputReceipt.cs`, `fine_folder_set.py`, `development_storage.py` | Set `H1FineFolderSetDeletionRequiresAValidSetAndTheLockAndResumesAtEveryCrashPoint`; Tool `test_reserved_fallback_files_belong_to_the_set_but_not_to_its_identity` |
| Settings file, strict loader, outside every identity | Design 4 | Done | `timed_save.json`, `TimedSaveSettings.cs` | `TimedSaveSettingsTests.cs`; Timed `H1FineAnOpenDraftSurvivesTimedSavesACrashAndASettingsChange` |
| Relaxed receipt rule: a root may move forward, never backwards | Design 3.7 | Done | `FineAcceptedInputReceipt.cs` | H1 `H1FineReceiptFollowsOnlyItsExactPredecessorAndNeverMovesBack` |
| Write order, checked at every crash point | M1 | Done | `FineTimedSaveWriter.cs` | Timed `H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave` |
| Done, failed or unknown after an error | M2 | Done | `FineTimedSaveWriter.cs`, `FineLiveDungeon.cs` | Timed `H1FineTimedSaveErrorAtEveryStepReportsWhatIsOnDiskAndTheNextSaveWorks`, `H1FinePlayerActionIsDoneNotDoneOrUnknownAsTheDiskSays` |
| Damaged record replaced from memory | M3 | Done | `FineTimedSaveWriter.cs` | Timed `H1FineTimedSaveReplacesADamagedRecordFromMemory` |
| Drafts tied to layout and placed content | M4 | Done | `FineNativeBootstrap.Timed.cs` (`LayoutIdentity`) | Timed `H1FineAnOpenDraftSurvivesTimedSavesACrashAndASettingsChange` |
| One owner thread, and the main-thread watcher | M5 | Done. The list of main-thread writes is PR 2 | `FineLiveDungeon.cs` | Timed `H1FinePlayStopsWithAMessageWhenSavingFailsAnEventFailsOrAThreadHangs` |
| Clock moved back; dropped time | M6 | Done | `FineLiveDungeon.cs` | Timed `H1FineClockChangesAndDroppedTimeNeitherBlockNorEarnAndPauseAndQuitSave` |
| Threaded play equals single-threaded play | M8 | Done | | Timed `H1FineThreadedPlayWithSavesAndActionsEqualsTheSamePlayOnOneThread` |
| Same gameplay at 2, 5 and 10 s, with building | Design 7, Q2 | Done | | Timed `H1FineTimedSavesEveryTwoFiveOrTenSecondsGiveTheSameDungeon` |
| Action cancels a save in step 1; waiting actions share a save; quick retries; threads stop with play mode | S1 to S4 | Done. Stopping with play mode has no test of its own | `FineLiveDungeon.cs` | Timed `H1FinePlayerActionsGoFirstAndShareOneSave`, `H1FinePlayerActionIsDoneNotDoneOrUnknownAsTheDiskSays` |
| Checks that protect no player removed from saving | Check, Q4 | Done | `FineTimedSaveWriter.cs`, `FineDetachedForeground.Running.cs` | The wider comparison is kept in every Timed equality test |
| Early measurement with the real dungeon screen | Owner, 2026-12-22 | Done, every target met | [Results](Timed-Save-Early-Measurement-2026-12-22.md) | |
| Old per-event saving, replay proof and root threshold removed; guard lowered and extended | Design 9; owner, 2026-12-22 | Done | [Removal record](Removed-Per-Event-Saving-2026-12-22.md) | The record maps every test; `InactiveNativeSuccessorHasNoNewProductionCaller` |
| A dungeon without a room plays, saves and builds its first room | Found during the removal | Done | `FineNativeBootstrap.cs` (`EncodeSave`), `PlayerActionKind.Starter` | H1 `H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom`, `H1FineTheRunningDungeonStartsFromANewSaveAndBuildsItsFirstRoom` |
| A purchase needs its permission, with the dungeon running or not | Found during the removal | Done | `FineActionRefusal` | H1 `H1FineBuyingWithoutPermissionIsRefusedWithTheDungeonRunningOrNot` |
| Review findings F1 to F6, F13, F15 and F16 | Code review and owner, 2026-12-22 | Done | [Review fixes](Code-Review-Fixes-2026-12-22.md) | The record names each test |
| N1 to N3 and N6: waiting clicks at Retry, false Done, opening a save twice, expedition size in long play | Second code review check, 2026-12-22 | Done | [Review fixes](Code-Review-Fixes-2026-12-22.md), section 6 | The record names each test |
| F12: adventurers freeze during an action save | Code review | Accepted for now (owner, 2026-12-27). On the list for five floors and phones | | |
| F14: repeated checks in each save | Code review | Before the five-floor work | | |
| Compact explored cells, sized for about 100 floors with about one party each | Owner, 2026-12-22 | Next save format version (P2) | [Review fixes](Code-Review-Fixes-2026-12-22.md), section 5 | |
| Lock each floor when a party reaches it, instead of the whole dungeon at entry | Owner, 2026-12-22 | **Decided on 2026-12-31:** a floor is fixed when a party sets out for it. Built in step 2 of [milestone 4](../milestone-4-architecture-plan-2026-12-31.md). Before that: open question, decided with the five-floor design; amends Phase 7 Decisions 57 and 63 | [Review fixes](Code-Review-Fixes-2026-12-22.md), section 5 | |

**Defects found while building it, all fixed here**
- A bought second floor without any room made every complete save, and every edit of the first floor, refuse. Older than timed saves. Fixed in `FineNativeRoomContent.Validate`; covered by the building case of the interval test.
- Each admitted party read the monster recovery rules again through `Resources.Load`, which only the main thread may do. Native play now uses the rules it was opened with (`ActiveFloorRunSnapshot.Create`).
- H1 recovery deleted a pending receipt before the staged document it names. A crash between the two would have left a save that refuses to open. The order is reversed.
- Letting a visitor in by hand added an entry to an in-memory list with a fixed limit, so a very long session would have refused further visitors. A native dungeon keeps no such list now.
- The running dungeon did not check the purchase permission. It does now.

**Implementation choice for the code review.** The origin that a visit's identity is derived from is now the save's id and the dungeon time, not the digest of the last saved document. It fills the same field, no rule reads it, and no identity depends on when the game saved.

## 11. Required in activation PR 2, before activation

This PR does not connect the native system to the game (owner decision, 2026-12-22). Nothing in this section is built here. All of it must work and be proved before native play is switched on.

| Item | Source |
| --- | --- |
| **A4.** The game opens, creates and runs a native save, and its real screens show the running dungeon | Activation plan; owner |
| **A4 gets its own independent review** before the switch-over | Owner, 2026-12-22 |
| **A5.** Measurements in a Windows build, limits approved by the owner, then pass or fail tests. Includes the check that a Windows build writes the same save bytes | Activation plan; Rev 2, 4.5 |
| **Research** works: start, change and claim. A claim also updates the first-session goal, as today. **Corrected 2026-12-23:** research does not open the second floor. Building it needs `ac_100` and side branches need `ac_300`, and no project in `research_projects.json` grants either | Owner, 2026-12-22 and 2026-12-23 |
| **Monster upgrades** work | Owner, 2026-12-22 |
| **Renovation** works: moving, adding and removing rooms and corridors, with undo. More than one room per floor changes the record limits, which must be derived again | Owner, 2026-12-22 |
| **Closing a floor** works | Owner, 2026-12-22 |
| Players lose nothing they can do today. Every action of the current game is compared with the native system before the switch-over | Owner, 2026-12-22 |
| F7. The time the player was away is settled before the dungeon starts and on resume | Code review |
| F8. Every player action goes through the running dungeon, or the other way gets the same retries and results | Code review |
| F9. Closing after play has stopped finishes a waiting save and tries one more | Code review |
| F10. The reset rules can remove a creation file that has no save and no receipt | Code review |
| F11. Every refusal has player text, with one general message for unknown codes | Code review |
| N4. After Done, a screen waits for `PlayerAction.Shown` before it redraws and before it opens the next draft. It stops waiting when the dungeon is no longer running | Second check |
| N5. An error from `BeginLive` is treated like a save that does not open | Second check |
| The messages `fine.store.in_use` and `fine.store.dungeon_running` tell the player to restart the game if the problem does not clear | Owner, 2026-12-22 |
| When the player leaves, the game always closes the dungeon first and then its save, so that nobody is locked out of their own save | Owner, 2026-12-22 |
| Real pause and quit events. Every place where main-thread code changes a saved value goes through the dungeon thread, or is shown not to be saved | Timed-save design, 9 |
| Previous-save fallback, with a full backup at each successful open | Timed-save design, 9.1 |
| The schema-23 refusal with its bytes kept, and the reset rules. No reset while a recovery obligation exists | Owner, 2026-12-17; registry |
| The shared recovery-evidence probe, and the wiring of the folder-set deletion | Owner, 2026-12-21 |
| The supervisor's evidence copies the whole save set | Rev 2, 10.5 |
| The Windows shutdown hang, and owner play testing with a forced crash. F12 was to be decided there | Changed by the owner on 2026-12-27: this play test is skipped, the forced crashes are done by the developer, and F12 is accepted for now |

**Progress after step 3 (2026-12-23), native preview only.** At that time the normal game could not start native play. Since step 13 it only starts native play. A row is finished only when it holds for all of section 11, so this list names what works so far.

| Item | Works in the preview | Still open |
| --- | --- | --- |
| A4 | Create, open and run a native save. The real screens show it (`NativePreviewSceneTests`) | Everything that later steps add to the screens |
| F8 | First room and room content go through the running dungeon, with several changes in one draft | Research, upgrades, renovation, floors |
| F11 | Refusals of step 3 have player text, with general messages for unknown codes | Texts of later steps |
| N4, N5 | Done, for these actions and for a start that fails | Actions of later steps |
| Leaving the game, a failed start, an error | The dungeon closes first, then its save | The Windows shutdown and forced crash play test |
| Real pause and quit events | Connected | F7, time away |
| Several changes in one draft | Done for room content | Changes on two floors |

**Test results of step 3**, code commit `1b02f9d8`. These are step tests, not merge evidence.

- Full EditMode run: 3215 passed, 1 skipped (it applies only outside Windows), 1 failed. The campaign verdict stays FAILED.
- The failed test is `WindowsNonReplacingMoveRejectsExistingDestinationAndReleasesSourceHandle`: Windows denied replacing a file that was written a moment before. Its whole class then passed five times out of five. `WindowsExistingIdenticalQuarantineCollapsesThroughOneReplacement` had the same message once in an earlier run. The code was not changed in PR 2, and about 12,800 such replacements in a separate probe were never refused. The cause is not proven. A running dungeon already tries a failed save again (`timed_save.json`: `ActionSaveAttempts`, `ActionRetryMilliseconds`, `SaveRetrySeconds`). **Open for step 5:** the file steps outside a running dungeon, such as opening, backup and reset, need the same tolerance or a clear message.
- PlayMode: 4538 of 4664 passed in one run on an earlier state of step 3, and 2 were skipped. Of the 124 failures, 118 needed the official runner and passed there on `1b02f9d8`. The other 6 passed after their corrections.

**Progress after step 3b (2026-12-23), native preview only.** The owner played Preview 1 and could not place a second monster, a second loot node or a trap.

- **Cause:** mana only. A new dungeon had 40, a Goblin and a Hidden Cache cost 30, and 6 stay in reserve for healing. With enough mana, two monsters and two loot nodes go into one draft, every kind of trap can be placed, and a later edit adds more. No placement failed for another reason (`NativePreviewSceneTests`).
- A new preview dungeon starts with 300 mana (`native_preview.json`, `StartingMana`). The shared price file and the normal game are unchanged.
- The edit screen marks what cannot be afforded before it is placed, with the price, the usable mana and the amount held back. Every refused placement gives a reason from the string table.
- Pictures in a native room are fitted to the cells they occupy. Before, a picture could be larger than its cells and cover the wall. The position was right.
- **Fault found in Preview 1:** after a real mouse click on the X of the window, the window went away but the program kept running. Everything had been saved. Unity quit while Windows was still handling the click, and its last message was lost. The preview now ends one frame later (`NativePreviewQuit`). **Open for step 12:** the normal game uses the same Unity version and was not tested for this. It was not changed.
- **Mana for each visit** with one Goblin and one Hidden Cache, visits 1 to 7: the current game loses 4.62, native play loses 4.89. The rules and prices are the same code. Fight mana is counted for each hit, and adventurers who move one by one hit a little differently. No balance was changed. Step 11 makes the full comparison.

**Progress after step 4 (2026-12-23).** Written design and throwaway trial only: [Renovation-And-Occupied-Building-Design-2026-12-23.md](Renovation-And-Occupied-Building-Design-2026-12-23.md). No renovation code exists in the game. Review 1 and the owner's decision D2 come before step 8.

- Completely full floors of 60 and 80 tiles work. One party's record then reached 225,453 bytes, 69% of its limit.
- **Finding, to be fixed in step 8:** a party's record keeps a note for every step over a trap that it has already used (`FineTrapContacts.Reach`, `AlreadyActivated`). Nothing limits their number. The normal game cannot reach this.
- With compact explored areas and without those notes, the largest record in play was 41,595 bytes, 13%.
- Building while adventurers are inside worked in the trial. The estimate stays at 4 to 6 hours.

**Record of "Access is denied" failures.** Every new one is added here with test, file and time.

| Test | File | Time | Afterwards |
| --- | --- | --- | --- |
| `WindowsExistingIdenticalQuarantineCollapsesThroughOneReplacement` | Not recorded by the test | 2026-12-23, PlayMode run of step 3 | Passed twice |
| `WindowsNonReplacingMoveRejectsExistingDestinationAndReleasesSourceHandle` | `source.tmp` to `destination.tmp`, `WindowsSpatialMigrationFileSystem.Move` | 2026-12-23 16:02:48 UTC, full EditMode run | Its class passed five times out of five |
| `H1FineABackupThatIsInterruptedAnywhereLeavesACompleteOne` | The safety copy in the folder `.opened-backup`, its document or its receipt (the test did not record which of the two), `WindowsSpatialMigrationFileSystem.Move`, replace | 2026-12-25, between 12:40:31 and 12:40:44 UTC, PlayMode run `s10play` of the number form | Passed on both reruns. The game tries such a refusal again, also for the safety copy. The test did not, and now works like the game |
| `WindowsNonReplacingMoveRejectsExistingDestinationAndReleasesSourceHandle`, the second time | `source.tmp` to `destination.tmp`, `WindowsSpatialMigrationFileSystem.Move`, replace | 2026-12-28 03:13:04 UTC, final EditMode run after PR #291, while the PC was in use | Passed when repeated. The test calls the file function directly, without the retry that the game has. The file code had not changed |

None happened in the tests of steps 3b to 9b. The third one happened in step 10. In the game the retry of step 5 covers the safety copy too: `NativePlay` switches it on before the copy is made (`AccessAttempts`), and a copy that stays refused only leaves a line in the log. The test called the copy directly, without the retry. `H1FineARefusedBackupNeverHarmsTheSaveOrStopsTheDungeon` now proves it with files that Windows really holds: after a moment the copy is made, and if it never ends the dungeon plays and saves on, the older copy still opens and the next start makes the copy. The new test `H1FineAFileThatWindowsHoldsIsTriedAgainOnlyWhenAsked` causes this refusal on purpose, with a file that it holds itself. Those are not failures and are not listed.

One related refusal of another kind, a sharing violation (Windows error 32), happened on 2026-12-23 at 21:28:50 UTC in the first version of that same test. The file was `active.json` in the test's own folder, just written. Another program had it open when the test itself wanted to hold it. The game code was not involved. The test now waits for the file.

**Added on 2026-12-23: items from the final review**

| Item | Source |
| --- | --- |
| Compare things that happen by themselves too: passive mana, research time, monster and trap recovery, and time away | Final review |
| Close the dungeon and its save on every way out, including a failed start and an error | Final review |
| Show a separate message when Windows denies access to the save | Final review |
| The cleanup of a full record folder also keeps the previous save | Final review |
| `ProductionSpatialContentRecoveryTests.JournaledInterruptions_RecoverTheExactDeterministicCompleteSet` records why it failed | Final review |
| The eight `Gd66GameRootBootIntegrationTests` cases for building and demolition run again before renovation is rebuilt | Final review |
| The decision log records that the full suite replaced the separate impacted stage for the final PR 1 tests | Final review |

**Added on 2026-12-23: losses found while planning.** Today's game can do these, native play cannot yet.

| Item | Source |
| --- | --- |
| Building stays possible while adventurers are inside a floor. They keep the old floor, new visitors see the new one. Native play refuses it today (`fine.foreground.construction_occupied`) | Owner decision D1, 2026-12-23; Phase 7 Decisions 57 and 63 |
| Recruiting a monster at a higher level | Plan |
| Retiring a monster or a trap for good, with today's refund. Replacing a monster gives the refund too | Plan |
| Several changes in one draft, saved or discarded together | Plan |
| Several rooms in the first layout of the second floor | Plan |
| Moving content directly to another floor stays one action. One save can hold changes on both floors | Owner, 2026-12-23 |
| The older screen's information works on a new dungeon in development builds, or each item is listed for the owner's decision: First Dungeon Contract, next steps, run recommendations, Spoils Ledger, adventurer interest and party previews | Owner, 2026-12-23; Phase 7A0 Decisions 72 and 73 |

**Added on 2026-12-23: owner corrections of the plan**

| Item | Source |
| --- | --- |
| A test unlock for `ac_100` and `ac_300`, only in preview and development builds and never in a release build. The real permit research stays in the Architecture milestone (DL-GAME-031) | Owner, 2026-12-23 |
| Before the switch-over, a table of every test that depends on the old save system or the old screens: still valid, moved, or replaced by which test. No test is deleted or skipped silently. The table also says what happens to the old code | Owner, 2026-12-23 |
| A balance comparison: the same dungeon and the same simulated time, old against new, for mana, Heat, visitors, deaths and loot. No tuning changes without owner approval | Owner, 2026-12-23 |

**Added on 2026-12-23: Review 1** ([full text](PR_291_Review_1_Design_2026-12-23.md)). Result: approved with corrections. The reviewer could not confirm High effort: that session showed only a number without a scale. Every correction was checked in the code and is right.

| Item | Required in |
| --- | --- |
| C1 to C9 as written in the [design, version 2](Renovation-And-Occupied-Building-Design-2026-12-23.md). **None may be left out** | Step 8. The upgrade rule C3 already in step 7 |
| Tests of C10: exact health for every case of damage with two floor plans; a full visit with and without changes by the player; a trap that was moved to another tile, moved inside its tile, and stored; a very long stay; the reader refuses every form that C6, 5.4 and 5.5 forbid | Step 8 |
| Tests of C10: closing and reopening a floor with a party inside, and with a party on its way down | Step 9 |
| Test of C10: the upgrade of a dead monster on the next floor is refused | Step 7, again in step 8 |
| C11: wrong numbers and statements in the design | Done in version 2 |
| **C12, decided on 2026-12-31:** one floor at a time, fixed when the party sets out for it | Step 2 of [milestone 4](../milestone-4-architecture-plan-2026-12-31.md) |
| Point 8: no private copies of shared knowledge after an exchange. Point 9: no map after a retreat has started. Both with the three rules of section 4 of the review (design 5.4 and 5.5) | Step 8 |
| Explored areas in the compact form (owner decision D2, option A) | Step 8 |
| **Upgrading a monster on the empty floor 2 while a party is on floor 1** is refused with `combat.monsterology.captured_obligation`. I checked it: before step 8 the dungeon would not stop, but the party would meet a stronger monster than at its entry. That breaks D1, and the current game refuses it. So the rule of C3 moves to step 7 | Step 7 |

**Added on 2026-12-23: losses in fights and visits.** Found by the owner in Preview 1b (L1) and by [comparing the code](Fight-And-Visit-Comparison-2026-12-23.md) (L2 to L11). The plan had marked this part as working. That was wrong.

| Item | Required in |
| --- | --- |
| **L1. Monsters walk** to adventurers they noticed in their own room, strike, and walk back to their post. They never leave the room and never follow a retreating party (owner, 2026-12-23; Phase 7A0 Decision 52; DL-GAME-042). [Design](Monster-Movement-Design-2026-12-23.md) | Step 8 |
| L2. A party can choose to skip a side branch | Step 9 |
| L3. Loot on the way is not left behind | **Step 8** (moved by Review 2). Step 11 counts what still stays behind |
| L4. A trap that nobody touched does not prevent success, nor that later visitors learn about the floor | Step 8, with C4 |
| L5. Each death costs 20% of the loot and adds 0.75 Heat | Step 7 |
| L6. The loot bonus also counts when the party carries the loot out | Step 7 |
| L7. The report holds attraction, interest forecast, demand and feedback tags | Step 7 |
| L8. Trap damage depends on what the party reached in the room | **Not carried over for now** (owner, 2026-12-26) |
| L9. A used-up trap has no effect and stops nobody | Step 8 for traps that are gone, step 11b for used ones |
| L10. Mages and rangers reach 4 tiles, not 15 feet | Step 11b (owner, 2026-12-26) |
| L11. Allies do not block a ranger's shot | Step 11b (owner, 2026-12-26) |
| **L12. A monster that nobody can reach** does not hold the party forever. It is passed without credit | Step 7, with A1 rule 2 |
| L13. Heat, a crisis and mana decide whether a room is cleared | **Not carried over** (owner, 2026-12-23) |
| L14. Reached loot adds its Heat | Step 7, with L5 |
| L15. The report holds the effects of the planned and of the cleared rooms | Step 7, with L7 |
| **L19. A room is added automatically,** at the end or between two others (owner, 2026-12-24) | Step 9b |
| **L20. A trap goes directly from a changed hallway to another allowed place** (owner, 2026-12-24) | Step 9b |
| **L21. A monster is dragged to its new place.** Selecting it and tapping the place keeps working (owner, 2026-12-24) | Step 9b |
| **L22. Adventurers who see the way on take it,** also when the hallway leads back toward the entrance (found in step 9b) | Step 9b |
| **L25. The result of a visit always fits its record** (found in step 10). With both floors full the largest result was bigger than its limit, and the save would have been refused | Step 10, limits raised (owner, 2026-12-25) |
| A fight that reaches 32 rounds must not leave a party in the dungeon for good. Tested with monsters of higher levels | Step 7 |
| The mana balance is decided after monsters fight back and before the switch-over (owner, 2026-12-23) | Step 11. **Result of 2026-12-26:** it waits for Monsterology, Architecture and Core |

**Added on 2026-12-23: Review 2** ([full text](PR_291_Review_2_Connection_And_Movement_2026-12-23.md), SHA-256 `bc24adf7c37056d951a5669072ce07914c7ffa6536ebb10ce698b7f482e85d3d`). Result: all three parts approved with corrections. The reviewer could not fully confirm High effort: the session setting says `high`, but the session also shows a number without a scale. Every correction was checked in the code and is right.

| Item | Required in |
| --- | --- |
| **A1, rule 1.** After every change of the content, a body of adventurer size must be able to walk from the entrance through each required room to the exit, with all loot nodes in place. With the monsters at their posts it must be able to stand completely inside each room. Otherwise the change is refused with its own text | Step 6, first, as its own commit |
| **A1, rule 2, with L12.** Every visit ends: a fight at its limit of rounds, a fight that cannot begin, and a blocked landing | Step 7 |
| A2. No busy loop after play has stopped | Step 6 |
| A3. A save still opens when an event of the game fails | Step 6 |
| **A4, decided on 2026-12-26.** A PC clock that was far ahead: the message tells the player from when time counts again. The game does not forgive it | Step 11b |
| A5. The file retry lasts until the dungeon really starts, and the reason is kept | Step 6 |
| A6. Three gaps in the tests: the exact sum for many pauses, closing after an unknown save and after a failed event, a start with a clock far ahead that is then corrected | Step 6 |
| L12, L14 and L15 | Step 7 |
| B1 to B9, as written in the [design, version 2](Monster-Movement-Design-2026-12-23.md) | Step 8. The design text is done |
| L3, loot left behind | Step 8 |
| The placement check of A1 also for renovation | Step 9 |
| How many traps fire, how much loot stays behind | Step 11 |
| **Long play with a harmless, a balanced and a deadly dungeon, in the current game and in native play** (owner, 2026-12-23): how Heat develops, how often each tier is reached, what it does to mana and visitors. If a deadly dungeon never reaches a higher tier, the owner gets options. No balance changes | Step 11 |
| **Decided on 2026-12-26.** No loot without loot nodes. One second for a round, one second at a trap, 20 feet of sight | Step 11b |
| Rows of its section 5.3, and the comment at `NativePlay.BuildFirstRoom` (the first room is free) | Done |

**Passive Heat decay (Spec 2) is not connected anywhere, in neither system** (checked 2026-12-23). `HeatSystem.Decay` and the value `decayPerTick` in `heat_runtime.json` exist. `GameRoot` reads the value, but only tests call the rule. Heat falls only through survivors and extracted loot, and never while the player is away. This is the same in both systems, so it is not a loss. Step 11 shows what it means.

**Progress: step 5 (2026-12-23)**

| Row | Result | Proof |
| --- | --- | --- |
| F7, time away | Mana, research, and recovery of monsters and traps are settled before the dungeon starts and when it resumes. The rules are those of the current game. The dungeon's own time stands still, so no visitor comes | `H1FineTimeAwayIsCreditedExactlyOnce`, `H1FineACrashAtAnyStepOfTheNextSaveCreditsTheAbsenceOnce`, `H1FineManyQuickPausesCreditTheSameAsOneAbsence`, `H1FineAnAbsenceHealsRepairsAndContinuesResearch`, `H1FineResearchDuringAnAbsenceFollowsTheCurrentRule` |
| F9, closing after a stop | A waiting save is finished, and saving is tried once more, for at most `QuitWaitSeconds`. If that fails, the old save stays and the log says so | `H1FineClosingAfterAStopFinishesTheSaveOrSaysThatItCouldNot` |
| F11, player text | Every code in the native sources is shown as a sentence, at the start and while playing. A code without its own text gets the general message | `EveryNativeRefusalCodeHasAText`, `H1FineEveryRefusalReasonOfTheSaveHasATextForThePlayer` |
| Windows denies access | Own message, `fine.store.access_denied`. The log names the file, the Windows code and the time | `H1FineAHeldSaveOpensAfterAMomentOrSaysThatWindowsRefused`, `SaveThatWindowsHoldsHasItsOwnMessage` |
| Short retry when Windows refuses a file | While a save is opened: reading, writing, moving, replacing and deleting are tried again, only when the refused try has changed nothing. The normal game does not use it. Backup and reset use it in step 6 | `H1FineAFileThatWindowsHoldsIsTriedAgainOnlyWhenAsked` |
| Restart advice | `fine.store.in_use` and `fine.store.dungeon_running` say to restart the game if the message stays | Language file |
| Values written by main-thread code | The screens hold a copy. Heat, last state, pause times, tick count, offline summary, chosen room slot, mana and completed research written there never reach the save | `ValuesWrittenByTheMainThreadAreNeverSaved` |
| "While you were away" | Shown once, after a pause and after a start, from 60 seconds. It waits behind another open question. A PC clock that shows an earlier time gives nothing, blocks nothing and has its own text | `TimeAwayIsReportedOnceAfterAPauseAndAfterAStart` |

Tests: 200 affected tests pass on the step 5 code: 186 save and rule tests, 13 screen tests and the 15 minute play test. One more is skipped because it is only for other systems than Windows. While working, the guard test that counts the callers of native play had to be updated for the new message on the screen, several faults in the new tests were corrected, and one fault that this step had caused in the shared absence rule of the current game was found by a test and fixed. After the last small change (a wrong clock is reported once) only the tests that it can affect ran again. The full regular suite did not run. It belongs to step 14.

How it stays exact: a save always holds the dungeon together with its wall time. The absence is settled in memory, and the next save carries both. Before that save a crash leaves the old wall time, so the whole absence is settled at the next start. After it, nothing is left to settle. No extra save and no change of the save format is needed.

Three limits, on purpose:

- Heat does not fall during an absence. This is the same in the current game.
- Time beyond the lag limit while the game stays open and in front, for example when the PC sleeps, is neither played nor credited. The approved timed-save rule and the current game (`KnownForegroundStallsAndUnknownClassificationCannotBecomeAbsence`) both say so.
- Native play cannot start research before step 7. Until then the research part is proved by tests of the shared rule only.

**Progress: step 6 (2026-12-23)**

| Row | Result | Proof |
| --- | --- | --- |
| A1, rule 1: a placement may not close the way | A blocked exit and a blocked doorway trap a party, shown first in a test. Such a placement is now refused with its own text. What was closed before the change does not refuse it, so an older preview save still opens and can be cleared one item at a time | `H1FineAClosedExitOrDoorTrapsAPartyForever` (commit `4766b96a`; since step 7 `H1FineAVisitEndsWhenTheExitOrTheDoorIsClosed`), `H1FineAPlacementThatLocksAdventurersInIsRefused`, `H1FineAnOlderSaveWithAClosedWayOpensAndCanBeCleared` |
| A2, A3, A5, A6 | Done | `H1F4RecoveryIntegrationTests.TimeAway.cs`, among them `H1FineASaveWhoseNextEventFailsOpensStopped` |
| Previous-save fallback, with a full backup at each successful open | As in the timed-save design, 9.1. Offered only when the newest save does not open, only after the full opening check, and used only when the player chooses it. The files that did not open are kept | `H1FineTheSaveBeforeAndTheBackupOfTheStartAreCompleteAndOpen`, `H1FineADamagedSaveOffersTheNewestGoodCopyAndOnlyTheChoiceUsesIt`, `H1FineABackupThatIsInterruptedAnywhereLeavesACompleteOne`, `H1FineARestoreThatIsInterruptedAnywhereCanBeRepeated`, `DamagedSaveIsReplacedByItsCopyWhenThePlayerChooses` |
| The cleanup of a full record folder also keeps the previous save | Both cleanups keep the records of the newest and the previous save | `FineRecordStoreTests` |
| F10, reset rules, shared recovery probe, folder-set deletion | A new dungeon replaces only a valid save, the rest of an interrupted deletion, or an unfinished creation. The player is asked first | `H1FineANewDungeonReplacesOnlyAValidSaveOrTheRestOfADeletionOrCreation`, `NewDungeonReplacesTheOldOneAfterAQuestion` |
| Schema-23 refusal | Own text, bytes unchanged, nothing takes its place | `H1FineASaveOfAnOlderVersionIsKeptAndNothingTakesItsPlace` |
| Supervisor evidence copies the whole set | Done, see the row above in the table of the tools | Tool classes `FolderSetTests`, `NativeSaveEvidenceTests` |

One limit, on purpose: a save that does not open and has no good copy cannot be replaced from inside the game. The registry forbids deleting a save that nobody can check. Its files stay.

**Progress: step 7 (2026-12-23)**

| Row | Result | Proof |
| --- | --- | --- |
| A1, rule 2, and L12: every visit ends | A party that has seen every place it can walk to, and found neither the exit nor loot there, turns back. So does one whose fight reaches its limit of rounds, and one that stood still in an older save. If it cannot even get back to the entrance, it leaves from where it stands. A party that finds no room on the next floor goes home. None of these visits is a success. A monster that nobody can reach is passed without credit | `H1FineAVisitEndsWhenTheExitOrTheDoorIsClosed`, `H1FineAVisitEndsWhenAFightReachesItsRoundLimit`, `H1FineAPartyThatStoodStillInAnOlderSaveLeaves`, `H1FineAVisitEndsWhenThePartyCannotLandOnTheNextFloor`, `H1FineAMonsterThatNobodyCanReachIsPassedWithoutCredit` |
| L5, L6, L7, L14, L15: the results of a visit | The same visit gives the same Heat, loot, casualties, attraction, interest, demand and effects as in the current game. The chance and its parts stay empty (L13) | `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame` |
| Heat tiers | Each tier changes the mana and the time to the next visitors as in the current game | `H1FineEachHeatTierChangesManaAndVisitorsAsInTheCurrentGame` |
| Research: start, change, claim | The rules of the current game decide. The dungeon applies the change itself and saves it like every other action. A claim also updates the first-session goal | `ResearchIsStartedContinuedAndClaimed`, `H1FineResearchThatIsRefusedChangesNothing` |
| Levels, upgrades, retirement | A monster can be bought at a higher level, raised, and given up. Traps can be given up. Prices and refunds are those of the current game. A replacement gives the refund too | `H1FineLevelsAndRefundsFollowTheCurrentRules`, `MonsterIsBoughtWithLevelsUpgradedAndRetired` |
| C3, and the test of C10 | A monster that a party inside may still meet cannot be raised, dead or alive (`combat.monsterology.captured_obligation`) | `H1FineAMonsterThatAPartyMayStillMeetIsNotRaised` |
| Second floor | Buying it, one of two first layouts, and opening it | `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `H1FineEveryOfferedLayoutOfTheSecondFloorWorks` |
| Moving content to another floor is one action, and one save holds both floors | Done | `H1FineOneDraftMovesItemsBetweenFloorsAndChangesBoth` |
| Test unlock for `ac_100` and `ac_300` | Only in the Editor, development builds and the preview. A test reads the sources and proves that a release build does not contain it | `NativeStartIsOnlyPossibleInThePreview` |
| The older screen's information | It opens in development builds for reading. Its old buttons do not exist in native play | `OlderScreenInformsAboutANewDungeonAndChangesNothing` |

**Draft files.** A change with levels, moves between floors, upgrades or retirements is written as its own kind of room change, with its own exact form. Drafts without them keep their exact old bytes, so the draft format number stays. A draft that an older build cannot read is refused and not repaired. Proof: `H1FineDraftsWithLevelsTransfersAndRetirementsHaveOneExactForm`.

Until step 8, a floor can be changed only while no adventurers are on it (`fine.foreground.construction_occupied`).

**Screen tests of the normal game.** Step 7 changed screen code that both games use, so all 124 cases of `PhaseSevenA4ProductionScene` belong to its selection. All 124 passed: 76 in the quick runner, 32 in the official runner (campaign `1a5c114c3dd343abbf5ac82f5cc92346`) and 16 in a second official run (campaign `30c042064fe943929f4df0fd0bad2c07`). These 16 had failed in the first official run while another program was in front of the Unity window. They passed on the same code (`343eb065`) while nobody used the PC. The verdict of the first campaign stays as it is.

**Added on 2026-12-24: work order for step 8.** The owner decides the first three in step 11. Nothing of them is built before that. Approved changes from step 11 are built before the owner's play test in step 12.

| Item | Required in |
| --- | --- |
| Heat differs from Spec 2 in both systems. A larger surviving party cools more, but the spec says it should cool less. The depth that a party reached is not counted. The passive decay is not connected. Options with numbers. The decay is not connected alone, because that only lowers Heat further | Step 11, owner decides |
| The empty mana store. The preview of step 7 ran all night: 585 visits took 1,000 mana to almost none, the monsters and the trap could no longer be restored, and the last ten parties won without a death. Compare several hours of unattended play in the current game and in native play: when the mana runs out, whether the dungeon can recover by itself, and options | Step 11, owner decides |
| Fewer visitors in higher Heat tiers. After a successful visit the time between two parties is the shortest one (30 seconds) in every tier that the preview can reach, because the score is above its highest step. Both systems use the same rule. With L4 more visits succeed, so the player sees this effect less often. Numbers, and options | Step 11, owner decides |
| The 300 compared visits of step 7 used the fights of the current game. Also compare Heat, deaths and loot from real native fights | Step 11 |
| **Visitors avoid a well defended second floor** (owner, 2026-12-24). In the owner's Preview 2b save the last ten parties all left after floor 1: floor 2 had a known danger of 12, and `DangerReference` is 9. More loot cannot outweigh the survival check, and the monster level does not count as danger. Measure in both systems how often parties go down with few, some and many monsters and with several rooms, and show options. Change nothing before that | Step 11 |

**Progress: step 8 (2026-12-24)**

| Row | Result | Proof |
| --- | --- | --- |
| Part 1: limits and save format (D2, C5, C6, C7, C8, C9, and the format of D1 and of the walking monsters) | One format change. Play is the same as before, visit by visit and hit by hit, in 96 compared visits. The calculated worst case of a party's record is 47% of its limit. What is still measured and not calculated is marked in the test and counted twice | `FineCellSetTests`, `FineRootLimitDerivationTests`, `H1FineAPartyKeepsNoFactTwiceAndNoMapOnItsWayBack`, `H1FineASaveWithAForbiddenFormIsRefused`, `AnEmptyPlaceDoesNotHideAMonsterSeenAtAnotherPlace` |
| Part 2: each party keeps its own floor plan (D1, C1 to C4, first part of L9) | The player can build on every floor while adventurers are inside. The party inside keeps the floor as it was, and the next one sees the new floor. The screen says so. Damage is charged to the real monster wherever it is now. A trap that was taken away stops nobody. Without building, play is the same as before, hit by hit | `H1FineAVisitEndsTheSameWhateverThePlayerBuildsMeanwhile`, `H1FineDamageIsChargedToTheMonsterWhereverItIs`, `H1FineATrapThatIsGoneHoldsNobodyUp`, `H1FineAMonsterIsNotRaisedWhileAPartyHasItInItsOwnPlan`, `H1FineBuildingAtRandomWhileAdventurersAreInside`, `H1FineOnlyAdmissionsAndTheEditorUseThePresentFloors` |
| Part 3: monsters walk (L1, B1 to B9) | A monster walks to an adventurer that it notices in its own room, strikes, and walks back afterwards. It never leaves its room and never follows a retreat. Two monsters directly behind a door cannot lock a party out. A second of play in a full large room costs 41 ms on average in the Editor, 76 ms at worst. The goal was 100 ms | `H1FineAMonsterAtTheBackWalksToThePartyAndStrikes`, `H1FineMonstersNeverJumpAndNeverLeaveTheirRoom`, `H1FineWalkingMonstersSurviveASaveAtAnyMoment`, `H1FineAWayBackGoesOnAfterASaveAtAnyMoment`, `H1FineMonstersThatBlockEachOtherFindTheirPosts`, `H1FineAMonsterThatCannotGoHomeStays`, `H1FineBuildingWhileMonstersWalkBack`, `H1FineOneMonsterInThePlansOfTwoParties`, `H1FineMonstersNearTheDoorLetTheFightHappen`, `H1FineAMonsterThatIsStruckFromFarAwayComes`, `H1FineAFullLargeRoomIsCalculatedFastEnough`, `WalkingValuesFailClosedWhenOneIsMissingOrInvalid` |
| Part 4: loot on the way and untouched traps (L3, L4) | Nobody goes to the exit while the party knows a loot node in a required room that it can reach. A room counts as cleared when the party's own monsters are down. A trap that nobody touched does not matter, as in the current game. Used traps that still stop people are decided in step 11 (L9) | `H1FineLootOnTheWayIsTakenAndAnUntouchedTrapDoesNotMatter` |
| Final checks on the finished format (commit `cb62fc3d`) | 124 of 124 screen tests of the normal game, the two tests that need the official runner, 43 other two-floor tests, long play saved every second, and 15 minutes of continuous play passed. The step 6 tests for older save copies passed again in the 982 play tests of part 4 | Campaigns `ca739116` (screens) and `86f4b1b9` (official runner); quick runs `1224-120921-part4-play`, `1224-133817-s8two`, `1224-134248-s8long` |
| Preview 2b | Built from `cb62fc3d`, started through the desktop shortcut and closed normally | Prepared dungeon with both floors open |

**Moved to step 9:** the test of a room that is renovated while a monster walks back (B4, B9). It needs renovation.

**Progress: step 9 (2026-12-24)**

| Row | Result | Proof |
| --- | --- | --- |
| Rooms and hallways in one draft, on both floors, with contents | The screens, steps, rules and prices of the current game work on the running dungeon. The commit of the current game and the native draft use the same calculation (`DungeonDraftFinalState`). A draft with unfinished rooms stays a draft and says what is missing. The save format did not change | `H1FineRoomsAreAddedMovedTurnedAndRemovedAtTodaysPrices`, `H1FineOneDraftBuildsOnBothFloors`, `H1FineRoomsBuiltAtRandomLoseNothing` (108 rebuilds, all with visitors inside), `RoomsAreBuiltMovedAndRemovedOnTheScreens` |
| Contents of removed rooms and hallways | They go to storage with the rules and prices of today. A trap keeps its place in a hallway only while the hallway still leads from and to the same places | `H1FineAHallwayThatLeadsElsewhereGivesItsTrapBack`, `SideBranchIsDrawnFilledAndTakenAway` |
| A1 for every renovation | The placement check runs on the final floor of the whole draft | `H1FineRoomsAreAddedMovedTurnedAndRemovedAtTodaysPrices` and the A1 test in `H1F4RecoveryIntegrationTests.Renovation.cs` |
| Several rooms in the first layout of floor 2 | "Plan this floor yourself" opens the same building screen | `H1FineTheSecondFloorStartsWithSeveralRooms`, `SecondFloorIsPlannedClosedAndOpenedAgain` |
| Undo steps while drafting | Every step can be taken back, also after leaving the game. The 30-second undo after saving (D4) is missing on a native save. Found in step 11 and left out by the owner on 2026-12-26, see L23 | `RoomsAreBuiltMovedAndRemovedOnTheScreens` |
| L2. Side branches are a choice | The rule of the current game decides, once the fight in the room is over and somebody has seen the branch. In 42 compared visits parties entered 24 times and passed by 18 times | `H1FineAPartyDecidesWhetherItEntersASideBranch` |
| C10: closing and reopening | The next party no longer goes down. A party inside, or on its way down, finishes its visit. A closed floor does not heal, and its counters continue when it opens again | `H1FineTheSecondFloorClosesAndOpensAgain` (four cases), `SecondFloorIsPlannedClosedAndOpenedAgain` |
| Section 4.4: the view of a party's own floor | While a party is inside a changed floor, the view shows the floor as that party has it, with the text that changes are for the next visitors. The editor shows the new floor | `H1FineAPartyKeepsItsFloorWhileRoomsAreRebuilt`, `SecondFloorIsPlannedClosedAndOpenedAgain` |
| L16 and L17: why a party left, and the mana of a visit | Found missing and restored | The same two tests |
| B4, B9: a room is renovated while a monster walks back | It goes to its new place, or to storage with its room | `H1FineARoomIsRenovatedWhileItsMonsterWalksBack` (six cases) |
| Crash at every step of a save with rebuilt rooms | Always exactly the old or the new save (65 stages) | `H1FineTimedSaveCrashAtEveryStepOpensExactlyTheOldOrTheNewSave("rooms built")` |
| "Reset hallways" | Clears every hallway of a floor in one step. Rooms and contents stay. The same hallways drawn again cost nothing | `H1FineAllHallwaysOfAFloorAreClearedAndDrawnAnew` (two cases) |

**Final checks of step 9:** the 124 screen tests of the normal game and the 3 tests that need the official runner passed there. 43 of the 45 two-floor tests passed in the quick runner; the other two are among those 3. Both long play tests passed. There was no new "Access is denied" failure.

**Progress: step 9b (2026-12-24 and 2026-12-25)**

| Row | Result | Proof |
| --- | --- | --- |
| L19: a room is added automatically | At the end or between two others, on both floors, with the rules, limits and prices of the current game. The game chooses the place and draws the hallways. They are ordinary drawn hallways. The player can tap another place or turn the room first. If no place exists, the draft stays as it was and the text says why. The placement check A1 runs on the whole draft | `H1FineARoomIsPlacedAndConnectedAutomatically` (three room kinds, parties inside), `H1FineRoomsAreAddedAutomaticallyUntilTheFloorIsFull`, `H1FineAnAutomaticRoomGoesWhereThePlayerPointsOrSaysWhyNot`, `H1FineOneActionIsOneStepBack`, `RoomsAreAddedAutomaticallyWithOneFinger` |
| L20: a trap goes directly to a new place | From a changed hallway to any allowed place, without storage. One undo step | `H1FineSomethingOwnedMovesToAnyExactPlaceInOneChange`, `TrapGoesFromAChangedHallwayStraightToItsNewPlace` |
| L21: a monster is dragged | Also traps and loot. The map stays still during the drag, and a cancelled drag changes nothing. Selecting and tapping still works | `MonsterIsDraggedToItsNewPlace` |
| L22: adventurers who see the way on take it | Found by the tests of L19. A visit through a hallway that leads back took about 195 seconds and now takes 34 to 47. The pinned text of the test save changed with it. With only the old search rule put back, the old text came back exactly, so the save format is the same | `H1FineAdventurersWalkOnThroughANewHallwayInAnyDirection`, `H1FineHistoryAndFinishedExpeditionsAreStoredOnceAndTheCanonicalTextIsPinned` |
| Lost taps | A button that disappeared while the finger left it could swallow the next tap. The screen now waits one frame. This was a fault of native play only | The three touch tests, which send simulated touches |

The logic is in `AutomaticRoomPlacement`, `FineDraftActions` and `FineRoomEditor`. The screen (`ProductionDungeonNativePlacing`) only turns taps and drags into questions.

**Progress: step 10 (2026-12-25)**

| Part | Result |
| --- | --- |
| Number form of its own for every decimal number of a native save | Done, `a571902c`. The current game writes the same bytes as before (test) |
| Limits for the largest visit result, and every size of the calculation measured or calculated again | Done, `fc2217aa`. The largest dungeon is a test |
| Editor against the Windows build after 600 seconds | The same bytes in every file: a copy of the owner's dungeon (49 files) and both floors full (48 files). Each program opens the save of the other |
| Measurements on Preview 3b | Done for a new dungeon, the owner's dungeon and both floors full. The owner approved the proposed limits on 2026-12-25 with one change (memory growth). They became an automatic check in step 11 |
| The program ends after a click on the X and after Alt+F4 | Done, `1ae8f98d`. Before it, 1 of 70 clicks on the X still left the program waiting. Now Windows ends it 3 seconds after the save is complete. 20 of 20 programs frozen on purpose and 60 of 60 normal closings went away with a complete save. The normal game has it since the switch-over (step 13) |
| Tests that only the official runner can run | Done on `fc2217aa`: 124 of 124 screen tests of the normal game and 3 of 3 others |

Correction: during step 10 it was said that a player action builds and checks the complete save twice. The measurement shows one complete save for each action. Its largest part is reading the finished save back in.

**Progress: step 11 (2026-12-25)**

| Part | Result |
| --- | --- |
| L18: the line for each trap in the result of a visit | Done, without the replay. The lines are not saved, as in the current game, so the save format is the same. 231 of 231 affected tests passed |
| The current game calculates as before with the shared number form | Proven by `TheCurrentGameCalculatesAsBefore`: every number of the game data and 600,000 random amounts with up to three decimals give the same result. Amounts with four or more decimals can differ in the last digit, because the old text misread them. No price or setting of the game has such an amount |
| All tests that depend on the old save system or the old screens | [Test-Migration-Table.md](Test-Migration-Table.md), last part. 101 screen tests still need a native dungeon behind the screen before the switch-over |
| What happens to the old code | [Old-Code-Table.md](Old-Code-Table.md) |
| Every action and every automatic event, old against new | [Action-Comparison-2026-12-25.md](Action-Comparison-2026-12-25.md). One more loss was found: the 30-second undo of the developer screen (L23) |
| L24: visitors who stayed away come back without an edit | Found by the long comparison and restored. `H1FineVisitorsWhoStayedAwayComeBackWithoutAnEdit` |
| The approved speed limits as an automatic check | `Tools/Presentation/check_native_speed.py`, with the values in `native_speed_limits.json` and its own tests. It opens a window, so it runs on the reference PC while nobody uses it |
| Memory growth over 30 minutes after a warm-up of 5 minutes | Limit 50 MB. Measured: it did not grow (13 MB less at the end), with 802 building changes and 68 visits |
| All other limits, with a copy of the owner's dungeon and with both floors full | **Corrected on 2026-12-26: not all hold.** In the 30-minute run one of 802 changes waited 8845 ms. The limit is 1500 ms, and the check reported the failure. The other limits hold. The cause and what was changed: progress of step 11b below |
| The long comparison with real native fights, and the options | Done. Eleven dungeons, up to three random seeds, up to four hours. One list with all decisions and one recommended set: [Step-11-Decisions-2026-12-25.md](Step-11-Decisions-2026-12-25.md). **Nothing of it is built, the owner decides** |
| The mana store runs out in every dungeon, and a dungeon can lose its visitors for good | Both are the same in both systems. Decisions 1 and 4 of the list |
| Faults of the current game only | In 11 of 20 runs of one hour it refused to go on after a visit, because a number of its history came back with another last digit (`living.scheduler.invalid_state`). One longer run stopped after 2 hours and 47 minutes (`living.foreground.invalid_state`), cause not found. Unity Editor only, the Windows version was not tested. Not repaired, because the switch-over retires this code. Native play had no such stop in 24 runs of 4 hours |
| All affected tests on the final code of step 11 | 734 of 734 Unity tests and 224 of 224 tool tests passed. No new "Access is denied" failure |

**Progress: step 11b (2026-12-26)**

| Part | Result |
| --- | --- |
| Owner decisions 8 to 13 (L8 to L11, loot nodes, times and sight) | Done, `be53b8b4`. A used trap does nothing until it is ready again, reach and sight are 20 feet, allies do not block a shot. `385450e9` pins the save text again: with only these rules taken back the old text came back exactly |
| 300 starting mana, a hint when nobody comes, and the clock message (A4) | Done, `60945941` |
| The 101 old screen tests | Done, `4950ce72`. 89 replaced, 7 wait for the owner's new screen, 5 go with the old save system: [Test-Migration-Table.md](Test-Migration-Table.md) |
| No permanent dead end (owner, 2026-11-30: blocks the merge) | Done, `50e892ac`. `H1F4RecoveryIntegrationTests.NoDeadEnd.cs`: without mana, without visitors, and both at once. The screen says what to do: `TheScreenSaysWhatToDoWithoutManaAndWithoutVisitors` |
| A save that takes long | Done, `50e892ac`. A message after 1.5 seconds, closing waits up to 30 seconds and says so, and a drive that answers late no longer counts as a failed thread. `H1FineADriveThatAnswersLateLosesNothing`, `ASlowSaveAndClosingTellThePlayer` |
| Cause of the wait of 8845 ms | Strong evidence for the daily Windows restore point: the Windows log shows 8462 ms for rereading the free space of drive C, ending in the same moment. Not measured directly |
| All affected tests on the final code of step 11b | New system 757 of 757 (4 of them on the second run, reasons in the packet), official runner 124 of 124 and 3 of 3, tool tests 224 of 224 |
| Review 3 | [Review-3-Packet-2026-12-26.md](Review-3-Packet-2026-12-26.md) |

**Review 3 and its corrections (2026-12-26)**

Result: the owner's play test may begin after K1 to K5 ([Review 3](PR_291_Review_3_Full_Code_2026-12-26.md)).

| Point | State |
| --- | --- |
| K1. A change to a ready trap on the closed second floor could not be saved while a party was inside | Fixed, `19780afb`. `H1FineATrapOnTheClosedFloorChangesWhileAPartyIsInside` |
| K2. A slow save could still count as a failed thread | Fixed, `8c91e7ea`. `H1FineASlowSaveThatHasJustEndedIsNoFailedThread`, `H1FineADraftThatIsDeletedSlowlyIsNoFailedThread`, `H1FineAnUnknownSaveThatIsSettledSlowlyIsNoFailedThread` |
| K3. Closing waited twice, and a failed last save was hidden | Fixed, `76b5fa2c`. `H1FineClosingWaitsOnlyOnce`, `H1FineTheLastSaveCanBeTriedAgain`, `ALastSaveThatFailsIsToldAndThePlayerDecides` |
| K4. The three long tests on the corrected code, in edit mode | Done, 3 of 3 passed on `ea753194` |
| K5. A new dungeon for the play test, because a Preview 3b dungeon is refused by the new rules | Two dungeons are prepared for Preview 4. The start sheet says that the Preview 3b dungeon cannot be continued |
| K6. A good save that is refused because the rules changed must offer a new dungeon and keep the old files | Done before the switch-over, `2fd4d30d`. The save gets its own text, is copied byte for byte into `<save>.old-N` after the player has confirmed, and only then makes room. `H1FineAWholeSaveOfOtherRules...`, `H1FinePuttingAnotherVersionsSaveAwayCanEndAnywhere` (every step can be the last one), `H1FineADamagedSaveOfOtherRulesIsNotAWholeOne`, `ASaveOfOtherRulesIsToldKeptAndANewDungeonStarts` |
| K7 a, b, e (L26, L27, L30) | Stay for now. On the list for the new screen |
| K7 c, d (L28, L29). Numbers while editing, and the research for another trap place | Fixed, `ea753194` |
| K8. `EveryScreenWorksOnEverySize` covers less than the old tests did, and 17 rows of the table name it | Done before the switch-over. The limits and the list for the new screen are in the [test table](Test-Migration-Table.md#limits-of-the-general-screen-test-k8). The corrected test found that the messages about the save had buttons too small for a finger: fixed. `MessagesAboutTheSaveWorkOnEverySize` |
| K9. Compare the save bytes of the Editor and the Windows program again, on the final code | Done in step 14. Both floors full: the same bytes in all 47 parts of the save. The owner's kind of dungeon: the same bytes in all 48 parts of the save |
| K10. Mistakes in the packet | Corrected, with a list at the end of the [packet](Review-3-Packet-2026-12-26.md) |
| N1. After Undo removed a room, the numbers while editing could stop the editor (full Review 3) | Fixed, `d983f2f7`. `ARoomThatIsGoneIsForgottenAndTheEditorGoesOn`, also with a kept draft of the other floor. Failed on the code before |
| N2. "Try again" was named when that button was missing | Fixed, `08a70e6f`. `WithoutTryAgainTheTextDoesNotNameIt` |
| N3. A change of the window while the game closes could start another pause and another save | Fixed, `08a70e6f`. `TheWindowMayChangeWhileTheGameIsClosing`, `H1FineAPauseWhileClosingChangesNothing` |
| Forced crashes while a building change is saved (owner, 2026-12-27) | Done. The Windows test program was ended by force 120 times, at moments spread evenly over the whole save: 88 times in the middle of writing a file. At the next start the change was completely there (41) or completely missing (79), never in between. Everything reported as saved was there (21 of 21). No mana and no item was lost or doubled: the largest difference to the expected mana was 0.018, with prices from 10 to 120. A change that was not saved was still there as a draft, a saved one was not offered again. Check: `Tools/Presentation/check_native_crashes.py`, only in the preview (`NativePreviewCrashCheck`) |

| Found in the Windows check of step 13: the messages about the save could not be read | Fixed, with its own commit before the switch-over. The light text color was only set inside the game screen, and these messages stand outside of it: dark text on a dark background, contrast 1.0 to 1. That was so for a save that does not open (since step 6), for "Saving your dungeon" and for the question after a failed last save (since step 11b). The tests looked at the words and the buttons, not at the color. Now `CheckScreen` measures the contrast of every text on every screen at every size (at least 4.5 to 1, as in the web rules for readable text). It failed 84 times before the correction |
| The review before saving said that a floor can only be changed while no adventurers are inside. Since step 8 that is not true | Corrected: "Adventurers who are inside still see the floor as it was." |

### Step 13, the switch-over (2026-12-27)

| Point of the plan | State |
| --- | --- |
| The normal game uses only the new system, with the new save name `dungeon_save.json` | Done. `TheGameOnlyStartsTheNativeDungeonWithANewSave`. The old start does not exist in a release build |
| The old save is never opened for writing, moved or changed | Done. `NothingReachesTheOldSaveOrTheOldClock`: the old save is locked for everybody while 277 methods are called, and no byte changes. In the Windows program an old save of version 23 lay in the same folder during every check below and kept every byte and its time |
| No action, timer, pause or closing reaches the old writer or the old clock | Done. The same test, and `EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown`. The old service refuses in native play (`RefuseInNativePlay`), the old clock cannot be made |
| 300 starting mana, the message during the last save, the question after a failed last save, the certain end of the program | Done, taken over from the preview. The time until Windows ends the program is now in `build_config.json` |
| One floor and no side branches until the Architecture milestone | Done. `TheNormalGameHasOneFloorAndNoSideBranches`. The test unlock is only in the Editor and in previews, not in any normal build |
| The cleanup tool protects the new save of the owner too | Done. `test_native_owner_save_folder_set_is_always_protected` |

**Check in a Windows program** (the normal game, built as "Dungeon Lord Switch Test", never with the real name): new start with 300 mana, first room, second floor locked, closing with the X (0.4 to 0.5 seconds, 8 times), reopening, 10 forced ends while it starts and plays (9 logs are kept), "Start a new dungeon", a dungeon of other rules (every file kept, compared by content; only the list from before is kept), a damaged save (offers the older copy, changes nothing before the choice), a last save that Windows refuses (question, then "Try again" saved and closed).

**What stays on purpose:** the preview form of the build with the test unlock, the speed check and the crash check, because step 14 and later previews need it. The plan said that it goes in step 13. The old start stays for its own tests only (product names with `B3B2 Smoke`, Editor and development builds), so that no old test had to be deleted or skipped. It goes with the old code after the merge.

**Limits of the forced crash check:** it ends the program, not Windows. A power cut can also lose what Windows has not yet written to the disk. That cannot be tested on this PC without cutting its power. The save asks Windows to write each file through before the next step.

**Two lists of known places were out of date since step 11b** and were not part of the test runs of that round: `InactiveNativeSuccessorHasNoNewProductionCaller` (the message about a slow save) and `EveryOtherWayToWriteANumberIsKnown` (the time shown after a wrong PC clock). Both places are harmless. The lists are corrected.

**Known limits of K6:**

- It recognises other rules only when the save is complete and has the same form of the records. A later change of `FineRecordKind.Version` needs its own recognition or a migration.
- When the save and both older copies are damaged, the game still offers only "Try again" (as before). The owner accepts this for now (2026-12-27). It must be solved before the first public release, see the next list.
- The kept folders (`.old-N`, `.refused-N`) are never deleted by the game.

### Step 14, the last tests (2026-12-27)

| Part | Result |
| --- | --- |
| The full regular suite, the affected tests and the three long tests on the final code | Every test of the inventory ran (3,420 edit mode, 4,887 play mode), except the three long tests in play mode, which run in edit mode only. The numbers, everything left out and everything that failed first are in the [packet for Review 4](Review-4-Packet-2026-12-27.md#s5-tests) |
| K9, the same bytes in the Editor and in the Windows program | Both floors full: the same bytes in all 47 parts of the save. The owner's kind of dungeon: the same bytes in all 48 parts of the save |
| The approved speed limits | All kept, with both floors full (90 seconds) and in the owner's kind of dungeon (30 minutes, memory did not grow). Usual wait after a building change: 0.5 seconds. Longest wait: 0.9 seconds, the limit is 1.5 |
| Execution plan, roadmap and PR text | Updated: what is finished, what is left out, what comes next |
| New "Access is denied" failures | None |

**Needed before the first public release (owner, 2026-12-27).** Rare problems with a save or a drive that a player does not meet in normal play go on this list. They are not built during development.

| Item | What is missing |
| --- | --- |
| **The save and both older copies are damaged, or the save is damaged after an update with other rules** (Review 4, R2) | The player must be able to start a new dungeon, and the damaged files must be kept. Today the only button is "Try again", so the player is stuck. After an update with other rules one damaged save is enough, because the older copies follow the old rules and cannot be opened either, even when they are whole. The proposal is written down: the way of K6 (copy byte for byte into a kept folder after the player has confirmed, only then make room) can be used for this case too |
| **Putting an old save aside fails** (Review 4, R3), for example because the disk is full or Windows refuses a file | The old save stays whole. But the screen shows the same message again without a reason, and every try starts one more folder `.old-N` of up to the size of a save. The game must say that it did not work and why, and remove or use again a folder that is not finished |
| A save of other rules whose records have another form | K6 recognises only the present form. Every later change of `FineRecordKind.Version` needs its own recognition or a migration |
| Which values may change without refusing a save | Every save holds the hash of the geometry and tuning file. A changed value means that the save is refused and a new dungeon is offered. That is allowed until the first public release |
| A power cut while saving | Not tested. The forced crash check ends the program, not Windows |
| Kept folders (`.old-N`, `.refused-N`) grow for ever | The game never deletes them. A player needs a way to see and remove them |

**The new screen (owner's plan).** These wait for it: L26, L27, L30, editing on an upright tablet with large letters, and the 7 old screen tests named in the [test table](Test-Migration-Table.md).

**Kept for later versions (owner, 2026-12-25)**

| Item | Needed for |
| --- | --- |
| **Write each thing only once in the result of a visit.** Today a result names every room and every thing on the way up to five times. The two copies of a result in the save hold the same facts | The save format version that splits the save by floor. **Needed before five floors:** with today's form the results of a dungeon with five floors do not fit |
| **A shorter pause after a building change (F12).** The dungeon stands still while the change is saved. Possible later: do not read old visits again (they never change), write each thing once per visit result, do not apply the rules twice, or let play go on while the save is checked (high risk). Measured on 2026-12-25: usually 0.5 seconds in the owner's dungeon, 0.84 with both floors full | Five floors and phones (owner, 2026-12-27). Accepted for two floors on a PC |
| Compare the save bytes of the Editor with an IL2CPP build | The phone version. IL2CPP is what Android uses. Its C++ tools are not installed on the reference PC, and nothing was installed for it |
| **A pause right after another one can be missed, and then the time away is not credited** (Review 8, R2). The save of the first pause can end the second one before the running dungeon has seen it. If the phone freezes the app just then and the player comes back later, the dungeon does not know that anybody was away. On a PC the program goes on running, so the dungeon sees the pause within about 20 milliseconds | The phone version. Check it with an app that the phone freezes just after a quick switch: leave, come back, leave again at once, and return after some minutes. Mana, research and recovery must be credited for the whole absence |
| The current game stores the same results in one document with a limit of 10,256 values and 5,392 list entries. With both floors full the calculation passes both. Not observed and not changed | Only if the current game stays in use. After the switch-over the native limits apply |
