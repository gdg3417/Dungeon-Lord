# System Spec 23: Player Inventory, Storage, and Item Lifecycle

### 2026-12-10 Workshop successor precedence

Apply [exclusive live paid stock, seeded extraction and original-payment refund](../docs/planning/decisions/workshops-1-10-blueprints-and-loot.md#custody-extraction-and-reward-value) in successor. Supersede admitted stock reservations, duplicate item inventory and historical deterministic rounding within that boundary. Keep existing receipts and readback.

Status: Locked v1

Scope: MVP plus forward compatible

1\. Purpose

This specification defines what exists as an item, how loot is represented in MVP, how absorption and research gates work, and how items eventually transition into the external world economy.

2\. MVP Representation Model

2.1 Loot as unlocks and parameters

In MVP, loot drops are not stored as individual item instances in player inventory. Loot functions primarily as unlocks and parameters that shape loot tables and crafting options.

2.2 Materials as counters

Materials are represented as numeric counters, categorized by tier and type.

2.3 No storage pressure for loot drops

Loot drops do not consume storage capacity because the dungeon conjures items on demand from its loot tables.

3\. Absorption and Sample Tokens

3.1 Extracted sample tokens

When a loot item is successfully extracted by surviving adventurers, the player can absorb it into research as an extracted sample token. The research UI shows progress as 1 of X tokens collected.

3.2 Survival requirement

Absorption requires successful extraction by surviving adventurers. Loot that is generated but not extracted cannot be absorbed.

3.3 Death requirement and tradeoff

Absorption also requires at least one adventurer death during the relevant run. This creates an explicit tradeoff: aggressive dungeons increase absorption rate, while safer approaches can gain tokens through lower heat contracts that reward research progress.

4\. Research Gating

4.1 Research eligibility

A loot item becomes researchable only when the player has collected enough extracted sample tokens for that item.

4.2 Research costs

Research consumes time and reserve mana. Research start and completion require online connectivity, with offline completion pending until the next online check.

5\. Loot Pool Unlocking

5.1 Unlock versus usage cost

Researching a loot item does not increase reserve cost by itself.

5.2 Reserve cost occurs on assignment

Reserve cost changes only when the player adds that researched loot item to a specific room's loot table.

6\. Item Improvement Research

After an item is researched and unlocked, additional research paths can improve it, such as quality variants, enchant hooks, or efficiency modifiers. These improvements should remain data driven.

7\. Prohibited Actions in MVP

Items cannot be destroyed, sold, or sacrificed for mana in MVP.

8\. Long Term Item Instances and the External Economy

8.1 External economy entry point

True item instances enter the external world economy only when adventurers successfully leave the dungeon with their loot.

8.2 Export crafting

Players can craft specific items for export in later releases. Crafted exports interact with the kingdom and global market simulation, influencing prices, scarcity, and demand.

9\. Save Data Requirements

Saves store: material counters, researched loot ids, sample token counts per loot id, loot table configurations per room instance, and any item improvement research states.

<!-- P8-00-2026-10-20 -->

### Phase 8 owner-approved design precedence (2026-10-20; after merged PR #245)

For **future Phase 8**, distinguish three independent entities: (1) authentic **adventurer-origin discovery and analysis samples**; (2) a reusable player's placed **loot node** with persisted focus and current paid stock; and (3) its **generated item unit** with original creation-cost provenance and collected/extracted attribution (D90–D105, D120–D143, D189–D197). This does **not** create a second physical player inventory. The historical universal requirement that a discovered item be successfully extracted *and* an adventurer die before a sample is eligible is superseded where authentic approved **nonlethal** discovery permits samples at every MVP tier. First eligible discovery counts as the first sample; at most one per item+tier+party visit; retain samples through analysis, clearing redundant counts only after a valid claimed blueprint. Items ignored by the party stay stocked. Collected, unextracted *paid* item portions can return a configured partial fraction of their **original creation mana cost** once at eligible settlement; never restore them to a node, credit unpaid/extracted items, duplicate refund or use world sale value (D195, D197). Existing single wallet, snapshot, occupancy and provenance rules remain. The item-to-party extraction adapter, stored IDs, fractional rounding and schema/migration mapping are a future reviewed implementation gate; the old aggregate roll alone is not sufficient proof. See [Phase 8 owner lock](../docs/planning/decisions/phase-8-owner-design-lock.md).

## 2026-12-01 Phase 8 workshop reconciliation

DL-GAME-029/033–035 govern scoped internal provenance without a physical player item inventory. Move preserves identity and actual cost history, including lawful node stock and compatible Ward association. Retirement requires explicit outcomes and unique receipts, with uncollected stock forfeited, Ward handled separately, and actual collected losses resolved at terminal run settlement. Keep sample and entitlement state separate from equipment, inventory and possession. Review supported legacy custody before replacement.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).
