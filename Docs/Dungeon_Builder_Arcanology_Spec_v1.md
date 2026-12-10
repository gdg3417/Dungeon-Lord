Status: Locked for MVP implementation support. Document date: January 15, 2026.

### 2026-12-10 Workshop successor precedence

Apply [L3 position-based authorization](../docs/planning/decisions/workshops-1-10-blueprints-and-loot.md#equipment-crosswalk-and-catalog) over original three-band scope and names. Retain Fundamentals, separate free analysis, paid projects, stock and successor authoring review. Follow L5.03 for the [separate Ward permissions](../docs/planning/decisions/workshops-1-10-blueprints-and-loot.md#perception-and-ward).

Scope: Research branch rules, data model, MVP node set, and expansion policy.

# 1. Purpose

Arcanology research governs loot blueprints, limited enchant hooks, and reserve efficiency for loot crafting. In MVP it stays lightweight and focuses on making loot feel like a strategic dial rather than a faucet.

# 2. Branch structure

- Arcanology is organized into: Loot Access, Loot Control, Craft Reserve Efficiency.

- Loot blueprint depth is post-MVP. MVP nodes should teach the loop and UI.

- Arcanology should connect to heat and reputation through extracted tradeable value.

# 3. Research unlocking contract

- Each research node unlocks exactly one effect profile.

- Effects are applied through the global stacking order and may be clamped or soft capped.

- Research progress continues offline but completion is pending until online verification.

# 4. Runtime behavior

- On completion, add the effect profile to active modifiers and unlock lists for loot tags when applicable.

- Blueprint style unlocks add permitted_loot_tags or permitted_items to the player unlock sets.

- If a save loads with a missing effect profile, disable the modifier and flag for review.

# 5. Balance guardrails

- Arcanology must not allow high tier loot without discovery gates in post-MVP.

- Reserve reductions must not trivialize the reserve pressure loop.

- Control nodes should improve clarity and tuning options more than raw output.

# 6. MVP node set

MVP includes a minimal, readable node set that demonstrates the branch fantasy and connects to the core loop.

## Loot Access

- ar_000: Arcanology Fundamentals

<!-- -->

- Unlock: Enables Arcanology research category

- Prereqs: None

- Notes: Root node

<!-- -->

- ar_100: Steel Loot Authorization

<!-- -->

- Unlock: Allow Steel tier items to appear in eligible loot tables

- Prereqs: ar_000

- Notes: MVP tier cap, future hooks: Mithril Authorization

## Loot Control

- ar_200: Room Loot Calibration I

<!-- -->

- Unlock: Unlock basic per room loot tuning controls

- Prereqs: ar_000

- Notes: Future hooks: calibration II, rarity shaping

## Craft Reserve Efficiency

- ar_300: Craft Reserve Efficiency I

<!-- -->

- Unlock: Small reduction to loot craft reserve costs

- Prereqs: ar_000

- Notes: Future hooks: efficiency II, category specific reductions

# 7. Data model and tables

- ResearchNode table is the single authoritative list of research entries.

- Branch specific effect tables store tunable effects referenced by ResearchNode.effect_profile_id.

- Profiles are data driven so tuning does not require code edits.

- Saves store unlocked IDs and completed research IDs, not numeric outputs.

# 8. Linting requirements

- FAIL if a ResearchNode references a missing effect_profile_id.

- FAIL on circular prerequisites.

- FAIL on duplicate IDs.

- WARN if a node has no future hooks declared in notes.

- WARN if a node effect is strictly positive with no tradeoff tags.

# 9. How to add new content

1.  Add a new effect profile row in CoreEffects with a stable eff_id.

2.  Add a ResearchNodes row that references the effect profile.

3.  Declare prerequisites and ui_group.

4.  Run lint checks, fix FAIL items.

5.  Add one test scenario verifying the modifier applies in the correct formula layer.

<!-- P8-00-2026-10-20 -->

### Phase 8 owner-approved design precedence (2026-10-20; after merged PR #245)

For future Phase 8, Arcanology permissions and discovered analysis evidence gate **individual item/material-tier Blueprint Research projects** on the independent one-slot Blueprint track (D90–D109). Item-tier research is not a rarity research per item; each researched blueprint authors eligible rarity profiles, items are automatically selected for suitable paid stock subject to legality/affordability and a saved loot-node focus, and General permissions may still gate blueprint availability. Keep `ar_100`/`ar_200` as **historical existing references** until reviewed content mapping determines how Steel/focus permissions are represented. Old loot-table reserve reductions and ongoing research project reserves cannot silently act as the new per-created-item or upfront project charge formula (D130–D139). Actual IDs/costs/sample targets/eligibility and data-authoring authority must be validated in a separate implementation/content PR. See [Phase 8 owner lock](../docs/planning/decisions/phase-8-owner-design-lock.md).

## 2026-12-01 Phase 8 workshop reconciliation

DL-GAME-033–034 supersede historical Steel, calibration and reserve-efficiency plans (ar_100/ar_200/ar_300) for the new catalog. Preserve IDs and compatible claimed/paid rights under explicit mapping. Fundamentals grants Bronze and free explicit analysis. Iron/Steel require sequential permissions, Core 3/5 and distinct claimed equipment Blueprints by approved counts. Specialization applies to future purchases; Craft Efficiency discounts future creation, never reserve or original paid cost. Two independent slots, local Start/Claim in MVP, genuine remote verification at release.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-037 supplies ordinary level availability for genuine discovery when implemented. Use actual individual levels under DL-GAME-033 and the independent causal sample source contract, including later Steel eligibility. No approved discovery weight or real Steel pacing follows from the recruitment worksheet. L7 retains trade, stock, extraction and Heat rules.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
