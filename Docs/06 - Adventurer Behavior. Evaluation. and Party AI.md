**System Spec 6: Adventurer Behavior, Evaluation, and Party AI**

### 2026-12-10 Workshop successor precedence

Apply the [actual movement and combat geometry](../docs/planning/decisions/workshops-1-10-spatial-and-ecology.md#actual-movement-and-combat-geometry) and [legitimate perception and tactics](../docs/planning/decisions/workshops-1-10-spatial-and-ecology.md#perception-party-behavior-and-defenders). Coarse shared-anchor, unavoidable strict shortest-route and universal transparency assumptions remain historical when a qualified successor activates. Preserve actual-level capture, typed damage and the verified transition of manual controls.

**Status:** Locked (v1 for MVP), forward compatible for expanded synergy\
**Scope:** MVP + forward compatible

------------------------------------------------------------------------

**1. Purpose of the Adventurer System**

Adventurers are the heart of the dungeon ecosystem. Their variety, motivations, and behaviors determine:

- Dungeon traffic and composition

- Mana generation via damage and deaths

- Heat generation via deaths and perceived unfairness

- Loot extraction based on survivors

- Emergent stories and dungeon identity

This system defines:

- How adventurers evaluate dungeons

- How parties form

- How they behave inside the dungeon

- How class and personality traits influence decisions

------------------------------------------------------------------------

**2. Adventurer Classes**

**2.1 Launch Classes (MVP)**

- Warrior (Defense)

- Rogue (Damage, melee physical)

- Mage (Damage, ranged magic)

- Cleric (Support)

- Ranger (Damage, ranged physical)

These map directly into the MVP synergy model (Defense, Damage, Support).

**2.2 Future Classes (Forward Compatible)**

Summoners, martial hybrids, advanced magic, and support specialists as defined in your design doc v2. These later hook into expanded synergy rules such as elemental school complementarity.

------------------------------------------------------------------------

**3. Adventurer Personality Traits**

**3.1 Trait Set**

Existing traits plus the new locked traits:

- Altruistic

- Goal oriented

- Gambler

**3.2 Trait Persistence (Locked for MVP)**

Traits are **fixed per adventurer** in MVP.

Forward compatible extension:

- Traits can evolve based on dungeon experiences, but this is deferred.

------------------------------------------------------------------------

**4. Party Formation and Synergy (Updated and Locked)**

**4.1 Role Buckets (MVP)**

Each class is assigned a primary role bucket:

- Defense: Warrior

- Support: Cleric

- Damage: Rogue, Mage, Ranger

Damage subtypes (for synergy variety):

- Physical melee: Rogue

- Physical ranged: Ranger

- Magic ranged: Mage

**4.2 Party Synergy Goal**

Parties attempt to form compositions that maximize survivability and efficiency.

High synergy example target:

- 2 Defense

- 2 Damage (ideally 1 physical and 1 ranged, or 1 physical and 1 magic)

- 1 Support

Other acceptable variations exist, but parties with only one role type are considered low synergy.

**4.3 Synergy Scoring (MVP)**

Each party gets a synergy score from 0 to 1 that influences:

- Expected deaths

- Retreat probability

- Loot extraction likelihood (through survival)

- Stability of behavior inside the dungeon

Proposed MVP rule based scoring:

Start at 0, add points:

- +0.30 if at least 1 Defense

- +0.20 if at least 2 Defense

- +0.25 if at least 1 Support

- +0.15 if at least 2 Damage

- +0.10 if damage includes at least 2 subtypes (melee physical, ranged physical, ranged magic)

Penalties:

- −0.40 if party has only Damage

- −0.40 if party has only Support

- −0.40 if party has only Defense

Clamp to 0 through 1.

This is intentionally simple, explainable, and easy to tune.

**4.4 Forward Compatible Synergy Expansion**

Later versions may add synergy based on:

- Complementary elements and schools of magic

- Counter coverage against dungeon monster types

- Status effect diversity

- Combo mechanics similar to type advantage logic

This can be layered on top of role synergy.

------------------------------------------------------------------------

**5. Adventurer Dungeon Evaluation**

Before entering a dungeon, adventurers evaluate:

- Expected extracted world value from loot (Spec 5)

- Dungeon heat level and reputation

- Known monster types and floor themes

- Dungeon rating

- Personal loot preferences by class

- Personality traits

Examples:

- Gamblers tolerate high danger for rare rewards

- Goal oriented adventurers prioritize shortest path to targets

- Altruistic adventurers avoid unfair lethal dungeons and retreat to save allies

Evaluation outputs:

- Enter or skip

- Party size selection

- Party role mix attempt

- Likelihood of repeat runs

------------------------------------------------------------------------

**6. In Dungeon AI Behavior**

**6.1 Navigation and Targeting (MVP)**

MVP path behavior is rule driven:

- Default parties clear rooms in order toward the depth goal

- Goal oriented trait increases preference for shortest path and skipping optional rooms

- Curious trait increases optional room exploration

**6.2 Combat Behavior (MVP)**

Combat behaviors are defined by role:

- Defense: draws threat, holds frontline

- Damage: prioritizes targets, seeks burst windows

- Support: healing, buffs, utility

Trait modifiers:

- Cautious retreats earlier

- Reckless pushes deeper and takes higher risk

- Gambler delays retreat and interacts with more loot and traps

- Altruistic attempts rescue behaviors

**6.3 Retreat Logic (MVP)**

Retreat decision uses:

- Party average health

- Number of downed allies

- Synergy score (high synergy reduces panic retreats)

- Trait modifiers

Retreat increases survival, reducing heat and increasing extracted loot.

------------------------------------------------------------------------

**7. Interfaces**

**7.1 Mana System**

- Damage drives skill spill

- Deaths drive death mana

- Gambler and reckless behavior increases volatility and spikes

**7.2 Heat System**

- Deaths drive heat, scaled by adventurer value

- Low survival means less loot extraction and less cooling

- More stable synergy reduces deaths and political danger

**7.3 Loot System**

- Loot preference influences who enters

- Survivors determine extracted loot

- Dungeon loot design shapes class distribution over time

------------------------------------------------------------------------

**8. MVP Constraints**

For MVP:

- Traits are fixed per adventurer

- Synergy uses role bucket scoring only

- No elemental school synergy yet

- AI uses rule based behavior

------------------------------------------------------------------------

**9. Phase 5B Authority Clarification**

The owner-approved [Phase 5B production tuning and run-condition contract](../docs/planning/phase-5b-production-tuning-and-run-condition-contract.md) merged in PR #211. Phase 5B1 merged in PR #212 at `ff797d7249d0ab50025a0e506d4c0c0c922f15ab` and owns the transient 3–5 member run roster, formation, targeting, integer HP, and death authority. Its per-run behavior profiles are assigned independently of class and remain distinct from any future durable adventurer-trait identity. Aggregate survivor-ratio rules are not a parallel casualty authority. PR #213 implements the Phase 5B2 decision, traversal, corridor encounter, survivor-learning, transient-diagnostics, Decision 30 v2, and atomic complete-run integration and has passed automated and owner manual qualification. Schema remains 10 and no migration is added.

Phase 5B uses configurable class-based formation and content-owned targeting. The initial optional-corridor trap uses `LeadActive`, but formation is not a universal targeting rule: later monsters and attacks may flank, target rearline or roles, or affect multiple members under their own approved content policies. The long-term Cleric Support/healing direction remains valid, but Phase 5B adds no healing mechanic without a later approved contract.

### Owner-approved monster combat and occupancy clarification (2026-10-14)

The [Combat and Reserve-Backed Floor Recovery Owner Design Lock](../docs/planning/decisions/combat-and-recovery-owner-design-lock.md) governs future monster combat and living-dungeon floor occupancy. Existing Phase 5B transient adventurer HP, casualty, formation, and mana authorities remain unchanged. Future combat starts with deterministic one-action rounds, basic attacks, simple class-aware targeting, eligible overlapping monsters, and legal geometry/range/line of sight; this does not authorize complex abilities or a second casualty/reward authority. MVP allows at most one party per floor, with multiple parties on different floors. No gameplay implementation is claimed by this addendum.

## 2026-12-01 Phase 8 workshop reconciliation

DL-GAME-030/032–035 govern future evaluation and party AI. Preserve legitimate formation and survival decisions, then consume actual admitted member level, HP, damage and applicable class stats. Affinity is authored multi-class reward appeal with no guaranteed slot and no duplicate multiplier. Discovery uses genuine adverse events and separate source profiles. Earlier boss-set party behavior is outside MVP. Keep optional bosses and evaluate risk with paid normal stock. No general in-run equipment, potion use or new persistent adventurer XP follows from these changes.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-037–042 govern successor formation, actual stats and retreat. Keep 3–5 and existing class selection while anchoring a reference level in one shared bounded companion window. Preserve heterogeneous lawful capabilities and individual actual stats through descent, reopen and replay. An objective is intent, with no guarantee, automatic difficulty match or hidden knowledge. After the configured complete rounds without actual party-inflicted defender HP loss, use lawful party retreat. Distinguish it from technical retreat, ordinary interruption and existing injury/defeat outcomes.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
