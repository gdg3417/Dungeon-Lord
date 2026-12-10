# System Spec 16: Adventurer Economy and External World Simulation

### 2026-12-10 Workshop successor precedence

Apply [W5 Guild admission, return and nonreturn](../docs/planning/decisions/workshops-1-10-spatial-and-ecology.md#guild-knowledge-and-natural-admission) over any private-expedition or hidden-state reputation interpretation. The introduction abstracts discovery. Ordinary production uses natural arrivals except two authentic tutorial triggers.

Status: Locked (v1)\
Scope: MVP with forward compatibility

## 1. Purpose

This system defines how adventurers exist in the external world, how they circulate between regions, how loot and death affect the economy, and how the dungeon interfaces with a living but bounded world.

## 2. World Model

Adventurers are finite and simulated at a high level. In MVP, ordinary adventurers are represented as pooled counts or cohorts per region and per level band.

## 3. Adventurer Lifecycle

Ordinary-adventurer lifecycle effects persist across dungeon runs at the pooled or cohort level: progression, gear distribution, retirement, death, circulation, and regional counts may remain durable without giving every ordinary adventurer an individual save identity. Death removes ordinary adventurers from the region with a short cooldown before reappearance elsewhere. Named characters or heroes are the future path for durable individual identity, history, relationships, rivalries, grudges, and disproportionate party-profile influence; that system is not implemented by Phase 5.

**Phase 5 owner clarification:** The pooled/cohort versus durable-individual identity distinction above clarifies the original locked v1 lifecycle language. See the [Phase 5 branching and route-choice design lock](../docs/planning/phase-5-branching-and-route-choice-design.md).

## 4. Loot and Economy

Extracted loot circulates abstractly. Merchant availability is fixed in MVP. No global supply saturation occurs.

## 5. Dungeon Competition

Dungeons do not compete for a single global pool. Competition is indirect through reputation and archetypes.

## 6. MVP Boundary

The world economy is a background approximation with visible effects only.

## Owner-approved living-dungeon scope addendum (2026-10-12)

See the [Living Dungeon Owner Design Lock](../docs/planning/decisions/living-dungeon-owner-design-lock.md). Spec 16's pooled/cohort lifecycle is explicitly **deferred for MVP**. Its locked v1 language about persisted ordinary-adventurer regional counts, progression, gear distribution, retirement, death/circulation and cooldown does not authorize implementing regional cohorts as part of the MVP living-dungeon work. A bounded waiting queue, deterministic party scheduler, or stable run identities are not cohorts and do not satisfy those lifecycle requirements. The future living dungeon may create independent dungeon parties from configured conditions; region-wide cohort simulation requires separate scope approval. Historical Spec 16 language remains traceability and is superseded only for MVP implementation scope as stated here.

## 2026-12-01 Phase 8 workshop reconciliation

DL-GAME-033–034 govern the MVP world-economy boundary. Independent authored world value and creation mana cost allow legitimate extracted goods to drive the approved attraction and tradeable Heat channels. Actual world value grants no mana. War/famine/demand modifiers and markets remain future options. Keep production value authoring separate from historical payments and only reward genuinely observed extraction.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-037–038 use statistical rarity, legitimate accessibility and opportunity suitability. Private discovery/report sale and Guild discovery/reward/dispatch are lore for the distinction between shared reports, a known dispatch and an unreported visit. No physical Guild payments, literal travel, persistent individual population or market in MVP. Legitimate scope and confidence are required for observations and nonreturn. Absolute traffic stays with existing admission authorities.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
