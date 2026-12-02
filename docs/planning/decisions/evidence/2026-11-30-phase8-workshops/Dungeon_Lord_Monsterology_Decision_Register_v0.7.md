# Dungeon Lord: Monsterology Decision Workshop Register

Version: 0.7 | Updated: 2026-11-30 | Workshop groups M1–M7 approved; M6 provisional tuning; implementation pending

## Status and governance

This is a cumulative owner-decision capture for later repository reconciliation, not a replacement for the canonical Gameplay Decision Log, merged specifications, or implementation evidence. Workshop IDs are temporary traceability labels, not assigned repository decision IDs. Repository `gdg3417/Dungeon-Lord`, last independently verified main `9c4a65517325392cc06416a460dd89602a43b2f4` (after PR #278). PR #279 Research and Trapcraft is the preceding capability; reassess its merged implementation before final Monsterology planning. No GitHub changes have been made by this workshop. All dates here refer to owner approvals captured in the current workshop on 2026-11-30.

### Source authorities

Paths relative to repository root:

- `docs/planning/decisions/gameplay-decision-log.md`, especially DL-GAME-006 through 009.
- `docs/planning/decisions/phase-8-owner-design-lock.md`, sections 5 and 6, D09–D44, D144–D173, D182–D185, D198 and D201.
- `docs/planning/decisions/phase-8-decision-traceability-index.md` (provenance, not independent authority).
- `docs/planning/decisions/combat-and-recovery-owner-design-lock.md`.
- `docs/planning/decisions/living-dungeon-owner-design-lock.md`.
- `Docs/Dungeon_Builder_Monsterology_Spec_v1.md`, especially balance guardrails and Phase 8 precedence addendum.
- `Docs/03 - Moster Stats and Upkeep v3.md`; preliminary numbers are not current combat tuning.
- `Docs/30 - Formula_Framework_and_Modifier_Stacking_Rules.md`; `Docs/38 - Dungeon_Floor_Spatial_Capacity_and_Route_Graph.md`.
- `docs/development/codex-development-rules.md`, especially Rules 1–4, 8–10; `AGENTS.md`; `docs/planning/post-gd60-mvp-execution-plan.md`.

## Development directions approved by owner

All six are subject to existing repository guardrails and approved specifications.

| ID | Approved direction | Reconciliation |
|---|---|---|
| DEV-01 | Delegate initial numerical recommendations: Codex or ChatGPT may propose complete configuration packages for owner approval instead of individual numerical questions. | Does not delegate final approval or allow hardcoded tuning. |
| DEV-02 | Initial tuning is provisional: coherent and validated now; final economy balance after integrated gameplay. | Reinforces Development Rule 10; does not waive qualification. |
| DEV-03 | Reusable content interaction patterns: consistent selection, inspection, placement, upgrade, move and removal across monsters, traps and loot. | DL-GAME-006; retain deliberate retirement, ownership and other consequential authorization boundaries. |
| DEV-04 | Provisional functional UI: understandable and testable without requiring final art or extensive visual refinement in each gameplay PR. | Functional, accessible, localized production presentation remains required. |
| DEV-05 | Prepare future implementation packages in advance: establish gameplay rules, content definitions, behavior and acceptance scenarios while preceding PR is developed. | Recheck dependencies and actual main before implementation. |
| DEV-06 | Record decisions in one canonical register: extend the existing Gameplay Decision Log with dated entries and precise specification references. | This working capture is to be reconciled into the existing register, not introduced as a competing repository authority. |

## M1: Individual progression and investment (approved)

### M1.01 — Equivalent cumulative pricing (A)

**Owner decision:** Direct recruitment and individual advancement to an equivalent configuration have equivalent cumulative standard pricing.

**Implications:** Preserve equivalent capability and price for equivalent configurations, not equal historical expenditure for monsters with additional dormant investments or prior operating costs. Shared pricing authority must prevent order-dependent shortcuts (e.g. leveling before vs after evolution). Direct recruitment produces a new identity, existing advancement preserves identity. Separate actual base acquisition and permanent progression payments even in one recruitment action; do not classify all advanced recruitment as 100%-refundable base. Discounts, provenance and exact rounding require explicit technical/configuration review.

**References:** Phase 8 §§5, D09, D21, D22; DL-GAME-007–009.

### M1.02 — Permanent forward form evolution (A)

**Owner decision:** Individual form evolution is permanent and follows approved forward paths only. No backward transformation or sibling form switching. Globally researched form branches remain nonexclusive.

**Implications:** Preserve paid class respecialization within valid form/class paths; incompatible prior class investment remains dormant. A valid transformation may convert to legal baseline configuration, but cannot grant an unresearched named class. Retirement/replacement is available for a different form. Preserve identity, level, proportional injury and actual investment. Validate the authored directed form graph.

**References:** Phase 8 §5, D09–11, D15, D21–23, D149, D158-CL1; DL-GAME-006–009.

### M1.03 — Reduced class reactivation fee (B)

**Owner decision:** First purchase of a class costs its full configured individual advancement price. Returning to an individually previously purchased, currently eligible class costs a smaller configured switching fee.

**Implications:** Global research permission is distinct from per-instance purchased class history and one active class. Reactivation cannot bypass legal class/form prerequisites. Fees are operating expenses, not permanent investments. No free reactivation or new discount amount approved.

**References:** Phase 8 §5, D10–11, D15, D23, D149; DL-GAME-008.

### M1.04 — Permanent investments including dormant investments (A)

**Owner decision:** Retirement includes all verified eligible permanent individual progression investments, including dormant class/form investments, at the already approved initial 80% refund fraction. Exclude recurring switching fees and operational expenses. Existing eligible verified base acquisition refund remains 100%.

**Implications:** Use actual paid history, never current catalog prices. Count each payment once in its correct classification. Research permission, recovery, revival, upkeep and operating costs are excluded. Unproven legacy acquisition/progression receives no invented payment credit; preserve valid owned assets. Condition-independent refund remains approved. Atomic retirement ends identity and future obligations; replacement is independent. Move does not refund or repurchase. Existing cap, reserve, same-floor investment reuse and other applicable settlement rules remain intact.

**References:** DL-GAME-004–009; Phase 8 §5; combat/recovery lock.

## M2: Level scaling and advancement constraints (approved)

### M2.01 — Research-gated maximum level (C)

**Owner decision:** Monsterology research progressively increases permitted maximum monster levels. MVP has a finite set of research caps, so excessive late-game levels are unavailable initially; later game updates may add higher-level research.

**Owner rationale:** Control MVP pacing and allow future releases to expand progression. Level 100 was an example of what should not be available in MVP, not an approved cap for any release.

**Implications:** Floor number never determines maximum level. No automatic instance leveling when research completes; higher levels still require paid advancement. Working interpretation is a dungeon-wide cap applied to all eligible monsters; scope of cap ranks (shared versus family-specific) was disclosed in the workshop and should be explicit in M6 before final contract. Do not invent a starting cap, rank count, final cap, duration or cost. Preserve existing lawful levels under migration and future tuning; any cap reduction requires explicit policy rather than silent downgrade.

**References:** Spec 38 §9; Spec 03; Phase 8 §§4–5; combat/recovery lock.

### M2.02 — Linear growth with distinct form and class profiles (modified A)

**Owner decision:** Use linear growth, with potentially higher baseline and/or growth rate for advanced forms. Equivalent levels do not imply equivalent strength across different forms or species. Owner example: level 1 Goblin may have 5 HP, level 1 Hobgoblin 10 HP, and both grow linearly. Dragon is a future example, not MVP content.

**Implications:** Common mathematical framework with authored form/class statistical baselines and coefficients. Suggested formulation is base + growth × (level − 1), so level 1 resolves to the authored baseline. Specific rounding, coefficients and modifier ordering remain M6/technical contract work. Class tradeoffs remain M3.01; basic forms retain economic or tactical value. Do not import obsolete workbook tuning or change frozen historical executables. Preserve proportional injury during advancement, including legal maximum-HP changes.

**References:** Spec 03 preliminary scaling; Spec 30 §5; Monsterology §5; Phase 8 §5; combat/recovery lock.

### M2.03 — Increasing marginal level prices (B)

**Owner decision:** Higher individual levels become progressively more expensive. Level 5→6 must cost less than 19→20; late-game high-level individuals should be substantially more expensive than a collection of low-level monsters. Level 50 is an illustrative comparison, not an approved MVP level.

**Implications:** Author a coherent increasing marginal cost schedule, with cumulative prices supporting M1.01. Shared level cost schedule across forms is a recommended initial approach, not a separately approved constraint. An alternative must avoid order-dependent price exploits. Protect reserve affordability; model cost, density and recovery tradeoffs. No actual price curve selected.

**References:** Spec 03 preliminary summon costs and reserve; Spec 21 economy sinks; DL-GAME-008; M1.01.

### M2.04 — No additional minimum individual level gate (A)

**Owner decision:** Approved research permissions and authentic achievement prerequisites are sufficient progression gates for forms/classes, subject to legal placement, affordability, reserve, ownership and other existing constraints. No separate minimum individual level for class/form advancement or direct recruitment.

**Implications:** A level 1 advanced form is legal once permissions are earned; valid evolution of a level 15 monster preserves level 15. Supersede contrary historical minimum summon level concepts for MVP. Research level cap still applies independently. Examples are conditional on actual cap.

**References:** Phase 8 §5, D09–10, D21–22, D157–173; older Game Design Doc minimum summon level concept; M2.01.

## M3: Monster roles and tactical differentiation (approved)

### M3.01 — Class strengths and weaknesses (A)

**Owner decision:** Class specialization introduces meaningful strengths and weaknesses, not universally superior upgrades.

**Implications:** Forms can increase vertical power potential; classes specialize how power is used. Each class should offer a meaningful tactical or economic tradeoff in authored stats, range, initiative, role, behavior or cost. No requirement that every class have a unique active ability. The workshop's proposed full role matrix remains an authoring proposal rather than separately approved numeric or exact tactical behavior.

**References:** Monsterology §5; Phase 8 D24, D27–31, D145–148; M2.02.

### M3.02 — Automatic class-specific targeting preferences (B)

**Owner decision:** Automatic authored class-specific targeting preferences for MVP. Owner identifies research-unlocked individual or global targeting customization as a possible post-MVP feature.

**Implications:** Use bounded configuration-owned behavior profiles, canonical ties, legal position/range/LOS, and one normal action economy. No manual combat control, individual targeting configuration, speculative UI or save fields for deferred features. Exact role priorities and coordination rules require authoring/review.

**References:** Phase 8 D28, D35; combat/recovery lock; M3.01.

### M3.03 — Initial single-target offensive Shaman support (B)

**Owner decision:** Begin with the proposed single-target offensive support behavior. Owner likes eventual all-rounder support, and identifies future Shaman class/tier paths emphasizing healing/support versus enemy debuff/offense.

**Implications:** MVP Shaman provides bounded single-target offensive ally support instead of its normal attack, with an ordinary legal attack when no worthwhile legal support target exists. This is an ordinary support action, not a fifth approved signature ability. Reuse required temporary-effect framework; exact target eligibility, effect, duration, stacking, cadence, and decision rule remain open. No MVP ordinary in-combat healing, combined heal/buff/debuff AI, or additional Shaman specializations from this decision.

**References:** Phase 8 §5–6, D156; historical Monsterology support role; M3.01–02. New explicit owner support direction supplements existing four signature abilities.

### M3.04 — No universal mixed-family bonus or penalty (A)

**Owner decision:** No global mixed-family bonuses, penalties or new cross-family synergy system for MVP. Family-specific behavior and effect eligibility remain intact.

**Implications:** Mixed rooms are legal subject to existing placement rules. Goblinoid coordination and Undead resilience remain distinctive; Rallying Order remains eligible Goblinoid-only. No automatic generic same-family damage bonus. Additional synergy systems are not authorized now; may be considered after MVP, not committed.

**References:** Phase 8 D24, D28, D35–36, D40, D153, D198.

## M4: Family mechanics and signature abilities (approved)

### M4.01 — Class preferences with coordinated targeting (B)

**Owner decision:** For MVP, Goblinoids consider both authored class-specific target preferences and opportunities to focus attacks on shared eligible targets. Owner identifies advanced group tactics/formations (Option D) as a desired long-term direction, but considers the complexity unsuitable now.

**Implications:** Use bounded deterministic targeting based on legal targets and authentic encounter actions; preserve individual role distinctions, canonical ties, geometry, range, LOS and normal action economy. Do not grant a generic damage multiplier or fabricate coordination achievement credit. No formation engine, group planning, or speculative post-MVP scaffolding now.

**References:** Phase 8 D28, D35, D184, D201; M3.02; combat/recovery lock.

### M4.02 — Profile-specific wounded resilience (B)

**Owner decision:** Eligible Undead profiles may have different wounded-resilience benefits; Wights specialize in this mechanic. Use the proposed bounded, configured HP-threshold model evaluated before an incoming attack rather than a continuous HP curve.

**Implications:** Actual damage mitigation is conditional on the eligible authored profile. Not every Undead must have mitigation. Record real damage prevented, including correct attribution when other defensive effects coexist; only qualifying Sentinel/Reaper evidence counts toward Wight Lord research. Thresholds, magnitudes, exact eligible profiles, rounding, lower bounds and effect interactions remain configuration/technical contract gates. No immunity or unbounded mitigation implied.

**References:** Phase 8 D24, D28, D36, D40, D185; M3.04.

### M4.03 — Automatic tactical ability activation (B)

**Owner decision:** Use automatic, authored tactical conditions to select abilities, rather than random activation or manual control. Attempt an ordinary legal action when the ability is unavailable or its conditions are not satisfied.

**Implications:** Preserve normal action economy, live eligibility, deterministic ordering, once-per-encounter advanced nonboss signatures, and configured repeatable boss cooldowns. Shaman is an ordinary support action; its specific cadence is still to be authored. Avoid speculative optimal-turn search. Exact activation predicates, target priorities and cooldown parameters remain to be reviewed.

**References:** Phase 8 D151–156, D198; M3.02–03; combat/recovery lock.

### M4.04 — Round-based temporary combat effects (A)

**Owner decision:** Temporary combat effects have configured durations measured in combat rounds, and expire no later than encounter end.

**Implications:** Apply effects immediately, with a deterministic round-boundary expiration contract. The workshop illustration used subsequent complete rounds; exact counting convention, including cast round, must be unambiguous and reviewed before implementation. Handle initiative ordering, defeats, reapplications, canonical strongest-effect selection and checkpoint restoration. No cross-encounter temporary effect carryover or wall-clock dependence. Cooldown counting/reset semantics must be specified separately in the implementation contract.

**References:** Phase 8 D151–156, D198; Spec 30; combat/recovery lock.

### M4.05 — Focused initial ability effects and targets (A)

**Owner decision:** Approve the focused ability package:

| Ability | Initial effect | Eligible recipients |
|---|---|---|
| Precision Shot | Increased damage for one ranged attack | One legal adventurer target |
| Shield Brace | Temporary incoming damage reduction, instead of an attack | Boneguard itself |
| Rallying Order | Temporary outgoing damage increase | All eligible same-room Goblinoid allies |
| Dread Presence | Temporary outgoing damage reduction | Multiple eligible adventurers |
| Shaman Support | Temporary outgoing damage increase, instead of an attack | One eligible allied monster, regardless of family |

**Implications:** The same named Shaman support effect uses the proposed strongest-only stacking rule, consistent with D198 for signature effects. Different named Shaman support and Rallying Order may coexist subject to approved effect types, deterministic modifier ordering and authored bounds. Exact self-target eligibility, target selection, activation, duration, cooldown, magnitudes, damage floors, source/recipient eligibility and attribution remain authoring/technical gates. Do not add new crowd control, healing, damage-over-time or forced movement in MVP merely from this package.

**References:** Phase 8 D151–156, D198; Spec 30; M3.03–04; M4.03–04.

### M4.06 — Boss-specific strategic archetypes (owner modification)

**Owner decision:** Do not impose a universal boss archetype. Boss design depends on its species, identity and intended role. A Goblinoid chief is strong alone but strongest in a complementary Goblinoid composition; a future dragon boss might be overwhelmingly powerful independently, even compared with ordinary dragons; a future lich might instead be a relatively weak individual combatant that resurrects, heals and buffs allies. All three archetypes may be valid for distinct bosses.

**Implications:** Preserve the already approved Warlord and Wight Lord MVP identities, signature effects and optional eligible placement. Author Warlord as a strong commander with family synergy; recommended initial Wight Lord profile remains a strong attrition-oriented defender with party debuff, not a new lich or resurrection capability. Exact relative solo strength and economy are part of M6. Future independent powerhouse and support-oriented boss archetypes are possible, not authorized MVP content or evidence of approved future exact mechanics. Do not hardcode an assumption that every boss requires supporting monsters, nor build speculative generic boss subsystems.

**References:** Phase 8 D32–34, D37–42, D148, D153–155, D198; M2.02, M3.01, M3.04.

### M4 technical clarification — Legitimate zero-HP-change rounds

**Owner clarification:** Combat can legitimately have rounds without damage or HP changes, e.g. attacks miss or buffs/debuffs are used. A round with no HP change does not by itself establish a stalemate.

**Implications:** The historical combat/recovery lock C0 addendum fails a detached manual transaction on a no-HP-change full round. Preserve frozen historical executable/checkpoint semantics. Specify a new-version progress/stalemate policy that accepts legitimate temporary effects, cooldowns and other legal actions, yet has deterministic bounded termination/failure for actual nonprogress and technical limit breaches; never silently truncate outcomes or publish partial canonical consequences. Test legitimate zero-damage rounds, eventual damage, effect expiration, repeated states, bounded failure, restore/replay, and atomicity. Misses are an example given by owner, not approval to introduce a new miss/RNG mechanic in MVP. Exact detection and bounds remain technical review gates.

**References:** Combat/recovery lock §8 C0 addendum; Phase 8 §6; M4.03–05.

## M5: Player interactions and combat feedback (approved)

### M5.01: Shared placement level and contextual advancement (owner modification)

**Owner decision:** The monster selection panel has a shared placement-level setting for newly recruited monsters, irrespective of their family or form. Select each researched form (Goblin, Hobgoblin, Bugbear, etc.) separately from the catalog and place at the selected level. Class selection, individual level upgrades and forward evolution occur through inspection, including in Edit Mode, in a tower-defense-like interaction pattern.

**Implications:** The shared setting is a recruitment preference, not a modifier of existing monsters. Validate it against the currently claimed level cap. Default to baseline class on placement, then permit paid eligible class advancement through contextual inspection. Preserve direct recruitment/advancement equivalent pricing, original payment classification, stable IDs, proportional injury, legal occupancy, protected reserve and current-run isolation. Edit Mode actions use the existing acknowledged draft and atomic Save Changes; discard restores canonical state. No separate permanent monster inventory. Exact persistence of the shared UI preference is not decided; avoid unnecessary save fields.

**References:** M1.01–04, M2.01–04; DL-GAME-006–009; Phase 7A0 graphical editor lock; Phase 8 §§5, 10.

### M5.02: Research-unlocked level increment convenience (modified C)

**Owner decision:** Begin with fixed increment controls. +1 available initially; larger increments such as +5 and +10 may be unlocked by research. Target-level selection is a potential later quality-of-life research feature.

**Implications:** Price each action as the cumulative marginal cost of the actual levels purchased, not a discount or new power permission. Validate target against research cap and affordability; do not silently clamp, partially buy or overspend. Preview cost, stats, reserve and final level. M6 provisionally approves +5 at Level Capacity I (cap 10) and +10 at Level Capacity III (cap 20). Target-level selection remains a potential later research convenience. See M6 for the approved initial package.

**References:** M1.01, M2.01–03; combat/recovery lock; Spec 03, Spec 30.

### M5.03: Individual advancement for MVP (A)

**Owner decision:** Individual monster progression only in MVP. Room-level and floor-level bulk progression are future usability improvements.

**Implications:** Existing multi-content construction drafts, relocation and replacement remain supported. No new bulk progression command, cross-floor roster management or speculative selection framework. Reassess if playtesting reveals excessive interaction friction.

**References:** M5.01–02; DL-GAME-006; Phase 7A0.

### M5.04: Contextual latest encounter feedback (B)

**Owner decision:** Show current monster statistics, state and available advances, plus latest relevant recorded encounter performance when authoritative evidence is available.

**Implications:** Show attributable actual damage dealt/received/prevented, ability outcomes, relevant attack or bypass reasons and applicable pooled research progress where supported by existing evidence. Distinguish individual performance from pooled research progress. If detailed encounter evidence is absent after reopen, say it is unavailable; do not invent or resimulate it. No independent analytics authority, permanent lifetime statistics or broad analytics dashboard.

**References:** Phase 8 §§6, 10; D182–185, D201; M4.01–05; localization/feedback guardrails.

### M5.05: Progressive research discovery (B)

**Owner decision:** Show researched content and upcoming progression branches with accurate requirements; reveal deeper branches progressively.

**Implications:** Extend existing General Research navigation, hierarchical expandable form/class branches and start/claim authority. Visible locked nodes explain actual unmet permissions, distinct-class counts, costs, duration and authentic achievement progress. No auto-unlock, early claim, duplicate research authority or hidden hardcoded prerequisites.

**References:** Phase 8 §§4–6; D13, D45, D48; M2.01; M4.

## M6: Initial numerical configuration package (owner-approved provisional tuning)

**Approval date:** 2026-11-30. **Owner choice:** A, approve as provisional tuning for implementation and integrated balance testing, with the express condition: “As long as everything is tunable I agree with these initial proposals.”

**Approved artifact:** `Dungeon_Lord_Monsterology_Balance_v0.1.xlsx`, SHA-256 `5ae53a85f855799ad48cb15898cf225e18a3386064515c91f8747d5226e07ea5`. Preserve this exact workbook as the approved initial numerical package, including its 12 worksheets, 23 roster profiles, 27 research entries, price paths, level curve, effect profiles and review gates. The workbook's original proposal labels are historical; this dated approval records its updated disposition without rewriting its bytes. Workbook inputs and formulas are an analytical reference, not a writable runtime authority or a combat qualification result. Scenario assumptions and examples are not gameplay requirements.

### M6.01: Initial level progression

| Permission | Max level | Mana | Eligible research minutes | New convenience |
|---|---:|---:|---:|---|
| Initial | 5 | 0 | 0 | +1 |
| Level Capacity I | 10 | 35 | 10 | +5 |
| Level Capacity II | 15 | 90 | 30 | None |
| Level Capacity III | 20 | 180 | 60 | +10 |

Initial marginal cost for level 1 to 2 is 2 mana, increasing by 1 mana per subsequent level; cumulative investment for level L is `(L-1)*(L+2)/2` at these initial values. Level 20 cumulative investment is 209 mana. Future levels above 20 in the workbook are sensitivity examples only. Capacity ranks and increment unlocks are configurable; existing individual levels are not silently lowered by a content update. Root and family permission handling, including initial starter access and General Analysis dependency, remain conditional on verified legacy and final Research contracts.

### M6.02: Initial roster, research and combat values

Approve the workbook's initial form and class baselines, growth coefficients, initiative, range, acquisition and advancement prices, room suitability proposal, research costs/durations/thresholds, wounded resilience profiles, signature/support effect magnitudes, activation conditions, durations, cooldowns and configured bounds, subject to reconciliation against existing approved gameplay rules. Preserve current starter Goblin/Skeleton anchors. The workbook's proposed achievement thresholds are 30 qualifying Archer attacks, 80 survived HP damage for Boneguard, 15 unique qualifying coordination encounters for Warlord, and 50 actual eligible Wight damage prevented for Wight Lord. Their precise counting semantics remain D182–185/D201, not spreadsheet estimates.

The proposed minimum legal attack damage is 1; combined mitigation cap is 65%; reactivation fee is 25% of the configured class price rounded up. Validate meaningful actual integer damage/effect differences and achievable mitigation credit at starter and advanced combat scales. These are initial tuning settings, not universal permanent values. No new accuracy/evasion mechanic, future boss, targeting UI or other post-MVP feature is authorized. All eligibility rules and application semantics must remain consistent with M1–M5 and existing locked decisions; resolve ambiguities rather than treating workbook comments as new gameplay authority.

### M6.03: Economy and protected reserve

Retain the existing 1,000 mana capacity, 40 starting mana, passive formula, 66% readiness threshold and 1 mana per recovered HP as initial anchors. Derive protected recovery reserve using each eligible active monster's effective scaled maximum HP and readiness rounding, with the existing active-floor obligation and one-wallet authority. Existing base/progression refund policies (100% / 80% initially), condition independence, actual paid provenance and operational exclusions remain binding. No new reserve surcharge or competing wallet. Reconcile the older Spec 03 faster-than-linear upkeep aspiration explicitly; do not silently introduce a second reserve component. Assess affordability of construction, research, acquisitions, level advancement and recovery under actual seeded runs and final Trapcraft settlement, not just spreadsheet gross income.

### Tunability and qualification conditions

- Configuration owns all gameplay numeric values, progression ranks, authored profile and behavior parameters, eligible targeting/ability conditions supported by the approved mechanics, costs, durations, effects, thresholds, refunds and reserve inputs. Use validated versioned production data, not duplicated magic numbers or a spreadsheet loaded at runtime. Tunability means developer/content-author configuration, not a player-facing tuning console or arbitrary live mutation.
- Preserve deterministic rounding, single writable authorities, versioned save and execution contracts, stable IDs, captured in-progress rules, paid historical amounts and frozen historical replay. Changes to tuning cannot retroactively reprice receipts, rewrite captured runs or silently destroy/strand owned monsters. Review migration/rebinding and unsafe configuration rejection explicitly.
- Provisional approval permits use of these values as initial implementation and test inputs. It does not waive independent review, allow unilateral material gameplay changes, authorize new scope, or establish balance acceptance. Record any proposed material retuning as a consolidated configuration diff for owner review, not piecemeal numerical prompts. Ordinary corrections to faithfully implement approved values remain within scope.
- Workbook remains a static model. No live or simulated gameplay performance, mobile workload, five-floor progression or merge gate has passed from this approval. Validate meaningful effects after integer rounding, reachable pre-boss achievement gates, late-game wallet/reserve affordability, no repeatable profitable transaction cycles, and legitimate non-damaging rounds with bounded termination.
- Reverify the final merged PR #279 research, trap restoration, active mana, save/executable and provenance contracts before starting Monsterology. At this update, main is `9c4a65517325392cc06416a460dd89602a43b2f4` and PR #279 remains open at `85cd847a7fdecd5dcf767c0f1394bb2eadbd4111`.

**References:** M1–M5; DEV-01–02; DL-GAME-005–009; Phase 8 §§4–6, 10, D150, D182–185, D198, D201; Spec 01, 03, 19, 27, 28, 30, 38; combat/recovery lock; Development Rules 1–4, 8–10; qualification supervisor readiness stages.

## M7: Integrated balance and implementation acceptance (approved)

### M7.01: Representative qualification using reproducible premade dungeons (B, owner refinement)

**Owner decision:** Require representative automated balance scenarios and focused gameplay testing, rather than exhaustive final balance optimization. Use a handful of premade dungeons with distinct configurations to observe actual gameplay outcomes. Owner expressed interest in scheduling long campaigns on the local Windows PC, for example at 11:00 PM, with Codex reviewing results in the morning or periodically and making appropriate experimental changes.

**Gameplay implications:** Validate meaningful choices among low-cost defenders, concentrated elite investment, Goblinoid coordination, Undead attrition, mixed-family compositions and optional bosses. Check that intended effects and research gates are achievable, recovery does not make progression inaccessible, and room layout and composition matter. The initial tuning need not be final; no single aggregate win rate is a substitute for gameplay judgment.

**Development implications:** Reuse existing deterministic production simulation and qualification infrastructure. Build reproducible isolated fixture layouts with valid research, stable IDs, initial conditions, adventurer inputs, and fixed seeds. Derive quantitative evidence from actual authoritative events. Do not add a second simulation engine, debug grants in normal gameplay, persistent analytics authority, production scenario-selector UI, or speculative five-floor/offline systems ahead of their approved milestones. Exercise only available legal floor configurations; extend the fixtures at subsequent milestones.

**Recommended initial fixture inventory (implementation proposal, not additional locked content):**

| Fixture | Main comparison |
|---|---|
| Starter Dungeon | Current starter accessibility and research pacing |
| Goblin Horde | Numerous inexpensive defenders versus comparable-cost developed defenders within legal capacity |
| Elite Defenders | High-level and advanced form opportunity cost |
| Goblinoid Warband | Coordination, placement, support and target legality |
| Undead Crypt | Actual wounded mitigation, sustained damage and achievement eligibility |
| Mixed Garrison | Complementary family roles and legal mixed-family effects |
| Boss Chamber | Warlord and Wight Lord separately, with and without complementary defenders |
| Recovery Stress | Injuries, depletion, protected reserve, trap restoration, competing research and affordability |

**Proposed evidence contract:** Pin source SHA, configuration identities/hashes, fixture and seed, simulated horizon/party inputs, initial wallet/reserve, run completion and coverage. Record actual party outcomes, throughput, monster/adventurer damage and deaths, damage prevented and ability uses, objective credit, passive and active mana, recovery/restoration and other spend, end balance, failure reasons and workload. Compare identical conditions between configurations; clearly distinguish deterministic repeated-result checks from multiple-seed balance samples. Report incomplete runs as incomplete, not passing. Preserve scenario and sample-level results, including adverse results. Include targeted owner UAT for player understanding, choices and tradeoffs. Reuse actual production APIs through existing isolated harnesses, not presentation-side re-simulation.

**Unattended execution proposal:** Use the existing completion-driven Windows qualification supervisor and a bounded local runner where practical. A local schedule (e.g., 11:00 PM) is an optional execution arrangement, not approval to install a permanent recurring task, alter machine power/security settings, run indefinitely, or use the owner's live save. Validate a short supervised pilot first. Pin disposable checkout/build/save, source and configuration manifests, independent artifacts, explicit time/work/iteration limits, exclusive process and project ownership, allowed experiment scope, stop conditions, durable logs and preservation checks. Run the expensive campaigns using the existing risk-based qualification stages, not after every small change. Use completion-driven checks rather than unnecessary periodic model turns. Morning analysis or bounded automatic experiment continuation is allowed when locally authorized; account/tool availability, usage limits, machine power, Unity licensing, prompts and scheduler behavior must be verified before relying on unattended execution. No local schedule has been created by this workshop.

**References:** DEV-01–02, DEV-05; M2–M6; Phase 8 §10; Development Rule 10; `Docs/testing/qualification-supervisor.md` readiness stages and process/preservation rules.

### M7.02: Independent experimental tuning with owner approval of permanent changes (modified B + C)

**Owner decision:** Codex may independently investigate, select alternative tuning values and run experiments without individual preapproval, then reset to the original approved configuration and provide findings and recommendations for consolidated final owner approval. This authorizes experiments, not autonomous permanent retuning.

**Implications and operating boundary:** Preserve the approved M6 workbook and a verified baseline of the actual production configuration and source before experimentation. Prefer an isolated disposable worktree or separately bound validated configuration inputs consumed by the actual production simulation, with no modifications to canonical owner saves, original approved workbook, production branch or captured historical runs. No new player-facing tuning system. Experimentation can vary supported numeric configuration within approved mechanics; changes to rules, eligible content, save contracts, permissions, gameplay behavior, scope or safety/qualification bounds require their ordinary approval gates. Ordinary fixes implementing approved behavior remain authorized; do not disguise design changes as defect fixes.

Codex may iteratively propose and test alternatives using the same fixture conditions, including multiple candidates in a bounded campaign. Select candidates on multiple metrics, not only kills or a single economic score. Keep rejected results and record negative tradeoffs. No unbounded autonomous optimization, hidden live retuning, weakening test assertions or bypassing workload limits. Stop on unresolved process/preservation/safety conflicts or required owner decisions. At completion, failure or interruption, verify the production baseline remains unchanged or has been restored exactly through authorized isolation/recovery; report unresolved preservation uncertainty and block further affected writes rather than claiming success. Do not commit, push, merge or ship experimental numbers as approved production values. Archive candidate configurations/diffs, source identities, comparative evidence and the recommended consolidated patch separately. Owner approval of the permanent changes and independent review precede production application; rerun or reconcile applicable qualification on final approved configuration. Preserve the initial numerical package as historical approval evidence even after any later approved retuning.

**References:** DEV-01–02, DEV-06; M6 approval/tunability; Development Rules 1–4, 8–10; qualification supervisor evidence identity/reuse and preservation policy.

### M7.03: Complete playable capability, not final polish (B)

**Owner decision:** Proceed to Architecture after Monsterology meets approved gameplay scope, meaningful strategic choice, applicable qualification and owner gameplay acceptance. Defer final polish and comprehensive integrated balance refinement.

**Acceptance inventory (all pending implementation/evidence):**

- Research and progression: approved roster/permissions and level-cap ranks; legitimate paid level/class/form changes; reduced class reactivation; dormant investment handling; authentic achievements and accurate requirements.
- Lifecycle/economy: shared recruitment level, direct form selection, inspection advancement, atomic draft and reserve-aware prices, identity-preserving movement/evolution, proportional injury, vacancy-only recovery, verified base/progression payments and refunds, no duplication, historical compatibility.
- Combat: class targeting, coordination, bounded wounded resilience, all four approved signatures and Shaman support, normal action economy, effect duration/stacking, legal non-damaging rounds, bounded nonprogress handling, deterministic chronological evidence and safe failure. Preserve historical executables and captured rules.
- Player experience: understandable and localized contextual controls, performance feedback from available evidence, research discovery, meaningful composition and layout choices, build/run/inspect/revise/rerun; applicable mobile accessibility and owner UAT.
- Qualification: configuration/content lint and export checks, affected Unit/SIT and integration tests, appropriate save/migration/readback/atomicity and replay/restore evidence, representative balance scenarios, Windows standalone/native/lifecycle/preservation and applicable platform/performance gates under existing governance. Focused implementation iteration, independent UAT readiness review, owner UAT, remaining final mandatory qualification, independent merge review. Do not claim a pass until evidence exists.

No requirement to complete later Architecture, full five-floor balance, exact offline activation, Blueprint and loot economy, post-MVP formations, manual targeting, extra Shaman classes, bulk progression, dragons/liches, resurrection or final artwork now. Preserve compatibility with eligible future exact-event processing without prematurely activating it. No automatic merge or unilateral scope expansion.

**References:** `docs/planning/post-gd60-mvp-execution-plan.md`; Phase 8 §§5–6, 10; Development Rule 10; `Docs/testing/qualification-supervisor.md#readiness-stages`.

## Existing approved invariants carried forward (not new votes)

- Goblinoid and Undead roster, nonexclusive branches, individually researched classes, optional Warlord/Wight Lord bosses and authentic achievement gates are governed by Phase 8 §§5–6. Crossbowman and Boneguard remain in scope. Goblin Warrior excluded as a new class; inspect `mon_300` legacy mapping without false credit or data destruction.
- D182: completed legal Goblin Archer ranged attacks dealing positive HP damage. D183: actual HP damage survived by Skeleton Warrior per incoming attack; fatal attack adds zero. D184/D201: eligible Hobgoblin plus another distinct eligible Goblinoid attacking same adventurer in same encounter, one credit per qualifying encounter, no positive damage requirement. D185: actual positive damage prevented by Wight Sentinel/Reaper wounded resilience; pre-boss achievable. Pool eligible evidence. D150: exact eligible offline credit, no estimates.
- D151–156: Precision Shot, Shield Brace, room-wide eligible Goblinoid Rallying Order, multi-target Dread Presence; ordinary action economy, advanced nonboss once per encounter, bosses reusable at configured cooldown; no separate ability research. D198: same-named effects strongest only with canonical ties; different names may coexist under approved types. Do not reopen settled rules without explicit amendment.
- One wallet, protected reserve, vacancy-only existing recovery, no free injury reset from moving, stable IDs, canonical ordering, atomic persistence, versioned saves/migrations, configuration-owned tuning, localization, exact-once authentic events, protected historical replay and mobile-safe workloads. No duplicate writable state authority.

## Completed workshop

| Group | Status |
|---|---|
| M1 Individual progression and investment | Approved (4 decisions) |
| M2 Level scaling and advancement constraints | Approved (4 decisions) |
| M3 Monster roles and tactical differentiation | Approved (4 decisions) |
| M4 Family mechanics and signature abilities | Approved (6 decisions, plus zero-HP-change clarification) |
| M5 Player interactions and combat feedback | Approved (5 decisions) |
| M6 Complete numerical configuration package | Approved provisional package v0.1, subject to configuration ownership and integrated validation |
| M7 Integrated balance and implementation acceptance | Approved (3 decisions; isolated experimental tuning and representative balance qualification) |

## Handoff and unresolved gates

At workshop completion, reconcile this capture with current main and the merged Research/Trapcraft PR; extend the canonical Gameplay Decision Log with actual repository decision IDs and dates, update affected specifications with narrow supersedence references, then prepare the implementation-ready package and acceptance plan. Do not add this capture as a second canonical authority. Review content schema, stable legacy IDs, payment provenance, direct recruitment/evolution pricing, cap ranks, combat profile versioning, active run snapshots, save/migration, recovery, deterministic ability events, offline eligibility, localization, qualification and mobile workload. The v0.1 numerical package is provisionally approved; reconcile it against the final dependency contracts and qualify the actual implementation. M7 acceptance decisions are approved; all implementation and qualification gates remain pending. This register is not merge approval or implementation evidence.

## Implementation preparation and next sequencing

All seven Monsterology workshop groups are complete. The approved numerical workbook is unchanged. The owner authorized preparation in advance, not immediate implementation against an unmerged dependency. The last independently verified dependency checkpoint remains main `9c4a65517325392cc06416a460dd89602a43b2f4`, PR #279 open at `85cd847a7fdecd5dcf767c0f1394bb2eadbd4111` (historical checkpoint; re-fetch at handoff). No current PR review or merge approval is implied.

Recommended dependency-ordered implementation milestones, subject to final repository inspection:

1. Reconcile owner approvals into the existing canonical Gameplay Decision Log and narrowly amend affected specs; verify stable legacy IDs, actual content export authority, current research gates, paid acquisition provenance and final Trapcraft settlement and save/executable contracts. Resolve ambiguous effect expiration, rounding, capability/profile eligibility, legacy permission treatment and level/cap update policy in a reviewed technical contract. Do not create a competing permanent register or second runtime authority.
2. Implement and validate authored profiles, research ranks and branch/achievement permissions, prices, individual progression authority and historical paid investment classification. Preserve one wallet and existing draft/transaction authority; reconcile legacy saves, captured runtime rules and failed writes.
3. Implement the versioned authoritative combat successor and genuine event receipts: targeting, support, mitigation, ability eligibility, timing, strongest-only stacking and bounded progress. Reuse current admission/workload guarantees; inspect effect branches, replay/checkpoint compatibility and prospective production admission safety before enabling.
4. Integrate the actual map-first placement and inspection flows, selection preference, upgrades, prices and research/encounter feedback. Qualify coherent production gameplay. Keep progression and simulation authority independent of presentation.
5. Execute representative fixture comparisons and owner UAT with the approved baseline. Use bounded isolated alternative experiments only as warranted; restore/verify baseline and seek consolidated approval for permanent retuning. Complete remaining applicable qualification and independent final review.

The exact PR decomposition is not decided: choose the smallest dependency-correct coherent capability after reviewing the merged predecessor, with incremental checkpoints or separate PRs where independent review capacity, save risk, or qualification boundaries require it. Do not start speculative scheduling infrastructure as a new prerequisite. Local unattended operation is an optional optimization to validate using the current supervisor, not a requirement for merge.

After Monsterology planning, Architecture and five-floor progression is the recommended next advance-planning workshop. Actual implementation sequencing must be reassessed against main and the active roadmap. No GitHub files or local machine schedules were changed by this workshop.
