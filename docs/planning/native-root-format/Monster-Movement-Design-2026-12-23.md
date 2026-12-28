# Monsters that walk: design

**Version 2, with corrections B1 to B9 of [Review 2](PR_291_Review_2_Connection_And_Movement_2026-12-23.md).** All nine were checked in the code and are right. Each one is marked where it changed a rule.

Activation PR 2, part 2 of the owner's order of 2026-12-23. **Built in step 8 on 2026-12-24.** [Section 9](#9-as-built) says what was built, what differs from this text and what was measured. The numbers in sections 4 and 6 come from the throwaway trial before that.

## 1. Summary

- **The fault is confirmed.** In native play `Plan` in `FineDetachedForeground.cs` asks only for adventurers to move. Monsters stand at their post until they die. The current game puts each living melee monster next to the party (`CombatC0Geometry.TryEngagement`), and Phase 7A0 Decision 52 requires movement toward targets.
- **The change:** a monster that sees an adventurer in its own room walks to the nearest one it can reach, step by step, and strikes. After the fight it walks back. It never leaves its room and never follows a retreating party.
- **In the trial** monsters struck more often than now in every setup: 32 instead of 22 strikes for one Goblin, 21 instead of 14 for one Skeleton, 61 instead of 45 for both.
- **It does not solve everything.** Mages and rangers were never hurt in native play, with or without walking. Today they are rarely hurt either (6 of 96). Section 7 lists options. No balance was changed.
- **Built in step 8**, as its own commit after each party has its own floor plan. Estimate: 4 to 6 hours.

## 2. Rules

Source of every rule: the owner's decision of 2026-12-23, Phase 7A0 Decision 52, DL-GAME-042 with its amendment of 2026-12-11, and the adopted Workshop 5 text ("Station by default and walk back after genuine resolution, with bounded blocked fallback and no readiness reset, teleport, extra admission gate or free healing").

### 2.1 When a monster notices adventurers

1. A living monster notices an adventurer when it can **see** that adventurer and at least one foot of the adventurer's body is inside the monster's own room. Walls and rocks block its view, as for adventurers.
2. How far a monster notices is its own value in the data file. The trial used 15 feet, the same distance that adventurers see. **(B7)** The sight of adventurers becomes a value of its own too. Today the code takes the largest reach of any adventurer (`FineDetachedForeground`, `vision`), so a change of the reach would silently change what they see, how they explore and when a fight starts.
3. Monsters do not tell each other. Each one decides from what it sees itself.
4. Nothing is remembered. The question is asked again at each step.
5. **(B2) While a fight in its room is running,** a monster notices everybody it sees **and everybody who could strike it from where they stand now**. So a monster that is shot from outside its sight goes to the shooter.
6. **(B2) While that fight is running,** a monster that notices nobody waits. It walks back only after the fight. This also stops it from walking to and fro when a loot node hides its target for a moment.

Rules 5 and 6 need no new saved data: positions and the members of the fight are saved already.

### 2.2 Whom it walks to

1. If it can already strike someone, it stays where it is. Whom it strikes follows the order of today: warrior, rogue, ranger, cleric, mage, only among those in reach.
2. Otherwise it takes the shortest free way to the nearest place from which it can strike anyone it noticed. **(B1)** "Can strike" is the rule of the fight itself (`FineActualCombat.Eligible`): both bodies stand completely inside the room. A place from which only a foot in the door could be hit does not count.
3. If two places are equally near, the fixed order of directions decides, as for adventurers. The result is always the same for the same dungeon.
4. It walks with its own speed from the data file (5 feet each second today) and one foot at a time. It can stop or turn after every foot.
5. It walks in four directions, as adventurers do today. Workshop 3 asks for diagonal steps. Neither side has them, and this design does not add them.
6. It walks slower over the bodies of the dead, as adventurers do.

### 2.3 Blocked ways, bodies and traps

- **Bodies.** Monsters and adventurers cannot pass through each other. Every step goes through the same check as the steps of adventurers (`FineMotion.Start`), so two bodies never claim the same place.
- **Blocked way.** If no place to strike can be reached, the monster walks to the nearest place it can reach and waits there. It looks again when a body near it has moved. There is no endless search: one search never looks at more places than its room has.
- **Doors.** The whole body stays inside its own room. A monster does not stand in the doorway or the corridor.
- **(B1) Room at a door.** While an adventurer stands in a door of the room, and is not completely inside, the monsters keep room for one adventurer body free directly inside that door. A monster that already stands there steps aside, if it can. In the reviewer's model, monsters that walk up to somebody in the doorway got stuck in 14 of 400 starts, against 4 when they stand. With the real strike rule it was 4 again.
- **(B1) Last safety.** A visit that still cannot go on ends by rule 2 of correction A1 (step 7).
- **Traps** do not harm monsters and are not triggered by them. The trap rules already react to adventurers only. The step over a trap costs a monster no time.
- **Striking and walking.** A monster that strikes in a round does not walk in the same moment. Moving gives no extra strike and costs none.

### 2.4 Retreat

The moment the retreat is ordered, walking toward adventurers ends and all strikes end. Monsters only make way, as today. They stay where they are until the party has left the floor. Then they walk back.

### 2.5 The way back

- **While adventurers are still on the floor** but not seen, the monster walks back like any other body.
- **When the floor is empty** the party's movement data is gone. Today every party finds all monsters at their posts. With walking monsters that would be a jump. So the dungeon keeps for each monster where it stood when the floor became empty, and when that was. From this the way back can be calculated exactly for any later moment. All monsters of a floor are calculated together, in a fixed order.
- **When the next party arrives,** each monster stands where it has got to. On floor 1 the next group comes at least 30 seconds later, and a room is crossed in a few seconds, so there they are normally back. On floor 2 the next party can arrive at once, so there it matters.
- **No bonus.** A monster on its way back heals as every monster on an empty floor. It is not healed for walking, and nobody waits for it.
- **If the way back is blocked** by another monster, it tries again a fixed number of times (value in the data file) and then stays where it is until the next chance. **(B5)** Posts never overlap, but a free way does not always exist: a monster that is home can close the only gap to a corner behind a loot node, and nobody checks a way to a post when it is placed. So a monster at its post steps aside when another one cannot reach its own post, and walks back afterwards. If that does not help either, the other monster stays where it is until the floor changes. It is never moved in one jump (Workshop 5).
- **If the player moved the post** meanwhile, the monster walks to its new post when that is in the same room. In another room or in storage it is simply there, as for every item that the player moves.
- **Dead monsters** come back at their post, as today.
- **(B4) Two floor plans.** After step 8 a party can still have an older plan of the floor than the present one:
  - **Place on arrival.** If the post in the party's own plan is not the present post, the monster stands at the post of the party's plan.
  - **Which place is stored.** Only a party whose plan has the monster in the same room as the present dungeon stores a place. Otherwise two parties that met the same monster on two floors would overwrite each other.
  - **Renovation.** The place is stored relative to its room. If the room was moved, turned, replaced or removed, or if the cells are now taken, the monster is simply at its post.
  - **Identity of a landing.** `DefenderIdentity` contains the places of the monsters. It uses the real place, not the post.
- **The next floor waits for nobody.** `CanResolveTerminal` waits for every movement on the floor. A monster on its way back must neither delay nor stop a party that goes down or leaves.
- **On the screen** the player sees the walk back between two visits. The picture uses the same calculation.

## 3. What a save must hold

| Data | Where | Size |
| --- | --- | --- |
| Position and step of a monster during a visit | Already in the party's movement record. Monsters are bodies in it today | No new field |
| For each monster on an empty floor that is not at its post: place and time | New, next to the monster's condition | **(B6)** 60 to 70 bytes each, because the condition record is text with field names. 154 monsters: about 10,000 bytes |
| Whom a monster noticed or walks to | Not saved. It follows from the positions | 0 |

**Limits**

- **(B6)** The condition record grows from at most 26% to about 34% of its limit. No limit has to rise for it.
- **(B6)** Each party keeps a copy of that record from its admission (`AdmissionContinuity`). The place is not copied there: a party gets the places when it arrives, and its movement record holds them from then on. If the building step shows that the copy needs them, every party record grows by the same amount and is calculated again.
- **To be derived again in step 8:** the movement part of a party's record. Today few monsters move at once. Now every monster in the rooms with adventurers can be in the middle of a step. The design of step 4 counts 20,480 bytes for this part. With option A for the explored areas about 70% of the record is free, so there is room, but the number must be calculated and not assumed. The reviewer estimates about 12,000 bytes with 36 walking monsters, against 6,000 when they stand.
- Sightings: the count stays the same (at most one shared and one newer private sighting for each member and monster). They change more often.

**Effect on step 8.** The new data belongs to the one format change of step 8. If walking monsters came later, the format would have to change again. Two rules of the step 4 design become necessary and not only useful: the newest sighting wins, and "this place is empty" cancels only a sighting of that place (section 5.4, rule 3).

## 4. Speed

Measured in the Editor on the reference PC with simple trial code:

| Setup, 24 visits | Searches | Places looked at | Time for all searches |
| --- | ---: | ---: | ---: |
| One Goblin | 195 | 23,985 | 519 ms |
| One Skeleton | 246 | 35,674 | 758 ms |
| Both | 500 | 64,344 | 1,440 ms |

One search took about 2.7 to 3.1 ms. That is fine for two monsters, but not for many: ten monsters that search at every foot of their way would need about 150 ms in each second. So the real version

- **(B3)** searches again after **every** change of a body in its room, and keeps no way between two changes. A kept way is not saved, so a running dungeon and a loaded one could take different ways. That would break the rule that a save gives exactly the same dungeon,
- calculates the places from which a target can be struck once for all monsters with the same reach,
- never looks at more places than the room has. The largest room has 1,600.

**(B8) The goal counts a whole second of play, not one search.** A blocked monster in a full large room looks at up to 1,600 places, about 35 ms with the trial code. And every step of a monster makes all adventurers search again. The trial did not measure that. So step 8 measures one second of play in a full large room, monsters and adventurers together. Goal: at most 100 ms of calculation for each second of play, which is 10% of one processor core. Single searches should stay under 0.5 ms on average. The owner sees both numbers. Step 10 repeats the measurement in a Windows build.

## 5. Values in data files

Nothing is fixed in code. All values go to `ContentAuthoring/DungeonSpatialFineGeometry/fine_geometry.csv`, and the game reads the compiled file.

| Value | For | Today |
| --- | --- | --- |
| How far a monster notices | Each monster | New. Start value 15 feet |
| How far an adventurer sees (B7) | All adventurers | New. Start value 15 feet, the same as today |
| Speed | Each monster | Exists, 5 feet each second |
| Reach of a strike | Each monster | Exists, 1.5 feet |
| Tries on a blocked way back | All monsters | New |
| Time between two tries | All monsters | New |

## 6. The trial

**Setup.** One basic room, 24 visits each, the same groups of adventurers in all three systems, 97 adventurers in total. The Goblin stood in the back left corner, the Skeleton in the back right corner, with one Hidden Cache. The dungeon had enough mana to heal the monsters after every visit. "Today" is the current game, "native now" is Preview 1b, "walking" is the trial.

| Setup | System | Strikes by monsters | For each visit | Visits without any strike | Adventurers hurt, of 97 | Dead | Health lost |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| One Goblin | Today | 21 | 0.88 | 3 of 24 | 21 | 0 | 21 |
| | Native now | 22 | 0.92 | 9 | 20 | 0 | 22 |
| | **Walking** | **32** | **1.33** | **3** | **28** | 0 | 32 |
| One Skeleton | Today | 23 | 0.96 | 1 | 23 | 0 | 46 |
| | Native now | 14 | 0.58 | 14 | 13 | 0 | 28 |
| | **Walking** | **21** | **0.88** | **6** | **20** | 0 | 42 |
| Both | Today | 64 | 2.67 | 0 | 24 | 1 | 107 |
| | Native now | 45 | 1.88 | 6 | 27 | 0 | 68 |
| | **Walking** | **61** | **2.54** | **3** | **35** | 0 | 88 |

- **What the owner saw is real.** In 9 of 24 visits with a Goblin, and in 14 of 24 with a Skeleton, the monster died without a single strike.
- Walking brings the strikes close to today or above it. The damage is spread over more adventurers. Today it falls on one adventurer in each visit, and one died.
- With both monsters, the health lost stays 18% below today.
- A fight lasts 1.2 to 1.4 seconds with one monster and 3.2 seconds with both.

**Who got hurt**, all three setups together:

| Class | Members in 3 x 24 visits | Today | Native now | Walking |
| --- | ---: | ---: | ---: | ---: |
| Warrior | 63 | 40 | 31 | 41 |
| Rogue | 72 | 16 | 16 | 27 |
| Cleric | 60 | 6 | 13 | 15 |
| Ranger | 39 | 6 | 0 | 0 |
| Mage | 57 | 0 | 0 | 0 |

**Limits of the trial.** One room size, monsters of level 1, posts in the back corners, low adventurer levels. It did not contain the walk back between two visits, traps on the way, or a retreat. Its code patch and raw results are in the private evidence folder `PR-activation-2/monster-trial`.

## 7. Ranged adventurers still win untouched: options

In native play rangers and mages were never hurt. Today mages are never hurt either, and rangers rarely. The reason is distance: they strike from 15 feet, a monster needs three seconds for that way, and a fight with one monster is over after about 1.3 seconds.

| Option | Effect | Cost |
| --- | --- | --- |
| **A. Leave it, and decide in step 11 (my recommendation)** | Real numbers with traps, two floors and higher monster levels. Step 7 brings those levels | None now |
| B. Monsters notice from farther away, up to their whole room | They start earlier. Helps only when the group enters slowly or comes from far | One number |
| C. Faster monsters | They arrive before they die. Easy to understand on the screen | One number for each monster |
| D. More health for monsters | They live long enough to arrive. Changes healing cost too | Numbers, and the mana balance |
| E. Shorter reach for mages and rangers | They must come closer. It is already shorter than in the current game (4 tiles) | One number |
| F. Leave the values, and tell the player | A monster near the door reaches its targets sooner. Placing becomes a decision | A text |

None of these was tried. The owner decides after the comparison in step 11, together with the mana balance.

## 8. When it is built, and tests

**Step 8**, after each party has its own floor plan and in the same format change. Its own commit, so that it can be reviewed alone. Not earlier, because the data for the way back needs the format change. Not later, because the balance in step 11 needs monsters that fight back, and Review 3 must see it. I propose a preview directly after step 8, so that the owner sees it before the rest is built.

**Estimate:** 4 to 6 hours, including the data values, the way back, the picture and the tests.

| Test | Proves |
| --- | --- |
| A monster at the back reaches a party at the door and strikes | The fault is gone |
| No monster ever leaves its room, over many visits with random seeds | Rule 2.3 |
| No step after a retreat was ordered, except to make way | DL-GAME-042 |
| Two monsters in a narrow room, one blocks the other | No overlap, no endless search |
| A monster crosses a trap | No damage, no trigger, no lost time |
| Party wiped out, next party lands at once on floor 2 | No jump. The monster stands on its way back |
| Post moved, stored or renovated during a fight and during the way back | Each rule of 2.5 |
| Saved and reopened every 2, 5 and 10 seconds, also in the middle of a step and of the way back | Exactly the same dungeon |
| A dungeon with all 154 monsters away from their posts | Record limits |
| Full room | Speed goal |
| Every new value missing or invalid in the data file | Refused with a reason |
| **(B9)** Two monsters near a door, adventurers with hand weapons outside, many starts | Nobody is stuck |
| **(B9)** An adventurer strikes from outside the sight of the monster | The monster goes there |
| **(B9)** A loot node hides the target on the way | No walking to and fro |
| **(B9)** A monster whose post was closed off | It stays, no jump, no endless search |
| **(B9)** Two parties with different plans and one moved monster | Each rule of B4 |
| **(B9)** A room renovated during the way back | The monster is at its post |
| **(B9)** A monster on its way back while a party goes down | The party is not delayed |

## 9. As built

Code: `FineDetachedForeground.Monsters.cs` and `FineWalkGrid.cs`.

**Values in the data file** (`fine_geometry.csv`)

| Row | Value | Meaning |
| --- | --- | --- |
| `Notice`, one for each monster | 60 | How far it notices, in quarter feet: 15 feet |
| `adventurer.sight` | 80 | How far adventurers see: 20 feet since step 11b (owner decision 13, 2026-12-26), so that it matches the reach of mages and rangers. Before: 60, 15 feet |
| `monster.return` | 3 tries, 1,000 ms | Tries on a blocked way back, and the time between two of them |
| `party.patience` | 10,000 ms | How long a party that can do nothing waits for monsters that still walk |

A missing or invalid row is refused (`WalkingValuesFailClosedWhenOneIsMissingOrInvalid`).

**Differences from the text above**

| Text | Built | Why |
| --- | --- | --- |
| Room at a door is kept while somebody stands in it (B1) | Also while somebody stands directly in front of it | A test found a party that stayed for good. A Goblin and a Skeleton stood close behind the door. The adventurers in front of it could not see them and could not enter, and the monsters did not see the adventurers. So no fight began, and the rest of the party kept walking in the entrance hall |
| A monster at its post steps aside for another one (B5) | Only on an empty floor | While adventurers are there, the fight decides where monsters stand |
| Nothing about waiting | A party that can do nothing waits at most 10 seconds for walking monsters. Then rule 2 of A1 ends its visit | Otherwise a party could leave just before a monster arrives |
| Part 1 of step 8 already holds all data for walking monsters | The record of a party got one more time in part 3: when it last did something. Without it, a dungeon that was closed and opened again would wait longer than one that kept running | No preview was made between part 1 and part 3, so for the player the format changes only once |
| The time of one search is a goal of its own (B8) | Only the whole second of play is measured | It contains every search. Adventurers now search on the same prepared table of steps as monsters. In 96 visits the result was the same as with the slow search, byte for byte |

**Measured** with the same groups in the same rooms, 24 visits each, about 4 adventurers for each visit:

| Setup | Strikes for each visit, before | Now | Adventurers hurt, before | Now | Deaths, before | Now | Heat from deaths, now |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| One Goblin | 0.92 | 1.21 | 0.83 | 1.00 | 0 | 0 | 0 |
| One Skeleton | 0.58 | 0.88 | 0.54 | 0.83 | 0 | 0 | 0 |
| Both | 1.88 | 2.58 | 1.12 | 1.33 | 0 | 0 | 0 |
| Two floors | 2.62 | 4.38 | 1.21 | 1.67 | 0 | 0.25 | 0.19 |

**Speed in the Editor:** a full large room with 4 monsters, 31 seconds of play: 41 ms of calculation for each second on average, 76 ms at worst. Goal: 100 ms. The first version needed 111 ms on average. The faster ones gave the same play, byte for byte. Step 10 repeats this in a Windows build.

**Tests of section 8.** All are built except one: a room renovated during the way back needs renovation, so it belongs to step 9. The others are `H1FineAMonsterAtTheBackWalksToThePartyAndStrikes`, `H1FineMonstersNeverJumpAndNeverLeaveTheirRoom`, `H1FineWalkingMonstersSurviveASaveAtAnyMoment`, `H1FineAWayBackGoesOnAfterASaveAtAnyMoment`, `H1FineMonstersThatBlockEachOtherFindTheirPosts`, `H1FineAMonsterThatCannotGoHomeStays`, `H1FineBuildingWhileMonstersWalkBack`, `H1FineOneMonsterInThePlansOfTwoParties`, `H1FineMonstersNearTheDoorLetTheFightHappen`, `H1FineAMonsterThatIsStruckFromFarAwayComes`, `H1FineAFullLargeRoomIsCalculatedFastEnough`, `WalkingValuesFailClosedWhenOneIsMissingOrInvalid`. The record limits are proven by `FineRootLimitDerivationTests`.
