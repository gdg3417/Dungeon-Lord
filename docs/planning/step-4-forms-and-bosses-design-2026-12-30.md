# Step 4: stronger forms and two optional bosses, the design

**State on 2026-12-30: the owner approved X1 to X9 as starting values, with changes to X7 and X9. The independent check of section 4 is finished, and its points are in this text.** Section 10 shows where. No second check is needed. Part 1 is being built.

- **Belongs to:** [the plan of milestone 3](milestone-3-monsterology-plan-2026-12-28.md), pull request C. It follows the designs of [step 2](step-2-monster-classes-design-2026-12-28.md) and [step 3](step-3-levels-and-visitors-design-2026-12-29.md).
- **Base:** `main` at `d098aa6e`, after PR #294.
- **Model:** Opus 5.6 High, recommended and used for this design. The plan calls step 4 Complex. Part 2 changes the save format, so I treat it as High-Risk like steps 2 and 3. If Opus 5.6 is not available, the work pauses and the owner is asked.
- **Balance is left out** (owner, 2026-12-30). Every value is a starting value in a data file.

## 1. What the player gets

**Six stronger forms and classes of Goblins, and four of Skeletons and Zombies.** Two of the ten are bosses.

| From | New form | Its classes |
| --- | --- | --- |
| Goblin | Hobgoblin, a balanced fighter | Tactician, acts earlier |
| Hobgoblin | **Hobgoblin Warlord, a boss** | none |
| Goblin | Bugbear, slow and strong | Crusher, slower and stronger still |
| Skeleton | Wight, takes less damage when badly hurt | Sentinel, tough. Reaper, hits hard |
| Wight | **Wight Lord, a boss** | none |
| Zombie | Ghoul, fast and strong | none |

Both bosses are forms and not classes (workbook M: form price 145 and 170, class price 0).

- **Evolving.** A monster keeps its place, its level and its share of health. The way goes only forward: a Hobgoblin never becomes a Bugbear or a Goblin again. Old classes stay paid and rest.
- **Hiring directly in a form.** Once a form is researched, a new monster can be hired in it, at every open level and at the same total price. It starts without a class. This holds for the bosses too: 165 mana for a Warlord and 195 for a Wight Lord, only into a Large Chamber.
- **Skipping a step.** A monster that skips a step pays all missing parts, as with the Crossbowman. A Goblin that becomes a Warlord pays 35 and 110.
- **Warlord: Rallying Order.** Instead of attacking, it makes all other Goblinoids in its room 25 percent stronger for the rest of the round and two more. It can do so again after three full rounds.
- **Wight Lord: Dread Presence.** Instead of attacking, it makes the visitors in its room 25 percent weaker for the rest of the round and two more. It can do so again after three full rounds.
- **Bosses are optional.** Nothing in the game needs one. They stand only in a Large Chamber. Hiring one, moving it, taking it out of storage and evolving into it are refused anywhere else, and the button says why. A monster in storage cannot evolve into a boss. A boss may lie in storage, for example because its Large Chamber was removed.
- **Two new counts** on the research screen: shared fights for the Warlord, and damage prevented for the Wight Lord.

## 2. Values with an approved source

**M** is `Dungeon_Lord_Monsterology_Balance_v0.1.xlsx`, approved with M6.02. **C** is the combat workbook v0.1, approved with DL-GAME-039. D numbers stand in the [design lock](decisions/phase-8-owner-design-lock.md), DL-GAME numbers in the [decision log](decisions/gameplay-decision-log.md). The fight values are already in `actual_level_combat.json`, switched off.

**Price and research** (M, sheets for forms, classes and research)

| | Own price | Total with base | Research: mana, minutes | Needs |
| --- | --- | --- | --- | --- |
| Hobgoblin | 35 | 55 | 70, 20 | Any two different basic Goblin classes: Archer, Spearman, Rogue, Shaman |
| Hobgoblin Tactician | 22 | 77 | 50, 15 | Hobgoblin |
| Bugbear | 40 | 60 | 75, 20 | Any two different basic Goblin classes |
| Bugbear Crusher | 24 | 84 | 50, 15 | Bugbear |
| Hobgoblin Warlord | 110 on top of Hobgoblin | 165 | 180, 60 | Any Hobgoblin class, and 15 shared fights |
| Wight | 55 | 80 | 80, 25 | Skeleton Warrior and Archer |
| Wight Sentinel | 25 | 105 | 55, 15 | Wight |
| Wight Reaper | 25 | 105 | 55, 15 | Wight |
| Ghoul | 45 | 80 | 80, 25 | Zombie Ravager and Bulwark |
| Wight Lord | 115 on top of Wight | 195 | 190, 60 | Any Wight class, and 50 damage prevented |

All ten researches together: 885 mana, 270 minutes.

**Fight values at level 1** (C). Damage is against a level 1 Warrior, Rogue, Ranger or Cleric. A Mage takes 1 more, except from the Wight Lord.

| | Health | Power | Speed | Defense, physical / magic | Damage | Kind of attack | When badly hurt |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Hobgoblin | 14 | 4.1 | 30 | 1.5 / 0.7 | 3 | Slashing | |
| Tactician | 13 | 4.1 | 38 | 1.4 / 0.8 | 3 | Slashing | |
| Bugbear | 12 | 5.1 | 28 | 1.4 / 0.6 | 4 | Bludgeoning | |
| Crusher | 11 | 6.1 | 24 | 1.3 / 0.5 | 5 | Bludgeoning | |
| Warlord | 28 | 6.1 | 36 | 2.0 / 1.3 | 5 | Slashing | |
| Wight | 19 | 4.1 | 27 | 1.7 / 1.3 | 3 | Slashing | At 40 % health or less, 25 % less damage |
| Sentinel | 24 | 3.1 | 24 | 2.3 / 1.5 | 2 | Bludgeoning | 45 %, 35 % less |
| Reaper | 17 | 6.1 | 32 | 1.4 / 1.2 | 5 | Slashing | 40 %, 25 % less |
| Ghoul | 15 | 5.1 | 42 | 1.2 / 0.8 | 4 | Slashing | 25 %, 10 % less |
| Wight Lord | 34 | 6.1 | 30 | 2.3 / 2.0 | 5 | Necrotic magic | 45 %, 35 % less |

**The other approved values**

| Value | Source |
| --- | --- |
| All ten reach 1.5 feet | C |
| Wights take 25 % more from Radiant and 30 % less from Necrotic, the Ghoul 15 % each. Goblinoids have none | C |
| Rallying Order: 25 %, two more rounds, three rounds of waiting, all Goblinoids in the room except the Warlord, at least one who gains from it | M sheet "Abilities", M4.05, D151 to D156, DL-GAME-040 and 042 |
| Dread Presence: 25 %, two more rounds, three rounds of waiting, at least two visitors for whom it matters | The same |
| The same ability never adds up, different abilities do. Shaman and Warlord together give 50 % | D198, DL-GAME-040 |
| Goblinoids like to attack the visitor whom another Goblinoid attacked in the same round | M4.01, built in step 2 for the Goblin family |
| A shared fight: a Hobgoblin and another Goblinoid attack the same visitor. Damage is not needed. At most one for each fight | D184, D201 |
| Prevented damage: health really saved by badly hurt Sentinels and Reapers, counted together | D185 |
| Several bosses are allowed | D198 |
| Bosses only in a Large Chamber | M, column "room suitability" |
| Forward only, no change to a sibling form, old classes stay paid | M1.02 |
| Hiring directly in a form at the same total price, without a class | M5.01, DL-GAME-029 |
| Selling gives back 80 % of form, class and level, and 100 % of the base | DL-GAME-007 and 008 |
| Going back to a paid class costs a quarter, rounded up: Sentinel and Reaper 7. A form has no way back | M1.03, W10 |
| Bodies 2 by 2 feet, 6 feet tall, room space as today, pictures in full size | The plan, V8 |

M calls some of these a proposal: the Large Chamber, the Warlord not helping itself, and at least two targets for Dread Presence. They were approved together with M as starting values that must stay tunable, so they go into data files.

## 3. Values that no approved text covers

Approved by the owner on 2026-12-30 as starting values. X7 and X9 are the owner's changed versions.

| | Question | Approved |
| --- | --- | --- |
| X1 | Whom does each one attack first? | Reaper and Ghoul look for the weak first: Mage, Cleric, Ranger, Rogue, Warrior. The other eight use the common order: Warrior, Rogue, Ranger, Cleric, Mage. Both orders exist already |
| X2 | When is Rallying Order worth it? | When at least one other Goblinoid would do at least 1 more damage with its next hit. That is the rule of the Shaman (V6). Then all of them get it |
| X3 | When is Dread Presence worth it? | When at least two visitors would do at least 1 less damage with their next hit. Then all visitors in the room get it |
| X4 | How far do both reach? | The whole room. No free line of sight is needed |
| X5 | Mana for a boss ability | Once for each use, not once for each target |
| X6 | How dangerous do the ten look to visitors who report them? (W1 counts an advanced class as 2 levels more) | Forms and their classes 2 levels more, bosses 4 levels more. The highest stays 20 |
| X7 | What is one fight for the Warlord count? | One running fight, the same as for "once in a fight". A fight ends when all monsters that the party has seen are defeated. So a hidden monster can start a second fight in the same room, and that one can count again. Nothing more is stored for this |
| X8 | What if a monster was sold while a party inside still fights it? | Shared fights count, like the hits of the Archer. Prevented damage does not, like that of the Skeleton Warrior |
| X9 | What does the latest visit of a boss say? | "Helped" once for each use. When Shaman and Warlord help the same hit, the Shaman gets what its help alone adds, and the Warlord gets the rest. So the sum is the real extra damage. Until now the game gives everything to the first helper by the name of the ability. Damage that fear prevents is shown for the Wight Lord, but does not count for the 50 |

## 4. The save format

**It changes, by a small part. The plan was wrong here, and point 6 of the check of step 2 was right.** The version goes from 5 to 6. An older dungeon is recognised and kept, and a new one is offered. Every step needs a new dungeon anyway.

**What needs nothing new:** forms and their payments, monsters hired in a form, the waiting times of the bosses, both counts, Rallying Order. They fit into the entries of steps 2 and 3. The longest list of payments of one monster has 8 parts (five Goblin classes, Hobgoblin, Tactician, Warlord). The limits already count with 8.

**What is new, only while a fight is running:**

1. **The first attacker of each visitor.** For each visitor, the name of the first Goblinoid that attacked them. One name is enough. If another Goblinoid attacks the same visitor and one of the two is a Hobgoblin, the fight counts. If neither is, the first name stays.
2. **One mark: this fight has been counted.** Then the names are removed.
3. **Fear on a visitor.** The list of running effects exists. Until now it may only name monsters, now also visitors.

All three end with the fight, so a second fight in the same room starts without the mark. If a visitor falls, also through a trap, their fear and their first attacker go at the same moment.

**The game refuses a save** with a name that does not exist, a fallen visitor, a wrong order, a double entry, names although the fight is counted, entries without a fight, two sibling forms on one monster, a form without the one before it, or a boss that stands in a room which is not a Large Chamber.

**A boss in storage is always valid.** Removing a Large Chamber puts its boss into storage, and that save must stay readable. Only a boss that stands in a room must stand in a Large Chamber. For a party inside, its own copy of the rooms counts, as it found them.

**Size of the fullest possible save.** First calculated by hand from the lengths of the entries. The test of part 2 now calculates it from the game data and comes to the same numbers.

| | Before | After | Limit | Used |
| --- | --- | --- | --- | --- |
| New for each party: fear 715, first attackers and mark 485 | | 1,200 | | |
| One party | 274,579 | 276,859 | 557,056 | 49.7 % |
| The whole save | 6,168,870 | **6,173,430** | 6,815,744 | **90.6 %** |

It was 90.5 percent. **No limit has to rise.** The numbers after include a correction: since step 3 the test counts 1,080 bytes too few for each party. This was harmless, because the same test counts far more monsters in one fight than a room can hold. I correct it in part 2. The other limits stay as they are, all below 50 percent.

## 5. The previews

| Part | What is built | What the owner can try |
| --- | --- | --- |
| 1 | F3 first. Then Hobgoblin, Tactician, Bugbear, Crusher, Wight, Sentinel, Reaper and Ghoul: evolving, hiring in a form, "any two of" in research, eight pictures. No change of the save format | **Preview 4a:** all eight, with all their research finished |
| 2 | The new save format, Warlord and Wight Lord with their abilities, the Large Chamber, both counts, how dangerous the ten look, two pictures | **Preview 4b:** both bosses, in a dungeon with a Large Chamber. Their research is finished too, so nobody has to reach 15 and 50 first |
| 3 | Everything together with the normal research times, long test runs, the packet for Review 8 | The complete step, if something changed after 4b |

Each preview has plenty of mana and the refill button. Before each one the test dungeon is prepared and the desktop shortcut is set.

**F3 (Review 7), first in part 1.** A test runs a complete dungeon through a fight with a Shaman and a Boneguard. It saves and reopens the dungeon in every round. A twin never stops. Both must be equal after every round and at the end. In part 2 the same test runs again with a Warlord and a Wight Lord. **Built and passed:** 5 rounds, the help of the Shaman was among what was saved in 3 of them, the raised shield in 1. **With both bosses, built and passed:** 6 rounds, Rallying Order and Dread Presence were each among what was saved in 2 of them, and the shared fight counted once.

**Two details of part 1.** Forms and their classes look 2 levels more dangerous already in part 1 (X6), because it is the same rule as for the classes of step 3. Only the 4 levels of the bosses wait for part 2. And a form that is hired in the draft shows its own picture at once, not only after saving.

**F4 (Review 7), with preview 4a.** The speed check runs once, when the PC is free. It is a check of speed, not of balance. **Done on 2026-12-30:** all ten limits are met with preview 4a. 59.5 pictures per second, the longest still picture was 84 ms, and 766 of 1,000 MB of memory were used.

## 6. Tests

- Each of the ten: price, research, refund, evolving, hiring in a form, and every refusal with its reason.
- Research: one, two equal and two different classes for "any two of". Any one class for the bosses.
- Rallying Order and Dread Presence: when they are used and when not, their end, their waiting time, no adding up of the same ability, Shaman and Warlord together, a boss that falls.
- Bosses and rooms: remove a Large Chamber with a boss, save, reopen, and place the boss in another Large Chamber. The same while a party is inside. Hiring, moving, taking out of storage and evolving are refused anywhere else.
- A second fight in the same room, started by a hidden monster, can count again.
- Both counts: exactly once, also after saving and reopening in the middle of the fight.
- Fear and a trap that fells the same visitor in the same round.
- The new save: every refusal of section 4, the fullest save, and a real dungeon of format 5 as test data.
- The border of the ten new pictures, and that they fit into their space.

## 7. Dead ends

**None found on paper.** Both counts can be reached with monsters that can be bought before the boss. A dungeon without a Large Chamber only has no boss. The most expensive monster, a Wight Lord of level 20, costs 404 mana, and the store holds 1,000. The long test runs of part 3 look for dead ends again.

## 8. What the owner decided on 2026-12-30

1. **X1 to X9** are starting values, with the changes in section 3.
2. **The independent check of section 4 is done.** Part 2 may be built with this text.
3. **In preview 4b the research of both bosses is finished** (section 5).
4. The owner says when the PC is free for the speed check (F4).

## 9. Texts that differ, and which one counts

| Text | Counts now |
| --- | --- |
| The plan: no further change of the save format in step 4 | Section 4 |
| Decision of 2026-12-28: one change of the save format, in step 2 | Replaced the same day: another change later is allowed during development |
| Decision of 2026-12-28: measure mana at the end of step 4 | Left out. Balance is its own milestone (owner, 2026-12-30) |

## 10. Where the points of the check stand

| Point | Where |
| --- | --- |
| 1. A boss in storage is valid, and a boss that stands needs a Large Chamber | 1, 4, 6 |
| 2. One fight is one running fight | 3 (X7), 4, 6 |
| 3. Bosses are forms, can be hired directly, and a skipped step is paid | 1 |
| 4. Shaman and Warlord share the extra damage | 3 (X9) |
| 5. The research of both bosses is finished in preview 4b | 5 |
