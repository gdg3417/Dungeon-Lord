# Step 3: higher levels, two advanced classes and stronger visitors, the design

**State on 2026-12-29: the owner approved W1 to W10 as starting values (section 9). The independent check of sections 3 and 4 is finished, and its eight points are in this text.** Section 11 shows where. No second check of the design is needed. Parts 1 to 3 are built. The owner tried preview 3b on 2026-12-30 and keeps all values.

- **Belongs to:** [the plan of milestone 3](milestone-3-monsterology-plan-2026-12-28.md), pull request B (steps 2 and 3). It follows the [design of step 2](step-2-monster-classes-design-2026-12-28.md).
- **Model:** Opus 5.6 High, recommended and used. Class of work: High-Risk, because the save format changes. If Opus 5.6 is not available, the work pauses and the owner is asked.

## 1. What the player notices

**Levels up to 20.** Three researches raise the limit from 5 to 10, 15 and 20. The monster panel gets "+5 levels" after the first and "+10 levels" after the third, beside "+1". A new monster can be hired directly at every open level, at the same total price.

**Goblin Crossbowman and Boneguard.** Their research opens as soon as the count is reached (30 hits, 80 damage survived).

- **Precision Shot:** once in a fight, the Crossbowman shoots with 75 percent more power. It uses it for the first shot in which the extra power really takes more health. So it is not wasted on a visitor who would fall anyway.
- **Shield Brace:** once in a fight, a Boneguard with half its health or less raises its shield instead of attacking. All hits on it are 40 percent weaker for some rounds. It does so only if a visitor can still reach it and the shield prevents at least 1 damage.
- **Buying:** a Goblin Archer pays 24, a Skeleton Warrior 25. A plain Goblin or Skeleton can go there directly and pays both parts, 36 or 40. The panel shows both parts. The lower class is then paid too and rests.
- On the map: the name of the ability, a stronger arrow for the shot, and a ring around the Boneguard while the shield is up.

**Stronger visitors, because of what is told about the dungeon.**

- An unknown dungeon attracts mostly levels 1 to 3.
- Every party with a survivor tells what it reached: the monsters with their levels, the traps and the loot. The next parties fit that.
- A party that never returns makes the dungeon look dangerous. Nobody learns why. The warning ends when a later party comes back.
- Rebuilding does not erase the reputation. Only the things that really changed become less certain.
- A few visitors are elite: stronger, with a gold star, and worth 2.5 times the mana when they die.

**Where the player sees it.** The panel that shows the visits today gets a few lines: "What adventurers say: strongest monster Skeleton Warrior, level 5 (certain). 1 trap. Loot: good. A party of levels 4 to 6 never came back. Expected visitors: mostly levels 6 to 10." No new screen.

**Recovery research.** Improved Recovery lets surviving monsters heal to full health when mana is left, not only those that stood up again. Six more researches make healing and trap repair 5, 10 and 15 percent cheaper.

## 2. All values

### Approved

| Value | Number | Source |
| --- | --- | --- |
| Level limit I, II, III | 10, 15, 20 for 35 / 90 / 180 mana and 10 / 30 / 60 minutes. The first needs Adventurer Activity Analysis | Workbook M, M2.01 |
| Price of a level | The number of the level to reach: level 2 costs 2, level 20 costs 20. Level 1 to 20 together 209 | Workbook M, M2.03 |
| Crossbowman, Boneguard research | 65 mana and 20 minutes each, with the counts 30 and 80 | Workbook M, D182, D183 |
| Crossbowman, Boneguard price | 12 + 24 and 15 + 25 | Workbook M, price paths |
| Precision Shot | 1.75 times the power, once in a fight, uses the normal attack | Workbook M, M4.05 |
| Shield Brace | 40 percent less from hits, once in a fight, at half health or less, instead of an attack | Workbook M, M4.05 |
| Most protection together | 65 percent for one damage type, 80 percent in all | DL-GAME-040 |
| Mana from the two abilities | Precision Shot as a physical skill (0.18), Shield Brace level x 0.15, both x 0.35 for monsters | DL-GAME-041 |
| Fight values of both classes and of all visitors, levels 1 to 20 | Already in `actual_level_combat.json` | Workbook C, DL-GAME-039 |
| Which level comes | Rarity 0.9 for each level, the share that lives nearby from 100 to 15 percent, interest 60 percent challenge and 40 percent loot, too strong at 5 levels above | Recruitment workbook v0.1, DL-GAME-037 |
| Levels within one party | At most 2, 3, 4 and 4 apart, for levels 1 to 5, 6 to 10, 11 to 15 and 16 to 20. Levels near the chosen one are more likely | DL-GAME-037 |
| Mana of a visitor's death | 5 for each level, 2.5 times for an elite | DL-GAME-041 |
| Improved Recovery | 80 mana, 20 minutes, after Adventurer Activity Analysis | W1 P6, [operating costs](decisions/workshops-1-10-progression-and-economy.md#operating-costs-and-calibration) |
| Recovery and Trap Restoration Efficiency I to III | 65 / 150 / 300 mana, 15 / 45 / 120 minutes, 5 / 10 / 15 percent cheaper in total. A higher rank replaces the lower one | The same |

### Approved by the owner on 2026-12-29 as starting values

No earlier text covers these. All stand in data files and can change after a trial.

| | Value | Starting value | Why |
| --- | --- | --- | --- |
| W1 | How dangerous a floor sounds | The level of the strongest monster that was reported, plus 1 for each reported trap up to 3. At most 20. An advanced class counts 2 levels more | Uses only what the plan names |
| W2 | How rich a floor sounds | The sum of the loot values that the data already has (3, 4 or 6 for each loot node). At most 20 | No new table |
| W3 | How sure a report is | 75 percent the first time, then 87.5 and 100 percent when later parties confirm it | The numbers the game already uses for what parties learn |
| W4 | What changed | Its certainty counts half until a party tells it again | "Less certain", but not erased |
| W5 | How far word travels | Reports / (reports + 10): half after 10 reports, 80 percent after 40 | Grows quickly at first |
| W6 | A missing party | Sounds as dangerous as its highest level plus 3, at most 20, with 55 percent certainty | 55 percent is the example of the workbook |
| W7 | How often an elite comes | 1 percent of the parties in an unknown dungeon, up to 10 percent in a famous one, one elite at most in a party | 1 percent is in an old text (section 10). About one party comes each minute, so 1 percent alone would hardly ever be seen |
| W8 | How strong an elite is | 25 percent more health and 25 percent more power | The same strength as the Shaman's help, visible but not a boss |
| W9 | How long Shield Brace lasts | The rest of the round plus **3** more rounds | A new decision of the owner of 2026-12-29. Workbook M says 1. The earlier decision of that day was only about the Shaman |
| W10 | Return fee for the two advanced classes | 25 percent of their own part: 6 and 7 mana | The other part still belongs to the resting lower class, which has its own fee |

### What these values do

Calculated with the approved formulas and W1 to W6, for one open floor. It is the level of the visitor a party is built around.

| What is told | Levels 1 to 3 | 4 to 5 | 6 to 10 | 11 to 15 | 16 to 20 |
| --- | --- | --- | --- | --- | --- |
| Nothing yet | 83 % | 14 % | 3 % | 0 % | 0 % |
| Monsters of level 1, loot 4, after 10 reports | 57 % | 19 % | 18 % | 5 % | 1 % |
| Monsters of level 5, one trap, loot 6 | 11 % | 24 % | 51 % | 11 % | 3 % |
| Monsters of level 10, two traps, loot 10 | 0 % | 0 % | 23 % | 63 % | 14 % |
| Monsters of level 20, loot 18 | 0 % | 0 % | 0 % | 0 % | 100 % |
| A party of level 3 is missing, nothing else | 58 % | 21 % | 17 % | 3 % | 1 % |
| A party of level 14 is missing, nothing else | 0 % | 5 % | 43 % | 34 % | 18 % |

Three honest remarks:

- **One strong monster changes everything.** A single monster of level 20 keeps everybody below level 11 away after the first report, and everybody below level 16 once it is certain. That is what the approved formula does. The player can use it on purpose.
- **Fame matters less than danger.** With one open floor, W5 moves these numbers by only 1 or 2 percent. It will matter more when several floors offer different things.
- **Whether a level 10 dungeon wins against such visitors** was not known when this was written. The measured visits stand below. Nothing is tuned without the owner.

### Measured whole visits, 2026-12-30

Twenty visits each with the built code of `aae0dbd8`. One floor with a first room and a large chamber, six monsters (Crossbowman, Spearman, Shaman, Ravager, Boneguard, Skeleton Warrior), loot of value as in preview 3b, no traps and no recovery research. All monsters have the same level and are healed before each visit. The mana is what one visit brings minus all healing after it. Income over time between visits is not counted.

| Monsters | Reports | Highest member, average | Parties lost | Visitors defeated | Visits in which all six monsters fell | Mana per visit |
| --- | --- | --- | --- | --- | --- | --- |
| Level 1 | none | 3.2 | 11 of 20 | 51 of 79 | 9 of 20 | -12.9 |
| Level 1 | 50 | 7.1 | 4 of 20 | 33 of 79 | 16 of 20 | -23.6 |
| Level 5 | 50 | 10.0 | 5 of 20 | 35 of 79 | 15 of 20 | -6.7 |
| Level 10 | 50 | 14.1 | 4 of 20 | 35 of 79 | 16 of 20 | +17.6 |
| Level 20 | 50 | 19.5 | 10 of 20 | 56 of 79 | 9 of 20 | +147.8 |

- A known dungeon gets visitors about four to six levels above its monsters, up to level 10. There all monsters fall in about four of five visits. At level 20 the visitors cannot be higher, and the dungeon holds in about half of the visits.
- A visit to a known dungeon costs mana at levels 1 and 5 and brings mana from level 10 on. With only two Goblins the mana still ran out at level 10 and above, because they defeat too few visitors.
- Twenty visits are few, so the numbers are rough. Nothing was tuned. **The owner keeps all values (2026-12-30).** Balance is its own milestone, after everything is built, and this table is a starting point for it.

## 3. How it works

**Who comes.** When a party arrives, the game looks at the reports as they stand at that moment. For each level from 1 to 20 it calculates how likely that level is, and picks one. One member gets exactly this level. The others get levels close to it, inside the allowed span. The choice uses the fixed number of the visit, as party size and classes do today. So it does not touch the random numbers of the fight, and the same dungeon always gives the same visitors.

There is always somebody who comes, because the danger never sounds higher than level 20. A test proves it for every possible report.

**What a survivor tells.** Everything the party reached, whether it cleared the floor or fled: which monster, which trap, which loot node. If all died, nothing is told.

- Level and class are those that **the party met**. They come from the copy of the monsters that the party keeps since its arrival, not from the dungeon as it is now. If the player raises a defeated monster while the party is still inside, the party tells the old level.
- A thing that was sold or stored before the party ended does not enter the reports.
- Things that nobody reached stay unknown.

**What changes a report:**

1. A thing that is told again takes the level and class of the newer report. If both are as before, it becomes more certain. If not, it starts again at 75 percent.
2. A thing counts half (W4) if it now has another level or class, if it stands on **another floor**, or if it is no longer in the dungeon. A stored thing is treated like a sold one. A report stores no place inside a floor, so a move within the floor changes nothing. The game compares when the next party is chosen. Nothing is stored for that.
3. A thing that is no longer on its floor is forgotten when the next party with a survivor returns from that floor.

**When a party counts as missing.** Not at once, because nobody outside knows it yet. A loss becomes known when a party with a higher visit number has ended, no matter how. While a party is inside, or while the game is closed, nobody is missing. If the later party had already ended before, the loss is known at once.

**When the warning ends.** The first party with a survivor that ends **after the loss became known** ends the warning. The party whose end makes the loss known does not end it, even if it has survivors. So when a party ends, this is the order:

1. If it has a survivor, the warning that was there **before** goes.
2. Every loss with a lower visit number becomes known. The highest level counts, several do not add up.
3. If it was lost itself, it waits to become known.

Example with one floor: party 1 is lost. Party 2 returns, so party 1 is now missing. Party 3 is chosen with the warning. Party 3 returns and ends it. Party 4 is chosen without it.

**From many reports to one danger, one reward and one certainty.** This is done for each open floor:

- **Danger:** each reported monster has a level (plus 2 for an advanced class) and a certainty. **The one with the highest product of the two decides, and brings both numbers.** At the same product the higher level decides. Each reported trap adds 1 to that level, up to 3, and changes nothing about the certainty. The sum is at most 20. If only traps were reported, their number is the level, and the most certain trap brings the certainty.
- **Warning:** it takes part like one more monster, with the level of W6 and 55 percent. Traps add nothing to it, because it says nothing about what is inside. It belongs to the first floor, because that is all one knows: the party went in.
- **Reward:** the sum of the loot values, at most 20. Its certainty is the average of the loot nodes, each weighted with its value.
- **Nothing reported:** certainty 0, so the approved interest for the unknown counts.

Example: a monster of level 5 that is certain (5.0) decides over one of level 6 that counts half (3.0). With one trap the danger is 6 with certainty 100 percent.

**Two open floors.** The previews open both. The level is chosen over all open floors together, as in the workbook: 20 percent of the weight for the first floor (shallow), 50 percent for the second (target), and 30 percent for the deepest open one. The way to the second floor leads through the first, so the danger of the first counts there as the danger of the approach. With one open floor everything counts for that floor. **How deep a party goes stays as today.** It is drawn on its own, from the number of the visit.

**What stays as it is:** how many parties come and when, party size, classes, behavior, and how deep a party wants to go. The approved text chooses level and depth together. With one open floor there is only one depth, so both give the same result. In a preview with two floors a party of high level can therefore stay on the first floor although the second one attracted it. When Architecture opens the second floor, the chosen depth must be saved with the party. That is not built now. The old knowledge record (`FloorKnowledgeRecord`) also stays. It only decides whether a party goes on to the next floor, and Architecture should replace it with these reports.

**Elites.** The level is chosen first, then whether one member is elite. The bonus applies to health and power, not to defense or speed. The data already says that the death of an elite adds 3 heat to the 1 of a normal death. It never counted, because there were no elites. It counts from now on.

**An elite in a running fight.** Today a running fight knows only class and level of each visitor. After reopening, a healthy elite would have more health than its class and level allow, and the save would be refused (`fine.combat.invalid_health`). So the elite status goes into the bindings of the fight, and into `DerivedIdentity`, which compares the fight before and after.

**Recovery research, as built.** Healing still happens at the same moments: when the last party leaves a floor, and before a party comes. Finished research counts from the next of these moments. Monsters that must stand up again come first. With Improved Recovery the others heal fully after them, only with mana that is free, so mana that is held back stays. The discount applies to healing, standing up again and trap repair. The result is an exact amount and is not rounded. The mana held back for healing is still counted without the discount. So it is never too little, and the player can spend slightly less than would be possible.

**A living monster keeps at least 1 health** in a class change. Without this, a badly hurt Boneguard that becomes a Skeleton Archer would round to 0.

## 4. The save format

The version number goes from 4 to 5. Everything else stays.

| Entry | What | Why | Limit | Damaged or impossible |
| --- | --- | --- | --- | --- |
| **Members of each party inside** | Level, and whether elite, for each member | They now depend on reports that change later, so they cannot be calculated again | 5 members | Refused: a level outside 1 to 20, levels that no member could have been chosen for, more than one elite, or a level or elite status that differs from the running fight |
| **Reports** | For each thing: its name, its floor, its class or kind, its level, and how often it was confirmed (1 to 3) | Decides who comes | As many as things fit into the dungeon | Refused: unknown kind, double entry, wrong order, level or count outside its limits |
| **Number of reports** | One number, stops at 1,000 | How far word travels | One | Refused if negative or too large |
| **Missing parties** | The highest level that is known to be missing, and **one** lost party that is not known yet: its visit number and highest level | The warning, and when it starts | One level and one entry. One is enough: when a later party has ended, every loss with a lower number is known | Refused: a level outside 1 to 20, or a visit that does not exist |
| **Used once in a fight** | The mark -1 in the waiting time, as designed in step 2 (3.1) | Precision Shot and Shield Brace | No new entry | Refused for an ability that the data does not mark "once in a fight" |

**The span of the levels.** The save does not say which member was the chosen one. So the check only asks whether the levels are allowed for at least one member as the chosen one.

"Refused" means the same as in step 2: the game does not guess, and offers the copy before.

- **Not in the copy that a party keeps:** the reports. A party does not need them after it has been chosen.
- **Nothing extra** for levels, the two classes, the payments and the shield. Step 2 already has a place for all of them.
- **An older dungeon** is recognised, kept, and a new one is offered. That exists since step 2.
- **Size.** At most 154 things, about 150 bytes each, so about 23,000 bytes more in the record of the dungeon. That record would pass the half that my rule allows, so **its limit rises** from 327,680 to 360,448 bytes. **As built, the reports stand only in this record, not in the save document.** The document therefore does not grow, and its limits stay as they are. The whole save is at about 90 percent of its limit. The test `FineRootLimitDerivationTests` counts all this with the real writers.

## 5. Kept simple on purpose

- No list of all reports, only what they say together.
- No names of adventurers, no guild, no travel, no time after which reports grow old.
- No upgrade of older dungeons.
- No new screen and no animation.
- No tuning of mana. High visitors bring more: a level 20 visitor gives 100 mana when it dies.

## 6. How it is tested

- **Levels:** research opens each limit, price and refund for every level, hiring at a level costs the same as raising to it, health share stays.
- **Classes:** both ways to buy, both payments kept, return fee, refund, at least 1 health for a living monster.
- **Abilities:** once in each fight, not wasted, the mark -1 survives saving after every round, the shield counts as "prevented", never more than 80 percent.
- **Visitors:** the workbook's own examples give the same numbers in the game. The span within a party holds for all levels. Somebody always comes. The same visit always gives the same party.
- **Reports:** only what a party reached, nothing after a total loss, half for changed things, forgotten when gone. A defeated monster is raised while the party is still inside: the party tells the level it met. A thing sold or stored in the meantime is not told. A move within the floor changes nothing, a move to the other floor does. The panel and the choice never use anything that nobody told.
- **One danger, one reward:** every rule of section 3 with several things of different certainty, a warning beside them, and two open floors.
- **Missing:** the example of section 3 with four parties on one floor. Also two parties inside at the same time that end in both orders, and nothing while a party is inside or the game is closed.
- **Elites:** save and reopen in the middle of a fight with a healthy elite.
- **Save:** save and reopen at every point above, every refusal in the table, a dungeon of format 4 is offered a new one, the largest possible dungeon fits.
- **On the way there:** a real dungeon that starts unknown must reach visitors of level 6, 11 and 20 by normal play, as the approved text demands.
- New tests go into the group lists. The existing check finds any that are missing. Only affected tests are repeated. The full set, in both modes and with the long plays, runs once at the end for the review.

## 7. Order and time

| Part | Content | Preview | My time | Tests on the PC |
| --- | --- | --- | --- | --- |
| 1 | Level limits, "+5" and "+10", Crossbowman and Boneguard with their abilities and pictures. No new entry in the save | **3a** | about 2 hours | about 20 minutes |
| 2 | Save format 5 with visitor levels, reports, missing parties, elites, and the lines in the panel | **3b** | about 3 hours | about 90 minutes |
| 3 | Recovery research, measurement of fights at levels 5, 10 and 20 | with 3b or a small 3c | about 1 hour | about 20 minutes |
| 4 | Everything together in both modes, long plays, packet for the review | | about 1 hour | about 5 hours, much of it when the PC is unused |

The times come from the parts of step 2. In preview 3a all level limits and both classes are already researched. Preview 3b gets a test button that sets what is told about the dungeon, so that strong visitors and an elite can be seen at once. Neither exists in a release build.

Part 1 does not change the save format. Part 2 follows without another check of the design.

## 8. The independent check

It covered the save format, and in section 3 when reports change and when a party counts as missing. It is finished. The rest is covered by the full review of pull request B.

## 9. What the owner decided on 2026-12-29

All four recommendations are approved, as starting values that can change after a trial:

1. **What reports do:** W1 to W6.
2. **Elites:** W7 and W8.
3. **Shield Brace lasts three more rounds:** W9. This is a decision of its own. The decision about lasting help from the same day was only about the Shaman.
4. **Return fee of the own part, 6 and 7 mana:** W10.

The owner also accepts the three differences from Workshop 5 in section 10, for now.

## 10. Approved texts that differ, and which one counts

| Texts | What counts |
| --- | --- |
| Workshop 5: rebuilding must not secretly reset what is known outside. Owner, 2026-12-28: what really changed becomes less certain | The newer decision. A changed thing counts half, and nobody learns what changed |
| The plan: how often an elite comes is not approved anywhere. Spec 04: 1 percent of the parties, more in better rated dungeons without weak monsters, even whole parties of elites. DL-GAME-037 and AP1.01: no elite rule is chosen, boss-like elites come later | The newer texts, so this is open. The 1 percent of the old text is the start of W7 |
| Workbook M: at most 65 percent protection and at least 1 damage. DL-GAME-040: at most 80 percent, and zero is possible | DL-GAME-040, as in the game |
| The combat workbook has fixed tables for who visits. The recruitment workbook calculates it | The recruitment workbook (DL-GAME-037) |
| Workbook M: Shield Brace lasts 1 round. Owner, 2026-12-29: three more rounds (W9) | The newer decision |

**Differences from Workshop 5** ([Guild, knowledge and natural admission](decisions/workshops-1-10-spatial-and-ecology.md#guild-knowledge-and-natural-admission)). The owner accepts all three for now:

| Workshop 5 | This design |
| --- | --- |
| Certainty fades with time | Reports do not grow old. Only what changed counts half |
| Without later visitors, a party is missing after an expected return time | There is no such time. Without a later party nobody becomes missing |
| Only what a survivor saw or was told is known, and only what was observed again is corrected | A survivor also tells what only dead members saw. A thing that is gone is forgotten after the next survivor of its floor, even if nobody checked its place |

## 11. Where the eight points of the check stand

| Point | Where |
| --- | --- |
| 1. When the warning ends | 3, 6 |
| 2. A report uses what the party met | 3, 6 |
| 3. Only another floor counts as a change, stored is like sold | 3, 6 |
| 4. One danger, one reward, one certainty, and two open floors | 3, 6 |
| 5. Limits of the save document | 4 |
| 6. One entry for a loss that is not known yet | 4 |
| 7. Differences from Workshop 5 | 10 |
| 8. Elite status in a running fight, the check of the span | 3, 4, 6 |
