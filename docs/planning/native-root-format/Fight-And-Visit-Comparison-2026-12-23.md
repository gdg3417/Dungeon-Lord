# Fights and visits: current game against native play

Activation PR 2, part 1 of the owner's order of 2026-12-23. Made by reading the code at `bec2f092`. Nothing was changed. Step 11 still measures both systems with numbers.

**Why now.** The plan said that visits and fights already work in native play (row E7). That was wrong: monsters never walk. The owner saw it in Preview 1b. So every part of a visit was compared at once, and not only in step 11.

**How to read it.** *Approved* names the owner decision or adopted design text that wants the difference. *Loss* means that native play does less, or something else, and no approval was found. A loss is fixed before the switch-over, or the owner approves it.

Current game: `RunSimulationService` with `CombatC0Geometry` and `CombatC0Kernel`. Native play: `FineDetachedForeground`, `FineActualCombat`, `FineMotion`.

## Losses

| No. | Current game | Native play | Fixed in |
| --- | --- | --- | --- |
| L1 | **Monsters go to the party.** Each living melee monster is put on a free tile next to the party, from any distance in its room (`TryEngagement`) | Monsters stand at their post and only make way during a retreat. Phase 7A0 Decision 52 requires movement toward targets | Step 8, [own design](Monster-Movement-Design-2026-12-23.md) |
| L2 | **Side branches are a choice.** A party weighs reward, danger and its condition, and can skip a branch (`BranchDecisionResolver`) | No choice. Members walk into a branch because it is unexplored | Step 9, together with side branches. No player can build one yet |
| L3 | **All loot on the way is collected.** The path leads to every loot node that can be reached in a room | A member goes to the nearest goal it knows. A node that nobody has seen, or that is farther away than the exit, can be left behind | Step 11 shows how often. Proposed rule: nobody goes to the exit while the party knows a reachable node in a required room |
| L4 | **A trap that nobody touched does not matter for success** | A room counts as cleared only when every trap in it has been used up. A party that walks past a trap is not successful, although it beat all monsters. This also lowers the number of new visitors (`AdventurerArrivalPressureResolver`) | Step 8, with the rule for room clearing (C4) |
| L5 | **Deaths cost loot and raise Heat:** 20% of the loot and 0.75 Heat for each dead adventurer, in addition to the normal Heat for a death | Only the normal Heat for a death. `ComposeFineTerminal` does not apply these two | Step 7, with the reports |
| L6 | **Extra loot value.** The loot bonus of placed items raises the value a second time when the party carries it out | Only when it is collected | Step 7 |
| L7 | **The report** holds attraction, interest forecast, demand and feedback tags | Empty. The older screen reads them | Step 7, with the information on the older screen |
| L8 | **Trap damage** depends on all items that the party has reached in the room | Depends only on this trap. The adopted text says to keep the trap rules until each trap has been reviewed | Step 11 shows the numbers, then the owner decides |
| L9 | **A trap that an earlier party used up has no effect** | It stops each member for one second at every step | Step 8 (C4) removes it for traps that are gone. For used traps the owner sees it in step 11 |
| L10 | **Mages and rangers reach 4 tiles** | 15 feet, which is 3 tiles. The authoring file calls the reach a test value, and no approval was found | Value in `fine_geometry.csv`. Decided with the balance in step 11 |
| L11 | **Allies do not block a ranger's shot** | They can block it, unless the arrow passes over them. One adopted text wants free flight for projectiles, another keeps shots through allies | Step 11, owner decides |

**Not a difference, but a risk that both share:** a fight may last at most 32 rounds. Native play then leaves the party standing in the room for good (`CombatStalled`), and the floor stays occupied. The current game stops with a technical error. With level 1 monsters no fight comes near this. Step 7 brings monsters of higher levels, so step 7 must test it.

## Approved differences

| Part | Current game | Native play | Source |
| --- | --- | --- | --- |
| Who acts | The whole party stands on one tile, and everyone can strike | Each adventurer stands alone. Only those in reach strike | Workshop 3, S3.01 and combat geometry |
| Who acts | A fight is calculated at once and takes 3 seconds | One round each second. Each living fighter has one action | Workshop 3, combat geometry. The one second is a value in the data file |
| Movement | One path for the party, 5 feet each second | Each member finds its own way, 5 feet each second. Bodies cannot pass through each other | Workshop 3, S3.02 to S3.04 |
| Movement | The party knows the whole room | Members see 15 feet, walls and rocks block the view, and they tell each other what they saw | Workshop 5, B2 to B4 |
| Movement | The party arrives as one | All survivors gather before they go down or leave | Workshop 3, S3.09 |
| Targets | Monsters choose warrior, rogue, ranger, cleric, mage. Adventurers choose by placement order | The same orders, but only among enemies in reach | Combat design lock, section 2 and Combat C0 rules |
| Start of a fight | On the first tile where one side can reach the other | When a member in the room sees a monster | Workshop 3, encounter boundaries |
| Reach | Counted in tiles | Counted in feet between the bodies. Hand weapons reach 1.5 feet | Workshop 3, combat geometry |
| Blocking | Bodies on other tiles do not matter | Bodies block hand weapons. Magic passes allies | Workshop 3, combat geometry |
| Bypass | A monster that cannot reach anyone may be passed, and the room can still count as cleared | It may be passed, but the room does not count as cleared | Workshop 3: "A legal bypass grants no clear or defeat credit" |
| Room cleared | A formula with Heat and mana also decides | The monsters must be beaten. L4 covers the traps | Same source |
| Traps | The first active member is hit | The member who touches the trap is hit and stands still for one second | Workshop 3, "actual contact/exposure" |
| Loot | Every cleared room gives a roll, also without a loot node | Only loot nodes give loot | DL-GAME-034, "no synthetic room bonuses/rolls". **You will notice:** a dungeon with monsters only gives no loot |
| Loot | Collected by the party | One member must stand next to it, after the fight | Phase 7A0 Decision 51, Workshop 5 |
| Retreat | Back along the walked way | The fastest known way. Monsters make room and do not attack | DL-GAME-042, amendment of 2026-12-11 |

## The same in both

- Party members, levels, health, damage, initiative and the retreat after three rounds without damage to a monster.
- A trap fires at most once for each party, and the best trap expertise among the living lowers its damage.
- No damage by monsters during a retreat, and no fight across rooms.
- The decision to go down to the next floor.
- Dead adventurers pay mana, and every executed strike gives a little.
- Healing and repair on an empty floor.

## What this list does not show

Reading shows rules, not how often something happens. How much loot stays behind (L3), how strong the trap difference is (L8) and what the shorter reach does (L10) need the numbers of step 11.
