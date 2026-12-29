# Step 3: higher levels, two advanced classes and stronger visitors, the design

**State on 2026-12-29: written, waiting for the owner's decisions (section 9) and for the check of the save format (section 4).** Nothing of it is built.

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
- A party that never returns makes the dungeon look dangerous. Nobody learns why.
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

### Not approved anywhere: proposals for the owner

| | Value | Proposal | Why |
| --- | --- | --- | --- |
| W1 | How dangerous a floor sounds | The level of the strongest monster that was reported, plus 1 for each reported trap up to 3. At most 20. An advanced class counts 2 levels more | Uses only what the plan names |
| W2 | How rich a floor sounds | The sum of the loot values that the data already has (3, 4 or 6 for each loot node). At most 20 | No new table |
| W3 | How sure a report is | 75 percent the first time, then 87.5 and 100 percent when later parties confirm it | The numbers the game already uses for what parties learn |
| W4 | What changed | Counts half until a party tells it again | "Less certain", but not erased |
| W5 | How far word travels | Reports / (reports + 10): half after 10 reports, 80 percent after 40 | Grows quickly at first |
| W6 | A missing party | Sounds as dangerous as its highest level plus 3, with 55 percent certainty | 55 percent is the example of the workbook |
| W7 | How often an elite comes | 1 percent of the parties in an unknown dungeon, up to 10 percent in a famous one, one elite at most in a party | 1 percent is in an old text (section 10). About one party comes each minute, so 1 percent alone would hardly ever be seen |
| W8 | How strong an elite is | 25 percent more health and 25 percent more power | The same strength as the Shaman's help, visible but not a boss |
| W9 | How long Shield Brace lasts | The rest of the round plus **3** more rounds | Workbook M says 1. The owner decided on 2026-12-29 that help lasts several rounds |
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
- **Whether a level 10 dungeon wins against such visitors is not known yet.** I will measure it with preview 3b and report it. Nothing is tuned without the owner.

## 3. How it works

**Who comes.** When a party arrives, the game looks at the reports as they stand at that moment. For each level from 1 to 20 it calculates how likely that level is, and picks one. One member gets exactly this level. The others get levels close to it, inside the allowed span. The choice uses the fixed number of the visit, as party size and classes do today. So it does not touch the random numbers of the fight, and the same dungeon always gives the same visitors.

There is always somebody who comes, because the danger never sounds higher than level 20. A test proves it for every possible report.

**What a survivor tells.** Everything the party reached, whether it cleared the floor or fled: which monster with its level and class, which trap, which loot node. Things that nobody reached stay unknown. If all died, nothing is told.

**What changes a report:**

1. A thing that is told again is more certain, with its present level and class.
2. A thing that was moved, changed or sold in the meantime counts half (W4). The game compares it with the dungeon when the next party is chosen. Nothing is stored for that.
3. A thing that no longer exists is forgotten after the next survivor of that floor.

**When a party counts as missing.** Not at once, because nobody outside knows it yet. It counts when a party that came later has left or was lost too. While a party is inside, or while the game is closed, nobody is missing. The next survivor ends the warning, because now somebody knows more. Several missing parties do not add up. The highest level counts.

**What stays as it is:** how many parties come and when, party size, classes, behavior, and how deep a party wants to go. The approved text chooses level and depth together. With one open floor there is only one depth, so both give the same result. When Architecture opens the second floor, the chosen depth must be saved with the party. That is not built now. The old knowledge record (`FloorKnowledgeRecord`) also stays. It only decides whether a party goes on to the next floor, and Architecture should replace it with these reports.

**Elites.** The level is chosen first, then whether one member is elite. The bonus applies to health and power, not to defense or speed. The data already says that the death of an elite adds 3 heat to the 1 of a normal death. It never counted, because there were no elites. It counts from now on.

**A living monster keeps at least 1 health** in a class change. Without this, a badly hurt Boneguard that becomes a Skeleton Archer would round to 0.

## 4. The save format

The version number goes from 4 to 5. Everything else stays.

| Entry | What | Why | Limit | Damaged or impossible |
| --- | --- | --- | --- | --- |
| **Members of each party inside** | Level, and whether elite, for each member | They now depend on reports that change later, so they cannot be calculated again | 5 members | Refused: a level outside 1 to 20, a span that is too wide, more than one elite, or a level that differs from the running fight |
| **Reports** | For each thing: its name, its floor, its class or kind, its level, and how often it was confirmed (1 to 3) | Decides who comes | As many as things fit into the dungeon | Refused: unknown kind, double entry, wrong order, level or count outside its limits |
| **Number of reports** | One number, stops at 1,000 | How far word travels | One | Refused if negative or too large |
| **Missing parties** | The highest level that is known to be missing, and for each lost party that is not known yet its visit number and highest level | The warning, and when it starts | One level, and one entry for each party that can be inside | Refused: a level outside 1 to 20, or a visit that does not exist |
| **Used once in a fight** | The mark -1 in the waiting time, as designed in step 2 (3.1) | Precision Shot and Shield Brace | No new entry | Refused for an ability that the data does not mark "once in a fight" |

"Refused" means the same as in step 2: the game does not guess, and offers the copy before.

- **Not in the copy that a party keeps:** the reports. A party does not need them after it has been chosen.
- **Nothing extra** for levels, the two classes, the payments and the shield. Step 2 already has a place for all of them.
- **An older dungeon** is recognised, kept, and a new one is offered. That exists since step 2.
- **Size.** At most 154 things, about 150 bytes each, so about 23,000 bytes more in the record of the dungeon. That record is at 48 percent of its limit now and would pass the half that my rule allows. So its limit rises a little. The whole save is at 90 percent of its limit, with about 690,000 bytes free. This is calculated by hand. The test that counts with the real writers decides, and I report the result before the preview.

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
- **Reports:** only what a party reached, nothing after a total loss, half for changed things, forgotten when gone. The panel and the choice never use anything that nobody told.
- **Missing:** not while inside, not after closing the game, only after a later party has ended, ended by the next survivor.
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

Part 1 does not change the save format, so it can start before the check. Part 2 waits for it.

## 8. The question for the independent check

Only the save format, as the plan says: section 4, and in section 3 when reports change and when a party counts as missing. The rest is covered by the full review of pull request B.

## 9. What the owner must decide

1. **The values W1 to W6 (what reports do).** Recommendation: yes, as starting values. They stand in data files and can change after the trial.
2. **Elites, W7 and W8:** 1 to 10 percent of the parties, 25 percent stronger. Recommendation: yes, as starting values.
3. **Shield Brace, W9:** 3 more rounds as with the Shaman, or 1 as in the workbook. Recommendation: 3, because it follows the owner's rule for lasting effects.
4. **Return fee, W10:** 6 and 7 mana for the own part, or 9 and 10 for both parts. Recommendation: the own part.

## 10. Approved texts that differ, and which one counts

| Texts | What counts |
| --- | --- |
| Workshop 5: rebuilding must not secretly reset what is known outside. Owner, 2026-12-28: what really changed becomes less certain | The newer decision. A changed thing counts half, and nobody learns what changed |
| The plan: how often an elite comes is not approved anywhere. Spec 04: 1 percent of the parties, more in better rated dungeons without weak monsters, even whole parties of elites. DL-GAME-037 and AP1.01: no elite rule is chosen, boss-like elites come later | The newer texts, so this is open. The 1 percent of the old text is the start of W7 |
| Workbook M: at most 65 percent protection and at least 1 damage. DL-GAME-040: at most 80 percent, and zero is possible | DL-GAME-040, as in the game |
| The combat workbook has fixed tables for who visits. The recruitment workbook calculates it | The recruitment workbook (DL-GAME-037) |
| Workbook M: Shield Brace lasts 1 round. Owner, 2026-12-29: buffs last several rounds | Open, decision 3 |
