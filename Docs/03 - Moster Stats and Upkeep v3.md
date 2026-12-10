**System Spec 3. Monster Stats and Upkeep (Draft v3 Locked Pending Final Numbers)**

### 2026-12-10 Workshop successor precedence

Apply the [merged recovery and successor mixed-deficit ordering](../docs/planning/decisions/workshops-1-10-living-dungeon-and-ui.md#vacancy-and-mixed-recovery) and [paid individual rules](../docs/planning/decisions/workshops-1-10-progression-and-economy.md#individual-progression-and-commitment). Same-individual revival preserves actual identity and the readiness/reserve contract. Qualified discretionary restoration uses usable mana only. The protected offline deficit and mixed entitlement remain successor work.

**Purpose**

Monsters define dungeon identity and difficulty. Their scaling and upkeep enforce tradeoffs between power, density, and sustainability.

------------------------------------------------------------------------

**Inputs**

- Monster base stats

- Monster level

- Evolution tier

- Synergy bonuses

- Active monster count

------------------------------------------------------------------------

**Outputs**

- Monster damage

- Monster health

- Summon cost

- Reserved mana upkeep

------------------------------------------------------------------------

**Core Rules**

**Stat Scaling**

Health = Base Health × (1 + Level × 0.12)

Damage = Base Damage × (1 + Level × 0.10)

------------------------------------------------------------------------

**Summon Cost**

Summon cost = Base Cost + (Level × 10 mana)

------------------------------------------------------------------------

**Evolution Efficiency**

Tier 2 evolution\
+20 percent stat efficiency

Tier 3 evolution\
+35 percent stat efficiency

------------------------------------------------------------------------

**Monster Upkeep**

Each monster reserves mana based on:

- Monster level

- Evolution tier

Upkeep is a **reserved mana cost**, not a continuous drain.

Upkeep formula conceptually scales faster than linear to prevent infinite low level stacking.

------------------------------------------------------------------------

**Replacement Logic**

When a monster dies:

- If sufficient mana exists, it is replaced automatically

- If insufficient mana exists, the slot remains empty

The dungeon continues operating with reduced effectiveness.

This can cascade into further danger if too many monsters are missing.

Monster deaths do not directly create penalties. The cost is implicit through upkeep pressure and replacement risk.

------------------------------------------------------------------------

**Player Decisions Enabled**

- Fewer elite monsters versus many weak ones

- Managing reserved mana headroom

- Intentional monster loss as a recovery tool

- Timing expansions around upkeep capacity

**Failure Conditions**

- Excessive upkeep starves usable mana

- Poor monster composition weakens dungeon defense

- Over commitment increases systemic risk

### Owner-approved recovery clarification (2026-10-14)

The [Combat and Reserve-Backed Floor Recovery Owner Design Lock](../docs/planning/decisions/combat-and-recovery-owner-design-lock.md) supersedes the future-facing automatic replacement and empty-slot rules above. On vacant floors, approved recovery first restores eligible injured or defeated existing monsters toward configured functional readiness, preserving monster identity and committed progression. Insufficient funding leaves an inactive pending defense and pending recovery; automatic creation of a replacement identity is not the default. New-identity replacement remains a separate future option. Stable monster HP/level persistence, slot representation, and migration require save-design review. The wording above remains historical design evidence and describes no shipped recovery implementation.

## 2026-12-01 Phase 8 workshop reconciliation

For the successor combat milestone, DL-GAME-029–030 supersede the draft summon price and stat formulas, minimum summon levels, floor-based progression caps and faster-than-linear upkeep aspirations. Use equivalent cumulative standard cost, paid individual progression at shared claimed caps, authored profile-specific linear monster growth and actual combat stats for both sides. Preserve identity and proportional injury. Readiness reserve derives from actual scaled max HP. Historical executable semantics stay frozen. The approved M6 baseline and missing adventurer curves/level generation and rounding gates are linked from the decision log.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-039–040 replace direct M6 combat growth, minimum damage 1 and its shared 65% mitigation cap in the successor. Profile-specific linear attributes derive actual HP, attack, defenses and initiative under the shared formula contract. Keep M6 as comparison and retain approved lineage, costs, readiness/recovery and tactical roles. The wallet reserve uses real max HP through the existing authority. Qualify injury preservation and historical versions.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
