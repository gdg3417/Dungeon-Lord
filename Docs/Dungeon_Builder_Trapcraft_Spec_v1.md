Status: Locked for MVP implementation support. Document date: January 15, 2026.

### 2026-12-10 Workshop successor precedence

Preserve qualified restoration, authorizations and actual original payments. Apply the [Ward successor](../docs/planning/decisions/workshops-1-10-blueprints-and-loot.md#perception-and-ward) over prior aptitude-first, Trapcraft prerequisite and survival assumptions. Apply [discount and calibration rules](../docs/planning/decisions/workshops-1-10-progression-and-economy.md#operating-costs-and-calibration) without overriding current executable economics.

Scope: Research branch rules, data model, MVP node set, and expansion policy.

# 1. Purpose

Trapcraft research unlocks trap types, trap behavior profiles, and limited synergy hooks. In MVP it supports simple trap variety that teaches risk and flow control without heavy simulation complexity.

# 2. Branch structure

- Trapcraft is organized into: Trap Unlocks, Trap Tuning, Trap Synergy.

- MVP should keep trap count small and emphasize clarity of cause and effect.

- Trapcraft must interface with heat through lethality and perceived unfairness messaging.

# 3. Research unlocking contract

- Each research node unlocks exactly one effect profile.

- Effects are applied through the global stacking order and may be clamped or soft capped.

- Research progress continues offline but completion is pending until online verification.

# 4. Runtime behavior

- On completion, add the effect profile to active modifiers and unlocked trap sets.

- Unlocked traps become available in the editor placement UI.

- If a trap id is missing on load, replace with safe fallback and flag for review.

# 5. Balance guardrails

- Traps should not create unavoidable wipes in MVP.

- Trap unlocks must not bypass dungeon difficulty estimate constraints.

- Synergy nodes should be small and additive, not combo explosions in MVP.

# 6. MVP node set

MVP includes a minimal, readable node set that demonstrates the branch fantasy and connects to the core loop.

## Trap Unlocks

- tr_000: Trapcraft Fundamentals

<!-- -->

- Unlock: Enables Trapcraft research category

- Prereqs: None

- Notes: Root node

<!-- -->

- tr_100: Spike Trap

<!-- -->

- Unlock: Unlock Spike trap placement

- Prereqs: tr_000

- Notes: Future hooks: poison spikes, armor pierce

<!-- -->

- tr_110: Snare Trap

<!-- -->

- Unlock: Unlock Snare trap placement

- Prereqs: tr_000

- Notes: Future hooks: sticky tar, frost snare

## Trap Tuning

- tr_200: Trigger Reliability I

<!-- -->

- Unlock: Reduce trap misfire chance and improve predictability

- Prereqs: tr_000

- Notes: Future hooks: reliability II, advanced triggers

## Trap Synergy

- tr_300: Trap Monster Coordination I

<!-- -->

- Unlock: Minor bonus when traps and monsters share a room tag

- Prereqs: tr_100

- Notes: Future hooks: room combo rules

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

The one approved **additional MVP trap archetype** is **Treasure Ward**, linked to an eligible room loot-node instance (D49/D50, D59–D88). It may legally share that node's tile only as a narrow named exception while using a separate trap-capacity slot; one Ward per node, one node per Ward. Security difficulty is individually configured/research-gated and mana-funded; a valid party receives **one seeded bypass attempt per linked node per visit**, with authored Mage/Cleric aptitude and team support; failure damages the primary specialist **or the attempted collector when no specialist is eligible** (D73), denies linked loot but does not necessarily end the visit. Later parties may try again without a generic per-attempt Ward recharge charge. Ward and node can be moved, unassigned and relinked under the explicit custody policies (D186–D188), preserving unrelated stock and immutable in-flight rules. Separately, ordinary authored traps choose **paid single-use replacement**, **paid mechanical reset** (Snare example) or **paid magical recharge** (Chilling Sigil example), with restoration on a legal vacant-floor opportunity following monsters and preceding loot (D199/D200). Do not infer Spike Trap's lifecycle, buy new monsters automatically or add a recharge fee to each Ward attempt. Details of replacement identity, per-trap costs, readiness state and event ordering are technical/data gates. See [Phase 8 owner lock](../docs/planning/decisions/phase-8-owner-design-lock.md).

## 2026-11-29 initial playable Trapcraft amendment

The [owner decision record](planning/decisions/gameplay-decision-log.md#2026-11-29-owner-amendment--initial-research-and-playable-trapcraft) governs initial availability, capacity Research, and restoration. Snare Trap, Spike Trap and Chilling Sigil are initially available. Historical starter unlock nodes and tuning examples remain historical. Analysis precedes the two sequential capacity projects. Spike and Snare use paid mechanical reset, and Chilling Sigil uses paid magical recharge. Trap-specific usable-mana costs are 3, 4 and 4 for Snare, Spike and Chilling Sigil respectively. Required corridors support ordinary traps, with activation in reached-tile order.

**2026-11-30 implementation amendment.** Traps have individual condition and original payment records keyed to their assignment. Spike's existing apparatus is a floor mechanism that extends spikes through openings on a trigger and retracts them when reset. Snare reset and magical recharge likewise retain their assignments and base acquisition payments. A paid restoration is eligible on vacant active floors after monster recovery, with current reserve obligations protected. Assignments are considered in floor order, then by stable assignment ID. An unaffordable apparatus retains its unready condition. Supported historical ownership without payment evidence carries no refund basis. Admitted parties retain their captured geometry, and reached traps check live identity, placement, and readiness before applying effects. See the [Phase 8 checkpoint contract](planning/phase-8-trapcraft-checkpoint-contract.md) for implementation and qualification scope.

## 2026-12-01 Phase 8 workshop reconciliation

#279 governs playable ordinary Trapcraft and its actual paid reset/recharge under the [merged checkpoint](planning/phase-8-trapcraft-checkpoint-contract.md). DL-GAME-035 governs future Ward separately. Claimed ranks grant permission, purchased and selected ranks remain distinct, active selected rank contributes only its specified reserve, one related room node/visit attempt, failure damages the eligible participant and denies linked stock only. No per-visit recharge. Review unimplemented Fundamentals prerequisite rather than repurposing old Research. Research uses local MVP Start/Claim under Spec 09.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-040 requires explicit source-specific applicability before a typed defense change. Preserve #279 trap authorization, existing damage/expertise and restoration. Ward has separate reviewed failure damage, exactly one attempt and selected-rank economics. Qualify real L7D band survivability using successor actual class and level HP, with no automatic typed defense reduction or Ward-specific HP curve. The AP workshop approves no changed trap or Ward values.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
