# Dungeon Lord: Architecture and Five-Floor Progression Decision Register

Version: 0.7 | 2026-11-30 | WORKSHOP COMPLETE: A1–A6 owner-approved; A5 provisional numerical baseline; A2.C2 conditional environmental affinity delivery; implementation and qualification pending

## Closure disposition

All workshop groups are approved. This is a design and provisional configuration lock, not an implementation or merge approval. A2.C2 remains an explicit conditional scope gate. The approved baseline workbook is unchanged. The separate `Dungeon_Lord_Architecture_Development_Handoff_v1.0.md` is an entry point for the future independent implementation review. Reconcile the owner-approved workshop decisions into the canonical repository decision log and specifications when implementation is authorized; do not treat either Markdown file as a competing runtime or permanent specification authority.

## Governance and baseline

Working capture for eventual reconciliation into the canonical Gameplay Decision Log, not a second permanent authority. Temporary workshop IDs are not repository decision IDs. No implementation, repository changes, merge approval or qualification implied.

Repository: gdg3417/Dungeon-Lord; main independently verified at `9c4a65517325392cc06416a460dd89602a43b2f4`. PR #278 merged at this SHA. PR #279 Research and playable Trapcraft progression was initially open at head `85cd847a7fdecd5dcf767c0f1394bb2eadbd4111`. At A6 review, main was reverified unchanged and #279 remains open, unmerged, at head `30abd89d34098c7f4da33b0a4bde71362e12ada6`. Only open PR returned at initial review; full PR inventory not refreshed at workshop closure. This is the last verified workshop checkpoint, not a fresh closure-day repository audit. This is a metadata check, not a PR review or qualification verdict. Reverify dependencies before implementation. Monsterology v0.7 register read; M1–M7 approved, M6 provisional and implementation pending. The prior balance workbook was intentionally not reopened per owner instruction; request only specific inputs if needed for A5.

## Sources and precedence

- `AGENTS.md`; `docs/development/codex-development-rules.md`; `docs/planning/post-gd60-mvp-execution-plan.md`; `docs/planning/phase-8-dependency-roadmap.md`.
- `docs/planning/decisions/gameplay-decision-log.md` (especially DL-GAME-002, 004–009, 012–014, 018–020, 024, 026–027); `phase-8-owner-design-lock.md` §§3–4, 8–10, D174–181; `phase-8-decision-traceability-index.md`; `docs/planning/phase-7a0-graphical-dungeon-editor-design-lock.md`.
- `Docs/38 - Dungeon_Floor_Spatial_Capacity_and_Route_Graph.md` §§6–10; `Docs/09 - Dungeon_Progression_and_Research.md` §2 and dated addenda; `Docs/01 - Mana System v3.md`; `Docs/30 - Formula_Framework_and_Modifier_Stacking_Rules.md`; `Docs/Cross_Spec_Glossary_of_Invariants_UPDATED.md`.
- `Docs/Dungeon_Builder_Architecture_Spec_v1.md`; `Docs/Dungeon_Builder_CoreTech_Spec_v1.md`; Monsterology Decision Register v0.7 M1–M7.
- Production evidence: `ContentAuthoring/DungeonSpatial/tables/floors.csv`, `floor_allowed_rooms.csv`, `floor_allowed_corridors.csv`; `Assets/_Project/Resources/floor_construction_profiles.json`, `structural_economy.json`, `passive_online_mana.json`; `Assets/_Project/Data/Production/Research/Dungeon_Builder_Research_Export_Bundle/{architecture,coretech}/research_nodes.json`.
- Code inspected: `Assets/_Project/Scripts/Gameplay/DungeonSpatial/FloorConstructionAuthority.cs`, `FloorLifecycleAuthority.cs`, `FloorActivationEligibilityAuthority.cs` (search excerpt), `Assets/_Project/Scripts/Economy/CanonicalPassiveManaService.cs`, `Assets/_Project/Scripts/UI/ProductionDungeonFloors.cs`, `Assets/_Project/Scripts/Gameplay/RunSimulation/ActiveFloorRunSnapshot.cs`. Source review is targeted, not exhaustive; full save/workload and multi-floor simulation integration audit remains pending.

## Existing approved rules (not new votes)

| Reference | Rule | Disposition |
|---|---|---|
| D174, D01–04 | Unified ranked Floor 1–5 Architecture permission; individual timed/start-paid projects; claim only grants permission | Approved; legacy ac_100 entitlement/project/cost compatibility required |
| D175–176, Spec 38 §9 | Floor 5 noticeably larger; no compulsory boss or floor-based level cap; freely chosen floor composition | Approved |
| D177–181 | Pillar Chamber blocks motion and ranged LOS; Flooded Basic Room delays logical traversal; separate research unlocks | Approved historical geometry/effects; A2.C1 now supersedes separate research unlocks with one MVP batch; authoring and implementation pending |
| Spec 38, construction amendments | Explicit construction and activation, contiguous active prefix, distinct envelope/capacity/occupancy, one required route and at most one approved optional corridor detour; no generalized loops or freeform terrain painting | Approved; production two-floor baseline |
| D106–109, D138, D196 | Independent General/Blueprint tracks; upfront usable-mana research spend, explicit once-only claims, eligible elapsed time; local MVP vs public verification | Approved; verify #279 final contract |
| DL-GAME-004–009, 012–014, 018–020, 024, 026–027 | Existing atomic renovation settlement, paid provenance, content lifecycle, length-qualified trap research, map-first geometry and room-based combat | Preserve; reconcile later dependency implementations |
| Monsterology M1–M7 | Separate monster level caps (provisional 5/10/15/20); no floor cap; identity/injury/payment preservation; protected reserve; targeting/LOS/effect rules; optional bosses | Approved design; implementation pending |

Supersedence: D174 supersedes D46 and the standalone future Floor 2 permit followed by separate unrelated ranks; do not erase legacy ac_100 evidence. D106–109 and D138 supersede historical single global slot, research-duration reserve and low-mana research pauses. D196 local MVP eligibility does not equal production online verification. The older optional branch-room language is limited by Spec 38's optional dead-end corridor contract. Old immediate canonical edit-save wording yields to the acknowledged draft/atomic Save Changes amendments. Older minimum summon-level and floor-based monster assumptions do not supersede Monsterology. Mana Farm is explicitly excluded through initial public release; H2 paused. A1 now selects fixed floor envelopes and capacity for MVP, research-based core progression, and removal of the historical Room Reinforcement concept. These decisions supersede contrary older MVP upgrade and reinforcement directions. Initial Core Tech rank effects and numerical progression are provisionally approved in A5; unapproved legacy effects remain excluded.

## Verified current production anchors

| Floor | Envelope | Structural capacity | Construction mana |
|---|---|---:|---:|
| 1 | 12 × 12 | 60 | Starter |
| 2 | 14 × 14 | 80 | 450 |
| 3–5 | Not authored | Not authored | Not authored |

Basic and Rectangle Rooms 100 mana each; Large Chamber 200; Straight Stone Corridor base cost 5; configured structural refund fraction 75% subject to actual eligible retirement/settlement. Wallet capacity 1,000. Passive core baseline level 1; 2 mana per core level per minute; 1 per active floor per minute; heat factors Peace 1.0, Notice 0.95, Concern 0.85. These are current data, not new balance approvals. Architecture export contains ac_000 (300s), ac_100 (3600s), ac_200 (1800s), ac_300 (1800s); export marks time values placeholders, and includes a non-content note row. Core Tech export has ct_000, ct_100 reservoir, ct_200 efficiency, ct_300 reserve buffer; exported nodes are not proof of active effects. Current construction code explicitly restricts production to Floor 2/ac_100. Lifecycle authority checks increased required reserve and cascades deactivation; active prefix includes Floor 1. Passive calculation uses fixed baseline core level and configured wallet cap. No verified five-floor production qualification.

Historical composition guidance (not hard counts): F1 2 rooms/0–1 corridor; F2 3 rooms/1–2 corridors; F3 3–4 rooms/2–3 corridors; F4 4–5 rooms/3–4 corridors; F5 5–6 rooms/~7–9 combined buildable route pieces; fixed structures excluded from piece counts.

## A1: Expansion and dungeon core progression (approved 2026-11-30)

### A1.01 — Floor research prerequisites (B)

**Owner decision:** Claim the preceding research rank and construct and activate the preceding floor before starting the next rank. Owner rationale: “No reason to unlock floor 4 if you haven't even built out floor 2.” No additional adventurer achievement gate. Carry forward the proposed start-time eligibility check; subsequent deactivation does not revoke permission or cancel already-paid research. Claim grants permission only. Existing ac_100 entitlement/project/cost compatibility remains mandatory.

**Implications:** Connect progression to actual building and legal activation without forcing a specific combat outcome. Derive eligibility from canonical state, not a duplicate milestone cache. Verify before/after activation, deactivation during research, save/reopen, claim once, no duplicate payment, legacy mapping. References: D174, Spec 09, Spec 38 §9.

### A1.02 — Earlier-floor expansion (A, owner refinement)

**Owner decision:** Fixed authored envelopes and structural capacity per floor for MVP. Owner likes both B (increased capacity within existing bounds) and C (increased physical envelope and capacity) as possible future expansions via research, likely very expensive and long research. Neither future option is a commitment or authorizes scaffolding.

**Implications:** Renovation and stronger content improve earlier floors without dynamic structural capacity progression. Preserve distinct constraints and meaningful Floor 5 milestone. Test legal varied compositions, bounds/capacity rejection, renovation and refund preservation. Supersede contrary MVP interpretations of optional growth in Spec 38 §§3,9; retain future expansion possibility. References: D175, Spec 38.

### A1.03 — Core progression and wallet capacity (A)

**Owner decision:** Core upgrades/level ups should be research-based; approve ranked Core Tech progression rather than automatic core advancement. Carry forward the proposed floor-related eligibility ceiling, permanently earned core level and storage capacity, passive core-level contribution under Spec 01, no combat bonus, and no loss of earned ranks on deactivation. Rank count, prerequisite floor milestones, costs, durations and storage are provisionally approved in A5; retain existing generation coefficients. Reconcile historical ct_100 reservoir with a single capacity progression model; no double stacking. Make needed storage headroom available before construction that requires it.

**Implications:** One effective capacity authority across all spending, credit, recovery, refunds and save validation; no second wallet or independently writable rank. Preserve historical receipts, in-flight research, and captured rules/time provenance. Test affordability under reserves, capacity clamps, no automatic grant of mana on upgrade, deactivation and reopen, repeatable cycle rejection, migration and time boundaries. References: Spec 01, Spec 09 §§2–3, Core Tech §6, Spec 30, M6.03.

### A1.04 — Remove historical Room Reinforcement I (D, owner modification)

**Owner decision:** Remove the Room Reinforcement concept from the planned research/gameplay catalog rather than defer or repurpose it. Owner does not see a meaningful use or implementation for it. The historical Architecture Spec §6 and ac_200 export described a small durability/stability effect without a defined gameplay loop. Supersede that planned research entry. No paid no-op, speculative structural durability, damage/repair, future reserved slot or repurposed ID. This does not prohibit independently designing a meaningful new mechanic in a future owner-approved expansion.

**Implications:** Preserve historical documentation and supported saved completion/in-flight evidence; explicitly review compatibility and do not delete history, silently grant a different effect, or double-charge. Retire/deprecate the catalog entry safely; validate absence from selectable new research, supported legacy mapping and stale project handling. No exact migration encoding approved. References: Architecture Spec §6, ac_200 export, stable ID/save guardrails, DEV-05.

## A2: Structural and environmental content (approved direction; conditional movement affinity delivery gate)

### A2.01 — Environmental research tiers (A2.C1 A approved)

Owner: different environmental rooms should have different unlock tiers; suggests initial MVP rooms unlocked in a batch, later rooms require new research rather than automatic entitlement. Approved direction: staged environmental progression; do not automatically grant future room releases via completed existing research. Approved C1: one initial Environmental Architecture I project grants Pillar Chamber and Flooded Basic Room together after Architecture Fundamentals and applicable introductory gate, without a floor-index restriction. This explicitly supersedes the separate-research portion of D177–181, not the distinct room definitions or effects. The earlier separate-project alternative is not selected. Names illustrative. Higher future tiers and individual specialized branches possible, no future room or tree commitment. Stable permissions and claims, versioned entitlement membership, no hidden floor index restrictions, no accidental future grants. Verify locked/claimed placement on legal floors, save/reopen, one payment per project, migration and content eligibility. Research cost and duration are provisionally approved in A5.

### A2.02 — Individually authored room specialization (owner refinement approved)

Owner supports a mixture of ordinary sidegrades, premium rooms and highly specialized rooms; pillars may reduce trap/loot space while changing combat. Future examples: loot/trap-only rooms and aquatic habitats for creatures that cannot be placed on land. MVP retains three ordinary rooms and two environmental rooms; no extra room type, lava, lake, elemental damage, global cover bonus or habitat mechanic added. Limited movement-only affinities remain conditional under A2.C2. Pillars block movement and ranged LOS in both directions; water delays authoritative logical movement. Each room owns authored dimensions, capacity, usable/blocked tiles, placement eligibility, connections, cost and effects; no universal formula or guarantee that all environmental rooms must reduce capacity or improve it. Preserve initial 40% ordinary-content occupancy authoring constraint unless explicitly amended; gross structural space, usable tiles and category capacities distinct. Exact profiles A5. Test useful alternatives, LOS in both directions, melee access, rotation, legal placement and route validity. References D177–181, Spec 38, DL-GAME-020, M3–M4.

### A2.03 — Placement on shallow-water cells (A MVP; B long term approved)

Ordinary monster starting positions, traps and loot nodes on dry usable tiles only for MVP; both creature types may traverse shallow water. Long-term authored content-specific terrain eligibility (including possible water-only habitat), distinct from traversal capability and preference. No aquatic roster expansion now. Existing reserved-tile mechanism excludes traversal and cannot represent water as such. Verify rotation, reposition, invalid placement, traversal, replacement rejection/preservation, atomicity and save/reopen.

### A2.04 — Path preference (B approved)

Choose least logical movement time within existing required goals (loot/exit and applicable engagement approach); deterministic canonical tie breaks, no hidden trap foresight or new route objectives. Bounded weighted local pathfinding, dry-only regression, authoritative actual path and time evidence. Test wet shortcut vs dry detour, equal-time ties, unavoidable water, rotation, checkpoint/restore, actual elapsed time and no duplicate settlement. References D178, Spec 38, IntraroomTraversal, Spec 30.

### A2.05 — Environmental capability and preference (C long-term direction; A2.C2 conditional delivery)

Owner prefers distinct monster-family and adventurer-class terrain advantages/disadvantages and adventurer interest/avoidance (e.g. fire mage attracted to fire/lava theme or heavy tank avoids water). Separate placement eligibility, movement/combat capability and recruitment/descent preference; no automatic implication between them. Future preference must consume legitimate outside-world knowledge, not secret canonical layout. Long-term direction only, not approval of a particular class, family, modifier, elemental system, recruitment formula or terrain type. Owner clarification: prefer class/family differences sooner than later if they will not substantially delay development. Do not record blanket deferral or unconditional MVP commitment. Recommended delivery gate: include limited configured movement-only affinities for existing classes/families in MVP if final Monsterology and time-bearing movement support them as a contained extension of the same configuration, simulation, snapshot, save and validation authorities. If not, deliver shared configured shallow-water movement cost for all actual time-bearing creature movement first and propose the earliest dependency-correct follow-up; explain tradeoff to owner before final implementation scope is locked. No new creature types, habitat system, combat modifiers, attack cadence changes, elemental mechanics or recruitment system authorized for MVP by this preference. The shared multiplier is provisionally approved in A5; exact class/family assignments, individual modifiers and affinity composition remain unapproved and require the dependency gate. Final Monsterology timing contract must be inspected; no invented tactical movement phase, no silent A-only substitution if dependency cannot support monster movement timing. Historical checkpoints retain their executable semantics. Test actual movement/time, no attack timing change solely due to water, parity, event ordering, vacancy/descent and eventual exact offline processing.

## A3: Multi-floor gameplay and specialization (approved; analysis gate resolved by A4.04)

### Reverified authority and preserved rules

Main unchanged at initial verified SHA. Reviewed `docs/planning/phase-6-multi-floor-foundation-design-and-tuning-lock.md` §§2–8, `docs/planning/decisions/combat-and-recovery-owner-design-lock.md`, `living-dungeon-owner-design-lock.md`, `phase-8-owner-design-lock.md`, `docs/planning/phase-8-dependency-roadmap.md`, `Assets/_Project/Scripts/Gameplay/RunSimulation/FloorTransitionDecision.cs`, `FloorTransitionPerceptionResolver.cs` and targeted repository search for objective and analysis code. No new vote on existing locked rules: one run starts Floor 1, retains RunId/member HP/identity/carried loot; no skip/backtrack, between-floor healing or forced boss; decision after completion, survivability veto, perceived not secret danger/reward, uncertainty not safety; known next-floor information survivor-derived and invalidated by material changes; occupancy one party per floor, waits on occupied destination, vacancy restoration, no healing/reset mid-party; active-prefix lifecycle, no floor-level difficulty multiplier; single terminal extraction/Heat settlement under governing newer exact-event contract. Preserve current two-floor foreground, eventual exact offline parity. Existing depth objective config has shallow, target depth (currently Floor 2), deepest reasonable, stable independent seeded selection. Resolved/impossible objectives give no pull. Existing target selection is not proof of 5-floor readiness. Initial attraction/code discovery returned a connection error; the subsequent A5 targeted source review is recorded under A4. Full final multi-floor coverage remains unverified.

### A3.01 — Depth objective selection across five floors (B MVP approved; C future)

A: preserve shallow, fixed Floor 2 target and deepest reasonable; simplest, limited intermediate objectives. B (recommended): preserve three behavioral modes but target-depth parties select from authored weighted eligible active deeper-floor targets at run formation; one immutable target per run, no forced continuation, no targets on inactive/unbuilt floors, existing survivability refusal and unknown-information handling preserved. C: new explicit quest or boss/loot-target objective system; defer. B requires reviewed deterministic target selection independent of other rolls and stable ID/target representation; preserve existing two-floor behavior and historical executable/checkpoints, inspect objective config validation before changing it. Initial target-pool weighting is provisionally approved in A5; no further weight changes approved. Tests one/two/three/five active floors, target resolution, ineligible targets, same snapshot/identity, survival veto, deactivation during active snapshot and reopen. 

### A3.02 — Attraction and expansion (A MVP approved; C future)

A (recommended): extend existing legitimate dungeon-wide attraction/traffic/Heat inputs to the five-floor scope where needed; no new direct floor-count multiplier or automatic adventurer-strength increase; new floors create opportunities for loot, danger, reputation and deeper objectives through actual approved systems. B: explicit bonus to attraction from active depth, even with empty legal floors; can motivate expansion but invites trivial floor farming and risks duplicate counting. C: theme/class/desired-floor recruitment based on compatible known reports; future, requires reviewed outside-world knowledge and recruitment design. Preserve current formula owners, no new grant or schedule; preserve the actual attraction implementation reviewed at A5 (see A4); no claim of full five-floor coverage. Test empty vs stocked and meaningful dangerous layouts, deactivation, knowledge isolation and no arbitrary bonus. 

Owner refinement: a deeper dungeon can legitimately offer greater total expected rewards despite lower per-floor rewards, and visit duration/occupancy may affect opportunity. Preserve indirect depth influence through actual available and legitimately perceived rewards, objectives, danger and reputation, not a direct floor-count bonus. No new XP, reward-rate, recruitment or traffic formula approved. Ten floors was an illustrative future comparison, not MVP scope. Any illustrative expected-reward calculation is not gameplay evidence.

### A3.03 — Floor-specific analysis (B approved; A4.04 establishes Core Level 3 prerequisite)

A: dungeon-wide aggregate only, limited diagnostic value. B (recommended): dungeon-wide analysis plus per-floor filter/summary based on existing bounded committed evidence (visits, completion/exit/descent/retreat/wipe, casualties, actual loot and known transition causes where attributable); include sample size and unknown/not retained states; no mandatory per-floor economy, no duplicate authoritative counters, no invented records or long-run telemetry. C: dedicated detailed permanent floor-level analytics with heat maps and separate ledgers; defer. Inspect existing bounded history and transient events; if necessary propose smallest versioned evidence extension separately and quantify workload, not assumed authorized schema. Preserve run-level final extraction/Heat, distinguish collected/carried vs extracted, count only actual eligible completed events, no misleading per-floor attribution of terminal effects. Test floor filters, mixed-run denominators, no data, unknown historical records, edit/applicability, reopen, resolution and mobile-safe presentation. No numeric reporting retention change approved. Owner suggests basic aggregate analysis first and floor-specific analysis as later research after unlocking a couple of floors. A4.04 resolves the gate: Core Level 3 and claimed introductory analysis, then a paid advanced-analysis project. Preserve existing Adventurer Activity Analysis entitlement/behavior and always-visible essential state; do not retroactively gate existing unlocked capabilities without explicit review.

## A4: Construction economy and player interactions (approved 2026-11-30)

### Reviewed authority and preserved rules

Main reverified unchanged at `9c4a65517325392cc06416a460dd89602a43b2f4` during A5. Existing floor-construction profiles and structural economy, FloorConstructionAuthority, Phase 7A0 graphical editor lock, gameplay decision log, Spec 09, Core Tech and Mana specs are applicable. Preserve all earlier approved atomic same-floor reuse, verified historical payment/refund provenance, separate content retirement and recovery, draft Save Changes, no player-facing timed undo, vertical floor selector, explicit contextual construction and activation, cascade confirmation, active-run snapshot isolation, and no whole-floor demolition/refund. Preserve Phase 7A0 D103 coarse durable history and transient detailed causes. Current Floor 2 shell costs 450 mana; final protected-reserve-aware transaction behavior requires verification. 

Additional A5 source verification: `Assets/_Project/Scripts/Services/AdventurerAttractionResolver.cs` derives a signal from actual extracted world value multiplied by configured attraction per extracted value; `AdventurerArrivalPressureResolver.cs` consumes placement-derived signals, recent loot, deaths and Heat inputs. This supports A3.02's no standalone floor-count attraction bonus. It does not establish all final multi-floor input coverage or prove arrival pacing; retain focused integration validation. `Assets/_Project/Data/Bootstrap/run_simulation_config.json` contains Phase Six 20/50/30 mode weights, 0/0.75/0.50 pull strengths, max active floors 5 and max transitions 4. `CanonicalPassiveManaService.cs` still consumes the fixed baseline core and structural economy cap; effective claimed rank requires reconciled consumers. Room authoring tables, reserved offsets, orientations and connection points were checked; initial ordinary reserved-offset table is empty. No fresh PR #279 review or final Monsterology implementation review.

### A4.01 — Floor shell pricing philosophy (A approved)

Owner: “A, not hardcoded but tunable values per floor.” Individually authored prices per floor, independent of any hardcoded index/area formula. Research permission, floor shell construction (including required fixed structures), and subsequent room/corridor/content construction remain separate expenses. Higher depth may cost more, but actual numbers are configuration-owned and provisionally approved in A5. Keep the single wallet, protected obligations, exact payment provenance and atomic construction. No refund from deactivation. Test locked, insufficient usable funds, cap, exact-once spend, inactive shell and reopen.

### A4.02 — Expansion cost and readiness preview (A approved; owner refinement)

Owner: “A, they don’t need to plan out an entire floor and sometimes it’s fun to see how much bigger it is when you unlock it.” Before purchase show shell price, actual affordability, eligibility and activation requirements, and clear distinction that development is separate; do not require planning a complete floor, preview a layout, or disclose exact authored dimensions/capacity as part of the purchase preview. Reveal the full physical envelope and structural capacity after construction through the ordinary editor. This preserves floor discovery and supersedes the recommended expanded-preview option B. Developer balance workbook layouts and bounds are not player-facing information. Preserve explicit activation and localized blockers, no automatic layout purchase or second planner. Test locked/unbuilt/inactive/active, insufficient funds and resolution/localization.

### A4.03 — Core research rank availability (A approved)

One permanent authored additional advancement opportunity per constructed floor, including the initial Floor 1 milestone. Claim prior rank; construction makes next rank eligible, but does not grant it. No separate activation prerequisite for core advancement. Deactivation does not revoke earned core level, storage or eligibility. Preserve A1.03's core research, passive core contribution, one wallet and no direct combat power. A5 provisionally approves baseline level 1 and five paid ranks (levels 2–6, requiring constructed Floors 1–5 respectively), including the initial research prerequisite and numerical tuning. Keep headroom before needed shell/permission payments; reconcile legacy ct_100 Reservoir with sole effective capacity authority; do not introduce duplicate cap bonus or new paid no-op root without decision. Validate all credit/spend/refund/recovery/save/UI consumers, claim once, migration, deactivation and no circular gates.

### A4.04 — Advanced floor analysis research gate (owner modification approved)

Owner: “I want it after they get core level to 3.” Supersedes the proposed constructed-Floor-2-only prerequisite. Later General research (working name Advanced Dungeon Analysis) requires Core Level 3 and claimed Adventurer Activity Analysis; it unlocks floor-specific reporting of genuine available evidence. Under proposed A5 rank mapping, Floor 2 construction permits the Core 3 rank but does not itself satisfy this gate. No loss of existing unlocked aggregate information or essential feedback; no auto grant, new research track, duplicated analytics authority or fabricated historical data. Preserve D103 durability boundary; verify supported saves, bounded history, missing historical detail, exact claim, localized presentation and no feature regression. Research price and duration are provisionally approved in A5.

## Workshop completion and decision status

| Group | Status | Scope |
|---|---|---|
| A1 Expansion and dungeon core | Approved | B, A with future options B/C, A, D removal |
| A2 Structural/environmental content | Approved direction; conditional affinity gate | Batch MVP unlock, mixed specialization, dry placement, fastest path, movement affinities sooner if contained |
| A3 Multi-floor gameplay and specialization | Approved | Variable depth objectives, indirect attraction, floor-specific analysis with Core Level 3 research prerequisite |
| A4 Economy and player interactions | Approved | Authored price, minimal preview and discovery, one advancement per constructed floor, Core 3 advanced analysis gate |
| A5 Consolidated numerical model | Approved provisional baseline | Editable Excel initial assumptions, anchors, geometry proposals, costs, rank mapping, objective pool and static affordability. No actual gameplay results or full integrated balance approval. |
| A6 Integrated qualification | Approved (B / B / B) | Reproducible fixtures, isolated experimental tuning, owner UAT, readiness/final gates, completion criteria |

## A5: Initial numerical configuration package (APPROVED PROVISIONAL, 2026-11-30)

**Owner decision A:** “Approve provisional tuning subject to configuration ownership and integrated testing.” This approves the initial numerical configuration proposals below and the unchanged v0.1 workbook as the provisional baseline, not final release balance or implementation authorization. Scenario assumptions, sample compositions, reserve estimates and simulated earning equivalents remain illustrative and are not gameplay tuning approvals. Historical references below to proposed values describe their origin; the owner has now accepted them provisionally. Exact legal profile validation, unresolved affinity and timing semantics, and actual balance evidence remain gates.

**Artifact:** `Dungeon_Lord_Architecture_Balance_v0.1.xlsx`, SHA-256 `9948c9f636654c816edf05def493f4e1ecb4719c0e050ea37d8ae6b5f9007ba4`. Eleven sheets: Review, Anchors, Floors, Rooms, Terrain, Research, Core, Objectives, Layouts, Economy, Qualification. Initial values only. All gameplay tuning must be validated, versioned developer configuration; editable workbook inputs are analytical, not a player tuning console or runtime authority. Keep baseline/approved anchors separate from proposals and scenario assumptions. Preserve exact approved historical workbook and track retuning as a consolidated reviewed candidate. SHA-256 independently rechecked at A6 review and matches the recorded original.

### A5.01 Floor profiles (provisionally approved; existing 1–2 anchors retained)

| Floor | Dimensions | Capacity | Shell mana | Permit mana | Eligible minutes |
|---|---|---:|---:|---:|---:|
| 1 | 12 x 12 | 60 | Starter | 0 | 0 |
| 2 | 14 x 14 | 80 | 450 | 150 | 25 |
| 3 | 16 x 16 | 115 | 800 | 350 | 45 |
| 4 | 18 x 18 | 150 | 1,400 | 650 | 90 |
| 5 | 22 x 22 | 210 | 2,300 | 1,100 | 180 |

F2 permit numbers proposed, not a verified active project price. Floor 5 has 40% more structural capacity than Floor 4. Candidate anchors for F3–5 (entrance 1,0; terminal 13,14 / 15,16 / 19,20; zero orientation) require actual geometric qualification. Example room/corridor count and gross tile screening do not establish physical fit or hard room count. Optional branch allowance remains authored 1, effective gate preserved; no cross-floor geometry or new length research.

### A5.02 Core ranks (provisionally approved)

| Core level | Constructed floor required | Research mana | Eligible minutes | Storage cap |
|---|---:|---:|---:|---:|
| 1 | 1 | 0 | 0 | 1,000 |
| 2 | 1 | 100 | 15 | 1,500 |
| 3 | 2 | 250 | 30 | 2,200 |
| 4 | 3 | 450 | 60 | 3,200 |
| 5 | 4 | 800 | 120 | 4,500 |
| 6 | 5 | 1,200 | 180 | 6,000 |

Baseline core 1, 1,000 wallet, 40 starting mana, per-core 2 mana/min and per-active-floor 1 mana/min, Peace 1.0, Notice .95, Concern .85 and offline base .15 retain anchors. Core ranks derive effective cap and core passive term; no second cap modifier or automatic level grant. First paid rank after introductory analysis and no independent paid no-op Core Tech root are proposals. Reserve readiness .66 and recovery 1 mana/HP retain M6 anchors; actual per-monster HP and obligations not inferred. No new reserve surcharge.

### A5.03 Environmental profiles and research (provisionally approved)

| Room | Dimensions | Solid/water | Monster/trap/loot cap | Mana |
|---|---|---|---|---:|
| Basic | 4 x 4 | 0/0 | 2/2/2 | 100 |
| Rectangle | 3 x 5 | 0/0 | 3/1/2 | 100 |
| Large Chamber | 5 x 6 | 0/0 | 4/4/4 | 200 |
| Pillar Chamber | 5 x 5 | 4/0 | 4/2/2 | 160 |
| Flooded Basic | 4 x 4 | 0/4 | 2/1/2 | 120 |

Ordinary room anchors unchanged; new rooms proposed, maximum 3 simultaneous connections, standard passage socket, symmetric initial orientation 0 and authored legal door points; actual catalog validation required. Proposed pillar cells (1,1), (3,1), (1,3), (3,3) opaque and nontraversable; proposed water cells (1,1), (1,2), (2,1), (2,2) traversable, transparent, no ordinary placement in MVP. Proposed shared water entry multiplier 1.5 relative to dry, use least logical time with canonical ties. Do not choose clock granularity, rounding, class/family modifier values or combat action policy from spreadsheet. Individual movement affinity values remain conditional on actual final movement authority, with shared multiplier fallback if needed. Environment permissions dungeon-wide subject to geometry and eligibility. No new damage/status or habitat system.

Proposed General projects: Architecture Fundamentals 35 mana/5 eligible min after starter analysis; Environmental Architecture I 100/15 unlocks both approved environmental rooms; Basic Branching 60/10 under existing legal one-detour gate and legacy reconciliation; Advanced Dungeon Analysis 150/20 after Core 3 and claimed intro; starter Adventurer Activity Analysis remains 10/2 and existing foreground eligibility; floor permits and core ranks as above. Labels are working names, not final IDs. No standalone paid Room Reinforcement. Historical Reservoir, Efficiency and Reserve Buffer concepts are not new approved effects; resolve legacy entitlement and avoid competing cap/reserve authority. Actual general timing/capture and online verification contract from final research predecessor governs.

### A5.04 Objective and economic model

Existing shallow / target depth / deepest reasonable mode weights 20/50/30%, pulls 0/.75/.5 retained. Propose equal target-pool weight per active deeper floor: when five active, 12.5% unconditional each F2–F5; one active floor has no eligible target, modeled as effective no-pull (not a new goal). Preserve survivability refusal, unknown information, deterministic selection, no hidden knowledge, no direct floor-count attraction bonus. Keep existing decision weights/thresholds unless explicitly reviewed for change.

Layouts and Economy sheets use example room/corridor composition; conservative static affordability with full wallet, selected prior core rank, illustrative current reserve 150/250/400/650 and added reserve 80/140/200/300 for F2–F5. Content budget defaults to zero explicitly excluding actual content. Direct expansion sums 940/1,740/2,870/4,350 mana for F2–F5, excluding core/other research, actual acquisitions, restoration, stock and recovery. Corridor modeled at 5 per tile as illustrative assumption from configured base; canonical quotes govern. Largest modeled payment is covered by assumed wallet after both reserves in each example; this is not transactional eligibility, actual reserve or feasible geometry. Passive-only gross earning equivalents at Notice and assumed prior core rank are about 198/229/275/327 minutes; not elapsed unlock times, net income, or gameplay pace results. Review potentially excessive pacing through actual seeded runs. Model excludes active income, changing heat, wallet-cap timing, spending and research overlap. No full Monsterology workbook accessed; only relevant M6 anchors used. If precise economic integration requires more numbers, request specific necessary HP/cost/Trapcraft inputs or retrieve final production config after merge, not entire Monsterology workbook.

**Validation of artifact:** 11 sheets, ZIP integrity, zero merge-cell records, targeted formulas evaluated and no error cells found. Visual review of overview completed. No gameplay, geometry or production qualification passed. Provisional numeric approval received. A6 defines the experiment and qualification requirements; actual evidence will be produced during the authorized implementation sequence.

## A6: Integrated balance and implementation acceptance (APPROVED, 2026-11-30)

**Owner selections:** A6.01 B, representative automated scenarios and focused UAT; A6.02 B, independent isolated experiments with final owner approval; A6.03 B, complete playable Architecture and advance. All three selections are approved as presented. No additional numerical or gameplay-rule changes authorized.

A6 extends the already approved Monsterology M7 framework. Source: Monsterology Decision Register v0.7 M7.01–03; active roadmap `docs/planning/post-gd60-mvp-execution-plan.md` (November 27 milestones, rechecked at A6); Phase 8 dependency roadmap; existing risk-based qualification and Windows supervisor. No new engine, player-facing scenario selector, permanent scheduler or permanent analytics authority. No new numerical targets or approval of unimplemented behavior.

### A6.01: Representative integrated Architecture scenarios (B approved)

A: Only structural correctness tests and ordinary UAT (fastest, weak balance evidence). B: Reuse actual production simulation and M7 fixtures, extend with a bounded set of Architecture-specific paired scenarios and focused UAT (recommended). C: Exhaustive combination and seed optimization before milestone completion (expensive, premature with later loot/offline systems pending).

Approved representative scenario coverage; exact fixtures are implementation proposals. Reuse and parameterize existing legal fixtures where possible, not seven new frameworks or mandatory hardcoded layouts:

| Scenario | Actual comparison and evidence |
|---|---|
| Early expansion | Start from supported starter state; legitimate research, core ranks, reserve-aware construction/activation of F2 and then F3; no hidden grants; record actual costs, waiting, caps and blocked reasons |
| Five-floor progression | Legal representative layouts and permissions through F5; compare actual footprint capacity, core progression, navigation, independent floor occupancy and exact transitions; include deactivation/reactivation and admission/waiting behavior |
| Front-loaded vs back-loaded defense | Comparable starting invested resources/composition, varied placement across floors; compare floor reach, attrition, retreat/wipe, extracted loot and recovery pressure; no mandatory monotonic difficulty |
| Pillar geometry | Same relevant combat inputs, unobstructed vs blocked sight lines and legal alternative positions; report actual target denial, movement, attacks and casualty outcomes; acknowledge room capacity differences |
| Flooded traversal | Matched legal dry vs wet paths, shortest-distance vs fastest-time alternatives and deterministic ties; actual elapsed traversal and affected creature movement; qualify individual affinities only if delivered under A2.C2 |
| Expansion and reserve stress | Scarce mana, ongoing restoration, competing research, deactivation and reactivation; final-state reserve/cap affordability, retry, exact accounting and no progression deadlock |
| Live renovation and reporting | Change room/door/terrain layout while a party is active, preserve its captured inputs, subsequent runs see new state; correct localized floor analysis gate at Core 3 plus claimed research and truthful available evidence |

Separate correctness from balance sampling. Same source/config/snapshot/seed must reproduce actual evidence; compare multiple fixed seeds for variation without assigning invented sample counts or success percentages. Compare equivalent initial resources where feasible and disclose mismatched capacity, investment and geometry. Pin source SHA, config and rule hashes, fixture, seed, initial state, logical horizon, completed/incomplete coverage, run/transition/occupancy events, per-floor reach/exit/descent/retreat/wipe, valid combat evidence, earned/spent mana with causes, reserves, caps, research/claim times, throughput and applicable workloads. Actual event receipts, not spreadsheet estimates; no inferred future loot/refill or offline results. No arbitrary balance threshold beyond approved mechanics; owner decides strategic quality based on comparative evidence. Full actual geometry and invalid boundary cases still required in correctness tests even if representative samples are favorable.

### A6.02: Isolated tuning experiments and permanent approval (B approved)

A: Every numerical experiment needs prior owner approval (slow but tightly controlled). B: Extend M7.02 to Architecture: Codex may explore bounded numeric alternatives independently using disposable inputs and actual production APIs, restore/verify the approved baseline, report comparative findings, then obtain consolidated owner approval before permanent application (recommended). C: Automatically adopt the best-scoring tuning candidate (reject: substitutes optimization for owner design judgment).

Preserve the exact approved A5 v0.1 workbook and record actual implemented baseline config hashes. Only vary supported numerical values within approved mechanics, catalog and safety limits. Geometry/eligibility/permission or rule changes need separate ordinary review; no speculative infrastructure or hardcoded tuning. Compare multiple metrics, retain failed and rejected candidates, disclose tradeoffs and incomplete samples. Archive candidate configs/diffs and source identities separately; verify original owner saves, protected inputs and production baseline unchanged or exactly restored, including on interruption. Stop when safety/preservation/approval is uncertain. Never ship experimental numbers as approved. Requalify affected behavior on owner-approved final config. Optional local Windows unattended campaign only after short supervised pilot, bounded horizon/iterations/resources, isolated checkout/build/save, explicit local authorization, durable logs, existing supervisor/process/preservation controls and stop conditions. No schedule created, no unattended work promised. Extend M7's existing experiment infrastructure rather than create another service.

### A6.03: Milestone completion and sequencing (B approved)

A: Defer Architecture acceptance until final loot, offline and all release balance work are complete (unnecessary coupling). B: Complete playable Architecture scope and applicable qualification, advance to Blueprint/loot, then rerun integrated balance and exact offline cases at their owning milestones (recommended). C: Merge numerical/configuration scaffolding without real five-floor gameplay acceptance (reject: incomplete player loop).

Proposed dependency order, not approved PR count: (1) after #279 and Monsterology acceptance, reverify actual main, AGENTS, save policy, authoritative Research and combat/movement contracts; reconcile workshop decisions into canonical Gameplay Decision Log/spec amendments; (2) integrate ranked permits and research-based core progression with shared cap/reserve and legacy ac_100 compatibility, then authored construction, activation and actual play through F3–5; split into smallest dependency-correct playable slices as needed, ensuring no circular cost/permission path; (3) integrate batch environmental room permission and authored terrain effects after actual movement/LOS prerequisites, include limited class/family affinities if the A2.C2 gate is met, otherwise shared baseline and earliest sensible follow-up; (4) deliver Core 3 advanced analysis research and usable per-floor reports from available authoritative evidence; qualify full Architecture. Order can change with verified implementation; no speculative PR commitments.

Architecture completion requires actual legal progression through F5, explicit construction/activation, fixed envelope/capacity, no floor-based power multipliers, no compulsory boss, no duplicate wallet/rank, exact transfer/wait/retreat/terminal settlement, versioned supported save/reopen and migration, protected reserve and actual cap across all consumers, immutable admitted snapshots, stable IDs, canonical order, localization and clear functional UI. Environmental paths, opacity, logical elapsed timing, placement and authored sockets must work; document any conditional affinity deferral with specific technical evidence and follow-up ownership. Reporting must distinguish observed evidence from unknown historical detail. Reconcile provisional balance using actual fixtures and focused owner UAT; resolve blocking progression/clarity/strategic issues, document accepted remaining tuning/polish limitations, complete existing risk-based Unit/SIT, Windows native/standalone/lifecycle/preservation and applicable mobile/performance gates, independent UAT readiness and final merge review. No blanket repeated full qualification on every experimental iteration; no bypassing mandatory applicable gates. No completion claim before evidence. Later Milestone 5 owns paid stock, extraction/forfeiture and Ward integration; Milestone 6 owns exact offline adventurer processing and final applicable research catch-up; Milestone 7 owns integrated release balance/polish, external testing and public verification. These are not required to be implemented prematurely; preserve compatible boundaries and requalify affected cases later.

## Implementation dependencies and acceptance gates

- #279 merge and qualification; completed Monsterology implementation and gameplay acceptance; reverify main and supported save policy; reconcile approved decisions in canonical Gameplay Decision Log and affected specs before enabling.
- Extend existing floor construction/permission/lifecycle, content validators, floor navigation, active run snapshots and time/combat authority. Verify exact predecessor, stable IDs, migration (legacy ac_100 and supported saves), no new duplicate writable state, protected reserve, captured runs, deterministic ordering, stable reason codes and localization.
- Inspect all wallet-cap consumers, including refunds, reserve, active/passive awards, restoration, time provenance, snapshots, validation and UI; verify construction affordability uses protected reserve in final transaction rather than treating total-wallet preview as proof of safe spending.
- Author/validate profiles and legal representative layouts for each floor; geometry/LOS/water tests, no illegal paths or overlap, active prefix and activation reserve checks, traversal/descent/retreat and completion through Floor 5, no repeated outcomes/charges, save/reopen, existing-run isolation, no invented offline outcomes; verify admission and mobile workload limits. Exact offline Living Dungeon processing follows its later milestone; foreground five-floor play is required for Architecture completion.
- Representative fixtures: compact elite Floor 1, balanced early-floor expansion, contrasting lethal and training/loot-oriented floors using existing legal loot, pillar ranged/melee comparison, flooded timing comparison, five-floor progression, reserve stress and deactivation/reactivation. Pin source/config, fixture, seeds, actual event receipts, complete outcomes, resource flows and workload. Use actual production APIs; isolated bounded experimental configs only, preserve/restore baseline, owner approves permanent changes. No new scheduler or permanent analytics authority.
- Apply existing risk-based Unit/SIT/UAT, Windows/native/lifecycle/preservation and applicable mobile/performance gates. Focused gameplay owner UAT after independent readiness review; no merge approval from spreadsheet or design lock. Qualitative/numeric workshop approvals are complete; do not issue the implementation prompt until the predecessor and dependency gates are independently verified.

Future possibilities (not authorized scope): expensive long-duration research for capacity within fixed bounds or expanded bounds plus capacity (owner interest), additional floor types, specialized rooms/habitats, terrain eligibility/capabilities and knowledge-based class preferences, terrain editing, richer branch networks, further Core Tech effects, greater floor count, advanced specialization. Room Reinforcement is removed, not a deferred feature commitment. No sub-dungeon or H2 scaffolding.

## Review limitations

Focused review at unchanged verified main, not a full audit of code, tests, saves, authored legal routes or PR #279. A1–A6 owner decisions resolved; conditional A2.C2 affinity delivery remains a technical gate. Rank mapping, numerical costs/times, room shapes/capacities, environmental multiplier and target-pool weighting are owner-approved provisional values; working names are not finalized IDs. A6 representative scenario coverage, bounded experiment authorization and milestone completion boundary are owner-approved. Exact fixture implementations, campaign limits and PR boundaries remain to be reviewed. No exact movement timing/rounding, family/class affinity values, roster-based reserve, live full expansion model or production balance proof. Existing attraction and pressure source inspected; full final multi-floor coverage remains unverified. Reverify predecessor, all wallet consumers, legacy entitlement, final Monsterology, Trapcraft and loot inputs before affected implementation. No repository changes, implementation prompt, Unity testing or merge approval. A5 workbook is the approved provisional baseline, preserved unchanged. A6 approval is complete; future implementation and qualification evidence remain pending. PR #279 metadata rechecked; no fresh diff or qualification review.


## Revision record

| Version | Disposition |
|---|---|
| 0.1 | Baseline and A1 proposals |
| 0.2 | A1 approved, A2 proposed |
| 0.3 | A2 reconciled, A3 proposed |
| 0.4 | A2 clarifications and A3 reconciled, A4 proposed |
| 0.5 | A4 approved, A5 numerical package proposed |
| 0.6 | A5 provisionally approved, A6 proposed |
| 0.7 | A6 B/B/B approved; workshop complete; superseded pending-approval language reconciled; unchanged workbook integrity verified |
