# Fights and visits: current game against native play

**Version 2, corrected after [Review 2](PR_291_Review_2_Connection_And_Movement_2026-12-23.md).** L12 to L15 and the corrections of its section 5.3 are included. Each was checked in the code.

Activation PR 2, part 1 of the owner's order of 2026-12-23. Made by reading the code at `bec2f092`. Nothing was changed. Step 11 still measures both systems with numbers.

**Why now.** The plan said that visits and fights already work in native play (row E7). That was wrong: monsters never walk. The owner saw it in Preview 1b. So every part of a visit was compared at once, and not only in step 11.

**How to read it.** *Approved* names the owner decision or adopted design text that wants the difference. *Loss* means that native play does less, or something else, and no approval was found. A loss is fixed before the switch-over, or the owner approves it.

Current game: `RunSimulationService` with `CombatC0Geometry` and `CombatC0Kernel`. Native play: `FineDetachedForeground`, `FineActualCombat`, `FineMotion`.

## Losses

| No. | Current game | Native play | Fixed in |
| --- | --- | --- | --- |
| L1 | **Monsters go to the party.** Each living melee monster is put on a free tile next to the party, from any distance in its room (`TryEngagement`) | Until step 8 monsters stood at their post and only made way during a retreat. Phase 7A0 Decision 52 requires movement toward targets | **Fixed in step 8**, [own design](Monster-Movement-Design-2026-12-23.md) |
| L2 | **Side branches are a choice.** A party weighs reward, danger and its condition, and can skip a branch (`BranchDecisionResolver`) | No choice. Members walk into a branch because it is unexplored | **Fixed in step 9.** The party decides with the rule of the current game, once the fight in the room is over and somebody has seen the branch |
| L3 | **All loot on the way is collected.** The path leads to every loot node that can be reached in a room | Until step 8 a member went to the nearest goal it knew. A node that nobody had seen, or that was farther away than the exit, could be left behind | **Fixed in step 8** (moved from step 11 by Review 2). Rule: nobody goes to the exit while the party knows a reachable node in a required room. Step 11 then counts what still stays behind |
| L4 | **A trap that nobody touched does not matter for success** | Until step 8 a room counted as cleared only when every trap in it had been used up. A party that walks past a trap is not successful, although it beat all monsters. This also lowers the number of new visitors (`AdventurerArrivalPressureResolver`), and later visitors learn nothing about this floor (`learnable` in `ResolveCompletion`) | **Fixed in step 8**, with the rule for room clearing (C4) |
| L5 | **Deaths cost loot and raise Heat:** 20% of the loot and 0.75 Heat for each dead adventurer, in addition to the normal Heat for a death | Only the normal Heat for a death. `ComposeFineTerminal` does not apply these two | Step 7, with the reports |
| L6 | **Extra loot value.** The loot bonus of placed items raises the value a second time when the party carries it out | Only when it is collected | Step 7 |
| L7 | **The report** holds attraction, interest forecast, demand and feedback tags | Empty. The older screen reads them | Step 7, with the information on the older screen |
| L8 | **Trap damage** depends on all items that the party has reached in the room | Depends only on this trap. The adopted text says to keep the trap rules until each trap has been reviewed. **It goes both ways:** a Spike Trap alone in a Basic room has a strength of 0.06 today and 0.16 in native play. After a Goblin and a Skeleton in the same room it has 0.52 today and still 0.16 in native play. Traps in corridors use the same rule in both | **Kept for now** (owner, 2026-12-26), until each trap is reviewed |
| L9 | **A trap that an earlier party used up has no effect** | It stops each member for one second at every step | **Fixed in step 8** for traps that are gone (C4) and **in step 11b** for used ones (owner, 2026-12-26). Somebody who stepped on the trap before it went off still waits for that second |
| L10 | **Mages and rangers reach 4 tiles** | 15 feet, which is 3 tiles. The authoring file calls the reach a test value, and no approval was found | **Fixed in step 11b** (owner, 2026-12-26): 20 feet, and adventurers see 20 feet |
| L11 | **Allies do not block a ranger's shot** | They can block it, unless the arrow passes over them. One adopted text wants free flight for projectiles, another keeps shots through allies | **Fixed in step 11b** (owner, 2026-12-26). Enemies and solid things still stop an arrow |
| L12 | **A monster that nobody can reach is passed,** and the visit goes on (`RecordBypass`) | A fight is opened as soon as somebody sees it, but it can never begin. From then on nobody goes to loot or to the exit. **The party stays forever** | Step 7, with A1 rule 2 |
| L13 | **Heat, a crisis and mana decide whether a room is cleared:** 0.6, minus 0.004 for each Heat, minus 0.3 in a crisis, plus 0.01 for each mana, plus content. Below 0.5 the party stops | No effect. The fight decides | **Not carried over. Approved by the owner on 2026-12-23.** See below |
| L14 | **Reached loot adds Heat:** a Glittering Hoard adds 0.5 for each visit | Only traps that fired count | Step 7, with L5 |
| L15 | **The report** also holds the chance and its parts, and the effects of the planned and of the cleared rooms | Empty. `GameRoot` and `MvpPlayerLoopSummaryPresenter` read them | Step 7, with L7. The chance itself is not carried over (L13) |
| L16 | **The screens tell why a party went on or left:** the texts `run.floor.exit_...` and `run.floor.descend_...` | The decision was made and used, but it was dropped before the screens could read it. The current game keeps it until the game is closed (`RunTransientEvidence.Retain`) | **Found and restored in step 9** (`DescribeNativeVisits`). The result of a visit also shows the reason on the main screen |
| L17 | **The result of a visit tells the mana** from deaths and strikes | Dropped in the same way | **Found and restored in step 9**, with L16. The mana is known after a restart too, the reason is not, as in the current game |
| L18 | **The result of a visit has a line for each trap:** how much health it took, or why it did not go off | The number of used traps is kept, but not what each one did. This text comes from the data of the detailed replay, which native play does not have (approved) | **Fixed in step 11.** Found in step 9. Each result now has the line for each trap, without the replay. As in the current game, the lines are known until the game is closed: the save does not hold them, so its format is the same. Tests: `H1FineTheResultTellsWhyAUsedTrapDidNothing` and the tests of the codec |
| L19 | **A room can be added automatically,** at the end or between two others | Only free placement, and the player drew every hallway. Step 9 had listed it as not offered | **Restored in step 9b** (owner, 2026-12-24): `AutomaticRoomPlacement` |
| L20 | **A trap in a changed hallway can go directly to another place** | It had to go to storage first, and be placed again from there | **Restored in step 9b** (owner, 2026-12-24): `FineDraftActions`, `FineRoomEditor.PreviewMove` |
| L21 | **A monster can be dragged to its new place** | Only selecting it and tapping the place | **Restored in step 9b** (owner, 2026-12-24), also for traps and loot. Tapping still works |
| L22 | **Adventurers go on when they see the way.** They follow the route of the dungeon | With a hallway that leads back toward the entrance, they first searched almost the whole room. A visit took about 195 seconds instead of about 34 | **Fixed in step 9b** (found by its tests): `FineDetachedForeground`. A part of the floor where the adventurer has not been comes first, then the part where it is, then the rest. A visit through one room takes as long as before. No balance value changed |
| L23 | **A saved room move or room exchange can be undone within 30 seconds,** with the exact mana back, on the developer screen only (`SaveService.UndoStructuralRenovation`) | Missing. Undo while drafting works | **Left out** (owner, 2026-12-26). This replaces D4. Undo while drafting stays |
| L24 | **Visitors who stayed away come back by themselves** when a later visit ends well or the Heat has fallen. The game asks at every step (`LivingDungeonForeground`) | It asked again only after an edit. If a party died and another one inside left well later, nobody came any more | **Fixed in step 11** (found by its long comparison): `FineDetachedForeground.WakeVisitors`. In both systems a dungeon can still lose its visitors for good, because Heat never falls by itself. That is a decision of step 11 |
| L25 | **The result of a visit always fits its record** | With both floors full the largest result was bigger than its limit | **Fixed in step 10** with higher limits (owner, 2026-12-25) |
| L26 | **Opening Analysis or Research with changes** asks: save, discard or continue (K7 a) | Only the message "Save or discard your changes first" | **Stays for now** (owner, 2026-12-26). On the list for the new screen |
| L27 | **Marks on every allowed place** when a room or an item is moved (K7 b) | The answer comes only for the place that was tapped or that the finger holds the item over | **Stays for now** (owner, 2026-12-26). On the list for the new screen |
| L28 | **The editor shows how full a room or hallway is,** for example "Monsters: 1 / 2 in this category" and "Corridor traps: 1 of 1 placed" (K7 c) | Missing. The player saw it only when something was refused | **Restored after Review 3,** `ea753194`: `FineRoomEditor.RoomUse`. A Glittering Hoard counts as two, because it takes the place of two small loot nodes |
| L29 | **A full hallway names the research that gives another trap place** (K7 d) | Missing | **Restored after Review 3,** `ea753194`: `CorridorTrapCapacityText`, the same code for both games |
| L30 | **An invalid place for a room can be kept in the draft** and corrected later, while a floor has one room (K7 e) | Not possible. The player chooses another place | **Stays for now** (owner, 2026-12-26). On the list for the new screen |

**L13, the owner's decision (2026-12-23).** Heat is pressure from the outside world that forces decisions (Spec 2, design document section 6.6, world lore). It is not a force inside the dungeon. The prototype formula is not carried over. Heat keeps its real effects: mana efficiency by tier, fewer visitors in higher tiers, Heat from deaths, and cooling from survivors and extracted loot. Raids and higher tiers stay later work. [Decision log](../decisions/gameplay-decision-log.md#2026-12-23-activation-pr-2).

**Not a difference, but a risk that both share:** a fight may last at most 32 rounds. Native play then leaves the party standing in the room for good (`CombatStalled`), and the floor stays occupied. The current game stops with a technical error. With level 1 monsters no fight comes near this. Step 7 brings monsters of higher levels, so step 7 must test it, together with every other way in which a visit can hang.

## Approved differences

| Part | Current game | Native play | Source |
| --- | --- | --- | --- |
| Who acts | The whole party stands on one tile, and everyone can strike | Each adventurer stands alone. Only those in reach strike | Workshop 3, S3.01 and combat geometry |
| Who acts | A fight is calculated at once and takes 3 seconds | One round each second. Each living fighter has one action | Workshop 3, combat geometry, approves the rounds. **The length of one second is a start value.** The authoring file calls it "Initial round" and names 2 seconds for comparison. Step 11, owner decides |
| Movement | One path for the party, 5 feet each second | Each member finds its own way, 5 feet each second. Bodies cannot pass through each other | Workshop 3, S3.02 to S3.04 |
| Movement | The party knows the whole room | Members see 15 feet, walls and rocks block the view, and they tell each other what they saw | Workshop 5, B2 to B4, approves the rule. **The 15 feet are a start value**, as in L10. Step 11, owner decides |
| Movement | The party arrives as one | All survivors gather before they go down or leave | Workshop 3, S3.09 |
| Targets | Monsters choose warrior, rogue, ranger, cleric, mage. Adventurers choose by placement order | The same orders, but only among enemies in reach | Combat design lock, section 2 and Combat C0 rules |
| Start of a fight | On the first tile where one side can reach the other | When a member in the room sees a monster **and** one side can strike | Workshop 3, encounter boundaries |
| Reach | Counted in tiles | Counted in feet between the bodies. Hand weapons reach 1.5 feet | Workshop 3, combat geometry |
| Blocking | Bodies on other tiles do not matter | Bodies block hand weapons. Magic passes allies | Workshop 3, combat geometry |
| Bypass | A monster that cannot reach anyone may be passed, and the room can still count as cleared | It may be passed, but the room does not count as cleared | Workshop 3: "A legal bypass grants no clear or defeat credit". **That passing works was wrong:** see L12 |
| Room cleared | A formula with Heat and mana also decides | The monsters must be beaten. L4 covers the traps | Workshop 3 for the monsters. For Heat and mana the owner's decision on L13. The source named before did not say it |
| Traps | The first active member is hit | The member who touches the trap is hit and stands still for one second | Workshop 3, "actual contact/exposure", approves the contact. **The stop of one second is a start value** from the authoring file. Step 11, owner decides |
| Traps | Every trap on the path fires | A trap covers one or two feet of a corridor that is five feet wide. A party can walk past it | Workshop 3, same text. Step 11 counts how many traps fire for each visit |
| Loot | Every cleared room gives a roll, also without a loot node | Only loot nodes give loot | DL-GAME-034, "no synthetic room bonuses/rolls". This text belongs to the paid loot system of Milestone 5, so it approves this **only partly**. **Open: the owner decides in step 11.** A dungeon with monsters only gives no loot, and two nodes give two rolls instead of one |
| Loot | Collected by the party | One member must stand next to it, after the fight | Phase 7A0 Decision 51, Workshop 5 |
| Bodies of the dead | No effect | Whoever stands on one takes 5% more physical damage, and walking over one takes 25% longer | Workshop 3 |
| Retreat | Back along the walked way | The fastest known way. Monsters make room and do not attack | DL-GAME-042, amendment of 2026-12-11 |

## The same in both

- Party members, levels, health, damage (except on the bodies of the dead, see above), initiative and the retreat after three rounds without damage to a monster.
- A trap fires at most once for each party, and the best trap expertise among the living lowers its damage.
- No damage by monsters during a retreat, and no fight across rooms.
- The decision to go down to the next floor.
- Dead adventurers pay mana, and every executed strike gives a little.
- Healing and repair on an empty floor.

## What this list does not show

Reading shows rules, not how often something happens. How many traps fire, how much loot stays behind after step 8 (L3), how strong the trap difference is (L8) and what the shorter reach does (L10) need the numbers of step 11.
