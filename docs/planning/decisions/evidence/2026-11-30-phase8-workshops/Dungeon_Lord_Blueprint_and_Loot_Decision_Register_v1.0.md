# Dungeon Lord: Blueprint and Loot Economy Decision Register

Version: 1.0 | 2026-12-01 | OWNER DESIGN WORKSHOP CLOSED; L1–L6 approved, L7A–L7D provisionally approved for initial testing, L8 methodology approved; implementation and qualification pending.

## Governance and source precedence

Cumulative working capture of the owner decisions in the Blueprint and Loot workshop conversation. Not a competing permanent specification or runtime authority. Temporary L-series identifiers are workshop references, not production IDs. Reconcile approved decisions into the canonical Gameplay Decision Log and applicable specifications before implementation. No repository changes, implementation authorization, qualification or merge approval are implied.

Repository: `gdg3417/Dungeon-Lord`, default branch `main`. Targeted repository evidence during this workshop resolves to `9c4a65517325392cc06416a460dd89602a43b2f4` (merged PR #278). The historical Architecture handoff records PR #279 Research and playable Trapcraft progression open at `30abd89d34098c7f4da33b0a4bde71362e12ada6`; this is not a fresh PR status audit. Before implementation verify current main, actual Trapcraft, Monsterology and Architecture acceptance, AGENTS.md, supported-save policy, final configuration and relevant tests. Design work can proceed while those predecessors are incomplete. H2 is paused; all sub-dungeons remain outside MVP and initial public release. Exact offline adventurer simulation is a subsequent milestone, not an excuse to fabricate offline results now.

Primary references:
- `docs/planning/decisions/phase-8-owner-design-lock.md` §§4, 7–10; `docs/planning/decisions/phase-8-decision-traceability-index.md` (D51–D143, D186–D197); `docs/planning/decisions/gameplay-decision-log.md` (DL-GAME-007, 010, 011 and subsequent construction amendments).
- `docs/planning/post-gd60-mvp-execution-plan.md`; `docs/planning/phase-8-dependency-roadmap.md`; `Docs/05 - Loot Tables  Value  Attraction.md`; `Docs/09 - Dungeon_Progression_and_Research.md`; `Docs/21 - Economy_Sinks_and_Late_Game_Deflation_Control.md`; `Docs/23 - Player_Inventory_Storage_and_Item_Lifecycle.md`; `Docs/01 - Mana System v3.md`; `Docs/02 - Heat System v3.md`; `Docs/29 - Time_Model_and_Tick_Resolution.md`; `Docs/Dungeon_Builder_Arcanology_Spec_v1.md`; applicable combat/recovery, Living Dungeon and graphical editor locks.
- Targeted code/config inspected: `Assets/_Project/Data/Bootstrap/loot_config.json`, `run_simulation_config.json`; production Research export `arcanology/research_nodes.json`, `arcanology/tables.json`, `trapcraft/research_nodes.json`; `Assets/_Project/Scripts/Services/LootExtractionResolver.cs`, `AdventurerAttractionResolver.cs`, `LootHeatCoolingResolver.cs`; placement identity and structural economy references. This is not a full code, save, test or PR audit.
- Architecture Decision Register v0.7 and Development Handoff v1.0; approved Monsterology design and balance as relevant. The original Architecture and Monsterology numerical workbooks are authoritative but intentionally not attached/reopened. Ask for specific missing inputs only. Preserve approved values absent actual gameplay evidence and explicit owner approval. No invented approved tuning, no duplicate workbook recreation, targeted repository inspection and incremental reviews.

## Existing decisions retained

Independent General and Blueprint slots (D106–109), one project each; upfront usable-mana payment (D138), explicit player start and once-only claim, eligible elapsed time/offline progression, no cancellation or auto-queue for MVP; local verification for MVP with real online verification at public release (D196). No paid no-op projects. Each nonstarter item/tier requires its own claimed Blueprint, not rarity-specific projects; independent item-tier prerequisites (D104), with General permissions and discovery/analysis gates. Starter entitlements are limited and family-themed. Research changes future admitted party snapshots, not in-progress runs. Single wallet and derived protected recovery reserve; all discretionary spending uses usable mana. Preserve legitimate perception, existing party formation and Heat rules, deterministic logical event boundaries, stable IDs and canonical ordering, atomic state publication, versioned saves/migrations, localized UI/reason codes, bounded mobile-safe workloads. Do not use obsolete room roll bonuses or reserve costs as additional authorities.

Historical baseline (not newly approved pricing): Bootstrap has Chipped Coin world value 2/legacy reserve cost 0; Goblin Fang 3/1; Trap Salvage 4/1; Bronze Relic 8/2 (nontradeable). Basic pool includes all four. Old Bronze Relic availability conflicts with new research gate; historical legitimate rights and paid projects require explicit mapping, not silent loss or invented grant. Existing Basic/Hidden Cache/Glittering Hoard acquisitions historically 15/10/25 mana; abstract loot bonuses 4/3/6, attraction 2/1/4, Heat pressure 0/0/1. New stocked value replaces/reconciles synthetic effects; no double counting. Historical Arcanology ar_000 fundamentals, ar_100 Steel authorization, ar_200 room calibration, ar_300 reserve efficiency; exports are not evidence of playable unlocks. Legacy time/discount placeholders are not new tuning. Preserve stable historical references and legitimate entitlements, do not silently repurpose paid effects. Current extraction resolver rounds down survivor-ratio item counts and selects deterministic item IDs, not sufficient proof of paid instance attribution. Current Heat resolver consumes extracted tradeable value; attraction resolver consumes extracted value; actual production path must be reconciled with expected-extraction design.

## L1: Catalog, categories, tiers and rarity (approved)

| ID | Selection | Owner-approved rule |
|---|---|---|
| L1.01 | A | Minimal starter economy, no starter equipment. Shared Chipped Coin, Basic Rations, Trap Salvage; one starter-family material. Other-family material discovered normally. |
| L1.02 | A MVP, B later | Compact catalog now; broader materials and treasure in future. |
| L1.03 | B | Common, Uncommon, Rare, Epic ceiling; per-item permitted rarities, not universal Epic. |
| L1.04 | B | Controlled overlap: high rarity of a lower tier may exceed ordinary adjacent higher tier; higher tiers retain overall potential. |
| L1.05 | B refined | Each item may have multiple primary and multiple secondary affinity classes, not a singleton. Future classes can share either ranking. |

Catalog: Sword, Daggers, Spear, Bow, Staff, Light Armor, Heavy Armor each Bronze/Iron/Steel (21 definitions). Staff rank is quality/capability rather than literal metal. Six materials/treasure: Chipped Coin, Trap Salvage, Goblin Fang, Bone Fragment (Undead material working name), Iron Ore, Bronze Relic. Two magical: Protective Spell Scroll, Magical Charm. Two consumables: Basic Rations, Healing Potion. Total 31 definitions; four starter entitlements per player; 27 remaining discoverable Blueprints (21 equipment, six other). Corrected prior 32-count error. No additional item implied. Stable IDs/working names require authoring review. No standalone ammunition, actual equipping, in-combat potion consumption or separate physical player inventory in MVP.

Owner's example: Warrior, future Swordsman and future Magic Swordsman can all hold primary Sword affinity; Rogue and future Heavy Tank may share secondary affinity. Future classes are examples, not approved content. Use authored sets of class IDs, no duplicate membership within/across rankings for the same item, no hardcoded class enumerations in attraction logic. Class may prefer multiple items; general economic appeal remains. Initial illustrative mapping: Sword Warrior/Rogue, Daggers Rogue/Ranger, Spear Warrior/Ranger, Bow Ranger/Rogue, Staff Mage/Cleric, Light Armor Rogue+Ranger/Mage+Cleric, Heavy Armor Warrior/no secondary, Scroll and Charm Mage+Cleric/other classes; supplies and materials general appeal. The effective mapping and weights are the provisionally approved L7B.05 table below, including Staff primary Mage and Cleric; the earlier illustrative mapping is historical. Affinities independent from primary loot-focus category and discovery eligibility.

## L2: Discovery, samples and analysis (approved)

| ID | Selection | Owner-approved rule |
|---|---|---|
| L2.01 | B | Authored discovery profiles based on class, level and eligible item types, separate from reward affinity. No full equipment/inventory simulation. |
| L2.02 | B | Death, qualifying combat injury, trap encounter and retreat may yield authentic item losses. No routine successful-exit discovery source. |
| L2.03 | A refined | At most one credited sample per item+tier across an entire continuous party dungeon run, not per floor. Item drops probabilistic, item- and event-specific, tunable; loss does not guarantee usable salvage. |
| L2.04 | A | Stop accumulation at required sample count; retain through analysis and research; clear redundant counts only on valid claim. |
| L2.05 | A | Explicit free, untimed analysis; research remains paid and timed. |
| L2.06 | B | Undiscovered category/tier silhouettes; exact identity and requirements revealed on first valid discovery. |

Owner examples: armor nearly impossible to lose nonlethally but can be too damaged to salvage after death; potion more likely to fall out on retreat or trap injury but may shatter on death. Recommended implementation refinement (not an approved exact algorithm): distinct configured loss and salvage probabilities per eligible item/event; resolve from authentic causal events, deterministic seeded streams and bounded opportunities, not fabricated drops or every rendered frame. First valid discovery is sample one; same item/tier may not be credited again in the same run even across floors, while different items can be credited. No guaranteed drop per run, mandatory pity, or samples-to-mana conversion. Meaningful nonlethal opportunities at every material tier remain approved (D142–143); validate ordinary reachable sources for every nonstarter including other-family material, Iron Ore and relic, avoid circular availability. Exact probabilities, event opportunities follow revised L7C.01; acquisition timing, reachable level bands, dedupe/event receipts and salvage implementation require predecessor contract inspection. No extra damaged-item inventory or repair system. Minimal live-observed discovery popups, durable progress independent of UI; no mandatory per-run item ledger (D141).

## L3: Blueprint and Arcanology progression (approved)

| ID | Selection | Owner-approved rule |
|---|---|---|
| L3.01 | A modified by L3.03 | Fundamentals after introductory Adventurer Activity Analysis; unlock explicit analysis and Bronze authorization (not Iron). |
| L3.02 | A | Discovery and samples accrue before Fundamentals; analysis and Blueprint Research wait for permissions. |
| L3.03 | B | Separate Bronze, Iron and Steel General authorizations, expandable beyond MVP. |
| L3.04 | C modified | Steel requires prior Iron authorization, configured Iron Blueprint count and initial researched Core Level 5. Core gates tunable. |
| L3.05 | B | Loot Specialization requires Fundamentals and configured completed nonstarter Blueprint count; permit zero threshold to disable count gate. Mixed initially. |
| L3.06 | B | Craft Efficiency reduces actual creation costs of newly stocked items only. |

Owner rationale: final game intended to sustain months of progression; MVP is a condensed five-floor experience, not the final pace. Extra meaningful research is acceptable; do not collapse goals solely for rapid unlocks. Configuration-own all Core Level and count gates; permit zero count, no hardcoded thresholds. Separate individually researched item/tier Blueprints on Blueprint track. No required lower-tier version of same item; tier gates can require aggregate counts. Efficiency never changes existing stock/payment receipts or creates retroactive refunds. Historical ar_100/ar_200 mapping and ar_300 old reserve effect require explicit compatibility review; no silent reinterpretation of the historical 5% reserve reduction. The provisional creation discount is 10% (L7C.05).

## L4: Node specialization, stock generation and replenishment (approved)

| ID | Selection | Owner-approved rule |
|---|---|---|
| L4.01 | B | Basic Loot Node balanced; Hidden Cache smaller capacity/lower collection likelihood; Glittering Hoard higher capacity/premium rarity weighting. Distinct authored profiles share one item/Blueprint authority, not exclusive catalogs. |
| L4.02 | B | Basic initially available; separate General Arcanology research for Hidden Cache (Fundamentals) and Glittering Hoard (Iron Authorization). |
| L4.03 | B MVP | Mixed, Weapons, Armor, Magical, Consumables, Materials & Treasure. Expand categories and introduce finer research-gated controls post-MVP. |
| L4.04 | B | Strong nonexclusive focus; retain meaningful other-category outcomes. If no affordable legal preferred candidate, temporary Mixed fallback without changing saved focus. |
| L4.05 | A | Focus change preserves existing paid stock; future stocking uses new focus. No free reroll or exchange. |
| L4.06 | B | Authored capacity per node type, partial replenishment allowed; item-unit payment receipts independent of room placement capacity. |
| L4.07 | B | Initial stocking and retries only at eligible vacant active-floor canonical events. |
| L4.08 | B MVP | Persisted per-node automatic refill enabled/paused setting; pause preserves stock and collection, stops new purchases. |

No separate stock upgrade purchase, per-item probability editor, custom spending budgets or player-configured restore priorities for MVP. Initial node purchase is separate from item stock payments; one payment per new real unit. Exclude unaffordable outcomes before selection. Ignored stock persists, even when focus changes or refill is paused. Actual collection depletes node; no refill mid-occupancy, no auto spending on inactive floors. Initial stocking on eligible vacant active floor avoids needing an already-completed run; retry mana-starved nodes at bounded causal opportunities, not frame polling. Recovery order: eligible monsters, eligible paid trap restoration, then loot; respect protected reserve and canonical floor/room/assignment order. Need decide precise unit ordering/refill fairness, timing, initial enable default, collection outcome granularity and UI state detail during numerical/technical review; do not assume an unapproved scheduler or fairness scheme. Show selected node stocked/empty/waiting for mana/paused with accessible noncolor cues and partial occupancy. Legal move preserves node, stock, focus, payment receipts and legal Ward link. Permanent retirement returns verified eligible original node base only and explicitly forfeits uncollected stock once (DL-GAME-011). Preview loss before atomic Save Changes; discard cannot mutate canonical stock. Never silently convert incompatible stock on move, erase legacy assets or duplicate paid rights. Optional-corridor loot topology/compatibility remains a dependency review; Ward restricted to room nodes.

## L5: Extraction, refunds, attraction and world economy (approved)

| ID | Selection | Owner-approved rule |
|---|---|---|
| L5.01 | B MVP, C possible later | Seeded probabilistic rounding of survivor-ratio extracted item count; eventual individual adventurer ownership possible. |
| L5.02 | A MVP, B/C later | Global configurable partial refund percentage on collected but unsuccessfully extracted paid items; future category/rarity/cause variations possible. |
| L5.03 | A | Refund only once at terminal settlement of continuous party run. |
| L5.04 | C | Independently authored world value and creation cost for every valid item/tier/rarity outcome; no mandatory shared scaling formula. |
| L5.05 | B, sanity checked | Authored tradeability per item; compatible with independent valuation. |
| L5.06 | B | Expected successfully extracted world value from stock, legitimate collection/extraction expectations and historical evidence. |
| L5.07 | B | Affinity affects relative class likelihood and bounded overall attraction; preserve general appeal/formation constraints. |
| L5.08 | A MVP, B future | No automatic boss rarity guarantee in MVP; possible later research-gated improved rarity weighting. Boss-exclusive items and themed equipment sets deferred from MVP by owner approval. |

Extraction: for collected count n and survivor ratio r, seeded probabilistic rounding of n*r (integer floor plus fractional Bernoulli, bounded to [0,n]); no survivor means zero extraction, all survivors means all collected extracted. Preserve deterministic selection of unique paid units/portions; no overlap between extracted/lost, never count uncollected stock. Exact stable seed inputs, payment/refund rounding, capped-wallet handling and reconciliation with existing rule versions require technical review. Original actual creation payment (including discount) is refund basis, never current cost or world value. Refund independent of the node and any replacement stock after floor vacancy; no restored item, free credit or refund on successfully extracted/uncollected/forfeited units. Refund fraction provisionally approved at 30% in L7C; exact rounding and capacity semantics remain technical review gates. Persist exact original paid provenance, route collection identities through continuous run transitions, atomic terminal settlement, no duplicate receipt even on resume/replay. No new physical player inventory.

Owner global-economy direction: war may increase weapons/armor demand, famine food demand, peace reduce weapon value. These events are post-MVP possibilities, not authorized systems now. Separate authored baseline world value from intrinsic creation cost; future effective value can change independently of identity, mana cost, original payment or refund. Shared workbook formulas may generate starting figures, but final valid outcomes need independently adjustable config values. Central valuation path, stable item/category IDs and rule versions; logical event/snapshot timing; no retrospective rewrite of settled results. Do not build a dormant market/event engine or network economy now. Tradeability is distinct from value (future regional restrictions possible); all successfully extracted value can contribute to attraction, only eligible tradeable extracted value to loot-based Heat cooling. No Heat reduction from unextracted items, no direct world-value mana source. Preserve other canonical Heat effects and prevent duplicate application. L7B owner-approved trade flags supersede the historical Bronze Relic nontradeable anchor: Bronze Relic is tradeable, Basic Rations is nontradeable for MVP, and all other catalog definitions are tradeable.

Attraction: current stock and expected extraction inform reward appeal under legitimate outside knowledge; avoid hidden layout/stock/trap omniscience and historical rewards permanently generating traffic from empty stock. Primary/secondary class affinities bounded, no repeated multiplying the same value, no guaranteed class slots or eliminated classes; keep existing reputation, Heat, arrival, party composition and survivability authorities. Actual formula/normalization and baseline no-loot traffic require L7C and implementation review. Avoid circular discovery where needed classes cannot arrive until their own loot unlocks.

### L5.08 follow-up (OWNER APPROVED 2026-12-01)

Owner accepts recommendation A: defer boss-exclusive items, equipment sets and set bonuses from initial MVP; no automatic boss-specific rarity guarantee or free reward generation. Historical Spec 5 §§5 and 6.7 require an explicit scope amendment. The one-set-per-family cap is a ceiling, not a requirement. Premium normal paid stock beside optional bosses is the initial design. L8-S09 compares boss encounters and ordinary encounters to assess whether reward accessibility and risk provide sufficient incentive. If insufficient, return to owner with a narrow paid exception or later design proposal, not an automatic scope expansion. Research-gated improved rarity weighting, boss-exclusive Blueprints, themed sets and boss-seeking objectives remain potential future features. No boss item or set statistics added to the 31-definition baseline.

## L6: Treasure Ward (approved)

| ID | Selection | Owner-approved rule |
|---|---|---|
| L6.01 | B | Sequential Trapcraft General Research security ranks; three MVP ranks proposed and accepted through L7A. |
| L6.02 | B | Individually purchased ranks; freely choose selected rank among owned ranks; new Ward Rank 1. Research grants maximum purchasable rank, not free upgrades. |
| L6.03 | A | One bypass for whole protected node per party/visit; success permits ordinary collection, failure denies all linked stock for visit. |
| L6.04 | A | Configured base failure damage by security rank, existing combat rules; no percent-of-HP damage model for MVP. |
| L6.05 | B | Authored class seal aptitude, full leading specialist and reduced team support; not hardcoded Mage/Cleric-only system. |
| L6.06 | B MVP, C later | Legitimately known/inferred protection affects expected extraction; possible extra specialist attraction later. |
| L6.07 | B | Explicit relocate or permanently retire linked Ward in same editing draft when protected node retired. |

Retain D59–88 and D186–188: one Ward per legal room node, specific same-tile overlap only, separate trap vs loot category capacity; no corridor Ward. Trigger only on authentic attempted collection, not entry. Parties without specialist may attempt, every legal matchup retains success and failure chances. Seeded bounded check with relative level/security; failure damages leading eligible magical specialist, or attempted collector if none; blocks only linked node and does not forcibly end party. No reattempt for same party/node/visit, no automatic recharge fee per new party. Snapshot selected security and rules for active parties; legal changes only affect later admitted parties. Ward remains separate stable asset; legal node moves carry association, focus/pause does not affect protection. Independent Ward movement relinks to eligible unprotected node. Retirement returns verified eligible base acquisition payment only, not paid rank upgrade costs; node stock retained when Ward alone retired. When protected node retired, require explicit legal relocation or retirement of Ward in atomic draft; no orphan, silent custody or automatic destruction. New direct workflow supersedes conflicting historical custody only where explicitly approved; reconcile older returned assets and legitimate paid rights. Security level reserve commitment D69 remains applicable; precise reserve basis (selected vs purchased rank, activation, caps), upgrade costs/damage/aptitude, level scaling, tie-break, formula and attempt identity/visit semantics require L7D and technical reconciliation. No extra trap restoration fee per attempt.

## L7A: Research and progression balance (provisionally owner-approved 2026-12-01)

All L7A.01–L7A.07 approved for now. These are baseline candidates to preserve until actual gameplay evidence and explicit owner approval warrant change, not final validated pacing or proof of implementation. Working project labels are not runtime IDs. All prerequisites require valid completed/claimed rights; all thresholds, times and costs configuration-owned. Gate count zero disables count condition; core thresholds tunable. Preserve independent paid research tracks and old-save compatibility.

Architecture anchor (previously approved, not changed here): effective researched Core ranks 1–6, constructed floors required 1/1/2/3/4/5, storage 1000/1500/2200/3200/4500/6000. Base mana/min = 2×core + active floor count, Peace factor 1, Notice .95, Concern .85; with all constructed floors active at required milestone, 3/5/8/11/14/17. Not net spendable income; reserve, recovery, trap costs, stock and other construction/research compete. Existing intro Adventurer Activity Analysis 10 mana/2 min remains separately governed, not included in new totals. Use actual final Monsterology reserve/combat inputs rather than recreating workbook.

### L7A.01–.04: Arcanology General projects

| Project | Mana | Minutes | Prerequisites |
|---|---:|---:|---|
| Arcanology Fundamentals | 35 | 5 | Adventurer Activity Analysis |
| Hidden Cache | 45 | 10 | Fundamentals |
| Iron Authorization | 100 | 20 | Fundamentals; 3 Bronze equipment Blueprints; Core 3 |
| Loot Specialization I | 75 | 15 | Fundamentals; 3 completed nonstarter Blueprints |
| Craft Efficiency I | 100 | 20 | Fundamentals; 5 completed nonstarter Blueprints |
| Glittering Hoard | 150 | 30 | Iron Authorization |
| Steel Authorization | 300 | 60 | Iron Authorization; 3 Iron equipment Blueprints; Core 5 |
| Total (7) | 805 | 160 | |

Iron unlock after Floor 2 constructed + Core 3 claimed; Steel after Floor 4 constructed + Core 5 claimed. No extra hard floor gate. Counts are distinct claimed relevant Blueprints, not starter grants, rarity outcomes, sample counts or unclaimed ready projects. This counting interpretation follows the approved wording; validate against canonical progression, including legacy entitlements.

### L7A.05: Equipment Blueprint profiles

| Tier | Required samples per definition | Mana | Minutes | Definitions |
|---|---:|---:|---:|---:|
| Bronze | 2 | 25 | 5 | 7 |
| Iron | 3 | 60 | 15 | 7 |
| Steel | 5 | 120 | 30 | 7 |
| Totals | 70 | 1435 | 350 | 21 |

Profile shared initially across all seven equipment types per tier, with future authored exceptions possible. This does not override individually authored item economic values. Each Blueprint requires discovery, completed samples, free explicit analysis and claimed relevant tier permission. Low armor loss rates and sample counts must be evaluated together; no higher armor thresholds currently approved.

### L7A.06: Other Blueprint profiles (six per player)

| Definition | Samples | Mana | Minutes | General prerequisite |
|---|---:|---:|---:|---|
| Other-family material | 2 | 15 | 3 | Fundamentals |
| Iron Ore | 2 | 25 | 5 | Iron Authorization |
| Bronze Relic | 3 | 35 | 10 | Fundamentals |
| Protective Spell Scroll | 3 | 45 | 10 | Fundamentals |
| Magical Charm | 3 | 45 | 10 | Fundamentals |
| Healing Potion | 3 | 40 | 10 | Fundamentals |
| Totals | 16 | 205 | 48 | |

Shared starters and chosen family material require no Blueprint purchase; other-family material definition depends on starter selection. Early samples may accumulate before permission. Do not include any boss-exclusive item in current approved totals.

### L7A.07: Treasure Ward General projects (Trapcraft)

| Project | Mana | Minutes | Prerequisites |
|---|---:|---:|---|
| Treasure Ward Rank 1 | 60 | 10 | Trapcraft Fundamentals; Arcanology Fundamentals |
| Treasure Ward Rank 2 | 150 | 30 | Rank 1; Core 3 |
| Treasure Ward Rank 3 | 300 | 60 | Rank 2; Core 5 |
| Total (3) | 510 | 100 | |

These purchase global permissions, not individual Ward placement/upgrades or reserve. Check actual completed Trapcraft prerequisite mapping before enabling.

### Consolidated baseline

| Track | Projects | Mana | Minutes | Samples |
|---|---:|---:|---:|---:|
| General (Arcanology + Ward) | 10 | 1315 | 260 | N/A |
| Blueprint | 27 | 1640 | 398 | 86 |
| Total | 37 | 2955 | 658 summed | 86 |

General timer workload 4h20m; Blueprint workload 6h38m. Parallel slots mean summed timer workload is not elapsed completion time; discovery, affordability, core/other research, claim actions and competing priorities constrain actual pace. Excludes intro, Trapcraft Fundamentals and other predecessor research, construction, stock purchases, recovery, individual Ward investment, and boss-exclusive content. No simulation throughput or final progression times claimed.

## L7B: Item numerical balance (provisionally approved, owner corrections incorporated)

Owner provisionally approved all L7B proposals except three explicitly corrected properties: Bronze Relic tradeable; initial food (Basic Rations) nontradeable for now; Staff primary affinity Mage AND Cleric (neither secondary). All other prices, values, rarity, capability and affinity values retained. These are approved starting values, not production simulation evidence. Existing L7A and prior Architecture/Monsterology approvals remain unchanged. Boss-exclusive items/sets are deferred from MVP under L5.08. Preserve original paid cost and independent world value authorities. The source workbook may use convenience formulas during authoring, but every valid outcome exports explicit independently editable values. No mandatory runtime cost-to-value formula. No market simulation in MVP.

### L7B.01: Equipment outcomes

Each cell is baseline world value / base mana creation cost. Integers proposed to avoid fractional cost authoring at this stage; final payment precision, discount/rounding and refund rounding belong in L7C. All equipment tradeable. Each rarity is an outcome of the same item-tier Blueprint; no separate rarity research. All costs positive, including low-cost starters. These prices are not claimed to produce sustainable net throughput; check actual production simulation in L7C/L8.

| Item | Tier | Common | Uncommon | Rare | Epic |
| --- | --- | --- | --- | --- | --- |
| Sword | Bronze | 8/2 | 11/3 | 15/5 | 20/8 |
| Sword | Iron | 14/4 | 19/5 | 26/8 | 34/13 |
| Sword | Steel | 24/7 | 32/9 | 43/14 | 57/22 |
| Daggers | Bronze | 6/2 | 8/2 | 11/4 | 15/6 |
| Daggers | Iron | 11/3 | 15/4 | 20/7 | 27/10 |
| Daggers | Steel | 19/5 | 25/7 | 34/11 | 45/17 |
| Spear | Bronze | 8/2 | 10/3 | 14/5 | 19/7 |
| Spear | Iron | 13/4 | 18/5 | 24/8 | 32/12 |
| Spear | Steel | 23/6 | 30/8 | 41/13 | 54/21 |
| Bow | Bronze | 9/3 | 12/3 | 16/5 | 21/8 |
| Bow | Iron | 15/4 | 20/6 | 27/9 | 36/14 |
| Bow | Steel | 26/7 | 35/10 | 47/15 | 62/24 |
| Staff | Bronze | 10/3 | 13/4 | 18/6 | 24/9 |
| Staff | Iron | 17/5 | 23/7 | 31/10 | 41/16 |
| Staff | Steel | 29/8 | 39/11 | 53/17 | 70/27 |
| Light Armor | Bronze | 10/3 | 13/4 | 18/6 | 24/9 |
| Light Armor | Iron | 17/5 | 23/6 | 30/10 | 40/15 |
| Light Armor | Steel | 28/8 | 38/10 | 51/16 | 68/26 |
| Heavy Armor | Bronze | 12/4 | 16/5 | 21/7 | 28/11 |
| Heavy Armor | Iron | 21/6 | 28/8 | 37/12 | 49/19 |
| Heavy Armor | Steel | 35/10 | 46/13 | 62/20 | 82/32 |

### L7B.02: Other outcomes and tradeability

Same value/cost notation. N/A means an illegal rarity outcome, not an eligible zero-price item. Starter definitions remain Chipped Coin, Basic Rations, Trap Salvage and the selected family material. Owner approved Bronze Relic as tradeable, superseding its historical nontradeable property. Basic Rations is nontradeable for MVP. New prices and rarity permissions are provisionally approved. Other-family material uses the same authored definition, not another item ID.

| Item | Common | Uncommon | Rare | Epic | Tradeable |
| --- | --- | --- | --- | --- | --- |
| Chipped Coin | 2/1 | N/A | N/A | N/A | Yes |
| Basic Rations | 4/1 | N/A | N/A | N/A | No |
| Trap Salvage | 4/1 | 6/2 | N/A | N/A | Yes |
| Goblin Fang | 3/1 | 5/2 | N/A | N/A | Yes |
| Bone Fragment | 3/1 | 5/2 | N/A | N/A | Yes |
| Iron Ore | 7/2 | 10/3 | 14/5 | N/A | Yes |
| Bronze Relic | N/A | 8/2 | 13/4 | N/A | Yes |
| Protective Spell Scroll | N/A | 12/3 | 18/6 | 25/10 | Yes |
| Magical Charm | N/A | 14/4 | 21/7 | 30/12 | Yes |
| Healing Potion | 8/2 | 11/3 | 16/5 | N/A | Yes |

Catalog check: 21 equipment definitions × 4 rarities = 84 outcomes; 10 other definitions = 22 valid outcomes; total 31 definitions, 106 valid item/tier/rarity outcomes. Four starter entitlements and 27 individual discoverable Blueprints per player remain unchanged. Each valid outcome has an explicit base cost/value; no free item or boss set added. Higher rarity can cost disproportionately more; actual traffic, extraction and Heat determine value to the player.

### L7B.03: Baseline rarity distributions

Percent weights before node-specific and affordability modifiers, applied within a selected eligible item definition in the joint item/rarity selection authority. Grouped display is an authoring convenience, not a limit on independently authored per-item profiles. Forbidden rarities must never appear; filter unaffordable outcomes before a seeded selection and normalize remaining legal weights. L7C must define item weights, focus, node rarity modifiers and the exact joint selection algorithm; avoid double-counting rarity or treating these weights as unconditional final probabilities. No guaranteed rare roll or pity system.

| Item profile | Common % | Uncommon % | Rare % | Epic % |
| --- | --- | --- | --- | --- |
| All 21 equipment definitions | 70 | 23 | 6 | 1 |
| Chipped Coin, Basic Rations | 100 | 0 | 0 | 0 |
| Trap Salvage, Goblin Fang, Bone Fragment | 85 | 15 | 0 | 0 |
| Iron Ore, Healing Potion | 75 | 22 | 3 | 0 |
| Bronze Relic | 0 | 80 | 20 | 0 |
| Protective Spell Scroll, Magical Charm | 0 | 75 | 23 | 2 |

### L7B.04: Capability index

Proposed relative capability ratings, within the same equipment type. Not actual adventurer combat damage, armor mitigation, character level, equip simulation or another currency. Initial shared authoring profile across equipment types, independently overridable per valid outcome; higher tiers retain the highest potential, Epic Bronze can exceed Common Iron, Epic Iron can exceed Common Steel, Epic Bronze cannot exceed Common Steel. Do not compare weapon vs armor as interchangeable combat stats.

| Tier | Common | Uncommon | Rare | Epic |
| --- | --- | --- | --- | --- |
| Bronze | 10 | 12 | 15 | 19 |
| Iron | 16 | 19 | 23 | 29 |
| Steel | 25 | 30 | 36 | 45 |

Proposed non-equipment capability profiles for magical/consumable rewards with meaningful future capability: Protective Spell Scroll U/R/E 12/18/25; Magical Charm U/R/E 14/21/30; Healing Potion C/U/R 10/14/20. These are relative within the item type, not healing quantities or spell damage. Basic Rations, coins, salvage, family materials, ore and relic use world value rather than artificial combat capability. MVP capability may contribute only to bounded class-specific reward desirability in the attraction model, not a duplicate global world-value bonus. Exact aggregation and proof against double-counting in L7C. No actual equipping, potion use or item combat effects.

### L7B.05: Affinities and tradeability

Proposed attraction affinity multipliers: primary 1.25, secondary 1.10, neutral 1.00. These are relative class preference inputs, not direct mana, effective world value, Heat multipliers or independent per-member global traffic bonuses. Use one rank per item/class pair; multiple classes may share rankings. Use a bounded aggregation once per class/party context, exact weighting/caps in L7C. Items with broad general economic interest do not need every class marked primary. Affinity is separate from discovery eligibility. Explicit authored class-ID sets, no future unimplemented classes added to runtime data. Preserve party composition requirements and general economic appeal for all classes.

| Item type | Primary classes | Secondary classes |
| --- | --- | --- |
| Sword | Warrior | Rogue |
| Daggers | Rogue | Ranger |
| Spear | Warrior | Ranger |
| Bow | Ranger | Rogue |
| Staff | Mage, Cleric | None |
| Light Armor | Rogue, Ranger | Mage, Cleric |
| Heavy Armor | Warrior | None |
| Protective Spell Scroll | Mage, Cleric | Warrior, Rogue, Ranger |
| Magical Charm | Mage, Cleric | Warrior, Rogue, Ranger |
| All other definitions | None | None |

Affinities initially shared across each equipment type's three tiers, with the option of independent authored exceptions. Tradeability in outcome tables applies per definition, independent of effective world value and rarity. Only Basic Rations is nontradeable for MVP; all other approved definitions, including Bronze Relic and Healing Potion, are tradeable. No implied change to future food tradeability or other consumables. Effective world value affects attraction; only actually extracted tradeable value may contribute to existing loot Heat cooling. No automatic world event modifier changes to tradeability, payment or refunds. Future demand conditions/market restrictions remain post-MVP.

### L7B review gates

L7B.01–.05 provisionally approved with the three owner corrections above. No implementation or gameplay qualification is claimed. L7C must evaluate affordability, recurring throughput, node/focus weights, discovery pacing, exact discount and refund rounding, expected extraction/affinity and Heat interactions. Existing protected reserve, recovery priority and bounded scheduler remain authoritative. L8 compare low-stock starter, reward-rich and lethal strategies, rare/epic premium expenditure and tier overlap, nontradeable attraction without cooling, deterministic outcomes and future-compatible valuation separation. The integer base costs in this proposal do not establish final wallet precision. Final rarity odds may differ from baseline under legal node modifiers or affordability filters. No production data or workbook updated.

## L7C: Discovery, stock and economic integration (provisional approval with owner revision)

Owner approved L7C.02 through .06 for initial baseline testing and revised L7C.01 to allow repeated authentic qualifying events. Values are provisional, not production evidence. The level bands and other source authoring details in .01 remain working proposals subject to reachability and review; do not treat unpresented technical refinements as independently approved. L7A/B and earlier approvals remain intact. Do not infer current adventurer level availability from hypothetical bands; confirm reachability against the implemented predecessor. Preserve the current canonical time, wallet, protected reserve, event and Heat owners.

### L7C.01 Discovery opportunity and source model

Owner revision: no first-event-only cap or arbitrary three-opportunity maximum per adventurer/run. Multiple distinct qualifying combat injury events and adverse trap activations may generate opportunities; one death event per deceased individual, and genuine retreat events for eligible individuals. A party wipe can yield independent opportunities for each deceased adventurer. Trap injury is not a second combat-injury opportunity for the same event. No routine successful-exit or floor-transition discovery. Preserve the already-approved one credited sample per item+tier per entire continuous party run and cap at required samples. Sample requirements and drop/salvage probabilities, not first-event caps, are the intended primary pacing controls. Keep L7A counts and L7C.02 probabilities for initial testing; compare changes independently using actual event frequencies and adverse seeds. No guaranteed samples.

Proposed technical interpretation: resolve one selected eligible item per authentic opportunity under authored class/level source rules, then loss and conditional salvage. Use stable event, adventurer and party identities; no repeated processing of the same injury/activation/death, no UI/replay/reopen rerolls, no duplicate credit on floor transition. Distinct events must be genuine causal events, not idle, artificial or duplicate checks. Avoid physically losing the same modeled item twice if its loss is already established, even where salvage failed; bounded evidence does not imply a complete equipment inventory. Technical workload safeguards remain mandatory; do not silently truncate eligible authentic events to balance discovery. Exact event granularity and source profile integration require predecessor review. Do not turn already-known items into guaranteed new discoveries.

Owner's future direction: trap-specific item loss and salvage profiles, independent of lethality. Examples: Spike Trap may damage armor but make weapons more recoverable; Chilling Sigil may destroy frozen potions while preserving scrolls; a future Lava Pit may kill while leaving almost nothing recoverable. Snare Trap may favor abandoned equipment/supplies (assistant illustration only). Proposed forward-compatible authoring: default event profiles plus optional trap-definition/item overrides for loss and conditional salvage, with no new trap archetypes or actual numerical overrides approved here. Default L7C.02 table is the initial baseline. Future item-specific trap tuning requires evidence and explicit approval.

Initial authored primary source examples (not exclusive): Warrior Sword/Spear/Heavy Armor; Rogue Daggers/Sword/Light Armor; Ranger Bow/Spear/Light Armor; Mage Staff/Scroll/Charm; Cleric Staff/Scroll/Charm/Healing Potion; general supplies and economic items across all classes. Healing Potion and other economic items may have additional authored sources; all nonstarter definitions need ordinary reachable sources, including other-family materials, Iron Ore and Bronze Relic. Proposed initial source weights: 3 for a typical class-specific item type, 1 for secondary/general eligible type. Separate source profiles from reward affinity. Choose weighted eligible item type first then eligible tier, where applicable. Proposed level bands (not established current runtime availability): levels 1–2 Bronze 100%; 3–4 Bronze 65%, Iron 35%; 5+ Bronze 40%, Iron 40%, Steel 20%. Iron Ore source minimum level 3; Bronze Relic and other non-equipment definitions minimum 1. Do not add a new adventurer-level authority or silently lock Steel to unreachable levels. If these bands do not fit actual level generation, report and request a narrow approved adjustment. No floor/Blueprint authorization gate on discoveries.

### L7C.02 Loss/salvage probabilities

Each cell is percent loss / percent salvage conditional on loss. Initial grouped profiles may be authored per item/tier/event, not hardcoded global category rules. These are conditional on that item being selected from an eligible source profile, not per-run drop percentages.

| Profile | Death | Combat injury | Trap encounter | Retreat |
|---|---:|---:|---:|---:|
| Sword, Spear, Staff, Bow | 65/80 | 12/80 | 12/75 | 20/90 |
| Daggers | 70/85 | 18/85 | 20/80 | 30/90 |
| Light Armor | 70/70 | 5/70 | 8/75 | 8/85 |
| Heavy Armor | 75/60 | 2/65 | 4/75 | 5/85 |
| Protective Spell Scroll | 45/50 | 12/65 | 25/70 | 35/85 |
| Magical Charm | 55/80 | 10/80 | 18/85 | 25/90 |
| Healing Potion | 40/35 | 20/60 | 40/65 | 45/85 |
| Materials, treasure and rations | 55/85 | 15/85 | 25/85 | 35/90 |

Probability of a sample before dedupe/cap = source selection probability × loss probability × conditional salvage probability. Example Heavy Armor retreat loss 5%, salvage 85% yields 4.25% conditional usable sample probability; if selected in 20% of eligible opportunities, 0.85% unconditional per opportunity. Five samples at constant 0.85% would require ~588 independent opportunities in expectation, not an accepted pacing target. Need special attention to armor, Steel and nonlethal reachability; evaluate actual class/level mix and event frequencies, not only drop percentages. No guaranteed drops, pity or hidden scaling; report long tail and adverse seeds before approval to ship.

### L7C.03 Stock profiles and placement prices

| Node | Base acquisition mana | Capacity | Per-unit collection probability after legitimate access | Common/Uncommon/Rare/Epic rarity multipliers |
|---|---:|---:|---:|---|
| Basic Loot Node | 15 | 2 | 75% | 1/1/1/1 |
| Hidden Cache | 10 | 1 | 40% | 0.75/1.25/1.5/1.5 |
| Glittering Hoard | 25 | 3 | 90% | 0.65/1.35/2.5/4 |

Base acquisition prices intentionally retain historical values as a new provisional proposal; actual predecessor config and verified historic acquisition/refund provenance require review. Capacities are item units, not placement slots. Default Mixed, automatic refill enabled. At most one eligible collection resolution per unit per party/node visit, after legal access and successful Ward bypass if applicable; no repeated rolls on idle/return. Ignored stock stays. No hidden-cache stealth system. Higher collection likelihood means higher recurring expense. Actual chance of collection also depends on legal route, arrival at node, decision to attempt, Ward and survival. No mid-occupancy stocking.

### L7C.04 Selection, focus and rarity

Mixed initially gives equal category mass to each category with at least one affordable legal outcome; within categories use authored item-tier selection weight Bronze 1, Iron 0.65, Steel 0.35, other 1 (individually adjustable). Apply node rarity multipliers to L7B per-definition weights and normalize within that definition before forming joint weights. Filter forbidden, unauthorized and unaffordable item-rarity outcomes before selection; never purchase a failed roll. For a selected non-Mixed focus with affordable candidates, allocate 70% of category mass to that category and 30% equally among remaining affordable categories; if no others, 100% preferred; if preferred unavailable, normal Mixed fallback with saved focus unchanged. Normalize remaining legal joint weights within each category. Use actual post-discount creation cost for affordability, process stock positions in stable order, debit and persist one unit/payment atomically; re-evaluate after each debit. No duplicate rarity roll, zero-cost accidental outcome, repeated paid reroll or forbidden rarity restoration.

### L7C.05 Efficiency, refunds and refill

Craft Efficiency I: proposed 10% multiplicative reduction to base creation cost of newly created units only. Failed extraction: 30% global refund of actual original paid cost of lost collected units at terminal continuous run settlement, after determining unique extracted/lost units. No refund on ignored, retired uncollected or extracted stock; no negative cost or refund in excess of payment. Use existing canonical wallet precision (historically double), preserve decimal amounts rather than round to whole mana. Proposed two-decimal payment/refund boundary for this baseline only if compatible with existing transaction precision; 10% discount on integer costs yields tenths, 30% refund yields hundredths. Do not change global wallet schema/precision; if incompatible, explicitly resolve before implementation. Sum lost-unit refund amounts once, cap credit at available storage, consume receipt once even if capacity clips credit. Refill only on eligible canonical vacant active-floor opportunities, after eligible monster and trap recovery, canonical floor/room/assignment order then stable stock position. New placement, vacancy and existing bounded economy opportunities after usable mana becomes available are candidate triggers; no new polling or scheduler authority. Pause stops purchases but preserves stock; resume at next eligible opportunity. Partial fill, affordability filtering, stock permanence and deterministic receipts required.

### L7C.06 Attraction and Heat integration

Conceptual expected extracted value E = sum across eligible publicly knowable/legitimately inferred reward opportunities of resolved world value × expected probability of reaching and collecting × expected extraction probability conditional on collection. No actual hidden stock/location/trap/Ward information leaked; current stock constrains real available opportunities, outside-facing estimate uses existing legitimate observation/reputation rules and is not omniscient. Unknown or sparse evidence requires existing bounded priors or a separately approved calibration, not a fabricated history. Do not add a second analytics authority or simulated future run. No stale past rewards permanently yield traffic with zero eligible stock; existing baseline no-loot traffic remains. For each class, weight each expected value contribution by its L7B affinity. Proposed capability normalization within item type: capability factor min(1, capability/highest permitted MVP capability for same type), applies only to uplift (primary/secondary multiplier minus 1), not general world value. For items with no capability use full configured affinity uplift where applicable. Class multiplier = affinity-weighted expected value divided by E when E>0, else 1, bounded 1–1.25. Apply once to existing eligible class weights and normalize respecting formation constraints; no class elimination/guarantees. Overall reward contribution = E × mean class multiplier weighted by existing eligible baseline class weights (maximum 25% uplift); do not apply a second class/party-size multiplier. Retain actual canonical arrival/Heat/reputation formula and calibrate only after inspecting final predecessor. Exact expectation/reach/history priors and integration coefficient are not finalized here; do not silently copy old synthetic signals or add a new formula in parallel. Preserve existing Heat cooling coefficient/cap unless evidence and owner approval change them; reconcile duplicate historical paths rather than apply twice. Cooling uses actual successfully extracted tradeable effective value, not expected value or affinity-adjusted value. Bronze Relic contributes if extracted; Basic Rations does not. Other existing survival/death Heat rules remain. Legitimate known Ward effects belong in collection expectation; no double-counted penalty. Test no-loot traffic and all class/tier sources reachable.

### L7C review and sensitivity

Owner disposition: .01 revised as above; .02–.06 provisionally approved for initial testing. Any additional technical details previously recorded but not expressly presented, including exact source weights, non-equipment source level gates, precise rounding and affinity normalization, remain proposed authoring/implementation details. L7D revised numeric baseline below is provisionally approved. The proposed model is not proof of economic sustainability or discovery pacing. At Core 1/F1 active Peace, gross passive income 3 mana/min; starter Mixed pool average cost approximately 1.1 mana per unit before modifiers, so a fully accessed Basic node with two stocked units and 75% collection per unit expects 1.5 replacements per visit, roughly 1.6–1.7 mana per visit excluding refunds and all other sinks. At one such visit per minute this is about half gross passive income; at two per minute it can exceed gross passive income. Actual throughput, occupancy, mana refunds, other costs, cap, recovery reserve and passive/active sources require production evidence. Do not infer sustainable node count, target completion time or change prior approved prices without review. Include low-income, high-throughput, nonlethal heavy armor, empty category fallback, scarcity, paused refill, and legitimate attraction/Heat cases in L8. Boss-exclusive items are deferred from MVP and excluded from this numeric baseline.

## L7 implementation and qualification gates

- L7B: provisionally approved; actual config IDs and source/export owner require review.
- L7C: owner-approved direction and .02–.06 provisional baseline; .01 revised for repeated authentic events. Confirm class/level reachability, exact event boundaries, compatible numeric precision and attraction integration. Compare actual throughput, event frequency, sample pacing and costs.
- L7D: revised numerical model provisionally approved. Review actual predecessor combat/Trapcraft/Architecture contracts and qualification evidence. Level-appropriate combat statistics for adventurers and monsters are mandatory, including maximum HP and damage; no invented growth curves.
- Consolidated approved L7 data into Blueprint and Loot Balance v0.1; workbook is a design/authoring reference, not runtime authority. Do not reopen Architecture/Monsterology workbooks wholesale.

## L7D: Treasure Ward numerical balance (PROVISIONALLY APPROVED, 2026-12-01)

Owner feedback on L7D.01: Ward failure must have meaningful consequences, potentially lethal when an adventurer overreaches or is already injured. Owner suggested initial intended adventurer level bands of 1–5, 6–10 and 11–15, with wider bands possible at higher future ranks. Owner subsequently agreed to the revised model and explicitly confirmed that adventurers must use their actual level health as the run baseline, not Level 1 health. This records provisional approval of the revised L7D numerical model, including unchanged aptitude, support, probability and reserve values, for initial baseline testing; no gameplay proof or permanent retuning authority. L7A Ward research prices/times/prerequisites remain approved. Exact tie-breaks and technical contracts not expressly selected still require implementation review. Historical combat configuration has level-one HP Warrior 10, Cleric 8, Rogue 7, Ranger 7, Mage 6. Targeted inspection of `Assets/_Project/Scripts/Gameplay/RunSimulation/RunParty.cs` on main shows the inspected RunPartyMember constructor stores the supplied Level but sets MaxHealth to c.LevelOneMaxHealth, and RunPartyGenerator.Create uses config.InitialLevel. Phase 5B contract section 17 explicitly deferred level 2–50 health progression. This is not evidence that final predecessors will have the same behavior; reverify before implementation. Authentic reachable levels and health progression are dependencies for the proposed level-band model and higher-tier discovery. No new independent Ward-specific health curve or invented Monsterology tuning is authorized.

### L7D mandatory cross-system dependency: actual levels and combat-stat progression

Owner expressly approved using the adventurer's actual class and level health as the baseline of the adventure run. Fresh ordinary party members start with their legitimate level-appropriate maximum and current HP, rather than LevelOneMaxHealth irrespective of level. Use one validated canonical class/level stat authority, configuration-owned health growth, genuine reachable levels, stable run snapshots and existing HP/damage/mitigation/death rules. Preserve current HP across encounters and floor transitions, without automatic healing on descent; preserve level, max HP and current HP on save/resume and do not silently recompute active parties from changed tuning. Test Level 1 compatibility and genuine Levels 5, 6, 10, 11 and 15 where supported, including weaker and stronger classes, injuries, damage/death, immutable snapshots and actual source availability for Steel discovery. The historical main constructor and generator above demonstrate a dependency risk, not a fresh post-predecessor audit. Reverify during Monsterology/combat progression and resolve there if appropriate; otherwise propose the smallest reviewed prerequisite PR before dependent loot/Ward behavior. Exact health curve, supported maximum level, selection distribution and any non-HP stat growth are unselected unless already approved in the Monsterology register/config. Request only the specific missing inputs; do not reopen its entire workbook, introduce permanent adventurer inventory/XP simulation or invent approved values. If intended bands cannot be reached legitimately or a healthy appropriate-level weakest class cannot survive one failed check, stop and reconcile with owner approval before acceptance. No synthetic high-level fixtures alone satisfy gameplay reachability.

**Owner clarification (2026-12-01):** The requirement extends beyond adventurer health to all applicable combat statistics, including adventurer damage and monster HP and damage. For example, a Level 1 Goblin and Level 5 Goblin must have different maximum HP and damage under their actual approved stat profiles. Apply level-dependent scaling through the canonical class/form/species and level stat authority for each side; retain identity and existing class/family/level distinctions, equivalent direct recruitment/evolution stats, and proportional injury rules. Stats that are categorical or intentionally level-independent remain so; do not assume every property must increase monotonically or add new combat mechanics. Use actual resolved stats in combat, mitigation, recovery obligations, ability calculations and relevant projections where applicable; no UI-only scaling or second Ward-specific authority. Verify level selection/reachability and damage as well as health through real gameplay and save/replay. Preserve historical executable versions and in-flight stat snapshots; use reviewed migration, not silent recomputation.

**Dependency action:** During Monsterology/combat progression, audit the already approved Monsterology decision register, relevant numerical inputs and actual implemented config for both sides' stat growth. The Phase 8 owner lock §5 distinguishes individual level and preserves equivalent capabilities and injury through evolution. Historical main RunPartyMember initializes HP at LevelOneMaxHealth, and Phase 5B §17 deferred full monster/adventurer stat growth. These are evidence of dependency risk, not proof of all current or future monster stats being absent. Reuse approved stat curves; identify precisely any missing adventurer or monster scaling inputs and obtain owner approval before implementing new numerical tuning. If unresolved after Monsterology, propose a focused combat-stat prerequisite before dependent Architecture/Blueprint/Ward features as required by actual dependencies. Do not introduce an unrelated equipment, persistent individual adventurer XP, global economy or full combat rewrite. No new health/damage values are selected in this clarification.

**Workshop closure:** Owner approved deferral of boss-exclusive rewards and equipment sets. No additional workshop-wide owner decision is required. Specific missing combat stat curves, source weights, timing/precision contracts and reachability remain implementation gates, not approved numbers.

### L7D.01 Individual investment and reserve

| Selected rank | Incremental placement/upgrade cost | Cumulative paid investment for new Ward | Required protected reserve contribution | Base failure damage | Seal security | Intended adventurer level band | Reference level |
|---|---:|---:|---:|---:|---:|---|---:|
| 1 | 20 | 20 | 3 | 4 | 2 | 1–5 | 3 |
| 2 | 30 | 50 | 6 | 9 | 3.5 | 6–10 | 8 |
| 3 | 60 | 110 | 10 | 16 | 5 | 11–15 | 13 |

Provisionally approved damage 4/9/16 supersedes the earlier 2/3/5 proposal; reference levels 3/8/13 are the midpoints of the proposed bands, replacing 1/3/5. Other candidate values unchanged. Bands are recommended difficulty ranges, not eligibility restrictions, and are independently authored per rank, not hardcoded rank × 5. Later ranks may have 10-level or wider spans if separately approved. Use existing canonical damage, mitigation and death rules; no arbitrary guaranteed kill, no percentage-HP damage, no hard level gate. At historical full level-one HP and assuming no mitigation, rank 1 leaves Warrior 6, Cleric 4, Rogue/Ranger 3, Mage 2 HP; rank 2 leaves Warrior 1 HP and kills other classes; rank 3 kills all five. Injured targets can die at any rank. These are arithmetic illustrations, not production outcomes. Intended in-band full-health targets should be able to survive a single failed check under the actual approved health/mitigation progression; underleveled targets may die. Verify achievable levels 6 and 11 and the weakest eligible class at each band entry before final qualification of these provisional numbers; resolve dependencies or recalibrate with explicit owner approval rather than fabricate HP or silently change combat progression. Higher rank should not be an unreachable or universally fatal reward trap for appropriate-level visitors. No new rank beyond 3 proposed for MVP.

Rank 1 placement cost, Rank 2/3 incremental upgrades. Global research unlocks permission, never grants individual paid ranks. Upgrade one rank at a time, atomically pay actual cost and select purchased rank; subsequent changes among owned ranks free. Provisionally approved reserve basis is currently selected rank on an active placed floor, not highest purchased rank. Lowering security lowers obligation without a wallet credit; raising it requires sufficient total mana to satisfy the increased global protected reserve after any direct payment. No bypass fees or automatic recharge; Ward contribution is protected allocation pressure, not recurring debit. Apply only through existing global reserve owner. Existing lawful retirement refunds verified eligible original base acquisition payment only, no upgrade refund. Inactive-floor obligations must match final existing reserve policy; do not create Ward-specific exception silently. Exact activation/edit/occupancy timing and compatibility require review.

### L7D.02 Aptitude and party support

| Class | Base seal aptitude | Eligible lead specialist |
|---|---:|---|
| Mage | 3.0 | Yes |
| Cleric | 2.5 | Yes |
| Rogue | 1.0 | No |
| Ranger | 0.5 | No |
| Warrior | 0.25 | No |

Authored eligibility independent of class name. Highest eligible living specialist by configured effective aptitude (base aptitude for initial model), then higher level, then canonical identity, leads; if no specialist, actual attempted collector leads. Lead contributes full base aptitude, other living eligible participants contribute 25% each, with aggregate support capped at 2.0 aptitude. Lead level used once for relative-level adjustment. Target on failure is the lead specialist, or actual collector if none. Do not substitute a dead/absent participant, count support twice, or reroll after target failure. Exact candidate/collector eligibility uses existing legitimate collection and combat event boundaries.

### L7D.03 Seeded bypass rule

Provisionally approved percentage-point formula: clamp(50 + 10 × (effective party aptitude − seal security) + 5 × (lead level − reference level), 10, 90). Effective party aptitude = lead base + min(2, 0.25 × sum(other eligible living base aptitudes)). Clamp to 10%–90% for all valid matchups. All constants, bounds, ranks, levels and class values authored and tunable. Revised candidate reference levels 3/8/13 change actual bypass probabilities and must be evaluated alongside stronger damage. With a solo Mage (aptitude 3), level 1 gives 50%/10%/10% for ranks 1/2/3; at respective reference levels 3/8/13, rates remain 60%/45%/30%. These are unvalidated arithmetic examples; aptitude, support and formula are provisionally approved starting values. One seeded check per legal party/node/visit. Success permits ordinary collection, not guaranteed collection; failure blocks only this node for that visit and applies configured damage using existing authoritative combat/HP/death/retreat rules. No separate bypass recharge, direct Heat grant or discovery grant. Any resulting genuine injury/death may qualify under existing approved discovery event rules, never double count the same event. Legitimately known Ward protection affects expected extraction via same bypass semantics and lawful information, no omniscience.

### L7D.04 Qualification and open choices

Test actual rank progression, specialist/no specialist, low/high level and probability clamps, full-health weakest class at each intended band minimum, injured in-band targets, underleveled overreach, actual mitigation, level reachability and distinct lethal vs nonlethal consequences, support cap, one attempt over multiple stocked items, denial of only linked stock, lethal and nonlethal damage, occupancy/move/retire/snapshot/reopen, no duplicate charges, reserve affordability and lowered/raised settings. Compare expected reward, mana expenditure, protected reserve pressure and Heat against unwarded equivalent node. Provisional baseline approval is not final gameplay qualification or permission to permanently adopt experimental changes or retune existing combat/Heat. Boss-exclusive loot is deferred from MVP under L5.08.

## L8: Qualification methodology (approved; fixture implementation pending)

Owner explicitly instructed that same tuning/testing decisions as Monsterology M7 and Architecture A6 remain approved. Use premade representative scenarios, automated production-path simulation, focused owner gameplay UAT, bounded isolated numerical experiments by Codex, preservation of original approved config and explicit owner approval before permanent tuning changes. Complete playable milestone and applicable qualification before advancing; no need to wait for unrelated later systems. Preserve source/config/saves; pin versions, hashes, fixtures, seeds, logical horizons and actual events/receipts. Separate same-seed determinism from multi-seed balance; report adverse/incomplete runs and mismatched inputs. No autonomous permanent tuning commits or gameplay-rule changes; no substitute simulator that fabricates evidence. Any unattended workflow requires the established bounded supervised-pilot authorization and stop controls. Use existing risk-based Unit/SIT/UAT, Windows native/standalone/lifecycle/preservation and applicable mobile gates; requalify changed config. No repeated full suite for every isolated experiment unless required. Independent review before UAT readiness and merge recommendation.

### L8.01 Representative scenario matrix (fixture implementation and qualification pending)

Reuse legal Monsterology and Architecture fixtures; create only missing loot-specific scenarios via actual production APIs. Every paired comparison holds relevant geometry, resources, party generation inputs, rule versions and logical horizon constant except the tested variable; disclose unavoidable mismatches. Use actual ordinary progression separately from prepared boundary fixtures. No fixed seed count or gameplay target invented. Owner UAT uses a small subset of ready-made isolated saves; automated tests cover exhaustive correctness boundaries rather than requiring owner to rebuild all layouts.

| Scenario | Fixture / comparison | Primary evidence and acceptance focus |
|---|---|---|
| L8-S01 Starter journey | Fresh Goblinoid vs Undead starters, same comparable starter resources, Basic node, early legal defenses | Four correct entitlements, affordable initial stock, ordinary nonlethal discoveries, no research circularity or deadlock; readable progress and real opportunity cost of replenishment. |
| L8-S02 Discovery strategies | Matched combat-, trap- and retreat-oriented legal encounters; individual deaths including wipe; repeated distinct causal events | Item/type/tier source distribution, loss/salvage rates, sample pacing including Heavy Armor and potions, no repeated event credits, one item-tier sample per continuous run, no guaranteed drops. Compare event-frequency and sample/drop tuning separately. Trap-specific overrides only when actually approved/implemented. |
| L8-S03 Progression and research | Actual progression through Bronze, Iron (Core 3 plus count) and Steel (Core 5 plus count), parallel General/Blueprint slots, level-appropriate parties | Reachable real level bands, authored actual class/level HP and damage on both sides, genuine level selection and discovery availability, discoveries before authorization, explicit free analysis and paid claim, count caps, no in-flight unlock retroactivity, save/reopen and no duplicate debit/claim. Distinguish prepared fixtures from naturally reached progression. |
| L8-S04 Node specialization | Comparable Basic, Cache, Hoard and Mixed vs specialized focus nodes | Actual stock rarity, category and collection rates, independent values and costs, accessible reward tradeoffs, no universal superior node; unaffordable outcome filtering, Mixed fallback, unchanged saved focus, retained ignored stock and no free rerolls. |
| L8-S05 Scarcity and renovation | Low usable mana with injured monsters, spent traps and several nodes; partial refill, pause/resume, inactive/occupied floors, legal move and retirement | Canonical recovery order, wallet/reserve and cap accounting, stock/payment identity preservation, no mid-occupancy or inactive automatic refill, explicit retirement loss and atomic Save Changes/discard/stale rejection; no duplicated or silent spending. |
| L8-S06 Multi-floor extraction | All survive, mixed survivors, wipe; lower floor restocks while collecting party continues deeper | Unique paid unit provenance, deterministic probabilistic rounding, terminal exact-once 30% refund from original actual payment, cap behavior, no refund of ignored/extracted stock, no resurrection of stock, tradeable-only Heat credit and unchanged later refill. Include interrupted/resumed runs. |
| L8-S07 Economic identities | Comparable low-lethality reward-rich, lethal and hybrid layouts; weapon vs magical focus; tradeable vs nontradeable stock | Actual traffic/class mix, legitimate expected extraction/attraction, bounded affinity, actual world value/Heat and mana flows, viable alternatives and player-readable consequences. Track net recurring costs, usable mana, recovery obligations, capacity losses and research affordability; no invented required ratios. |
| L8-S08 Ward progression | Matched unprotected and protected loot; ranks 1–3, specialists/no specialist, actual levels at band boundaries, full/injured/underleveled targets | Actual level-appropriate max/current HP, meaningful injury and lethal overreach, appropriate-level full-health survivability, seeded bounds/support, one check per party/node, only linked loot denied, rank purchase/selection/reserve, legal move/relink/retire, immutable active rules; no bypass fee. Compare costs, collection and Heat, not just success rates. |
| L8-S09 Boss risk/reward | Ordinary and boss rooms with comparable legal premium paid stock, plus ordinary-reward baseline | Observe actual route/encounter choices, boss encounter risk, access, extraction and value versus cost. No boss-only content or free reward minting assumed. Assess whether premium stock is sufficient; reconsider a narrow boss-exclusive exception only by separate owner decision. |

### L8.02 Tuning and reporting (inherited approval)

Use an initial baseline run followed by bounded isolated comparisons, with actual implemented config hashes, source SHA, fixture inputs, seeds and event horizons. Measure sample progress/distribution, actual party and monster levels, resolved HP/damage and other applicable combat statistics, loss/collection/extraction, actual cost/refund receipts, mana sources/sinks and protected reserve, Heat, traffic and workload. Same seed replay checks exact determinism; multiple seeds support descriptive balance comparisons and long-tail findings, not a guarantee of acceptable pacing. Retain failed/adverse/incomplete outcomes; do not hide blocked progression. Avoid changing several interacting variables together without a controlled explanation. Owner-approved baseline stays unchanged until owner chooses consolidated candidate. Requalify affected tests and required final campaign; no new engine or duplicate simulator, no permanent experimental commits, no unrestricted unattended experimentation.

### L8.03 Completion and owner UAT (inherited approval)

Use prepared isolated saves for an early research/discovery journey, stock economics/focus/refill comparison, multi-floor settlement, and Ward level/risk contrast. Codex completes required automated correctness, save/migration, determinism, Windows lifecycle/standalone and applicable workload evidence before independent review and owner UAT. Owner checks readable decisions, actual effects, sensible progression and ability to adjust dungeon identity; not redundant reruns of automated boundary matrices. Do not claim acceptance on ambiguous evidence. Complete the playable milestone after predecessor and safety requirements are met; exact offline adventurer simulation remains the later milestone and must requalify authentic event processing. No unresolved blocker waived. Boss-exclusive rewards and sets are deferred from MVP by owner approval; no automatic boss rarity guarantee or boss-only items. L8-S09 is a qualification gate for the premium normal stock strategy. No additional numerical values approved in L8.
## Implementation and review boundaries

Reverify predecessors and current main before planning; exact offline adventurer milestone follows Blueprint/Loot and must requalify applicable authentic discovery, stock, recovery, refund, research and Heat timing without extrapolation. Use canonical content authoring/exports, one wallet, existing scheduler and save transaction boundaries. Reconcile legacy loot tables/abstract bonuses, supported saves, old paid/claimed research, starter family rights and node custody before replacing. Preserve in-flight immutable snapshots and supported rule versions; no silent deletion, duplicate stock, refund, rerolls, guessed migrated payments or speculative compatibility grants. Explicitly review optional corridor eligibility and multi-floor collection identity, Ward placement constraints, payment receipts, stable ordering, localization, fail-closed invalid state and bounded workloads. No new second inventory, valuation authority, simulator, market engine, speculative boss systems, broad refactor or H2 work. Final PR sequencing depends on actual code and dependencies, not fixed count. No repository write, gameplay qualification or merge approval in this workshop checkpoint. See the Development Handoff v1.0 for the proposed small adoption PR and subsequent implementation gates.

## Closure and next PR boundary

Fresh repository observation 2026-12-01: main `9c4a65517325392cc06416a460dd89602a43b2f4` (#278); #279 open draft, recorded head `2b12bc8f0150e895608b13768b03c72a9ecd8395`; PR body records accepted owner UAT and final integrated qualification in progress. This is metadata verification, not an independent final review. Owner expects a small PR before Monsterology and Architecture. Recommended interpretation: documentation-only design adoption and dependency reconciliation after #279 merges, not early Blueprint implementation. Preserve active milestone order: Monsterology/combat, Architecture, Blueprint/loot, exact offline Living Dungeon, release. Verify post-merge main, reconcile canonical decisions and specifications, and explicitly identify missing actual level/HP/damage progression for adventurers and monsters. Do not introduce unapproved stat curves or speculative runtime scaffolding. If a separate executable prerequisite is necessary, scope and approve it after inspection. The accompanying balance workbook is provisional authoring evidence; no new executable export or runtime workbook reader is authorized.

## Revision record

| Version | Disposition |
|---|---|
| 0.7 | First materialized cumulative Blueprint and Loot register. Reconstructed L1–L6 and L7A from this conversation; L7A all seven decisions provisionally approved, boss follow-up still open, L8 common method inherited. No earlier Blueprint/Loot register attached or mounted. |

| 0.8 | Added L7B proposed item economic values, rarity, capability, tradeability and affinity profiles; owner approval pending. L7A and all prior approved decisions preserved. |

| 0.9 | L7B provisionally approved with Bronze Relic tradeable, Basic Rations nontradeable, and Staff primary Mage + Cleric. Added proposed L7C numerical/operational model; all L7C values pending owner approval. Boss follow-up and L7D pending. |

| 0.10 | Owner approved L7C.02–.06 initial baseline; revised L7C.01 to permit repeated authentic discovery opportunities, independent individual deaths and future trap-specific loss/salvage profiles. Preserved per-run per-item sample limit and earlier values. Added proposed L7D balance, pending owner approval. Boss follow-up remains open. |

| 0.11 | Recorded owner feedback requiring materially stronger Ward damage, lethal overreach/injury risk and expandable intended level bands. Revised provisional proposal to 4/9/16 base damage and level bands 1–5, 6–10, 11–15 with midpoint references 3/8/13. Inspected current RunParty level/HP contract; real level reachability and health scaling are dependencies requiring verification. All L7D numerical decisions still await explicit approval; boss-exclusive reward follow-up remains open. |

| 0.12 | Owner agreed to revised L7D and explicitly required actual class/level health for adventurer runs. Reconciled L7D provisional approval and cross-system prerequisite, preserved prior numbers, added proposed L8 scenario matrix under inherited testing/tuning methodology. Boss-exclusive rewards and exact adventurer scaling/reachability remain outstanding; no repository edits or gameplay qualification. |

| 0.13 | Owner extended mandatory level scaling to all applicable adventurer and monster combat statistics, explicitly HP and damage. Preserve approved Monsterology tuning and request only specific missing curves after targeted review. Updated cross-system dependency and L8 evidence; boss-exclusive reward disposition is the remaining owner design decision for workshop closure. No repository edits, new stat curves or gameplay qualification. |

| 1.0 | Owner approved boss reward deferral; workshop closed, L7 numerical baseline preserved, L8-S09 retained. Added fresh PR #279 metadata and proposed small design adoption PR boundary. No production or gameplay qualification claim. |
