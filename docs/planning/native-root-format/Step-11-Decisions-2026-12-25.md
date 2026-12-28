# Step 11: the decisions for the owner

**Decided on 2026-12-26** ([decision log](../decisions/gameplay-decision-log.md#2026-12-23-activation-pr-2), entry 14). The owner approved the new recommendations: 1 to 7 wait for the later milestones, 8 A, 9 A, 10 B, 11 B, 12 B, 13 A with a sight of 20 feet, 14 A, 15 B, 16 B, 300 mana for a new native dungeon, and a text that says why nobody comes. The rest of this file is the list as the owner saw it, with its numbers as the baseline for the later balance check.

## Correction of 2026-12-26: read this first

The owner asked whether later milestones change mana, so that tuning it now is pointless. The check says yes. The list below did not take these approved texts into account:

- **Balance waits.** The owner accepted the negative mana as temporary balance debt on 2026-11-30, to be measured again after Monsterology, Architecture and Core, and once more at MVP completion ([decision log](../decisions/gameplay-decision-log.md), "Trapcraft economy acceptance"). Before the full calibration, only corrections "needed for functional development" are made ([roadmap](../phase-8-dependency-roadmap.md#integrated-calibration-and-product-completion)).
- **Decision 2 B** contradicts the retained two stages of loot cooling (M6-FU0, kept on 2026-12-10).
- **Decision 4 B** contradicts DL-GAME-037: nobody is forced to come when nobody wants to.
- **Decisions 3, 5, 6 and 7** change rules that natural arrivals and adventurer knowledge will replace (DL-GAME-037 and 038).
- **Decision 11:** the text below says that nobody approved the reach. 20 feet is approved (combat lock, "ranged 4"), and new movement must not change it. 15 feet is the deviation.
- **Decision 12:** the workshop text of 2026-12-10 also keeps shots through allies. Another sentence of the same text wants free flight for projectiles.

**New recommendation:** decisions 1 to 7 are not built in this PR. The numbers below stay as the baseline for the later check. Decisions 11 and 12 become B, as in the current game.

**A player cannot get stuck for good in the tested cases** (temporary test, `step-11/ZZStuck.cs.txt` and `stuck.txt` in the evidence). With an empty mana store, moving the monsters to storage costs nothing, and mana comes back at about 180 in an hour. No visitors come in that time. A dungeon that nobody visited after five or six deaths, at a Heat of 29 or 49, had visitors again 60 to 90 seconds after its loot node was replaced by a Glittering Hoard for 25 mana.

**New question:** a new dungeon in the normal game starts with 40 mana. The approved successor design says 300, which only the preview uses today.

Date: 2026-12-25. Nothing of this is built. All options were tried with temporary code on test dungeons, and that code is removed again.

**How it was measured.** Every number comes from the real game code, without player actions, starting with 300 mana. "Today" is the current game. "New" is the new system with its real fights. Eleven test dungeons were played:

| Name here | What is in it |
| --- | --- |
| Harmless | One room, a Goblin, a Hidden Cache |
| Balanced | One room, a Goblin, a Skeleton, a Spike Trap, a normal loot node |
| Deadly | One room, two Skeletons of level 5, two Spike Traps, a Glittering Hoard |
| Traps | One room, a Goblin, two Spike Traps, a Hidden Cache |
| Few | Floor 1 as harmless. Floor 2: a Goblin and a Glittering Hoard |
| Some | Floor 1 as harmless. Floor 2: two Skeletons, a Spike Trap, a Glittering Hoard |
| Many | Floor 1 as harmless. Floor 2 with two rooms: four Skeletons, two Spike Traps, a Glittering Hoard |
| Strong | Floor 1 as harmless. Floor 2: one Skeleton of level 5 and a Glittering Hoard |
| No loot on floor 2 | Floor 1 as harmless. Floor 2: a Skeleton, no loot node |
| Side branch | As harmless, plus a side branch with a Glittering Hoard |
| Empty | Like balanced, but it starts with 1 mana |

## Overview: my recommendation for each decision

| | Decision | Today, in one line | Recommendation | Effort |
| --- | --- | --- | --- | --- |
| 1 | Mana | Runs out after 11 to 68 minutes and never recovers | **B.** Healing and trap repair at a quarter of the price | 1.5 to 2.5 h |
| 2 | Heat | Falls so easily that only a deadly dungeon notices it | **B.** Cooling as Spec 2 says, with slow decay | 2 to 3 h |
| 3 | How often visitors come | The same in every Heat tier after a good visit | **B.** 1.5 times the wait in Notice, 2.5 times in Concern | 1 to 1.5 h |
| 4 | A dungeon that nobody visits any more | Possible in both systems, for good | **B.** One party at least every 90 seconds, times the wait of decision 3 | 0.5 to 1 h |
| 5 | Second floor with many monsters | 58 to 89% of the parties stay away | **B.** Parties accept twice the danger | 0.5 h |
| 6 | Monster level as danger | Does not count | **B.** A quarter of the monster's danger for each extra level | 1 to 1.5 h |
| 7 | New side branch | 4 to 20% of the parties enter it | **B and D.** The loot can be seen from the fork, and the result says why a party passed by | 2.5 to 4 h |
| 8 | Loot without loot nodes | New: only loot nodes give loot | **A.** Keep the new rule | none |
| 9 | Trap damage (L8) | New: each trap counts for itself | **A.** Keep the new rule | none |
| 10 | Used traps (L9) | New: they still stop each adventurer for a second | **B.** No effect, as today | 0.5 h |
| 11 | Reach of mages and rangers (L10) | New: 15 feet, today 20 feet | **A.** Keep 15 feet | none |
| 12 | Allies who block shots (L11) | New: they can block a ranger | **A.** Keep it | none |
| 13 | Start values | 1 second, 1 second, 15 feet | **A.** Keep all three | none |
| 14 | D3, your current dungeon | Cannot be continued | **A.** New save file name, the old file stays | in step 13 |
| 15 | A4, a wrong PC clock | Can stop the counting of time away for a long time | **B.** Say until when | 0.5 to 1 h |
| 16 | L23, undo within 30 seconds after saving | Missing in the new system | **B.** Leave it out | none |

Decisions 1 to 7 influence each other. They were also measured together, see "The recommended set" at the end.

## 1. Mana

**What happens today.** In both systems a monster gets its health back for 1 mana for each point, and a used Spike Trap costs 4 mana. That is more than a visit earns.

| Dungeon | Today: empty after | New: empty after |
| --- | --- | --- |
| Harmless | 46 min | 31 to 32 min |
| Balanced | 14 to 18 min | 11 to 12 min |
| Deadly | 20 to 22 min | 47 to 68 min |
| Traps | 21 min | 17 min |
| Few | 21 min | 16 to 17 min |
| Some | 31 to 41 min | 20 to 33 min |
| Many | 41 to 60 min | 37 to 47 min |
| Strong | 20 to 21 min | 18 to 22 min |

**Can an empty dungeon recover?** No, in neither system. Every point of mana goes into healing at once. I saw no recovery in three hours of today's game and in four hours of the new system.

- **A. Leave it.** You would have to watch the mana all the time, and every pause empties the dungeon.
- **B. Healing and trap repair at a quarter of the price (recommended).** After 90 minutes the balanced dungeon has 350 mana, and the one with some monsters on floor 2 has 678. Only the prices for upkeep change. Building and upgrades keep their prices.
- **C. A third of the price.** Balanced ends at 47 mana after 90 minutes, so it loses mana slowly.
- **D. More income instead of lower prices.** Three times the passive mana, or three times the mana from fights, was not enough: the balanced dungeon was still empty.
- **E. B and also twice the mana from fights.** I measured this with trap repair still at the full price: after 90 minutes the balanced dungeon had 482 mana, and the one with some monsters on floor 2 had 942. With cheap trap repair too it would be more. This is the option if B feels too slow to you.

**What you would notice.** Monsters and traps are ready again for most visits. You can save mana for building. **Limit:** a dungeon with 1 mana recovers only slowly, to about 15 mana in 90 minutes. A visit goes on earning, but this stays the weakest point. Time away helps, because passive mana is then counted without visits.

**Affects:** 2, 3 and 5, because parties meet healthy monsters more often. The planned research for cheaper healing (5, 10 and 15%) stays useful.

## 2. Heat

**What happens today.** A death adds Heat, a party that survives completely and carries out loot lowers it. The loot counts twice. In the long play Heat stayed near 0 in every dungeon except the deadly one:

| Deadly dungeon | Average Heat | Highest | Time in Notice | Time in Concern |
| --- | --- | --- | --- | --- |
| Today, 3 hours | 2.1 | 27 | 9% | 2% |
| New, 4 hours | 45.7 | 49 (the maximum) | 4% | 93% |

So today even a deadly dungeon cools down again, because its monsters run out of health when the mana is gone. In the new system it stays at the top. The difference from Spec 2: a larger surviving party should cool less, the depth should count, and Heat should fall slowly by itself. That passive decay is not connected in either system.

- **A. Leave it.** Heat matters only for a deadly dungeon.
- **B. As Spec 2 says (recommended).** A smaller party that survives cools more, a deeper visit cools more, loot counts once, and Heat falls by 1 point in 4 minutes. With some monsters on floor 2 the average Heat is then about 10, and Notice is reached 59% of the time.
- **C. Only halve all cooling.** Simpler, but it does not follow Spec 2. A dungeon with many monsters reached Notice 18% of the time.

**What you would notice.** Heat moves up and down in a well defended dungeon, and not only in a deadly one. Loot that is carried out still cools, but only once. **Said plainly:** a deadly dungeon reaches Concern within about 5 minutes and stays there, with every option I tried. That changes only with raids and higher tiers, which are later work.

**Affects:** 1 (mana is 5% lower in Notice and 15% lower in Concern) and 3.

## 3. How often visitors come

**What happens today.** After a good visit the next party comes after 30 seconds, in every Heat tier. The tiers slow visitors down only after a failed visit. That gives about 118 visits in an hour for a harmless dungeon and 60 for a deadly one in the new system.

- **A. Leave it.**
- **B. 1.5 times the wait in Notice and 2.5 times in Concern, always (recommended).** The deadly dungeon gets about 25 visits in an hour.
- **C. Milder: 1.25 and 2 times.** The deadly dungeon gets 30 visits in an hour and earns a little more mana.

**What you would notice.** A dangerous dungeon has noticeably fewer visitors. This is the price of danger, until raids exist.

**Affects:** 1 (fewer visits give less mana) and 2 (without this, Heat has almost no effect).

## 4. A dungeon that nobody visits any more

**What happens today.** This is a new finding, and it is the same in both systems. After a visit with several deaths, a dungeon with little loot can become so unattractive that nobody comes. Heat does not fall by itself, so this never ends unless you change something. The screen only says "No arrival opportunity yet." One test dungeon stopped after 5 visits, with 29 Heat.

- **A. Leave it, and explain on the screen what to do.** 1 h.
- **B. At least one party every 90 seconds, times the wait of decision 3 (recommended).** 0.5 to 1 h.
- **C. Only the slow decay of Heat.** Not enough: the same dungeon then had 10 visits in an hour, with pauses of more than 10 minutes.

**What you would notice.** Somebody always comes, but rarely.

**Affects:** 2 and 5. If you choose B for decision 5, this one becomes important, because more parties die on floor 2.

## 5. Why visitors avoid a well defended second floor

**What happens today.** Before going down, a party compares its health with the known danger. A Goblin counts 2 and a Skeleton 3. At 9 the danger counts as the maximum, and then loot cannot make up for it.

| Parties that go down to floor 2, first hour | Today | New |
| --- | --- | --- |
| Few | 100% | 98 to 100% |
| Some | 56 to 79% | 67 to 87% |
| Many | 15 to 42% | 11 to 29% |

- **A. Leave it.** The better you defend floor 2, the emptier it is.
- **B. Parties accept twice the danger: 18 instead of 9 (recommended).** With some monsters 94% go down, with many monsters all of them at first. Many of these die, so this needs decisions 3 and 4 as a counterweight.
- **C. Loot makes parties braver.** With some monsters 78% go down. With many monsters the result was the same as with B.

**Note:** once the mana is gone and the monsters stay down, the parties go down more often again (66% with many monsters over two hours). That is not a success, the floor is just undefended then.

**What you would notice.** Your second floor gets fights. Parties still turn back when they are hurt.

**Affects:** 1, 2, 4 and 6.

## 6. Monster level as danger

**What happens today.** The level does not count. A Goblin of level 5 looks as harmless as a new one, but in the new system it is much more dangerous: on a strong second floor 0.08 to 0.19 adventurers die for each visit, and today almost none.

- **A. Leave it.** Upgrades are a hidden trap for visitors.
- **B. Each extra level adds a quarter of the monster's danger (recommended).** Measured alone, 80% instead of 97% of the parties went down to the strong floor. Together with the other recommendations it is 97%.
- **C. Each extra level adds half.** Not measured. More parties would stay away.

**What you would notice.** Upgrades scare weak and careful parties a little. Without decision 5, B would empty the second floor even more.

**Affects:** 5.

## 7. A new side branch

**What happens today.** You were right: loot that nobody has found yet does not count, in both systems. A party decides by known loot, danger and its own condition.

| Danger on the branch | Unknown branch | With a known Glittering Hoard | B: loot seen from the fork (Glittering Hoard) |
| --- | --- | --- | --- |
| 0 | 18% | 97% | 92% |
| 3 | 8% | 91% | 83% |
| 6 | 4% | 82% | 72% |

In your Preview 3 dungeon nobody had a record of the branch, so the first four parties passed it.

- **A. Leave it.** A new branch waits for the first curious party.
- **B. The loot can be seen from the fork (recommended).** With a Hidden Cache 63, 50 and 38% enter. So better loot attracts more visitors.
- **C. Parties are more curious about unknown branches.** 39 to 73% at medium danger, depending on the value. But it does not matter what you put into the branch.
- **D. The result of a visit says why a party passed by (recommended together with B).** For example "The branch looked too dangerous" or "Nobody knew what was in it".

**What you would notice.** A new branch with good loot is used at once, and otherwise you can read why not. B costs 1.5 to 2.5 h, D 1 to 1.5 h.

**Affects:** almost nothing else. Loot carried out lowers Heat a little.

## 8. Loot without loot nodes

**What happens today.** In the current game every cleared room gives a random find, also without a loot node. In the new system only loot nodes give loot. With a second floor without a loot node, a visit gives 8.5 instead of 10.5 to 10.9 loot value.

- **A. Keep the new rule (recommended).** Loot comes from what you place. This fits the approved plan that loot is a stock you pay for (DL-GAME-034, later milestone).
- **B. Bring the random find back.** 1 to 2 h, and it would be removed again with that plan.

**What you would notice.** A room without a loot node gives nothing.

**Affects:** 2 and 3, very little.

## 9. Trap damage (L8)

**What happens today.** In the current game a trap gets stronger with every monster and item the party has met in the room. In the new system each trap has its own fixed strength. A Spike Trap alone: 0.06 today, 0.16 new. After a Goblin and a Skeleton: 0.52 today, 0.16 new.

- **A. Keep the new rule (recommended).** A trap works the same wherever you put it. That is easier to understand.
- **B. The rule of the current game.** 1.5 to 2.5 h. Traps behind monsters are three times as strong, traps alone are weaker.
- **C. Keep the new rule with 1 more damage.** Balanced dungeon: 2.19 instead of 1.43 health lost for each visit, and deaths rise from 0.09 to 0.17.

**What you would notice with A.** Traps help, but they do not win a fight.

**Affects:** 1 and 2 a little.

## 10. Used traps (L9)

**What happens today.** A trap that has already gone off does nothing in the current game. In the new system it still stops every adventurer for one second.

- **A. Leave it.** Adventurers stop at a trap that does nothing.
- **B. No effect, as in the current game (recommended).** In the measurement deaths, mana and Heat stayed the same.

**What you would notice.** Adventurers walk past a used trap. **Affects:** nothing else.

## 11. Reach of mages and rangers (L10)

**What happens today.** 20 feet in the current game, 15 feet in the new system. The 15 feet are a test value that nobody approved.

- **A. Keep 15 feet (recommended).** It equals the distance at which they see, so nobody shoots at something unseen.
- **B. 20 feet, as today.** 0.5 h. In rooms of 20 feet the result was exactly the same. In larger rooms monsters would be hit earlier. I did not measure that.

**What you would notice.** In a normal room nothing. **Affects:** 13 (sight).

## 12. Allies who block shots (L11)

**What happens today.** In the current game a ranger shoots past other adventurers. In the new system an ally in the line can block the shot.

- **A. Keep it (recommended).** Position matters, and a narrow room helps you as the defender. A balanced dungeon has 0.09 deaths for each visit.
- **B. Allies never block.** 0.5 to 1 h. Deaths in the balanced dungeon fall to 0.02, the deadly dungeon stays the same. Two approved texts disagree here, so your word decides. The other text is then corrected.

**What you would notice with A.** Rangers sometimes wait or move. **Affects:** 1 and 2 a little.

## 13. Start values

| Value | Now | What other values did |
| --- | --- | --- |
| One round of a fight | 1 second | 2 seconds: deaths in the balanced dungeon 0.23 instead of 0.09, deadly the same. 3 seconds: 0.24 |
| Stop at a trap | 1 second | No stop: deaths in the balanced dungeon 0 instead of 0.09 |
| Sight | 15 feet | 20 feet: no difference. 10 feet: deaths 0.02 instead of 0.09, and fewer parties beaten in the deadly dungeon (41% instead of 61%) |

- **A. Keep all three (recommended).** The fights are quick to watch, and nothing in the numbers speaks against them.
- **B. A round of 2 seconds.** 0.5 h. Fights are easier to follow, and monsters are somewhat stronger.

You can still change them after your play test in step 12. They are plain numbers in a data file. **Affects:** 1 and 2 a little.

## 14. D3: your current dungeon at the switch-over

**What happens.** The new game cannot continue your current dungeon. In both options it says so clearly, and the old file is not changed.

- **A. The new game uses a new save file name (recommended).** The old file stays where it is, and you can start a new dungeon at once.
- **B. The same file name.** The game refuses the old file until you start a reset. The reset keeps a copy first.

**You should know:** I found a fault in the current game. After some visits it writes its history back with a slightly different last digit, and its own check then refuses to go on: no more visitors, with the message that the dungeon is blocked. The save file is not damaged. In the Unity Editor this happened in 11 of 20 test runs of one hour, after 5 to 46 minutes. In one longer run another error stopped the current game after 2 hours and 47 minutes. I did not find its exact cause. I did not test the Windows version. The new system does not have these faults: 24 runs of 4 hours went through without one. I recommend not repairing it, because the switch-over replaces that code.

**Effort:** part of step 13. **Affects:** nothing else.

## 15. A4: a wrong PC clock

**What happens today.** The saved time never goes back. If the PC clock is one year ahead during one save, time away does not count for a year after you correct the clock. The dungeon itself keeps working while you play. The message only says that the time could not be counted. The current game is stricter: it refuses such a clock.

- **A. Leave it.**
- **B. The message says until when time away does not count (recommended).** 0.5 to 1 h.
- **C. The game accepts the corrected clock.** 1.5 to 2.5 h. Then a player can gain time away again and again by moving the clock.

**What you would notice.** Only a clearer message in a rare case. **Affects:** nothing else.

## 16. L23: undo within 30 seconds after saving

**What happens today.** On the developer screen of the current game you can take back a saved room move or room exchange within 30 seconds and get the mana back. I wrote after step 9 that this works in the new system. That was wrong, it is missing. Undo while drafting does work.

- **A. Bring it back, on the developer screen only.** 2 to 4 h.
- **B. Leave it out (recommended).** Players never see that screen, and you can check everything before saving.

This changes your decision D4, so I need your word. **Affects:** nothing else.

## The recommended set

These changes were measured together: decision 1 B, 2 B, 3 B, 4 B, 5 B, 6 B, 7 B and 10 B. All other values stay. Eleven dungeons, three random seeds each, two hours of play, no player actions, start with 300 mana. "Now" is the new system without the changes over the same two hours.

| Dungeon | Mana after 2 hours, now | With the set | Visits in an hour, now | With the set | Deaths in an hour, now | With the set | Average Heat, now | With the set |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Harmless | 0 | 545 to 551 | 118 | 118 | 0 | 0 | 0 | 0 |
| Balanced | 0 | 343 to 356 | 118 | 110 | 0 | 8 | 0 | 0.4 |
| Deadly | 14 to 22 | 996 to 1000 | 61 | 25 | 163 | 71 | 45.9 | 46.9 |
| Traps | 0 (1 hour) | 274 to 287 | 117 | 118 | 0 | 0 | 0 | 0 |
| Few | 0 | 549 to 561 | 118 | 118 | 0 | 0 | 0 | 0 |
| Some | 0 | 750 to 804 | 108 | 48 | 4 | 26 | 0.1 | 17.4 |
| Many | 0 | 812 to 872 | 96 | 29 | 10 | 25 | 0.5 | 32.4 |
| Strong | 0 | 998 to 1000 | 111 | 75 | 8 | 41 | 0.2 | 5.5 |
| No loot on floor 2 | 0 (1 hour) | 565 to 578 | 114 | 117 | 0 | 0 | 0 | 0 |
| Side branch | 1 | 544 to 551 | 118 | 118 | 0 | 0 | 0 | 0 |
| Empty | 0 (1 hour) | 13 to 24 | 117 | 117 | 0 | 2 | 0 | 0.1 |

**What this shows**

- **Defending well pays off.** The well defended dungeons gain about 225 to 450 mana in an hour, a harmless dungeon about 125. Monsters are ready for almost every visit.
- **Danger has a price.** More deaths mean more Heat, and then fewer visitors, less loot and up to 15% less mana. With some monsters on floor 2, Notice is reached 58% of the time and Concern 21%. With many it is 20% and 72%.
- **Nothing gets stuck.** No dungeon ran out of mana. The longest time between the end of two visits was a little over 4 minutes.
- **Parties go down.** 93% with some monsters, 38% with many, 97% with a strong one. With many monsters more parties are beaten there (13% of all visits), so others stay careful.
- **Branches are used.** 99% of the parties entered the branch with the Glittering Hoard.

**What it does not solve**

- **A small defence earns less than a harmless dungeon.** The balanced dungeon gains only about 25 mana in an hour, the one with two traps loses about 10. The harmless one gains about 125. A room costs 100 to 200. Option E of decision 1 would help. I would decide that after your play test, because then you know how it feels.
- **The deadly dungeon still gets the most mana** and stays at the top of the Heat. Its price is only fewer visitors and very little loot. A real answer comes with raids and higher tiers.
- **Mana has a maximum of 1,000.** A strong or deadly dungeon reaches it in less than two hours.
- These numbers are for dungeons without player actions. Your own play will differ.

**Effort for the set:** about 8 to 13 hours with tests. That includes the reason why a party passed a branch (7 D), the clearer message about the clock (15 B), and measuring the same dungeons again with the finished code. The save format and the limits should not have to change. If I find during building that they do, I stop and ask you.

**If you want less:** with decision 1 alone, no tested dungeon with a start of 300 mana ran empty in 90 minutes. But then Heat stays near 0 in most dungeons, and a strong second floor stays empty.
