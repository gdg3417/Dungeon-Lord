**System Spec 30: Formula Framework and Modifier Stacking Rules**

### 2026-12-10 Workshop successor precedence

Preserve the global formula order and exact arithmetic. Apply [W1 provisional total discounts](../docs/planning/decisions/workshops-1-10-progression-and-economy.md#operating-costs-and-calibration), [authentic costs and paid stock](../docs/planning/decisions/workshops-1-10-blueprints-and-loot.md#owned-nodes-and-actual-paid-stock), and the existing pre-own-Heat and cap/reserve contracts.

*Dungeon Builder, locked design specification*

| Status | Locked |
|----|----|
| Scope | Economy formulas, modifiers, stacking order, caps, advanced view |
| Primary goal | Consistency and predictability across all systems |

# 1. Purpose

Define the standard format for modifiers and the stacking order used by all formulas. This spec ensures that balance changes are predictable, advanced view explanations remain accurate, and event rules can be applied safely.

# 2. Modifier sources

- Research

- Heat state

- Dungeon identity

- Room tags

- Monster family traits

- Seasonal rules

- Contracts

- Sub dungeon modifiers

# 3. Standard modifier types

- Additive flat: adds or subtracts a fixed value

- Additive percent: adds percent in a bucket that is summed, for example plus 10 percent plus 20 percent equals plus 30 percent

- Multiplicative percent: multiplies by a factor, for example times 1.10

- Clamp: min and max bounds applied after stacking

- Soft cap: diminishing returns curve applied after stacking but before rounding

# 4. Stacking philosophy

All systems use a layered stacking model with the same bucket order.

# 5. Bucket order

1.  Base value computation (including per entity base stats and level scaling inputs)

2.  Heat layer (state effects and heat linked multipliers)

3.  Research layer (unlocks and numeric modifiers)

4.  Event or season layer (world event modifiers, season dungeon overrides where applicable)

5.  Clamps and soft caps

6.  Final rounding and display formatting

# 6. Consistency rule

- No per system exceptions to stacking order in MVP.

- If a future exception is required, it must be declared explicitly in that system spec and reflected in advanced view.

# 7. Soft caps and diminishing returns

## 7.1 Where soft caps apply

- Mana per hour

- Loot odds

- Heat reduction effects

## 7.2 Layout stacking diminishing returns

- Diminishing returns are based on threat concentration within a room.

- Threat concentration is computed from monster threat plus trap lethality density.

- The curve is smooth, meaning output still increases but at a slower rate.

Upkeep curves should scale reasonably with progression and are not intended to hard cap play.

# 8. Advanced view requirements

- Show the final formula with substituted values.

- Show modifier breakdown by source and by layer.

- Do not show a delta explanation since last run in MVP.

# 9. Telemetry hooks

- formula_evaluated (formula_id, result_value, layer_summary_hash)

- advanced_view_opened (panel_id, formula_count)

# 10. MVP constraints

- One global stacking order across all systems.

- Layer reporting must match formula evaluation.

- Soft caps are used instead of hard caps where possible.

# 11. Open questions

None.

## 2026-12-01 Phase 8 workshop reconciliation

For DL-GAME-029–035, equivalent cumulative progression uses one price path. Resolve both sides' actual combat stats centrally, author form/class growth and effect semantics, and review integer rounding, damage floors, mitigation attribution and strongest same named effect. Stage-specific single-rank cap and passive contribution apply once. Expected extraction and actual tradeable Heat are separate consumers. Item cost/value and original payment do not share a multiplier chain. Preserve approved numeric packages and review exact receipt precision without global rounding changes.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-039–041 define successor formula order. Direct profile attribute resolution to tenths yields tenths for attack/defense/initiative and whole HP. Sum distinct strongest-eligible outgoing effects, quantize effective attack, subtract eligible typed fixed absorption, cap signed subtype contributions, add eligible tactical mitigation, clamp and apply once, then round final loss half-up and clip to actual HP. Read pre-target power for damaging-action spill and actual actor level for eligible non-damaging spill. Preserve historical arithmetic and existing wallet precision. The exact outgoing bounds and deterministic numeric encoding remain implementation gates.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
