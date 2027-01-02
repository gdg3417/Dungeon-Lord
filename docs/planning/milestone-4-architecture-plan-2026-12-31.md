# Milestone 4: Architecture and five-floor progression, the approved plan

Approved by the owner on 2026-12-31, with all eight recommendations and six additions. The additions are already part of this text. The binding short form is in the [decision log](decisions/gameplay-decision-log.md#2026-12-31-milestone-4-architecture-and-five-floor-progression). **Step 1 is finished:** merged on 2027-01-01 as `9c521c9a` (PR #297), after Review 9. The [design of step 2](step-2-floors-three-to-five-design-2027-01-02.md) was approved on 2027-01-02. Its save format waits for the check by the reviewer and for the owner's yes.

Base: `main` at `929d3ca8`, after PR #295.

## What the player gets

Today the real game has one floor. After this milestone a player researches, buys, builds and opens floors 2 to 5, and visitors go down through them. The Core of the dungeon grows through research, holds more mana and earns more. New things for rooms are stone columns, low rocks and shallow water. A new dungeon starts with one monster family, and the second one is earned late.

## The four playable steps

| Step | What the player gets | Save format | Pull request |
| --- | --- | --- | --- |
| 1 | **The Core and the second floor.** Core levels through research, the first permits, floor 2 and side branches in the real game. Visitors choose their level and their depth together | Small change: the chosen depth of a party | A |
| 2 | **Floors 3, 4 and 5**, with a permit and a price for each. A shorter pause after building | **Large change:** the save is split by floor | B |
| 3 | **New surroundings.** Columns, low rocks, the Flooded Basic Room, the pillar pattern, water that slows down | Step 2 already leaves room for the owned columns and rocks. The design says exactly what is added | C |
| 4 | **Families and floor reports.** Choice of the first family, the second one through Core 4 and 6, reports for each floor from Core 3 | Step 2 already leaves room for the floor reports. The design says exactly what is added | C |

Each step starts with a short design that the owner approves, and ends with a preview. Every step changes the rules, so each one needs a new dungeon.

**Why this order.** Floor 2 is already built and only locked, so step 1 shows progress early. Floors 3 to 5 cannot come before the new save format. The second family needs Core 6, and Core 6 needs floor 5, so it comes last.

**Reviews.** A: one review before the merge. B: a check of the save format before it is built, and a full review before the merge. C: one review before the merge. The owner tries a preview before each review.

**Model.** Steps 1 and 2 are High-Risk, because they change saves and the one place that decides how much mana fits. Steps 3 and 4 are Complex. Recommended: Opus 5.6 High for all four. If Opus 5.6 is not available, the work pauses and the owner is asked.

## Approved values

All are approved as starting values (2026-11-30). They stay in data files and are not tuned in this milestone.

**Floors** ([register A5.01](decisions/evidence/2026-11-30-phase8-workshops/Dungeon_Lord_Architecture_Decision_Register_v0.7.md))

| Floor | Size in tiles | Floor space | Permit | Research time | Price of the floor |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | 12 x 12 | 60 | none | none | free |
| 2 | 14 x 14 | 80 | 150 | 25 min | 450 |
| 3 | 16 x 16 | 115 | 350 | 45 min | 800 |
| 4 | 18 x 18 | 150 | 650 | 90 min | 1,400 |
| 5 | 22 x 22 | 210 | 1,100 | 180 min | 2,300 |

- The research for a permit can start when the permit before it is claimed and the floor before it is built and open.
- A permit only allows buying. The floor, its rooms and its hallways cost extra.
- Before buying, the game shows price and conditions. It shows the exact size only after buying, as the owner wished.

**Core** (register A5.02)

| Core level | Needs a built floor | Price | Research time | Mana that fits | Income of the Core per minute |
| --- | --- | ---: | ---: | ---: | ---: |
| 1 | 1 | free | none | 1,000 | 2 |
| 2 | 1, and claimed Adventurer Activity Analysis | 100 | 15 min | 1,500 | 4 |
| 3 | 2 | 250 | 30 min | 2,200 | 6 |
| 4 | 3 | 450 | 60 min | 3,200 | 8 |
| 5 | 4 | 800 | 120 min | 4,500 | 10 |
| 6 | 5 | 1,200 | 180 min | 6,000 | 12 |

Every open floor adds 1 mana per minute, as today. Closing a floor never takes a Core level away.

**Other research** (register A5.03)

| Project | Price | Time | Needs |
| --- | ---: | ---: | --- |
| Architecture Fundamentals | 35 | 5 min | Adventurer Activity Analysis |
| Basic Branching (side branches) | 60 | 10 min | Fundamentals |
| Advanced Dungeon Analysis (reports for each floor) | 150 | 20 min | Core 3 and Adventurer Activity Analysis |

**Checked on paper for dead ends: none found.** Every price fits into the mana store that the player can have at that point. The tightest case is floor 5 for 2,300: it needs Core 4, and Core 4 needs only floor 3. Mana held back for healing can lower what is free. The player can always sell monsters again. The real check follows in each step.

**For information:** permits and Core levels together take 745 minutes, about 12 hours, in the one General research slot. Monsters and upkeep take about 14 hours in the same slot. This is a fact for the later balance milestone, not a question.

## Step 1: the Core and the second floor

- One Core level decides how much mana fits and what the Core earns. Today both are fixed numbers in two files. Every place that adds, spends or returns mana must use the same level.
- The Core level follows from the claimed research, which is saved already. So it needs no new entry, and nothing can disagree.
- `ac_100` stays the permit for floor 2 and `ac_300` the one for side branches. The old plans `ac_200` (Room Reinforcement) and `ct_100` (Reservoir) are never offered.
- **Depth and level together.** Today a visitor of a high level can stay on floor 1 although floor 2 attracted it. The approved text chooses both together. The chosen depth is saved with the party. Target floors have equal weights, 20/50/30 percent for shallow, target and deepest stay.
- **Going deeper by reports** (decision 3). A party compares the reports of earlier visitors with its own level. **A floor without reports counts as unknown, not as too dangerous.** A test counts how many parties of different levels reach each floor, here with two floors and in step 2 with five. It looks for a dead end, that is a floor that nobody can reach. It tunes nothing.
- **F1 of Review 7.** When a floor was closed in the meantime, what visitors know about it must stay known. With a test.
- **Preview 1:** a new dungeon on one floor, with a button that finishes the running research. It exists only in previews, like the mana button.

## Step 2: floors 3 to 5

**First of all, left over from step 1** (owner, 2027-01-01, after Review 9):

- `RunSimulationService.Branches.cs`, line 27, uses the dungeon's own Core level.
- New tests: visits, refunds and time away at a full store of Core 2 and of Core 3.
- New test: a member of a party falls before the next floor, and the party decides with the average of the others.

Five full floors do not fit into today's save. This step therefore begins below the surface, **in this order**:

1. **The new save format with two floors and unchanged play.** It is fully tested before anything else of this step is switched on.
2. **The new rule for changes** (decision 2): a party fixes one floor at a time.
3. **Floors 3 to 5** are switched on.

The format is calculated for five floors **and with room for steps 3 and 4:** owned columns and rocks, and the reports for each floor.

| Part | Today | Needed |
| --- | --- | --- |
| Save split by floor | Some lists hold all floors together | Each floor on its own, also monsters and traps. This is required before the public release anyway |
| Result of a visit | Names every room and thing up to five times | Every fact once |
| Things in one save | At most 165 | At least 363 by the old estimate |
| Hallway tiles, all floors together | At most 64. Two floors use up to 45 | **Must grow before floor 3.** Counted again for five floors |
| Fullest save | 90.6 percent of its limit, with two floors | New limits, calculated for five floors |
| Code that allows only two floors | Several places | Five, from the data |

- **The old estimate is too low.** It assumed 100, 120 and 140 tiles of space for floors 3 to 5. Approved are 115, 150 and 210. I count again before the design. If a list needs more than 256 entries, the design says so, as decided on 2026-12-21.
- Explored areas are already stored compactly. Floor 5 is about two and a half times as large as floor 2, so its share grows by about that much.
- Entrance and exit of floors 3 to 5 have proposed places. They are checked with real rooms, hallways and full contents.
- **The pause after building (F12, F14).** The dungeon stands still while a change is saved: up to 0.9 seconds today with two floors. Planned: write only the floors that changed, do not read old visits again, and do not check the same thing twice. Letting the dungeon run on during the check stays out, because that is risky.
- **Speed and memory** are checked with five full floors against the ten approved limits, the same that preview 4a of milestone 3 met (`Tools/Presentation/native_speed_limits.json`). The goal of half a second for the pause (decision 8) comes on top.
- **When a monster never becomes free** (decision 7): I check whether a monster on a busy floor can wait forever for a change. If so, the owner gets a proposal before pull request B is finished.
- **Previews:** 2a with floor 3, 2b with all five floors.

## Step 3: new surroundings

Newer decisions of 2026-12-10 replace the first plan here ([text](decisions/workshops-1-10-spatial-and-ecology.md#architecture-profiles-and-movement-exposure)):

| Part | First plan | Counts now |
| --- | --- | --- |
| Research | One project for both | Two independent projects: Environmental Features I and Flooded Room Architecture I |
| Pillar Chamber | A room of its own for 160 mana | A pattern of columns for a room that already stands |
| Columns and rocks | Fixed part of a room | Things you own: buy, move, turn, store, use again on another floor, sell |

- **Stone column,** 2 x 2 feet and tall: blocks walking and shots. **Low rock,** 1 x 1 foot: blocks walking, and shots can pass above it.
- **Flooded Basic Room,** 4 x 4 tiles with 4 tiles of shallow water in the middle, 120 mana. Walking in water takes 1.5 times as long. Monsters, traps and loot stand only on dry ground.
- Visitors choose the way that takes the least time, so a dry detour can be better than a wet short way. They know nothing about hidden traps.
- The game refuses a column that would close the way through a room.
- **Real walking time exists.** The game moves everybody with a speed in feet per second. So the open condition of A2.C2 is met, and water can slow different visitors differently. See decision 5.
- **Pictures:** I found none for column, rock and water in the repository. Without them the game draws plain shapes. That blocks nothing.

## Step 4: families and floor reports

- A new dungeon asks for the first family: Goblinoid or Undead. The choice gives **the permission** for its basic monster for free. The monster itself costs its normal price.
- Until Core 4 the other family stays hidden. From Core 4 the player sees its name and conditions. From Core 6 it can be researched and then belongs to the player for good.
- This replaces the data setting that opens both families today. The owner decided that on 2026-12-28. Until step 4 both stay open.
- **Open point for the design:** side branches still use the old danger value 3, which ignores monster levels. The design of step 4 proposes whether they should use the reports too (owner, 2026-12-31).
- **Reports for each floor:** visits, deaths, retreats, loot carried out and why parties went on or left. The report always says on how many visits it rests, and says so when nothing is known. It invents nothing about older visits.

## What stays out

- **Balance.** No tuning and no measuring of mana, Heat or visitors. Only a dead end is reported. This replaces the interim measurement that the execution plan names for this milestone.
- Milestone 5: item research, paid loot, Ward. Milestone 6: exact events while the player is away. Milestone 7: the 36 quests, the introduction, the name of the Core, the new screen.
- The larger low rock of 4 x 2 feet, research for better refunds on columns and rocks, sub-dungeons, larger early floors.
- Old saves that survive a game update. That must be solved before the public release, but not here.

## The eight decisions

The owner approved all recommendations on 2026-12-31. The additions are in bold type where they change a line.

| No. | Question | Approved |
| --- | --- | --- |
| 1 | Four steps in three pull requests, in this order? | **Yes** |
| 2 | **When does a building change count for a party inside?** Today a party keeps the whole dungeon as it was when it came in | **From the next floor on. A floor is fixed for a party from the moment the party sets out for it.** Until then it may be changed, also its monsters. If it is closed by then, the party leaves the dungeon normally. Saves get smaller. This changes Decisions 57 and 63 of Phase 7, the glossary of invariants and the Living Dungeon lock. Built in step 2. Its design says what this means for a party that waits because the next floor is occupied |
| 3 | **What decides whether a party goes one floor deeper?** Today it is an old value for danger that ignores monster levels. In your trial of 2026-12-24 the last ten parties all avoided a well defended floor 2 | **The reports of earlier visitors, compared with the level of the party.** These reports exist since milestone 3. Without this, floors 3 to 5 could stay empty. **A floor without reports is unknown, not too dangerous.** Exact numbers come in the design of step 1 |
| 4 | **The Intermediate Chamber,** 5 x 5 tiles? It needs your yes, because it must be worth having beside Basic and Large | **Yes, as a trial in preview 3.** It fills the gap between 16 and 30 tiles. Start: 3 monsters, 3 traps, 3 loot, 150 mana, allowed by Architecture Fundamentals. You can drop it after the preview |
| 5 | **Does water slow everybody equally?** You wanted differences early if they cost little | **Differences for adventurer classes and monster forms, only in walking.** The numbers come in the design of step 3. The others keep 1.5 |
| 6 | **Prices without an approved text,** as starting values | Column 15 mana, low rock 5 mana, 75 percent back when sold, as for rooms. Each of the two environment projects 50 mana and 8 minutes, because one project for both was 100 mana and 15 minutes. Second family 500 mana and 60 minutes |
| 7 | **"Change when free"** for monsters on a busy floor? You postponed it until floor 2 opens | **Still no.** With decision 2 a party on another floor no longer blocks the change. I check in step 2 whether a wait can still last forever. **If it can, a proposal comes before pull request B is finished** |
| 8 | **A goal for the pause after building,** with five full floors on your PC | **At most half a second.** If it cannot be reached without risk, I report the number that can be, before pull request B is finished |

## What comes next

The design of step 1, still without building. The [handover](milestone-4-handover-2026-12-31.md) says how the work goes on.
