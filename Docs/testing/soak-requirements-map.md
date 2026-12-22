# Soak requirements map and lever dispositions

This record supports the two-tier policy in the [qualification supervisor](qualification-supervisor.md#two-tier-regression-and-soak-qualification) and the dependency declarations in [`soak-dependencies.json`](soak-dependencies.json). It maps every requirement of the native retention disposition to the test that proves it. It then records which cost levers were applied to the six soak cases and why none removes a proof. Independent review decides applicability, soak membership and the flagged levers. Original campaign verdicts for PR #286 (`e28d119e`, `473620bd` and the superseded discoveries) are unchanged and stay as recorded.

## 1. Requirement sources

- The native registry section "Verified complete-state persistence root" ([registry](../planning/decisions/phase-8-fine-native-registry.md)) and its lines 21 and 31. Line 21: transcript retention across sustained concurrency, with no compact checkpoint and no assumed simultaneous vacancy. Line 31: proof of sustained transcript retention.
- The independent disposition of 2026-12-16 (five root conditions) and owner decisions 1 to 4 of the same date.
- The 2026-12-15 decision-log entry for the real transcript limit ([decision log](../../docs/planning/decisions/gameplay-decision-log.md)).
- Design revision 2, section 3.5.

Soak test names below are the PlayMode-visible names (`DungeonBuilder.M0.Tests.EditMode.H1F4RecoveryIntegrationTests.<Method>`). In the EditMode runner the same methods run as `DungeonBuilder.M0.EditorTools.Tests.H1F4RecoveryContract.<Method>`.

## 2. Requirement to proof

Soak cases are marked **S**. Regular cases are marked **R**. A requirement listed under both is proven in the regular suite at small scale and at the real limits in the soak case. Real limits (5,392 records, 1,376,846 bytes), threshold 48 and 12,288, and the run-history cap of 10 are used only where marked soak.

| ID | Requirement | Proven by | What the test asserts |
| --- | --- | --- | --- |
| R1 | Refusal at the real serialized limit with `ui.living.retention_capacity`; committed save, receipt and session unchanged; cold reopen exact | **S** `InactiveNativeTranscriptLimitRefusesAtTheRealCapWithoutEffectAndColdReopens`; **S** `H1FineTranscriptCapRefusesWithAPlayerFacingReasonChangesNothingAndStaysRecoverable` | The cap is 5,392; the next observation is refused with the reason; save, receipt, session bytes and file set are byte-identical; two cold reopens equal the retained publication. The second case asserts the same refusal reason and byte identity on the bench state |
| R2 | The cap is recoverable: a root verifies and publishes at the cap and play resumes | **S** `H1FineTranscriptCapRefusesWithAPlayerFacingReasonChangesNothingAndStaysRecoverable` | A root publishes from the retained segment, the transcript is empty after it and observations are accepted again |
| R3 | Sustained mixed inputs beyond the existing limit; transcript and save stay bounded | **S** `H1FineSustainedMixedInputsWellBeyondTheRecordBoundStayBounded` (registry line 31) | Cumulative records exceed the cap; the transcript stays below one quarter of the cap on every step; every save stays under the production byte limit |
| R4 | At least three root cycles under continuous overlapping two-floor occupancy at the configured threshold with real limits; no admission pause | **S** `H1FineSustainedOverlappingPartiesTakeRepeatedRootsAtTheConfiguredThreshold` (registry line 21); **S** the mixed run above | Six roots at the configured threshold; every root taken with parties present; admissions and observations accepted while a root validates; nothing abandoned |
| R5 | Admissions and observations accepted while a root verifies; unresolved expeditions carried across roots; pending transfers | **S** the overlapping-parties and mixed runs; **R** `H1FineStaleAndCompetingRootPublicationsAreRefusedAndCaughtUp` | Soak: admissions and observations during validation are greater than zero and expeditions are carried across a root. Regular: commands and observations proceed while candidates validate, a stale candidate is refused, a moved head is caught up and re-verified, two candidates for one head cannot both publish, and admission never paused after the root |
| R6 | Cold reopen exact after each root | **S** the mixed and overlapping runs; **S** `H1FineOccupiedRootGrowthPublishesEveryRootAndContinuesExactly` | A cold reopen of the rooted head equals the live head after every root |
| R7 | Old root and new root give the same complete state, outcomes and continuation, including after the run-history window rotates | **S** `H1FineOccupiedRootGrowthPublishesEveryRootAndContinuesExactly`; **R** the exact-runtime tests (section 3) | Eight roots at the history cap of 10; a no-root twin driven through the same wall time stays bit-identical |
| R8 | Root size bounded by content caps, not by refusal and retry | **S** `H1FineOccupiedRootGrowthPublishesEveryRootAndContinuesExactly`, `H1FineFullLayoutStorageAndRunHistoryAtTheirCapsRootReopenAndContinueExactly`; **R** `H1FineFullLayoutWithStorageFilledToTheRecordCapRootsReopensAndContinuesExactly` and the two storage-only cases | Every root publishes; the size plateaus once the history is full. A full layout with storage at the spatial record cap still roots |
| R9 | Threshold set by measurement of record count, bytes, root size and validation lag | **S** `H1FineRetentionThresholdMeasurement`; **R** `H1FineRetentionThresholdIsBoundToTheRecoveryContextAndTheQueryIsReadOnly` | Measurement rows for each mark. Lever L5 adds deterministic size assertions. The regular test binds the threshold to the recovery context and shows the due query is read-only |
| R10 | Every authoritative expedition state reached at a root (collecting, combat, landed, maintenance, pending transfer, transfer due, waiting for vacancy) | **S** `H1FineSustainedMixedInputsWellBeyondTheRecordBoundStayBounded` (asserted by lever L4); **S** the overlapping run (combat) | The mixed run asserts that each of the seven states is reached at a root |
| R11 | Interruption at every H1 stage around a root | **R** `H1FineRootTransitionRecoversExactlyFromAnInterruptionAtEveryStage` | Recovery at every durable stage lands exactly on the committed head or the root; a retried transition reproduces the same root; the receipt names the head or the completed root, never a mixture |

### Disposition conditions and owner decisions

| Item | Proven by |
| --- | --- |
| Independent causal verification before publication | **R** the stale and competing test and **R** the interruption test (`Verified` and `Proves` gate every publication); **S** every soak driver publishes only through a verified transition |
| Exact restoration | **R** `OccupiedRootRuntimeRecordIsBitExactWhereTheCodecIsNot`, `ManaReserveLastBitChangesTheRecordAndIsRestored`, `MalformedRuntimeRecordAndUncarriedMembersFailClosed`, `NestedNullsAreRestoredExactlyByTheRootAndByEveryFork`, `EveryRuntimeFieldIsSerializedCarriedOrJustified`; **S** the cold reopens above |
| Existing H1 authority (`fine.h1.accepted-input.root-transition.v1` receipt) | **R** the stale and competing test (the receipt binds the prior transcript) and the interruption test (the receipt names the head or the root) |
| Complete dependency preservation | **R** the exact-runtime tests; **S** the growth case (rooted branch equals the no-root twin) |
| Equivalent future execution | **S** the growth case; **R** `H1FineNativeFloorShellRequiresEntitlementAndPaysCanonicalBasis` (`QualifyOccupiedRoot` and `ProvesOccupiedTransition`) |
| Decision 1, threshold 48 and 12,288 | **S** the mixed, overlapping and growth cases run at the configured threshold; **R** the threshold-binding test |
| Decision 2, no gameplay restriction (no suspended admission, no vacancy requirement) | **S** the overlapping run (`RootsWithLiveParties` equals `Roots`, admission attempted on every step) and the mixed run; **R** the stale and competing test (admission continues during and after the root) |
| Decision 3, transitional replay limitation | **R** `NativeRetentionReasonsAreStableAndLocalized` and `FineDetachedForegroundSchemaTwentyThreeAdmissionRecordsNoNativeBasis` |
| Decision 4, two-PR split | Process decision; no test |

## 3. Coverage statements for review

- **Sustained progress without admission pause under interruption.** No single case combines sustained admission with an interruption at every stage. The two properties are proven by two cases and each is unchanged by any lever: sustained progress without admission pauses by the soak mixed and overlapping runs and by the regular stale and competing test; recovery at every stage by the regular interruption test. This is stated so the reviewer knows it is not one test.
- **Competing publications, stale validation and commands during validation** are proven in the regular tier (`H1FineStaleAndCompetingRootPublicationsAreRefusedAndCaughtUp`) and again at scale by the soak admission and observation counters.
- **No PlayMode-only behavior loses its only coverage.** The six cases are removed from the PlayMode and regular selections by category. Each runs unchanged in the EditMode runner under the Soak category. The PlayMode runner executed the same compiled methods in the Editor and added no PlayMode-specific behavior, because the methods call no player-only API. Independent review confirms this statement at each change of soak membership.
- **Seven regular cases carry a timeout of 900,000 ms or more.** They are listed with reasons in `reviewed_regular_long_timeouts` of `soak-dependencies.json`. Three of them (the 68-run profiles) measured over 300 s in retained campaigns and are flagged for reclassification review. They were not moved to Soak.
- **Short-form regular counterparts (lever L6) were not built.** The owner did not select L6 on 2026-12-17. Each soak entry records `no_counterpart_reason`. A scaled counterpart per case is an open follow-up.

## 4. Cost levers: disposition

Levers are those of the planning review of 2026-12-17. The owner decided them on 2026-12-17. No test name, namespace, real limit, threshold 48 and 12,288, run-history cap of 10 or assertion was removed or weakened. Every lever only adds assertions or removes duplicated work.

| Lever | Decision | What changed | Flag |
| --- | --- | --- | --- |
| L3 | Applied | `H1FineSustainedMixedInputsWellBeyondTheRecordBoundStayBounded` first targets cap + cap/20 (5,662 inputs) instead of cap + cap/4. It is still asserted greater than the cap. The run continues past the first target only while it has not completed at least three roots after the cumulative transcript passed the cap, or has not reached every authoritative state at a root. It never exceeds the original ceiling of cap + cap/4 | **Independent review** |
| L4 | Applied | The same case asserts that each of collecting, combat, landed, maintenance, pending transfer, transfer due and waiting for vacancy was reached at a root, and that at least three roots completed after the cap | Reviewed with L3 |
| L5 | Applied (measured: 321 s against 1,394 s retained) | `H1FineRetentionThresholdMeasurement` runs marks 25, 50, 100 and 200 by default. Marks 400 and 800 run on request with `DUNGEON_H1F4_RETENTION_MARKS=extended`. It asserts reference bytes within 3% of 4,650 B + 93 B per input (calibrated from the six marks of retained run 29, which fit within 0.2%), a candidate root at or under 605 KiB (since root format v2 this covers the document plus every record it references), and the save and candidate under the production byte limit. Timings stay measurements | **Independent review** |
| L7 | Applied | The inherited cap case and the bench cap case share one fill to the real transcript limit on the built two-floor bench state, not the minimal native save. The second case to run restores the durable directory bytes and the wall clock and opens the state cold. Every assertion of both cases remains. The restored state is compared with the live-built state | **Independent review** |
| L8 | Rejected by the owner | None | |
| L9 | Reported, not adopted | S0 measured about 16% of soak (section 5). Adoption needs the owner decision | Owner |
| L10 | Not applicable | Batchmode already ran Release code optimization (verified by `CompilationPipeline.codeOptimization` in every probe) | |
| L12 | Rejected by the owner | None | |

### L7 detail and the 48 KB figure

The planning review quoted a root at the cap of about 48 KB (retained `RECOVERED rootBytes=47896`). That figure is the rooted head of the bench state after an observation-only fill, which holds no live party and no run history. The 0.57 to 0.61 MB per publication after a root belongs to a different state: two live expeditions with the run-history window full (the growth case). The two do not conflict and neither is an assumption of the shared fixture, which fills with observation-only steps and so has the small root. The fixture uses the same bench state as the bench cap case, whose retained save at the cap is the one asserted below the production byte limit. Focused verification on the changed code (2026-12-17, Unity 6000.3.2f1 EditMode): the shared fill reached the cap at 5,388 steps and 5,392 records in 1,558 s. The refusal reason was `ui.living.retention_capacity`. The saved state at the cap was 699,949 bytes, below the production limit of 1,376,846 bytes. The rooted file after recovery was 48,148 bytes (`RECOVERED rootBytes=47896 rootFileBytes=48148`), which reproduces the 48 KB figure for a state with no live party. The 0.57 to 0.61 MB figure is the growth case with live parties and is covered by the growth case, not by this fixture. Elapsed: the bench cap case 1,633 s, including the one fill, and the inherited cap case 221 s, restored from the fill's directory snapshot, together 1,854 s against 2,654 s retained (-30%). The restored state opens cold at exactly the bytes the fill committed (asserted in the fixture).

The inherited cap case used a different time model (1 ms steps on a minimal save) than the bench (1 s steps). The proofs it keeps do not depend on step length: the refusal at exactly the real limit, nothing changed by it, no accepted time granted, and exact cold reopens.

## 5. S0 measurement (before any lever relying on it)

Unity 6000.3.2f1, batchmode EditMode, Windows, 600-step prefix of the mixed run and 1,500-step prefix of the cap fill, each on the real file system and in memory:

| Probe | Real file system | In-memory file system |
| --- | --- | --- |
| Mixed run prefix, 600 steps, 7 roots | 742.8 s | 607.3 s (-18%) |
| Cap fill prefix, 1,500 steps | 278.4 s | 130.7 s (-53%) |

The mixed-run time splits (real file system) into 483.5 s of cut processing (65%, 2,323 cuts), 146.1 s of verification and publication, 104.9 s of observation acceptance and 6.8 s of admission. Per-step cost rises with save size: about 0.5 to 0.8 s at 47 KB, 1.0 to 1.2 s at 428 KB and 1.3 to 1.8 s at 420 to 580 KB. The file system accounts for a constant 90 to 106 ms per step in the cap fill. Applied to the retained workloads, in-memory would save about 35 to 38 minutes of the 229-minute soak (about 16%). Evidence: the S0 evidence folder of the PR (`s0/S0-summary.md`).
