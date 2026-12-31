**Cross Spec Glossary of Invariants**

### 2026-12-10 Workshop successor precedence

Preserve single-writer, exact-once, deterministic capture and localized reasons. Apply the [workshop precedence map](../docs/planning/decisions/gameplay-decision-log.md#2026-12-10-workshops-110-and-lore-adoption) to weighted geometry, committed placement/progression, distinct evidence and mixed-time protection. Keep accepted schema 23/continuity 3/spatial 19 and pinned prior readers. Use lore and actual owner decisions without new writable representations.

**H1-F2 candidate amendment (2026-10-25):** [Eight approved directions/status](planning/h1-f2-time-provenance-paired-cuts.md) supersede contrary older proposed H1 wording. One compound accounted/passive boundary uses lastSavedUtcUnix plus its versioned fraction; there is no second W/cursor. Paired cuts distinguish captured, accepted and closed work, preserve C≤A and storage elapsed time, and reject ambiguous credit. Proposed schema 16 only permits zero-fraction legacy mode. Fractional settlement, original/residual recovery, episode closure, overload, H2 and O1 remain deferred. Independent review is required; H1 and Phase 7 are not complete.

**Combat C2 implementation status (2026-10-16, pending independent review):** The owner's Combat C2 implementation instruction approves schema 15's ninth `primary.monsterContinuity` owner: existing AssignmentId, individual level, integer HP and explicit revival-required state. Maximum HP/readiness and required reserve are derived from validated configuration; `StructureRuntimeState.ManaReserve` remains total mana. Injuries, vacant active-floor living-first recovery and whole-HP debits use the existing complete-save transaction, while spatial/custody authorities retain location and ownership. C2 does not activate Living Dungeon scheduling or reinterpret frozen C0/B1/B2 evidence. See [contracts, qualification and owner validation still required](testing/evidence/combat-c2/implementation-and-qualification.md); earlier dated schema and unapproved-design statements remain historical.


**Phase 6 final implementation status (2026-10-01):** PR #220 is merged at `e9f93b8d742ccaba38c7de32b776970006791d93`. Phase 6 is complete. Writable schema 12 includes `sharedFloorKnowledge`; lifecycle activation alone does not invalidate knowledge, while material gameplay-affecting floor changes make it inapplicable until fresh qualifying evidence replaces or reconfirms it. Knowledge-backed transitions and coarse durable aggregate reporting are complete; detailed transition causes remain same-session/transient.

**Historical Phase 6A3 implementation status (2026-09-29):** Floor 2 activation eligibility is a deterministic derived read-only result, not a second activation owner or persisted cache. It consumes the sole writable per-floor `ActivationState`, canonical prefix/order validation, duplicate-safe `ac_100` completion, production semantics, and independent `ActivationValid` layout validation. Eligibility additionally requires the same-floor required Entrance-to-Completion route to contain at least one room. Stable reason codes are identifiers rather than player-facing text. No activation mutation, passive-mana change, player control, or multi-floor run support is added; the existing run projection continues to reject a second Active floor.

**Phase 6A2 merged status (2026-09-29):** PR #216 merged at `45ac7da34bb4527b9b45fcaeb9ec5ec01d816e7f`; external review, automated qualification, Editor qualification, and Windows standalone qualification passed. See [Phase 6A2 evidence](testing/evidence/phase6a2-floor2-construction-inactive-editing/implementation-evidence.md).

**Historical Phase 6A1 implementation status (2026-09-28):** Schema 11 is the current writable target. Each persisted floor owns one explicit `ActivationState` (Active or Inactive), the sole writable activation authority. Frozen schemas 7–10 retain their historical shapes; the sequential migration chain maps every schema 10 floor to Active, preserves existing state and extension members, and creates no floors. Validation requires Floor 1 active and deeper active floors to form a contiguous prefix. Online and offline passive mana count only validated Active floors. Production still contains only Floor 1; Floor 2 construction, lifecycle actions, and multi-floor runs remain deferred.

**Historical Phase 3B2B status (2026-09-01), superseded by PRs #200–#202:** Schema-8 leaf deletion and returned-custody integration are present and under static review and required Unity validation. Phase 3 is not closed; Phase 4 remains unimplemented.
**Historical Phase 2B6B closeout status (2026-08-21), superseded by subsequent merged packets:** PR #195 activates schema 7 with `SaveMigration.LatestSchemaVersion = 7` and `LegacyCompatibilitySchemaVersion = 6`. Legacy schemas 1–6 use the production compatibility profile and the raw-before-legacy coordinator to migrate to canonical schema 7; native creation, canonical loading, transaction/recovery, and exact-byte canonical writes are live. The validated canonical graph/content state is the sole writable spatial authority, while `mvpDungeonPlacements`, `mvpDungeonFloorLayout`, and `mvpRoomSlotAssignments` are frozen read-only migration evidence; `dungeonLayout` remains independent writable nonspatial/economic state. The approved production-owned save workload profile is loaded from `Assets/_Project/Data/Production/Save/save_spatial_migration_limits.json`. Activation remains fail-closed outside qualified Windows Editor/Standalone local, nonredirected NTFS paths. Narrow Hall remains a repair-only legacy migration blocker, canonical placement omits it, and native R1→R2 structural construction remains deferred to Phase 3. Required automated, Editor, Windows Player qualification, and Windows x86_64 Development-build validation passed at `c4ba1f68985c18c2a6a62bcfd84c217e0cf07b06`; GD66 is complete pending merge of PR #195.**

**Historical Phase 2B6A status:** PR #194 is merged at `2bcc336f5fbbb9797f6f319f738e7b9f7d0613bd`; detached candidate construction, transaction/recovery, activation preflight, and Windows durability qualification are complete. Phase 2B6A adds a fail-closed Windows durability selector and activation preflight for Windows Editor/Standalone on local, nonredirected NTFS only. Live save schema remains **6** and schema 7 remains inactive. `SaveService`, `GameRoot`, native creation, canonical readers/writers, legacy writable authority, and ordinary gameplay remain unchanged; Phase 2B6B owns the final live activation.

*Dungeon Builder, locked global invariants*

| Status | Locked |
|----|----|
| Purpose | Prevent contradictions across system specs and ensure consistent implementation |
| Format | Human readable list, paired with spreadsheet checklist |

# 1. How to use this glossary

- Every new spec must list which invariants it depends on.

- Spec review must confirm that no invariant is contradicted.

- When a change is proposed, update this glossary first, then update dependent specs.

# 2. Invariants

## INV-01

Offline play is allowed, but purchases, events, leaderboards, research start, and research completion require online verification.

NEW paid acquisition evaluates the existing RestrictedActionType.Purchase gate using current GameRoot.IsOnline and VerificationPending before canonical mutation; offline/pending attempts are blocked without state changes. Returned owned-content redeployment is not a new purchase and remains outside that gate. Repeated MONSTER acquisition is allowed while MonsterCapacity remains: every successful acquisition charges again and creates distinct AssignmentId/sequence; capacity rejection charges zero. Stale-session protection is separate from intentional current-session repeated acquisition. Trap/loot same-option live placement remains unchanged pending explicit approval. StartingMana 40 and the eight approved prices remain config-owned. PR #203 changed no schema; schema 10 was introduced later by PR #209; Phase 6A1 advances the writable target to 11. See [final qualification evidence](testing/evidence/phase4-content-acquisition/static-review-evidence.md).

Referenced by: Spec 19, 25, 29, 33, 34, 35, 37

## INV-02

**Historical wording, amended for living-dungeon implementation by the 2026-10-12 owner design lock:** Offline adventurer outcomes may change numeric Heat, but cannot move Heat out of the tier established at the accepted offline interval boundary. Login must not apply a second run-derived rebound. Foreground-eligible contributions may cross tiers. Heat remains continuous and fractional; tier lower bounds are inclusive and the next tier's lower bound is exclusive, with no arbitrary epsilon or rounding.

Referenced by: Spec 7, 18, 25, 29, 35

## INV-03

Research progress continues offline, but completion is pending until online confirmation.

Referenced by: Spec 9, 18, 25, 29, 35

## INV-04

Saves store stable IDs and player progress. Numeric tuning resolves from current content tables.

Referenced by: Spec 19, 28, 33, 34

## INV-05

Authority model: server authoritative for premium currency, leaderboards, season dungeon, research timing, and primary dungeon when online.

Referenced by: Spec 25, 28, 34

## INV-06

Modifier stacking uses layered buckets with a single global order: base, heat, research, event or season, clamps and soft caps, rounding.

Canonical passive online mana resolves and rounds an authoritative mana/hour rate in that order, then converts it to a fractional configured-tick award. The current Research and Event/Season stages are neutral because no canonical effect authorities exist. Mana soft-cap support is configuration-owned and explicitly disabled without sentinel values until start/slope tuning is approved. The temporary configured `MvpBaselineCoreLevel` of 1 is not persisted progression. Active floors come from validated canonical spatial state, heat from `StructureRuntimeState.Heat`, the wallet from `StructureRuntimeState.ManaReserve`, and capacity from structural economy configuration. Future offline mana must consume this canonical applicable mana/hour result rather than reimplement its formula.

Canonical offline passive mana consumes that same applicable online mana/hour result at the validated configured base efficiency of 15%, preserves fractional wallet precision, and applies one capacity-clamped grant for exact valid forward elapsed time. Offline mana has no duration cap; the existing 86,400-second scaffold is diagnostic-only. Invalid/backward timestamps fail closed. Heat and active simulation remain frozen. The wallet and consumed save timestamp publish only after one detached current-schema candidate—schema 10 at the PR #210 baseline—is atomically persisted and durably read back. Structured result evidence is available for future security monitoring without becoming gameplay authority or a claim of reliable clock-cheat detection.

**Living-dungeon amendment (2026-10-12):** The mana paragraph above remains the authority for passive offline mana. Its statement that active simulation is frozen is superseded for future party simulation: parties progress and may produce individually eligible outcomes during valid offline time. Offline-created parties use the canonical formula to evaluate mana logically available at admission; historical evaluation issues no grant, replays no online ticks and creates no wallet. No change to the existing 15% base efficiency or one-time capacity-clamped grant is approved.

Referenced by: Spec 30, 18, 21, 32

## INV-07

Seasons run in a separate season dungeon and override identity effects inside season rules.

Referenced by: Spec 22, 31, 32

## INV-08

Event state changes apply only after online verification. Runs in progress complete under rules active at run start.

Referenced by: Spec 29, 32, 35, 37

## INV-09

Telemetry is tied to account sign in when linked. Retention uses D1 and D7 with at least 60 seconds active time.

Referenced by: Spec 18, 28, 33, 37

## INV-10

If rollback is detected: force cloud pull, disable offline grants, and lock research until online verification.

Referenced by: Spec 25, 28, 35

# 3. Enforcement

- Primary enforcement is during spec review.

- QA scenarios in Spec 37 must cover invariants that involve offline, saves, time, and event boundaries.

- Telemetry in Spec 18 and Spec 37 provides observability for invariant compliance.

## ADDENDUM – POST AUDIT LOCKS

INV-11 Heat Model Definitions

Heat Tier is the configured continuous numeric interval over the valid configured Heat domain. The lower threshold is inclusive; the next tier's lower threshold is exclusive, and the final tier is bounded by the configured valid maximum. Heat State is the numeric Heat value, including fractional values. Do not quantize, round, or introduce epsilon to assign a tier. The current active configuration begins at `HeatPeaceMinimum = 0`; the v3 spec's -15 minimum is historical, not active. Negative-Heat support and its tier mapping require a separate future design/configuration decision and are not activated or silently clamped/discarded.

**Living-dungeon amendment (2026-10-12):** The older “one Heat State step” login rebound rule is superseded for offline adventurer outcomes. Their numeric effects are applied subject to the tier fixed at the accepted offline interval boundary; prevented excess is discarded and never banked. A separate rebound requires independent approval. Existing foreground Heat behavior and the retained two-stage run Heat/cooling composition remain unchanged.

INV-12 Dungeon Editing Save Safety

During the Phase 7 production editor, each accepted discrete draft mutation is queued for ordered persistence to separate non-authoritative draft storage; continuous pointer/drag frames are transient. Presentation may lead persistence. The live acknowledged prefix advances only after the required persistence operation reports success. An uncertain result enters an explicit localization-backed durability-unknown failure state, preserves evidence, leaves live acknowledgement unchanged, blocks Save Changes, and neither mutates canonical gameplay nor spends or reserves resources. Restart recovery determines the recoverably committed predecessor-complete prefix from explicit, internally consistent transaction commit evidence bound to candidate identity, baseline, sequence and predecessors; candidate bytes alone have no commit authority. Recovery may resolve an unknown outcome as committed even when the previous process did not observe success. It does not reconstruct historical callbacks, choose the newest parseable file, create a predecessor hole, or guess between contradictory states. If only the predecessor is proven, recover it; if no unique trusted prefix can be established, fail closed. An unacknowledged presented suffix may be lost, but need not be discarded when conclusive commit evidence survives. Save Changes requires a completely live-acknowledged or validly recovered committed draft, then final validation/economics and one separate atomic canonical commit; failure applies nothing and preserves the durable draft.

INV-13 Offline Crafting Constraints

Offline crafting must be deterministic, non-premium, and non-gating.

Economy-impacting crafting must be marked pending verification.

INV-14 Telemetry Reliability Rule

Telemetry may buffer offline and upload idempotently.

Strict acknowledgment applies only to economy-critical mutations.

INV-15 Dungeon Floor Spatial Validity

Every active dungeon floor must remain within its configured spatial capacity, and every active room must be reachable from that floor's entrance through a valid saved same-floor route graph.

Physical tile footprints are the geometry, fit, occupancy, overlap, and used-floor-space authority. One occupied active structure tile equals one used floor-space unit. Rectangular bounds define legal coordinates, and final available capacity cannot authorize placement outside them. The exact buildable-tile unlock/expansion and modifier model remains an authored gate; it must not introduce weighted space. Mana price and content-specific capacities remain separate, content-owned concepts. Graph ordering is deterministic; saves use stable IDs.

Numbering convention: post-audit invariants continue the glossary sequence; therefore the spatial invariant following INV-14 is INV-15, independent of its owning specification number.

Referenced by: Spec 38, 19, 28, 30, 36, 37

## Living-dungeon owner-approved amendments (2026-10-12)

**Authority:** [Living Dungeon Owner Design Lock](../docs/planning/decisions/living-dungeon-owner-design-lock.md), approved 2026-10-12 against verified baseline `39ed8aa160aef65f874cc8cc5609002c8fb5e9a4`. Its decisions govern future living-dungeon implementation where older wording conflicts. Historical wording/evidence is preserved; only the clauses named below are superseded. Existing foreground behavior and unrelated online requirements remain unchanged.

### INV-02 — Offline Heat

Supersedes “Heat is frozen while offline” and “on login, heat may rebound” for future party outcomes. Offline adventurer outcomes may change numeric Heat while remaining inside the tier held at the accepted offline interval boundary. No second run-derived login rebound is applied. Foreground-eligible effects retain foreground tier-crossing eligibility. Fractional Heat and continuous inclusive-lower/exclusive-next-lower tier membership must be preserved without epsilon or rounding. Spec 25's normal online-restriction list is unaffected.

### INV-06 — Modifiers and passive mana

The existing canonical offline mana rate, 15% base efficiency, fractional precision, single capacity-clamped grant, and atomic persistence remain unchanged. Historical mana at an offline party's admission timestamp is a read-only logical evaluation; it must not create another grant, replay online ticks, or create another wallet. The statement that active simulation is frozen is superseded only for future party simulation. It does not authorize a change to passive mana.

### INV-11 — Heat tier continuity and foreground/offline attribution

Tier is continuous numeric membership over finite values valid under the applicable configured Heat range: lower bound inclusive, next tier's lower bound exclusive, final tier bounded by the configured valid maximum. Preserve fractional values; no arbitrary epsilon or rounding. The current active range begins at `HeatPeaceMinimum = 0`; the old -15 minimum is historical design text. Negative-Heat support and its tier mapping are a separate future design/configuration decision, not currently active. The accepted offline interval's tier boundary constrains offline contributions. Excess is discarded. For mixed-period runs, attribute effects to their causal periods; foreground-eligible effects can cross tiers, offline effects cannot. Mapping aggregate bonuses and both cooling stages remains an implementation contract; retain M6-FU0's two-stage foreground composition and do not invent coefficients or formulas.

### Living-dungeon simulation, persistence and scope invariants

- Deterministic configured automatic arrivals; actual-geometry movement duration; configured interaction duration; deterministic logical event ordering independent of frame/floor selection; incremental authoritative consequences even if paths are planned ahead.
- **Amended by the owner on 2026-12-31, from step 2 of milestone 4 on:** a floor is fixed for a party from the moment the party sets out for it, not the whole dungeon at run start. An edit then also counts for parties inside that have not set out for that floor. A floor that a party is on, has left or has set out for never changes for this party. Rules, party members and chosen depth stay fixed at run start. This applies to every statement in this glossary that binds an active run to the run-start dungeon. Until it is built, the next statement describes the game. [Decision](../docs/planning/decisions/gameplay-decision-log.md#2026-12-31-milestone-4-architecture-and-five-floor-progression).
- Immutable run-start dungeon/rule inputs and compatible historical executable behavior; edits affect later runs. Selected-floor presentation is optional to simulation and may use historical route/geometry overlays.
- Exact deterministic offline event processing with bounded resumable batches and only mathematically equivalent acceleration. Arbitrary hourly sampling/extrapolation is not approved authority. A measured coarse model needs explicit owner approval and exact-reference comparisons.
- A single eventual canonical save authority owns active parties, scheduling and catch-up. Schema 14 is provisional only pending schema/migration review. Persistence failure recovers a proven committed prefix without duplicate settlement, fabricated events or a competing journal.
- Offline outcomes and objectives are individually eligibility-classified. Applicable survivor knowledge and abstract loot extraction are eligible subject to existing restrictions; restricted rewards/research/gated actions retain verification requirements.
- Draft editing remains available during catch-up; commits cannot retroactively change an earlier run (with the amendment of 2026-12-31 above: a floor that the run has already fixed). No run-derived login rebound overlays offline-run Heat.
- Spec 17's prohibition on offline raids and permanent losses to the player's dungeon remains in force. Only approved ordinary adventurer-party activity and individually eligible outcomes may advance offline; no new destructive player-dungeon consequence or raid mechanic is authorized.
- Spec 29's classification remains: foreground play is active without internet; background and closed-app intervals are offline and use the approved offline policy. The superseded freeze applies to party simulation and offline numeric Heat, not to this time classification.
- Spec 16 regional population/cohort lifecycle is deferred for MVP. A stable run ID or admission queue is not a regional cohort implementation.

See the design lock's approved decision list and open implementation contracts for details. The roadmap's A/B/C sequence is recommended dependency order, not a fixed PR count.

### Phase B2 implementation boundary (2026-10-13; merged PR #235)

The approved B2 schema/migration direction is implemented as schema 14's eighth canonical `primary.livingDungeon` owner. Existing seven owners and frozen schemas 7–13 remain authoritative. Trusted checkpoint pins, shared run-history allocation and resumable integer-clock scheduling use the existing detached complete-save transaction. Profile A's two-active/four-retained values remain technical qualification, not gameplay occupancy. The pre-merge review status in the linked original qualification is historical. This does not activate production automatic arrivals or offline progression. See the [implementation contract](planning/living-dungeon-phase-b2-implementation-contract.md) and [qualification evidence](testing/evidence/living-dungeon-phase-b2/qualification.md).

**Schema 14 supersedence:** The statement above in the 2026-10-12 Living-dungeon amendments that schema 14 was provisional accurately described the design-lock stage at that date. Merged PR #235 subsequently approved and implemented schema 14 as the writable baseline, including the eighth canonical `primary.livingDungeon` owner and explicit 13→14 migration; schemas 7–13 remain frozen authorities. That merge supersedes the earlier provisional status for the B2 save contract only. It does not approve future combat monster-state, protected-reserve, occupancy, or settlement persistence, nor a new schema or migration for those additions; those still require separate review.

Structural capacity, admission demand and technical processing/storage bounds are independent concerns. Initial two-active/four-retained qualification limits are versioned configuration, not permanent gameplay ceilings. The owner scenarios (25 attractive floors/20 parties and 100 dangerous floors/2–5 powerful parties) remain architectural requirements without approved capacity/attraction formulas. Current B1 checkpoint storage exceeds Profile A for the synthetic scale workloads; production floor/content qualification and storage/performance approval remain dependencies. Terminal records are retained unconsumed until a later approved economic settlement/retirement contract.

## Combat and reserve-backed recovery owner-approved amendments (2026-10-14)

**Authority:** [Combat and Reserve-Backed Floor Recovery Owner Design Lock](../docs/planning/decisions/combat-and-recovery-owner-design-lock.md), approved against verified `main` baseline `1a6861c1a77493822540b051c5d1db739d68e39e`. This amendment governs future combat, monster recovery, mana reserve, and floor occupancy where earlier future-facing language conflicts. Historical evidence, frozen outcomes, and existing foreground authorities remain unchanged.

- Combat begins with a new versioned deterministic implementation for new manual runs. Each eligible living combatant initially gets one action per round in deterministic initiative order; defeated combatants cannot later act. Geometry/configuration govern engagement capacity, attack eligibility, range, and line of sight. Solid barriers block ranged line of sight; allies do not automatically do so. C0 emits chronological authoritative evidence; presentation never resimulates it.
- C0 is run-local monster HP/defeat and does not change writable schema or B1 executable/checkpoint semantics. C1 is read-only graphical replay. C2 requires reviewed canonical monster-state and reserve persistence, stable identity, vacant-floor recovery, and atomic retries; schema/identity representation remains unapproved.
- MVP permits at most one party on each floor. Parties may occupy different floors; a descending party waits at an occupied destination. No automatic recovery, healing, revival, trap reset, or reusable loot replenishment happens while a party occupies its floor.
- Vacant floors may automatically recover injured/defeated existing monsters toward configured readiness when affordable. Preserve identity and progression. Partial funding restores functional readiness first in stable order; outstanding work stays pending and retries only while vacant. Automatic replacement with a new identity is superseded; it is a separate future option. Offline-attributed monster injuries/deaths create no new permanent dungeon losses or lasting recovery costs, without erasing foreground injury or legitimate prior costs.
- One canonical total-mana wallet remains. `StructureRuntimeState.ManaReserve` is a spendable wallet, not implemented protected allocation. Future required reserve is a configured global protected floor; usable mana is `max(0, TotalMana - RequiredReservedMana)`. Ordinary spending respects it; authorized recovery may debit total mana once without reducing the obligation. MVP construction/upgrades must afford direct cost plus added reserve obligation. Preserve existing mana sources.
- B2's two-active qualification profile is technical only. Living Dungeon activation additionally requires automatic admission, durable waiting, exact-event settlement, offline protection, and existing specified run-event mana. The 2026-10-12 Living Dungeon Heat, exact progression, canonical ordering, and no-offline-permanent-loss invariants remain binding.

These are approved but unimplemented directions. See the lock's supersedence map for clause-specific precedence. This addendum makes no schema or migration change beyond the already implemented B2 schema 14 boundary described above; combat monster-state, protected-reserve, occupancy, and settlement persistence/migration remain unapproved.

<!-- P8-00-2026-10-20 -->

### Phase 8 owner-approved design precedence (2026-10-20; after merged PR #245)

**Future Phase 8 precedence summary (D01–D201; v41):** one canonical wallet/protected obligation; paid **two-track** General+Blueprint research; offline-first locally validated **MVP** research with **real backend online verification before public production release**; ranked Floor 1–5 Architecture permission with explicit `ac_100` historical entitlement migration; nonexclusive form/class research and event-evidenced achievements; boss same-name strongest-only effect; item-origin cost/provenance, safe paid stock/refill and exact-once limited failed-extraction refund; separately paid trap replacement/reset/recharge; one narrow linked Ward/room-loot co-location; authored Pillar opacity distinct from traversal and Flooded water logical-time slowdown; authentic **exact eligible offline** event processing and normal save/localization/workload constraints. These are **design and implementation gates**, not a statement that current #245 implements Phase 8. Later approvals explicitly supersede D46 (D174), D47 (D106+), D54 (D92), D160 (D166/D171), D163/D164 (D172/D173), D184's previously open count (D201), D193 unconditional no refund (D195/D197), and D199's cost-open text (D200). This is not a new writable authority or a rewrite of historical evidence. See [Phase 8 owner lock](../docs/planning/decisions/phase-8-owner-design-lock.md).

## 2026-12-01 Phase 8 workshop reconciliation

The post-#279 [baseline contract](planning/phase-8-trapcraft-checkpoint-contract.md) is schema 22, spatial registration 19. Older dated baseline entries retain their historical scope. Workshop adoption governs future Milestones 3–5 through [DL-GAME-028–036](../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption). Keep one wallet and one derived protected reserve, using the effective researched Core rank only once for capacity and the passive Core term when Architecture ships. On eligible vacant active floors settle monster recovery, eligible paid trap restoration, then future loot refill. Paid base, progression, stock, restoration and terminal refunds retain distinct original actual provenance and exact-once receipts. Use canonical event ordering, immutable admitted configuration/stats, and reviewed live continuity for mutable deployed identities and paid stock. Save/rule versions, explicit supported migrations, fail-closed preservation and historically executable replay remain required. Local MVP Research is distinct from public remote verification. Exact offline adventurer effects follow integrated foreground mechanics.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

Under DL-GAME-037–043 use one attributable statistical recruitment/admission boundary, one canonical actual-level combat/stat/effect authority and one terminal settlement. Separate actual injury, counterfactual eligible mitigation credit, released action power, knowledge provenance and payment. Preserve frozen B1/C0/#279 versions, immutable admitted state and exact committed recovery. Legitimate technical retreat is conditional and adverse evidence. No fabricated observed run, hidden knowledge, unauthenticated reward or duplicated obligation.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
