# PR 294, Review 7: milestone 3, steps 2 and 3 (classes, levels, visitors, recovery)

Date: 2026-12-30. Independent and read only. I did not write or supervise this code. This chat also made the two design checks of this PR. I changed nothing in the code, on GitHub or on the PC.

## 1. Result

**May PR #294 be marked ready and merged? Yes, after Claude Code has explained one failed measuring run (F2).** I found no fault that a player would run into in normal play, and nothing that would be hard to correct later. No code change and no new test run is needed.

| No. | Finding | Seriousness | Before the merge? |
| --- | --- | --- | --- |
| **F1** | If the second floor is closed while a party is on it, and that party returns, everything told about that floor is forgotten, although its monsters still stand there | Low. Only previews have a second floor today | No. When Architecture opens the second floor |
| **F2** | A measuring run on 2026-12-29 at 11:39 PM was refused with "the save is invalid". The packet does not mention it. Everything I can see points to a dungeon that the measurement itself put together wrongly, not to the game | Low, missing explanation. If the cause were the game, it would be serious, and I cannot prove the cause myself | **Yes. One sentence, no code** |
| **F3** | Fights with a Shaman or a Boneguard were reopened after every round only in tests of the fight itself, not through a complete saved dungeon. Archer, Crossbowman and elite were tested completely | Low, missing proof. I found no fault behind it | No. One test in step 4 |
| **F4** | The speed of the game was last measured with preview 2a, before levels, visitors and reports | Low, missing proof | No. With the next preview |

## 2. What was reviewed, and how

| Item | Value |
| --- | --- |
| Code reviewed | `40b6c7a4`. The branch head is `beafa324`, and after `40b6c7a4` only documents changed |
| Base | `main` is still `0e772ef9`. The branch stands directly on it, so there is no conflict |
| Read | The packet, both designs, the differences in rules, fight, visitors, reports, saving, buying, research and recovery, the panels and map drawing, the data files, the preview tools and the changed tests |
| Results | I recounted the result files of all final runs with my own script |
| Same code? | I compared the recorded fingerprints of all 684 code and data files of the game folder with GitHub, for three runs. **All are identical** to `38e11277`, `aae0dbd8` and `40b6c7a4`. The game code is the same in all three. The other final test runs carry the same overall fingerprints |
| Model | Claude Opus 5.6 (`claude-opus-5-6`), as recommended. **No effort level with a name is shown to me, so I cannot confirm High.** No fallback and no substitution that I know of |
| Task class | High-Risk, because the save format changes |

**What I could not do:** start Unity, open the PR page on GitHub, or search the finished release program, because it is not in the evidence folder.

## 3. The twelve questions

| Question | Answer |
| --- | --- |
| 1. Is the save safe? | **Yes, once F2 is explained.** F3 can wait |
| 2. Is an older dungeon treated rightly? | **Yes** |
| 3. Is a fight the same after reopening? | **Yes, with a correction that can wait** (F3) |
| 4. Are prices and refunds right? | **Yes** |
| 5. Do changes refuse at the right moment? | **Yes** |
| 6. Do visitors follow the approved text and W1 to W8? | **Yes, with a correction that can wait** (F1) |
| 7. Do the abilities do what the designs say? | **Yes** |
| 8. Is the recovery research right? | **Yes** |
| 9. Are the preview tools missing from a release? | **Yes** |
| 10. Tests and the reset of the test runner | **Yes. No changed test lost its meaning, and the reset is sound** |
| 11. Were the points of both design checks built? | **Yes, all eighteen** |
| 12. Ready and merge? | **Yes, after F2** |

### Question 1: the save

- I compared each new entry in both directions: what the game can write, and what it accepts when reading. This covers classes, payments, help, waiting marks, counts, latest visits, reports, missing parties, levels and elites. I found no healthy state that would be refused.
- Impossible entries are refused: a class that was not paid, an advanced class without the one before it, more hits than needed, a visit that has not begun, levels too far apart, two elites, a loss that should already be known.
- A lost party that nobody knows yet cannot block a save. I followed parties ending in both orders.
- The limits rose where the calculation needs it. The largest possible save is at 90.5 percent of its limit. That is enough now, but the next format change has little room.
- **F2 in detail:** run `1229-233940-p3-levels-2` failed eight times at the first save after the measurement had put monsters into the dungeon by hand. The game code was the same in the later runs. Only the measuring file changed, and then all five cases passed with levels 1 to 20. When a class is bought normally, the game writes the payments in the right order. The measuring file is not in the evidence folder, so I cannot name the exact cause.

### Question 2: older dungeons

Real dungeons of formats 3 and 4 were tested. They are recognised, kept byte for byte, and a new one is offered. With damage at many places in the document and its receipt, none was mistaken for a healthy old one. A newer, unknown format is left alone.

### Question 3: reopening a fight

Everything that lasts longer than a round is saved: help, shield, the mark "used in this fight", class, level and elite. What is over is removed when a round closes. Help stays when only its giver has fallen. The tests compare a fight that is reopened after every round with one that never stops.

### Question 4: prices and refunds

- Class prices, return fees, both parts of Crossbowman (12 and 24) and Boneguard (15 and 25), and the level prices match the approved sources.
- Several levels at once cost the same as one by one. 80 percent of levels and classes comes back. The return fee does not come back, as designed.
- Buying works on a copy. If the save fails, the player keeps the old dungeon and the mana.
- Switching to and fro is never cheaper than healing. A living monster keeps at least 1 health.

### Question 5: refusing

The game checks this itself, not only the panel. The check covers the party's whole floor and the floors ahead. A party on its way out blocks nothing. The panel gives the reason and updates when a party comes or leaves.

### Question 6: visitors

- The formula and all values are those of the workbook and W1 to W8. In an earlier check I rebuilt the formula on my own and got nearly the same visitor levels as the 20 measured visits.
- Only what a returning party reached is told, with the level it met. The order "old warning ends, then the loss becomes known" is right.
- **Somebody always comes.** No danger can sound higher than level 20.
- **F1 in detail:** the game counts only things on open floors as "still there". So a party that returns from a floor closed in the meantime tells nothing about it and erases what was known. The approved text says that rebuilding must not erase the reputation. Correct it together with the saved depth of a party, which is already planned for Architecture.

### Question 7: abilities

- The Shaman helps each friend once, then attacks, and helps again when the help has worn off.
- Precision Shot is used on the first shot in which it takes more health, once in a fight.
- Shield Brace comes at half health or less, only when it would save something. It lasts for the rest of the round and three more.
- "Prevented" counts only health that would really have been lost. The 30 hits count only hits that took health, also after the Archer was sold. The 80 damage counts only what the Warrior survived.

### Question 8: recovery

First come monsters that must be healed, then traps, then those that stood up again, then the survivors. The last two use only mana that is not held back. The discounts apply to healing, standing up and trap repair. Costs and times match the approved list.

### Question 9: preview tools

The buttons, the actions behind them and the finished research are compiled only for the Editor and for previews. The release build of `40b6c7a4` compiled successfully. The settings file and the button texts are in the release, but nothing there reads them. For the finished program itself I rely on the source code and the build log.

### Question 10: tests

| Mode | Known to Unity | Passed | Skipped as planned | Left out on purpose |
| --- | --- | --- | --- | --- |
| Edit mode | 2,326 | 2,325 | 1 | 0 |
| Play mode | 3,366 | 3,361 | 2 | 3 long plays, which ran in edit mode |

- Four results failed at first and passed when repeated: one changed save text, one list of preview research in both modes, and one screen test that did not wait long enough. I read these corrections. Only tests changed, no game code.
- The longer wait still demands that the hint appears.
- The new save text is expected, because visitors now have different levels.
- The reset is an improvement. Before it, a test could begin in the middle and "pass" without testing anything. Now each test must reach its end. It uses an inner part of Unity, so after a Unity update it may stop with a clear error.
- The locked file test that failed once has passed in every later full run that I looked at. Its cause stays unproven, and it does not block.

**I accept these runs together as the combined regression assessment for `40b6c7a4`.** This is separate from your play test and from your decision to merge.

### Question 11: the design checks

I looked for all ten points of step 2 and all eight points of step 3 in the code, not only in the text. All are there. The optional point is built too: a party's copy of the monsters holds no latest visit.

### Balance and dead ends

I left balance out. No value differs from its approved source, and I found no dead end. Mana keeps coming in at zero, and visitors always come.

## 4. Message for Claude Code

```
Review 7 of PR #294 is finished: yes, ready and merge, after point 1. No code change and no new test run is needed.

Before the merge, documents only:
1. F2: why did 1229-233940-p3-levels-2 fail with fine.root.occupied_invalid at the first Spend after the monsters were put in by hand? Tell me the exact cause and add one sentence to the packet. If the cause was not the hand-made dungeon, or you cannot say it for certain, stop and tell me.
2. Record the result of Review 7 for 40b6c7a4, with F1, F3 and F4 as open points.

Later, not in this PR:
3. F1, with Architecture: ThingsNow holds only open floors. A party that returns from a floor closed in the meantime erases the reports of that floor. Things that still stand on a closed floor must stay known. Add a test.
4. F3, in step 4: one test that saves and reopens a complete dungeon in every round of a fight with a Shaman and a Boneguard, compared with a twin that never stops.
5. F4, with the next preview: run the speed check once when the PC is free.

Do not mark ready and do not merge. I do that.
```

## 5. What happens next

1. Give Claude Code the message above.
2. When it reports that the cause of F2 was the hand-made dungeon, mark the PR ready and merge it. Your trial of preview 3b on 2026-12-30 is recorded.
3. After the merge, build the real game again and open it once. The release build was compiled but never started.
4. Then step 4 can begin.
