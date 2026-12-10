# System Spec 9: Dungeon Progression and Research

### 2026-12-10 Workshop successor precedence

Apply [Core and Research](../docs/planning/decisions/workshops-1-10-progression-and-economy.md#core-research-and-five-floors), [actual project authorization](../docs/planning/decisions/workshops-1-10-blueprints-and-loot.md#equipment-crosswalk-and-catalog), and the [claimed Core 4/6 family pathway](../docs/planning/decisions/workshops-1-10-progression-and-economy.md#core-research-and-five-floors). The starter root is free. Paid successor Research preserves explicit Start/Claim, eligible duration and independent slots. Separate valid private local verification and genuine remote public verification.

Status: Locked v1

Scope: MVP plus forward compatible

1\. Purpose of the Progression System

The progression and research system governs how the dungeon grows in power, complexity, and identity over time.

It delivers fast early excitement while sustaining long-term engagement through depth and scarcity.

Progression is capacity-driven, not raw power-driven.

2\. Progression Philosophy

2.1 Overall Progression Curve

Dungeon progression follows a fast early, slow late curve.

Early unlocks arrive quickly while late game depth focuses on optimization and resilience.

2.2 Dungeon Core Leveling

Dungeon core level is capped by a combination of floors and research.

Adding floors increases potential core level, while research unlocks access to higher levels.

2.3 Core Level Effects

Core levels increase maximum mana capacity and unlock new research gated by mana thresholds.

No direct power bonuses are granted.

3\. Research Structure

3.1 Research Cost Model

Research requires both time and mana investment.

Mana is reserved while research is active.

Certain research paths require dungeon activity prerequisites.

3.2 Research Slots

Research is limited by concurrent slots.

Slots are expandable via premium currency.

3.3 Research Priority Rules

Research pauses when usable mana is insufficient.

Reserved mana for infrastructure and monsters always takes priority.

4\. Research Categories

4.1 MVP Research Categories

Mana and efficiency research.

Dungeon infrastructure and rooms.

Monster evolution and behavior (limited).

4.2 Non-MVP Categories

Loot blueprints and enchantments.

Adventurer manipulation and attraction.

Political, economic, and guild interaction research.

5\. Loot and Research Interaction

5.1 Loot Absorption

Loot absorption creates a temporary analysis state.

Blueprints become researchable after analysis.

5.2 Higher Tier Loot Requirements

Higher tier loot requires multiple samples and longer research.

5.3 Discovery Rules

Items must be discovered before research.

Merchant contracts may introduce new items.

6\. Long-Term Pacing and Balance

6.1 Research Caps

No hard caps exist.

Soft caps emerge through rising costs.

6.2 Failure Impact

Failed runs and raids slow research and may destroy partial progress.

7\. Player Choice and Identity

7.1 Specialization

Players may specialize deeply or research everything over time.

Specialization is faster and more efficient.

7.2 Research Permanence

Research choices are permanent in MVP.

8\. System Interfaces

Research interacts with Mana, Loot, Reputation, and Raid systems.

9\. Failure Conditions

The system fails if progression becomes trivial or ignores mana pressure.

System Spec 9 is locked.

<!-- P8-00-2026-10-20 -->

### Phase 8 owner-approved design precedence (2026-10-20; after merged PR #245)

This is an **approved future Phase 8 design**, not a claim about current production research. Sections 3.1–3.3 and the historical one-global-slot requirement are superseded **for Phase 8 MVP** to the extent they reserve research mana throughout a timer, pause paid projects for lower later mana, or allow only one shared General/Blueprint project. The owner approved **two independent single-project tracks** (General and Blueprint); manual start; **one-time atomic upfront spend of usable mana**; offline timer progression; explicit once-only locally validated MVP completion/claim; no cancel/automatic queue; and no unlock/slot release before valid claim (D106–D109, D137–D140, D196). A public production release **after the offline-first MVP** requires genuine backend/online start and claim verification; locally checked state is not online verification. Actual timed/state/save design, gate bypass of legacy online-only restrictions and future server integration require reviewed contracts. Monsterology prerequisite gates may count *distinct researched predecessor-form classes* and authentic achievements (D157–D173, D182–D185, D201), rather than assume universal direct-parent class dependencies. No costs/durations/thresholds are set by this addendum.

Current `PlayerResearchActionHandler` is a **single-slot, no-charge, no-offline-progress local-MVP scaffold**, not proof of Phase 8 paid dual tracks. Follow [the Phase 8 owner lock](../docs/planning/decisions/phase-8-owner-design-lock.md), research section; preserve current behavior until a separately tested PR activates it.

### Owner-approved starter balance and tier direction (2026-11-19)

The owner approved Adventurer Activity Analysis as the introductory Tier 1 balance reference for [PR #271 Review 2](https://github.com/gdg3417/Dungeon-Lord/pull/271). The starting cost is 10 usable mana and completion requires 120 seconds of eligible progression. The existing simulation tick remains 10 seconds. Cost and duration are independently authored project values. Activation depends on establishing how the canonical Research rule is retained for active projects across saves and H1 accepted-time recovery.

Research projects belong to meaningful progression tiers. Higher tiers increase baseline starting costs and completion durations and expand the player's strategic options. Future catalog work should evaluate reusable tier profiles that allow independently balanced project values and preserve deterministic validation and stable content IDs. General and Blueprint remain distinct tracks under the Phase 8 owner lock. Tier count, later project values, and detailed balance remain open.

### Starter Research slice (2026-11-20)

The starter project uses the schema 18 timing contract merged in #272. The starter selection enables an immutable archived rule for 10 usable mana and 120 seconds of eligible foreground activity. An active project retains the rule it started with. The local MVP authorizes Start and Claim without connectivity, subject to the same save and foreground barriers. The initial rule excludes absence from Research progress. Exact eligible offline progression, a separate Blueprint slot, production backend verification, and further tier content remain future work.

## 2026-11-29 initial Research amendment

The [owner decision record](planning/decisions/gameplay-decision-log.md#2026-11-29-owner-amendment--initial-research-and-playable-trapcraft) governs the initial General catalog, independent slot occupancy, local MVP Start and Claim, and eligible offline progression for new paid starts. Already-active projects retain their timing releases. The initial Blueprint catalog is empty, and genuine remote verification remains required before public production release.

## 2026-12-01 Phase 8 workshop reconciliation

DL-GAME-029–035 extend the existing #279 lifecycle. General owns level-cap, floor permit, Core, environmental batch, analysis, Arcanology and Ward permissions. Blueprint owns each analyzed nonstarter item-tier, never its rarities. Floor permit Start requires preceding rank claimed and floor constructed and active. Later deactivation preserves valid paid work and rights. Advanced Analysis needs introductory Analysis and Core 3. Iron/Steel require counted distinct claimed relevant Blueprints and Core 3/5 respectively, not additional floor gates. Start and Claim remain local for MVP, with genuine remote verification at release. Keep immutable active rule versions and upfront actual payment. Exact legacy root/permit/family mappings require review.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

DL-GAME-039–040 preserve authentic D182–185/D201 achievement semantics under the successor. Wounded Sentinel/Reaper credit measures actual incremental rounded and HP-capped prevention by the qualifying contribution. Attack release, fully absorbed hits, flat absorption and an irreversible threshold do not invent positive damage or independent research progress. Keep verified Research and #279 starter claims unchanged. Qualify achievement reachability before dependent unlocks.

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
