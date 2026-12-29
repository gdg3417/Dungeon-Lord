# Step 2: monster classes, the design

**The owner answered the open decisions on 2026-12-28 (section 10). The independent check is finished.** On 2026-12-29 its ten points went into this document in one edit, and the owner released part 2. The last section shows where each point stands. No second check of the design is needed. Part 1 was built before.

- **Belongs to:** [the plan of milestone 3](milestone-3-monsterology-plan-2026-12-28.md), pull request B (steps 2 and 3).
- **Base:** `main` at `0e772ef9116bf5629d5a09d3bf6040bb7ce735d9`, after PR #293.
- **Model:** Opus 5.6 High, recommended and used. Class of work: High-Risk, because the save format changes. If Opus 5.6 is not available, the work pauses and the owner is asked.
- **Names:** a *profile* is one row of the fight data, for example Goblin or Goblin Archer. The *active profile* of a monster is its class, or its plain form if it has none.

## 1. What the player notices

**Researching a class.** The research screen gets eight new entries: Goblin Archer, Spearman, Rogue and Shaman, Skeleton Warrior and Archer, Zombie Ravager and Bulwark. They work like the Zombie: pay, wait, claim. The two Zombie classes ask for the Zombie first. Crossbowman and Boneguard already appear as locked entries with their real requirement and the count so far, for example "Hits by your Goblin Archers: 12 of 30". They open in step 3.

**Giving a class to a monster.** Tap a monster. Below "Advance", the present panel shows one button for each class of its kind.

- A researched class shows price, new values, and the mana that is left. One confirmation, as for a level.
- A class without research says which research is missing.
- A new monster always starts plain. Every class works at every level.
- After the purchase the name, the picture and the values change. The monster keeps its place, its level and its share of health: a Goblin with half its health becomes an Archer with half its health.

**Switching.** A monster has one active class. Classes it paid for before stay its own and rest. Going back to one costs 25 percent of the class price, rounded up: 3 mana for Archer, Spearman and Rogue, 5 for the Shaman, 4 for the Skeleton Warrior, 3 for the Skeleton Archer, 5 for each Zombie class. This fee is never refunded. Selling returns 80 percent of all class prices that were paid, resting classes included.

**What each class does differently, at level 1.** Calculated with the approved values against level 1 visitors.

| Monster | Health | Damage for each hit | What is special |
| --- | --- | --- | --- |
| Goblin | 8 | 1, Mage 2 | Cheap |
| Goblin Archer | 6 | 2, Mage 3 | Shoots 20 feet, past its friends. Dies quickly |
| Goblin Spearman | 8 | 2, Mage 3 | The simple upgrade: twice the damage, same health |
| Goblin Rogue | 6 | 2, Mage 3 | Acts before almost everybody, goes for the weakest visitor in reach |
| Goblin Shaman | 6 | 1 | Helps its friends first, then attacks |
| Skeleton | 10 | 2, Mage 3 | Reliable |
| Skeleton Warrior | 14 | 1, Mage 2 | Takes 1 instead of 2 from Warriors and Rangers |
| Skeleton Archer | 8 | 2, Mage 3 | Shoots 20 feet |
| Zombie | 17 | 2, Mage 3 | Slow, a lot of health |
| Zombie Ravager | 14 | 4, Mage 5 | The hardest hit of this step |
| Zombie Bulwark | 22 | 1, Mage 2 | A wall. Takes 1 from Warriors and Rangers |

**How the Shaman helps** (owner's rule of 2026-12-29, after the trial of preview 2b). First it helps every friend once, one in each round. Then it attacks. When its help on a friend has worn off, it helps that friend again before it goes on attacking.

- The friend whose next hit becomes the strongest comes first, whatever its family. A friend whose help still counts gets none again, also not from a second Shaman. The same help never adds up.
- A friend whose next hit would gain nothing is left out (V6), and so is one that reaches nobody or that the Shaman cannot reach.
- The friend hits 25 percent harder for the rest of the round and for **three more rounds**. There is no waiting time any more.
- **Why three:** the largest room holds four monsters, so a Shaman has at most three friends. With three rounds it can help all of them, attacks once, and then starts again. With one round it would only renew its help and never attack beside two or more friends. In the measured fights, four rounds gave nearly the same result as three. Two rounds were a little weaker in a full room.
- All of this stands in `monster_progression.json`: how long it lasts, the waiting time, how much harder the hits are. It can be tuned without a change of the code.

A friend that acts **after** the Shaman gets four stronger hits, one that acts **before** it has already attacked in the first round and gets three. At the same level every Goblin acts before the Shaman.

On the map: the name of the ability above the Shaman, a ring around the friend, and a mark at the friend while the help lasts.

*Honest expectation:* damage is counted in whole health points. At the approved 25 percent, help adds 1 point to most hits, and 1 or 2 to a Ravager's hit. Because of rounding it adds nothing in some cases: at level 1 for a Goblin, a Skeleton Warrior or a Bulwark that hits a Warrior, and against a Mage for everybody except a Ravager. Then the Shaman attacks or helps another friend. Nothing is tuned here.

**Measured on 2026-12-29 with this rule.** The Shaman gives up its own attack in the round in which it helps, which is 1 or 2 damage. The numbers compare four rounds with one help and three attacks against four rounds in which the Shaman only attacks. They are the damage of the Shaman and one friend together, everybody at the same level, as the average over the five visitor classes.

| Friend | Level 1 | Level 3 | Level 5 |
| --- | --- | --- | --- |
| Zombie Ravager | +22 % | +16 % | +19 % |
| Skeleton, Zombie | +19 % | +11 to 15 % | +12 % |
| Skeleton Warrior, Zombie Bulwark | +20 % | +15 % | +10 % |
| Skeleton Archer | +19 % | +15 % | +9 % |
| Goblin and its other three classes | +13 to 14 % | +8 to 9 % | +6 to 10 % |

This counts only while the friend stays alive. In whole fights against five visitors of the same level, small teams last 2 to 5 rounds and a full room 7 to 11. There, the total damage with help was between 2 less and 4 more than without. Teams of Goblins still lost 1 or 2 every time, because they fall before the help pays off. Nothing else was tuned. (Temporary tests, runs `1229-141713-help-effect` and `1229-142609-help-effect`. The rule before, with one round and a waiting time, made Goblins 6 to 10 percent weaker at levels 3 and 5: run `1229-131855-help-effect`.)

A Shaman also helps another Shaman, once that one has nobody left to help itself.

**The latest fight of a monster.** The monster panel gets a few lines: "Latest visit: 12. 5 attacks, 9 damage dealt, 11 received, 2 prevented. Helped 2 times, 3 extra damage." "Prevented" is only what a protection really prevented: the protection of a badly hurt Zombie, and later abilities like Shield Brace. It is the difference between the damage with and without that protection, after rounding and never more than the health that was left. Normal defense and resistances do not count. If it did not attack, the panel says why: it was defeated first, or nobody was in its reach. Without a fight it says "No fight recorded yet". The game never invents numbers.

**Achievements** stand at the research that needs them. There is no new screen.

**Difference from the approved text M5.04:** that text also shows the progress of a research at the monster. This design shows it only at the research, so the same count does not stand in two places.

## 2. All values

"Workbook M" is `Dungeon_Lord_Monsterology_Balance_v0.1.xlsx`, approved 2026-11-30 as tunable (M6). "Workbook C" is the combat workbook v0.1, approved 2026-12-02 (DL-GAME-039). The fight data of today's game already holds every row of workbook C, and I compared them.

### Prices and research

| Class | Price | Return fee | Research mana / minutes | Needs |
| --- | --- | --- | --- | --- |
| Goblin Archer, Spearman, Rogue | 12 each | 3 | 25 / 5 each | Goblinoid family |
| Goblin Shaman | 18 | 5 | 35 / 8 | Goblinoid family |
| Skeleton Warrior | 15 | 4 | 25 / 5 | Undead family |
| Skeleton Archer | 12 | 3 | 25 / 5 | Undead family |
| Zombie Ravager | 18 | 5 | 35 / 8 | Zombie research |
| Zombie Bulwark | 20 | 5 | 35 / 8 | Zombie research |

Source: workbook M. Fee: M1.03 and M6.02, 25 percent, rounded up. Refund: M1.04 and DL-GAME-008, 80 percent. All eight researches together: 230 mana and 49 minutes.

### Fight values at level 1

| Class | Health | Power | Initiative | Defense physical / magic | Reach | Type | Badly hurt: below, prevents |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Goblin Archer | 6 | 3.1 | 35 | 0.7 / 0.6 | 20 feet | Piercing | none |
| Goblin Spearman | 8 | 3.1 | 34 | 0.9 / 0.6 | 1.5 feet | Piercing | none |
| Goblin Rogue | 6 | 3.1 | 48 | 0.7 / 0.7 | 1.5 feet | Piercing | none |
| Goblin Shaman | 6 | 2.1 | 32 | 0.6 / 1.1 | 15 feet | Arcane | none |
| Skeleton Warrior | 14 | 2.1 | 23 | 1.8 / 0.7 | 1.5 feet | Slashing | none |
| Skeleton Archer | 8 | 3.1 | 30 | 0.9 / 0.7 | 20 feet | Piercing | none |
| Zombie Ravager | 14 | 5.1 | 22 | 1.0 / 0.5 | 1.5 feet | Slashing | 30 %, 10 % |
| Zombie Bulwark | 22 | 2.1 | 12 | 2.2 / 0.6 | 1.5 feet | Bludgeoning | 35 %, 15 % |

Source: workbook C, sheets Profiles and Resistances. Growth with level, resistances and rounding come from the same place (DL-GAME-039, 040). A melee reach of one tile counts as 1.5 feet, as for today's monsters. Four tiles are 20 feet, three are 15.

### Ability, achievements, body

| Value | Number | Source |
| --- | --- | --- |
| Shaman Support | 25 % more outgoing power, one friend of any family for each use, not itself, repeatable | Workbook M (Effects), M3.03, M4.05 |
| How long it lasts | 3 more rounds, no waiting time (workbook M: 1 and 1) | Owner, 2026-12-29 |
| When an effect starts and ends | At once for later actions of the round, plus the next full round. Ends with the fight | AP6.01, DL-GAME-042 |
| Waiting time of 1 (no ability uses one at the moment, the rule stays for later ones) | Blocks the next full round. A skipped action starts nothing | AP6.02, DL-GAME-042 |
| Mana from helping | Level x 0.25 x 0.35 | DL-GAME-041 |
| Crossbowman | 30 finished ranged attacks of Goblin Archers that do damage | D182, workbook M |
| Boneguard | 80 damage that Skeleton Warriors survive. The deadly hit counts nothing | D183, workbook M |
| Body and room space | 2 by 2 feet, Goblins 3.5 feet tall, others 6 feet | Plan, "Body sizes" |
| How far a monster notices visitors | 15 feet | Movement design, 2026-12-23 |

### Values from the owner's decision of 2026-12-28

No earlier text covers these. The owner approved them as starting values. All stand in data files, and the owner may change them after the trial: V1 to V4 in `monster_progression.json`, V5 to V7 in `fine_geometry.csv` and V8 in `pictures.json`. V6 and the picture sizes come with parts 3 and 4.

| | Value | Starting value | Why |
| --- | --- | --- | --- |
| V1 | Whom a Goblin Rogue attacks first | Mage, Cleric, Ranger, Rogue, Warrior | Its approved role is "vulnerable target". The exact order was left open (M3.02) |
| V2 | Whom both Archers attack first | Mage, Ranger, Cleric, Rogue, Warrior | They shoot those who also stand behind |
| V3 | All other classes | Warrior, Rogue, Ranger, Cleric, Mage | Today's order |
| V4 | Goblins focus | Between two visitors of the same class, the one another Goblin already attacked in this round | The approved rule (M4.01) gives no exact form |
| V5 | How far the Shaman can help | 15 feet with a free line, the same as its attack | One number for both |
| V6 | When help is "worthwhile" | It adds at least 1 health point of damage to the friend's next hit | The smallest amount that changes anything |
| V7 | Height from which Goblins shoot and cast | 3 feet | A human shoots from 4.5 feet, which is higher than a Goblin |
| V8 | Picture sizes | Goblin classes 0.76, all others 1, like Goblin and Skeleton today | Never above 1, so a picture never leaves its space |

## 3. The new save format

The version number of the records goes from 3 to 4. Three things are added. Everything else stays as it is.

### 3.1 What is stored

| Entry | What | Why | Limit | Damaged, impossible or too large |
| --- | --- | --- | --- | --- |
| **Active profile** of each monster | One name. Empty means plain | Without it a class is lost after a restart | One of the profiles of its kind | Refused if it does not belong to this kind of monster, or was never paid |
| **Payments for profiles** of each monster | A list of name and paid mana. Resting classes are the ones in the list that are not active | Return fee, 80 percent refund, and no second full price | One entry for each profile. 4 in step 2, 5 in step 3, at most 8 in step 4 | Refused: unknown name, double entry, wrong order, zero, negative or broken amount |
| **Latest visit** of each monster | Visit number, attacks, damage dealt, received, prevented, times helped, extra damage by helping, reason for no attack | The lines in the panel | Eight numbers | Refused if negative or if the visit does not exist yet |
| **Achievement counts** of the dungeon | A list of name and count, in the same record as the monsters | Research needs them | Counting stops at the needed number | Refused: unknown name, double entry, wrong order, zero, more than needed |
| **Running fight: effects** | Who is affected, by whom, which effect, last round in which it counts | The fight must go on the same after a restart | One for each friend and effect name. A new one of the same name only moves the end | Refused: unknown fighter or effect, a defeated friend, already over, or longer than the data allows |
| **Running fight: waiting times** | For each fighter with an ability, the first round in which it may use it again | Same reason | One for each fighter | Refused: a defeated fighter, one without an ability, no longer in the future, or later than the data allows |

"Refused" means what happens today with any damaged save: the game does not guess and does not repair. It says that the save does not open and offers the copy before it. Each record also has a fingerprint, so damage on the disk is found before these checks.

**What is removed, and when.** The game saves only between rounds. So when a round closes, before any save, these go:

1. effects whose last round is before the next round,
2. waiting times whose first allowed round is the next round or an earlier one,
3. the effects on a defeated friend,
4. the waiting time of a defeated Shaman.

An effect that was already given stays when only its caster falls (DL-GAME-042). At the end of a fight everything goes. So in a healthy save no entry is ever over, and the checks in the table refuse only what cannot happen. The rounds are counted from 0. Example with one round of help and one of waiting, as the tests use it: help given in round 3 counts until round 4, and the Shaman may help again in round 5. After round 3 both entries are saved. When round 4 closes, both go.

**"Not again in this fight" (step 3)** is not a waiting time with a very late round, because the check above would refuse it. It gets its own marking: the number -1 in the place of the first allowed round. It is accepted only for an ability that the data marks as "once in a fight", and it goes only when its fighter falls or the fight ends. Step 2 has no such ability, so today -1 is refused.

"Too large" cannot happen in play, because the limits come from the largest dungeon that can be built (3.3). If it happened, saving would be refused with a message and the last good save would stay.

**What makes each achievement count only once.** The count goes up in the same step as the damage it belongs to. Both are saved together or not at all. After a restart the game continues from the saved moment. So no list of receipts is needed.

**What counts.** The two achievements follow their own approved texts:

- **Hits of Goblin Archers (D182):** every finished ranged hit of a Goblin Archer after which the visitor has less health. It also counts when the Archer was sold in the meantime, because the visitor really lost the health.
- **Damage survived by Skeleton Warriors (D183):** only the health that the real monster of the dungeon loses. A Warrior that was sold while a party still fights it loses nothing, so it earns nothing. The hit that defeats it counts nothing. Hits it survived before stay counted.

**Two parties at the same time.** If a monster was moved and a second party meets it, the panel shows the newer visit. Damage from the older one is not mixed in.

**Same effect twice.** The approved rule is "the strongest counts". In this milestone an effect of one name always has the same strength, so only the later end matters. That is why one entry is enough.

### 3.2 What of the plan's list is stored, and what is left out

| From the list in the plan | Now |
| --- | --- |
| Class, class payments, resting and active class | Stored |
| Achievement counts, each credit once | Stored |
| Effects, waiting times, used abilities, damage prevented | Stored. "Used once in this fight" (step 3) gets its own marking in the waiting time, see 3.1 |
| Latest fight of each monster | Stored |
| Form, form payments and forward path (step 4) | **Needs nothing extra.** A form is also a profile. The same list holds its payment, and the paid forms are the path |
| Two boss abilities (step 4) | **Need nothing extra.** The list of effects already works for monsters and visitors |
| Level and elite status of a visitor (step 3) | **Not saved.** After a restart the game calculates the members of a party again from the number of the visit (`ReadRootExpedition`). That works only as long as nothing else decides their level. Step 3 lets the reputation decide, so it must save level and elite status, together with the reports |
| The Warlord achievement (step 4, D184 and D201) | **Left out.** It needs one small entry in the running fight: which Goblinoids have already attacked which visitor. Not built now |
| Bodies that are not square | Position and direction are already saved. Nothing to do |
| **Reports, missing parties, reputation (step 3)** | **Left out.** We know what the player should experience, but not yet which facts, how many reports, and how certainty fades. Anything stored now would be a guess |

So step 3 needs one more format change: the reports, and level and elite status of visitors. I will write its small design before step 3 starts. Step 4 needs one small entry in the running fight for the Warlord achievement. Each of these costs one new dungeon, which every step needs anyway because the rules change.

**The copy of the monsters that each party keeps** holds what the party meets: profile, payments, level and health. The latest visit and the achievement counts are not in it.

### 3.3 The largest possible save

Two full floors, all storage used, two parties inside, ten old visits. Counted by `FineRootLimitDerivationTests` with the real writers after part 2 was built (2026-12-29). The rule stays: each part uses at most half of its limit.

| Part | Worst before | Worst with everything up to step 4 | Limit before | New limit | Used |
| --- | --- | --- | --- | --- | --- |
| One monster | 222 bytes | 911 | | | |
| Dungeon record | 122,883 | 229,581 | 262,144 | 475,136 | 48% |
| Monster record | 46,110 | 152,808 | 131,072 | 327,680 | 47% |
| One party inside | 158,697 | 268,717 | 327,680 | 557,056 | 48% |
| Save document, bytes | 655,148 | 774,287 | 1,376,846 | 1,572,864 | 49% |
| Save document, values | 21,000 | 32,185 | 49,152 | 65,536 | 49% |
| Save document, list entries | 10,358 | 15,635 | 24,576 | 32,768 | 48% |
| **Whole save** | **5,494,738** | **6,124,378** | 6,815,744 | unchanged | 90% |

- The calculation counts level 20 with its 19 payments and eight paid profiles for every one of the 154 things that fit. Real dungeons are far smaller: the previews so far need about 0.3 MB on disk.
- The document is a measured one with 40 things in rooms, plus 83 more things that the largest dungeon can hold. **All 123 grow**, the 40 measured ones too, in bytes, values and list entries.
- **The limit for list entries (`MaximumDocumentRecords`) rises too.** The worst case is 64 percent of the limit before, more than the half that the rule allows.
- "Whole save" counts most records at their full new limit and not only at their worst size, as the present calculation does. That is why it is larger than the sum of the rows.
- The limits are set once for step 4. They are only numbers in a data file, and this avoids doing it three times. Step 3 calculates them again for the reports.
- The whole save stays below its limit and below the owner's 8,000,000 bytes.
- Two limits are a little higher than the design first said (one party 524,288, values 57,344). The calculation by hand had counted too little for the help and waiting times in a fight and for the values of the document. The test found both.
- The byte limit of the document has a place of its own for the native save (`MaximumDocumentBytes` in `fine_store_limits.json`). The design had named the limit that the older game shares, and that one stays as it is.
- Visit results are already at 49.5 percent of their limit. Nothing is added there.
- The space counted for finished research is almost used up (1,743 of 2,048 bytes). I count 1,024 bytes more for step 2 and 2,048 for all steps, and the test measures it.

## 4. Kept simple on purpose

- One list for classes and forms, not two.
- No list of receipts for achievements.
- No upgrade of older dungeons. A new one is offered.
- No statistics over a whole life, only the latest visit.
- "Any two of these classes" as a research requirement is first needed by the Hobgoblin. It moves to step 4. It is not stored anywhere, so this has no effect on the format.
- The list of allowed monsters stands twice today, in the data and in the code. The one in the code goes.
- No new screen, no animation, no choice of targets by the player.

## 5. Recognising an older dungeon

**Today:** a dungeon with other rules but the same format is recognised, kept, and a new one is offered. A dungeon with an older format is not recognised, because the check reads every record in the present format. So the player only gets "Try again".

**Change:** the check first makes sure that the save document and its receipt belong together, as today. Then it reads the version number from the manifest inside the save document. The receipt protects the document with its fingerprint, so this number is protected too. If it is lower than the present one, the dungeon counts as "played with another version of the game".

- `PriorOf` in `FineNativeBootstrap.cs` accepts today only the present version. It must also accept an older one, because the check of the receipt needs the two names it reads there.
- `FineRecordCheck.Check` also accepts only the present version. So the check over all single records is left out for an older version. The records are neither read nor judged.
- A dungeon without a manifest, for example a new one without its first room, has no version number. It must still be recognised by its rules, as today.

The rest exists: the message, the question "Start a new dungeon?", and the old files that move into a folder of their own. The program keeps every file and deletes nothing.

A higher number, a damaged document, or a receipt that does not fit are still treated as today.

**Test:** a small real dungeon, saved by the present game before the format changes, is kept as test data. The new game must offer a new dungeon and leave every byte of the old one unchanged. The same with a dungeon that has no first room yet. Damage is tested in the document and in the receipt: such a copy must not be mistaken for a healthy old one. Damage in a single record of an older dungeon is not found, and that harms nobody, because the dungeon is only put aside.

## 6. Changes while a party is inside

A party plays against the monsters as they were when it came in. The check for levels exists already (`MayStillMeet`) and a class uses the same one. It looks at whole floors, not at rooms:

- A **living** monster is locked while a party that goes on is on its floor, or still has that floor ahead of it. It stays locked after the party has passed its room. It is free when the party has left the floor, turns back, or is gone.
- A monster that this party has **defeated** on the floor it is on is free at once.

| Action | Level (today) | Class (new) |
| --- | --- | --- |
| Raise the level, buy a class, or switch, while a party is on the floor of the living monster or still has it ahead | Refused | **Refused, by the same check** |
| The same after the party has left that floor, turned back or is gone | Allowed | Allowed |
| The same for a monster that the party defeated on the floor it is on | Allowed | Allowed. The monster stays defeated |
| Move or store | Allowed. The party still fights it at its old place. The damage reaches the real monster | The same. It keeps its class |
| Sell | Allowed. The party still fights it. No damage and no cost for the dungeon. Refund as always | The same. The refund includes 80 percent of the class payments |
| Hire a new monster | Allowed. Only the next party meets it | The same |

**Why refuse?** The party would fight an Archer with 6 health while the panel shows a Spearman with 8. The damage of one could not be charged fairly to the other.

**The panel says why.** The button is off, and the reason stands beside it: "A party is on this floor or on its way to it. Try again when it has left the floor or turned back." The same text counts for levels.

**Held back mana.** Stronger monsters raise the mana that the dungeon holds back for healing. A class uses the same check and the same display for this as a level: the panel shows the mana that is left and the amount that is held back after the change, and a change that the mana cannot cover is refused with the same reason.

**How long is the wait?** Measured on 2026-12-28 as the owner asked, with the real rules and 40 minutes of play per line. Every second the test asked whether one monster may be changed. "Refused" is the share of the time in which it may not. "Wait" is the average for a player who asks at a refused moment. In the busiest play a new party is sent in as soon as one may enter.

| Dungeon | Play | Monster in the first room: refused, wait, longest | Monster in the last room of floor 2: refused, wait, longest |
| --- | --- | --- | --- |
| One floor, one monster | Normal | 18 percent, 3 s, 7 s | |
| One floor, one monster | Busiest | 35 percent, 2 s, 6 s | |
| Two floors, 2 monsters | Normal | 16 percent, 3 s, 7 s | **83 percent, 103 s, 364 s** |
| Two floors, 2 monsters | Busiest | 17 percent, 2 s, 7 s | **100 percent, never free in 40 minutes** |
| Two floors, 5 monsters | Normal | 13 percent, 3 s, 8 s | 37 percent, 11 s, 74 s |
| Two floors, 5 monsters | Busiest | 32 percent, 3 s, 7 s | **95 percent, 16 s, 111 s** |

Runs: `1228-203344-waiting-1` and `1228-204507-waiting-2`. In the first run the dungeon with 5 monsters was built wrongly by the test and refused, so the second run measured it.

- **The long waits were measured only on floor 2.** The real game keeps the second floor closed until Architecture. Only the test opened it. On floor 1 the longest wait was 8 seconds.
- **Near the entrance** the wait does not matter.
- **Near the end** it is too long. The next party often comes in before the last one has passed the monster. In the busiest play a monster that is free again is free for only one second, so "try again later" is a matter of luck. A strong dungeon waits less, because it turns parties back earlier.
- Levels have the same wait in the game today, because they use the same check.

**Decided on 2026-12-29: for now a change is only refused, with its reason. "Change when free" is not built.** The proposal stays here for the time when the second floor opens (Architecture):

1. If the change is refused, the player can press "Change when free". The panel then shows "Waiting for the party inside" and a button to cancel.
2. While a change waits, no new party comes in. The parties inside finish their visit as always. Without this the change might never happen, as the busiest play shows. **This stops new visitors for a moment.** The owner's decision of 2026-12-16 says "Do not suspend admissions". It was made for the save history: saving must never hold up play. It does not decide this case, but whoever builds the proposal must name it to the owner.
3. As soon as no party can meet the monster, the change happens by itself, and visitors come again. The mana is paid at that moment. If there is not enough mana by then, nothing changes and the panel says so.
4. Only one change waits at a time. It is not saved: after closing the game, the monster is as before and nothing was paid. So the save format needs nothing for it.
5. Levels use the same button.

A party alone blocked the last monster for about 15 to 35 seconds in the normal play. That is the wait I expect with this proposal. It is an estimate and is measured when it is built. The price is a short pause without new visitors.

A class change follows the approved rule for levels in one more case: a defeated monster stays defeated, and a change that would revive it by rounding is refused.

As with levels today, a class is bought directly and not as part of an open building draft. The approved text M5.01 also names Edit Mode. The present game already does levels without it, and I keep both the same.

## 7. The same fight after closing and reopening

- The game saves only between rounds, never in the middle of one. That is so today.
- So effects and waiting times are stored in rounds and not in seconds. Example with one round of each: help given in round 3 is stored as "counts until round 4", the waiting time as "again from round 5". When a round closes, what is over is removed (3.1).
- Whom the Goblins focus on is forgotten after each round. It never has to be saved.
- Everything else follows from data already saved: who fights, class, level, health, place, order.
- At the end of a fight, all effects and waiting times are gone.

**Test:** the same fight is played twice, once without a break and once closed and reopened after every round. Both must end in exactly the same state: health, effects, waiting times, counts, latest visit, mana. The fight has a Shaman, an active effect, a running waiting time, and a friend that dies while it is helped. Two more fights are saved and reopened after every round: one where the waiting time of the Shaman is over but it attacks, because help adds nothing, and one where the Shaman falls while its help still counts. The same is checked with two parties inside, and for a class change before and after a reopen.

## 8. How it is tested

| What | How |
| --- | --- |
| Every class | Values at level 1 and 5 against the workbook. A real visit against each class |
| Class change | Price, return fee, refund, share of health, defeated monsters. Not enough mana. Refused while a party may meet the monster |
| Switching to and fro | Every pair of classes, every level and every health. Rounding may change the health by 1. Expected: never more than 1 after switching there and back, and switching is never cheaper than healing the same health |
| Shaman | Helps every friend once, the strongest first, then attacks, and starts again when help has worn off. Attacks when help adds nothing, waiting time, another family, blocked line, two Shamans |
| Archers | Shoot past friends, not through walls. Stop walking when they can shoot |
| Achievements | Count at the hit. Archer: also after it was sold, nothing for zero damage. Skeleton Warrior: only health that the real monster loses, nothing for the hit that defeats it, nothing after it was sold. Stop at the needed number. Once only after a failed save |
| Save format | Every entry of 3.1 once damaged, once impossible, and at its largest. The size calculation of 3.3 |
| Older dungeon | Section 5 |
| Pictures | A picture never leaves its space, for all new ones, with the present test |
| **E3** | A test measures the empty border of every picture in its pixels and compares it with the data. **It comes before the new pictures** |
| **E2** | Saving fails exactly while early research prepares the dungeon. Afterwards the dungeon, the mana and the research are all old or all new |
| **D1 b** | The last check refuses an unknown floor, an unknown room, a hallway type that is not allowed, and an entrance of the wrong kind |
| **D1 c** | A hallway name in use is refused. So are missing and double numbering records |
| **D1 d** | The text reader refuses broken characters and too deep nesting. At each exact limit it accepts, one above it refuses |
| **E4** | The speed check once with the new drawing, with the preview, when the PC is free |

**How no test gets left out again.** Last time nine tests were in no group, because the lists were kept by hand outside the repository. Now:

1. The lists and the check stand in the repository, in `Tools/Testing/test_groups.json` and `test_groups.py`.
2. The last group is no longer a list. It is calculated: everything that no other group names. So a new test is always in a group.
3. The test runner takes its groups from there. It refuses to start if a test stands in two groups. `check` compares the lists with all tests that Unity knows, and also finds names that no longer exist.
4. `ran` compares all tests in the code with the results of the runs and names every test that has not run or did not pass. The packet for the review contains its answer.

**What runs when.** While building: only the tests of the changed part, in the background at low priority. Before the review of pull request B: all native groups once in both modes, and the long plays. Screen tests wait until the PC is unused. After a correction only the affected tests run again.

## 9. Order and time

My own working time, without waiting for the owner or the check. The basis is step 1, where three previews and their corrections took most of one day.

| Part | Content | Time |
| --- | --- | --- |
| 1 | The test groups. The picture border test (E3). Eight classes with values, reach and targets | about 1.5 hours |
| 2 | The whole new save format at once, limits, recognising the older dungeon | about 1.5 hours |
| 3 | Research, class buttons in the panel, eight pictures, texts | about 1.5 hours |
| **Preview 2a** | **Research classes, give them, switch, and watch them fight** | **after about 4.5 hours** |
| 4 | The Shaman's help with ring and name, achievements, latest visit | about 2 hours |
| **Preview 2b** | **The complete step 2** | **after about 6.5 hours** |
| 5 | D1 b, c, d and E2. The speed check (E4). Wider tests | about 1.5 hours, plus about 2 hours of tests in the background |

The format comes whole in part 2, so it does not change between the two previews. In preview 2a the Shaman only attacks, and the panel says so. **Every preview of step 2 starts with all eight class researches finished** and with the mana button, so the owner can compare all classes at once (owner, 2026-12-28). The normal game keeps its research times.

Step 3 follows on the same branch. The one full review comes at the end of pull request B, as planned.

**Risks**

- *The class of a monster is asked in about 20 places in the code that today only know its kind.* A missed place would show a Goblin's values for an Archer. One function answers the question for all of them, and a test compares the panel, the map and the fight.
- *Archers could make a room too strong or too dull.* That is for the owner's trial. All numbers are data.
- *Longer fights could hit the limit of 32 rounds.* A Bulwark with a Shaman is measured. The approved retreat after 3 rounds without damage stays.

## 10. What the owner decided on 2026-12-28

**Decision 1: the values V1 to V8 in section 2. Answer: yes, as starting values.** They stay in data files and may change after the trial. Mostly: the Goblin Rogue and the Archers go for Mages first, and the Shaman helps within 15 feet and only when it adds damage.

**Decision 2: may a monster go back to being plain? Answer: no, not for now.** For example, an Archer becomes an ordinary Goblin again. The approved rules only name a price for returning to a class that was paid for. A plain Goblin has no price, so 25 percent of it would be free, and free switching was never approved. The player can switch between paid classes, or sell the monster and hire a new one. A way back can be added later without a new format.

**Added by the owner:** the measurement of the wait (section 6), the reason in the panel (section 6), and a preview 2a in which all classes can be compared without waiting for research (section 9).

**Decision 3, on 2026-12-29: "Change when free"? Answer: no, only refuse for now.** The proposal stays in section 6 for the time when the second floor opens (Architecture).

**Decision 4, on 2026-12-29, after the trial of preview 2b:** the Shaman first helps its friends, each once, and then attacks. It helps again when the help has worn off. Help lasts several rounds and can be tuned. See section 1.

Nothing else is open. These follow from approved rules or from the owner's request, and I only name them:

- Class changes are refused while a party is on the floor of the monster or on its way to it, as for levels.
- Reports, reputation, and level and elite status of visitors are not stored yet, so step 3 brings its own small format change.

**Only noted for the design of step 3:**

- A living monster keeps at least 1 health in a class change. A Boneguard with little health that becomes a Skeleton Archer would round to 0.
- Crossbowman and Boneguard are two payments each: 12 + 24 and 15 + 25. The design of step 3 must say on which price the return fee is based.

## Approved texts that differ, and which one counts

| Texts | What counts |
| --- | --- |
| The plan: the format change of step 2 covers steps 3 and 4 completely. The owner's request of 2026-12-28 (step 2 design): store only what is clearly needed | The newer request |
| The plan: "any two of" comes in step 2. The first research that needs it is the Hobgoblin | Step 4 |
| Workbook M: at least 1 damage, at most 65 percent protection. DL-GAME-040: zero damage is possible, at most 80 percent | DL-GAME-040, as in today's game |
| M5.01: classes also in Edit Mode. Today's game: levels only as a direct purchase | Direct purchase, the same for both |

## The independent check and where its points stand

| Point | Where |
| --- | --- |
| 1. Remove what is over when a round closes. "Not again in this fight" | 3.1, 7 |
| 2. Recognise an older version from the manifest in the document | 5 |
| 3. The check looks at whole floors. Long waits only on floor 2 | 6 |
| 4. How many hits the help reaches | 1 |
| 5. Level and elite status of visitors are not saved | 3.2 |
| 6. Step 4 needs an entry for the Warlord achievement | 3.2 |
| 7. What each achievement counts | 3.1, 8 |
| 8. Size of the 40 placed things, limit for list entries | 3.3 |
| 9. Switching to and fro | 8 |
| 10. "Prevented", held back mana, difference from M5.04 | 1, 6 |
| Noted for step 3 | 10 |
| Optional: the copy of a party without the latest visit | 3.2, it is easy and part of part 2 |
