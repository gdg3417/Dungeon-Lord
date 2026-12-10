# System Spec 21: Economy Sinks and Late Game Deflation Control

### 2026-12-10 Workshop successor precedence

Apply [W1/W2 operating costs and calibration](../docs/planning/decisions/workshops-1-10-progression-and-economy.md#operating-costs-and-calibration) and [G2.02 recovery](../docs/planning/decisions/workshops-1-10-living-dungeon-and-ui.md#vacancy-and-mixed-recovery). Preserve paid spending, reserve and one authority. Craft I 5% replaces earlier 10% and later authorized ranks set total discounts.

Status: Locked v1

Scope: MVP plus forward compatible

1\. Purpose

This specification defines mandatory economic sinks and the deflation control levers that keep the game strategically interesting as output scales.

2\. Design Intent

2.1 Late game feel

Late game should feel powerful but still pressured. Players should always be managing tradeoffs, not idling into an unbounded optimal state.

2.2 Heat as risk driver

Heat is primarily a risk driver and limiter. It is not a required progression ladder.

3\. Growth Speed Control

3.1 Fill time guardrail

The economy must avoid reaching maximum mana capacity too quickly. A primary guardrail is a minimum fill time target, initially about 2 minutes, meaning the player should not fill from empty to full in less than this target during the stages where it applies.

3.2 Future scaling of the guardrail

At later points, the minimum fill time target can increase or shift to a different controlling variable to slow pacing as complexity rises.

4\. Mandatory Sinks

4.1 Monster upkeep

Monster upkeep is a reserved mana sink that scales with both monster level and monster count.

4.2 Expansion upkeep

Expansion upkeep is a persistent sink tied to dungeon size and depth.

4.3 Renovations

Renovations are an active sink tied to structural changes to layout and room typing.

5\. Expansion Upkeep Scaling

5.1 Components

Expansion upkeep scales using three components: tiles influence cost per room, rooms influence cost per floor, and floors increase costs using an escalating coefficient per floor index.

5.2 Tuning knobs

Tuning knobs include per tile base upkeep, per room multiplier, and per floor escalation coefficient.

6\. Renovation Rules

6.1 Cost triggers

Renovation costs trigger when moving tiles or swapping room types.

6.2 Loot table edits

Loot table edits do not trigger renovation costs. Loot table edits change reserve cost through the loot system's reserve computation.

6.3 Experimentation grace window

For the final Phase 7 production graphical editor, experimentation occurs in a non-authoritative transactional draft and final commit review; a 30-second cost-free canonical renovation undo is not required. The Phase 4/Bootstrap legacy undo remains historical implementation evidence and may remain temporarily while production capability migration is incomplete, but it is not the final production-editor contract.

7\. Deflation Control Levers

7.1 Primary lever

The primary stabilizer is increasing upkeep curves, especially monster upkeep scaling.

7.2 Soft caps

Soft caps are preferred. Output can continue to grow but should do so with diminishing efficiency and increasing management cost.

7.3 Layout stacking control

If needed, introduce diminishing returns for repeated identical tile patterns or repeated identical monster stacks within a room, but only as a secondary lever.

8\. Risk Reward at Higher Heat

8.1 Positive pressure

Higher heat implies higher tier adventurers, which can yield better loot odds and higher value extraction when successful.

8.2 Counterbalancing risk

Higher heat also increases raid risk and the probability of outcomes that set back research progress.

9\. Player Fairness and Escape Hatches

9.1 Intended escape hatches

When players feel stuck, they should be able to rebuild layout, change monster roster, and refocus research. Progress should not require pushing into high heat as the only solution.

9.2 Clarity

The UI should make clear which sink is limiting progress, for example expansion upkeep, monster upkeep, or lack of usable mana due to reserves.

### Owner-approved protected reserve and recovery spending clarification (2026-10-14)

The [Combat and Reserve-Backed Floor Recovery Owner Design Lock](../docs/planning/decisions/combat-and-recovery-owner-design-lock.md) governs future reserve-backed affordability. Keep one total-mana wallet; derive a global required protected floor from configured obligations and calculate discretionary usable mana as `max(0, TotalMana - RequiredReservedMana)`. Construction and upgrades must afford both purchase cost and added obligation. Recovery may spend protected mana once, while leaving the required amount unchanged. The current `ManaReserve` field remains the spendable wallet; no second balance, tuning value, or implementation is introduced here. Existing mana sources and sink authorities remain in force.

<!-- P8-00-2026-10-20 -->

### Phase 8 owner-approved design precedence (2026-10-20; after merged PR #245)

For future Phase 8, the older loot-table edit reserve-pressure model is superseded where it implies a recurring fee for stocked item definitions; actual individually selected item **creation** charges mana once, and later affordable vacancy refill charges again only for a **new unit**. General and Blueprint Research charge once at start rather than reserve/pausing for research upkeep. Safe vacancy restoration priority is **monster recovery → eligible paid trap replacement/reset/recharge → eligible paid loot-node refill**, never authorization for automatic purchasing of new monsters (D138, D189–D200). True single-use replacement, mechanical Snare reset and magical Chilling Sigil recharge each have **definition-authored costs**; no global free reset (D199/D200). Partial failed-extraction item-cost recovery is a narrowly bounded adjustment (D195/D197), not a freely farmable world-value-based income source. The current single wallet and existing protected-reserve owner remain definitive; ordinary optional actions must not spend protected funds absent reviewed authorization. See [Phase 8 owner lock](../docs/planning/decisions/phase-8-owner-design-lock.md).

## 2026-12-01 Phase 8 workshop reconciliation

DL-GAME-029/031/034–035 distinguish old paid base, permanent advancement (including dormant history), operating cost, stock, Ward rank and protected reserve. Separate actual receipts and exclude reactivation/recovery/permission and current prices from permanent monster investment refunds. Rank reserve is not expense, no Ward recharge, and node retirement forfeits uncollected stock. Actual original paid collected loss can receive a separate capped exact-once terminal credit. Preserve structural reuse and settlement. Model operating margin across combat, Architecture, Trapcraft and loot at their checkpoints before final release acceptance.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-041 changes the successor’s spill source. Retain authenticated death mana and historical #279 HP-loss-based receipts. Use observed gross and capacity-clipped credits, reserve and actual operating expenses to qualify economics, particularly repeated absorbed hits and support before lawful retreat. No separate per-action wallet grant, reserve sink or universal ratio/profit target.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
