# Review 8: milestone 3, step 4 (stronger forms and two bosses)

**Result: yes, at `9c85fe1f`.** The owner merged PR #295 on 2026-12-31 as `929d3ca8`. F3 and F4 of Review 7 are closed. The [open points](../milestone-3-monsterology-plan-2026-12-28.md#the-open-points-of-review-8) stand in the plan. The text below is the packet as the reviewer got it, except for the paragraph marked R1.

For one independent reviewer. This is the third and last pull request of milestone 3. The review decides whether the owner may mark it ready and merge it.

**Before you start, please confirm that you run at High effort, and say where you read it.** The class of work is High-Risk, because the save format changes.

## The questions

1. **Is the save safe?** Record version 6 adds the first attacker of each visitor, one mark that a fight has counted, and fear on a visitor. Can a healthy dungeon write something that it refuses to read? Can a damaged or impossible entry be read? Do the limits hold for the largest dungeon?
2. **Is an older dungeon treated rightly?** Formats 3, 4 and 5 must be recognised, kept byte for byte, and a new dungeon offered.
3. **Is a fight the same after closing and reopening?** With both bosses, after every round, and with a trap that fells an afraid visitor.
4. **Are prices and refunds right?** Growing into a form, hiring in a form, skipped steps, forms with classes, 80 percent back when selling.
5. **Do Rallying Order and Dread Presence do what the design says?** When they are used and when not (X2, X3), whom they reach (X4), how long they last, their waiting time, their mana (X5).
6. **Is the extra damage shared rightly** when Shaman and Warlord help the same hit (X9)? The sum must be the damage that was really added.
7. **Do both deeds count exactly once?** Shared fights (X7, D184, D201) and the damage that a badly hurt Sentinel or Reaper prevents (D185). Damage that fear prevents must not count for the 50.
8. **Did the late change of the boss rule leave anything behind?** Until commit `69ccff92` a boss could stand only in a Large Chamber. Now it stands in every room. See "The late change".
9. **Research:** "any two of", one of the classes for a boss, and what the list says is still missing.
10. **Tests.** Did a changed test lose its meaning? See "Tests that were changed".
11. **Are the points of the design check built?** Five points, in section 10 of the design. Point 1 was partly dropped by the owner.
12. **May it be marked ready and merged?**

Please answer each question with yes, yes with corrections (list them, and say if each must be done before the merge), or no (with the reason).

**Not a question of this review: balance.** The owner decided on 2026-12-30 that balance is its own milestone after everything is built. Please report a value only if it differs from its approved source, or if it leads to a dead end in which a player cannot continue at all.

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/monster-forms-and-bosses`, [#295](https://github.com/gdg3417/Dungeon-Lord/pull/295) |
| Start | `d098aa6e957c08f4c3a2cee1e1e495217dedfbe3` (merge of PR #294) |
| Code to review | `5fc302a8` with the documents that follow it. The rules were last changed in `69ccff92`. `5fc302a8` changes one mark on the screen and one test |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: High-Risk |
| Approved basis | [Plan](../milestone-3-monsterology-plan-2026-12-28.md), [design of step 4](../step-4-forms-and-bosses-design-2026-12-30.md), [decision log](../decisions/gameplay-decision-log.md#2026-12-30-decisions-on-the-design-of-step-4) |
| Save format | `FineRecordKind.Version` from 5 to 6. No upgrade of older dungeons, by decision of the owner |
| Evidence | Outside the repository, in `PR-forms-and-bosses` of the author's evidence folder. Every run folder has `inputs.json` (commit, changed files, fingerprint), and test runs also `results.xml` |

## The commits

| Commit | What | Read |
| --- | --- | --- |
| `bed7de5b` | F3 of Review 7, a test only | The test |
| `59e53a16` | Eight forms and classes, hiring in a form, "any two of" in research | **All code** |
| `2eaed74e` | Both bosses, **save format 6** | **All code** |
| `6d89ce41`, `16202d17` | Boss pictures, corrected and new tests | The tests |
| `7817f2bc` | Five corrected tests | The tests |
| `69ccff92` | Bosses in every room | **All code** |
| `5fc302a8` | The mark of a selected item | `ProductionDungeonController.cs`, four lines |

The other commits change documents only. 60 text files changed, without documents, pictures and `.meta` files: 2,166 lines more and 249 less.

## Reading order

Paths are below `Assets/_Project/Scripts/Gameplay` unless another folder is named.

| Part | Files | What to look for |
| --- | --- | --- |
| All values | `Resources/monster_progression.json` (format 8), `Resources/research_projects.json`, `MonsterProgressionRules.cs` | The approved sources stand in sections 2 and 3 of the design |
| The fight | `RunSimulation/FineActualCombat.cs`, `ActualLevelCombatRules.cs` | `RoomToReach`: when a boss uses its ability. `Strike`: who gets which part of the extra damage. `EndWhatIsOver`: what ends with a round, a fall and a fight |
| Saving and reading | `FineActualCombat.RestoreRoot`, `FineDetachedForeground.OccupiedRoot.cs`, `MonsterContinuity.cs` | Every refusal of section 4 of the design |
| Forms and payments | `MonsterProgressionRules.cs` (`Way`, `CanBecome`, `ValidPayments`, `UnpaidParts`), `MonsterDraft.cs`, `FineNativeRoomContent.cs` | A form belongs to one way. Two sibling forms on one monster are refused |
| Research | `ResearchProjectCatalog.cs` | `anyOfProjectIds` with `anyOfCount` |
| Danger for visitors | `RunSimulation/VisitorRules.cs`, `DungeonReports.cs` | Forms count 2 levels more, bosses 4, at most 20 (X6) |
| Screen | `Scripts/UI/ProductionDungeonNative.cs`, `ProductionDungeonNativeFloors.cs`, `DungeonFloorWorldLive.cs` | Hiring in a form, the parts of a price, red rings for fear and purple rings for help |

## The late change

The owner tried preview 4b on 2026-12-30: "This all worked for the test I did, however bosses shouldn't be only confined to large chambers". "Large Chamber only" was a proposal in the balance workbook. D34 and D176 allow bosses in every suitable room. The owner then decided to allow every room.

- **Removed:** the rule in `MonsterDraft.cs`, the check of the save in `MonsterContinuity.cs`, both reasons with their texts, and the greyed out buttons. In the data `OnlyRoom` became `Boss`, a yes or no. It only says that this form looks 4 levels more dangerous.
- **Kept on purpose:** `FineDetachedForeground.OccupiedRoot.cs` still checks the monsters of a party inside against the rooms as that party found them. The check was added in `2eaed74e` for the old rule. It is also right without it, because it refuses a damaged entry.
- **The format stays 6.** No entry was added or removed. But the game data changed, so a dungeon of preview 4b does not open in 4c. The game keeps it whole and offers a new one, as with every change of the data. The author found this when the picture check of 4c refused the dungeon of 4b, and prepared a new one.

## The largest possible save

Counted by `FineRootLimitDerivationTests` with the real writers:

| Part | Worst case | Limit | Used |
| --- | --- | --- | --- |
| Dungeon record | 229,581 | 475,136 | 48.3% |
| Monster record, with the reports | 172,386 | 360,448 | 47.8% |
| One party inside | 276,859 | 557,056 | 49.7% |
| Document: bytes, values, list entries | 774,287 / 32,185 / 15,635 | 1,572,864 / 65,536 / 32,768 | 49.2 / 49.1 / 47.7% |
| Visit results (nothing added) | 40,586 | 81,920 | 49.5% |
| **Whole save** | **6,173,430** | 6,815,744 | **90.6%** (before: 90.5%) |

A party grows by 1,200 bytes for the new entries, and by 1,080 bytes that the test had counted too few since step 3.

## Tests

**The final runs.**

| Run | Commit | What | Passed | Skipped | Failed |
| --- | --- | --- | --- | --- | --- |
| `1230-234737-P-rest-4c-2` | `5fc302a8` | Everything in no other group, PlayMode | 3,036 | 2 | 0 |
| `1230-235343-E-rest-4c-2` | `5fc302a8` | The same, EditMode | 2,062 | 1 | 0 |
| `1230-233025-E-screens-4c-2` | `5fc302a8` | The whole game with its screen, EditMode | 58 | 0 | 0 |
| `1230-174149-P-native-1-4c` | `f37bd39a` | Native group 1, PlayMode | 38 | 0 | 0 |
| `1230-175513-P-native-2-4c` | `f37bd39a` | Native group 2, PlayMode | 20 | 0 | 0 |
| `1230-181107-P-native-3-4c` | `f37bd39a` | Native group 3, PlayMode | 44 | 0 | 0 |
| `1230-182537-P-native-4-4c` | `f37bd39a` | Native group 4, PlayMode | 59 | 0 | 0 |
| `1230-184024-P-native-5-4c` | `f37bd39a` | Native group 5, PlayMode | 187 | 0 | 0 |
| `1230-185516-E-native-1-4c` | `f37bd39a` | Native group 1, EditMode | 22 | 0 | 0 |
| `1230-194236-E-native-2-4c` | `f37bd39a` | Native group 2, EditMode | 31 | 0 | 0 |
| `1230-195718-E-native-3-4c` | `f37bd39a` | Native group 3, EditMode | 22 | 0 | 0 |
| `1230-201222-E-native-4-4c` | `f37bd39a` | Native group 4, EditMode | 28 | 0 | 0 |
| `1230-202648-E-native-5-4c` | `f37bd39a` | Native group 5, EditMode | 119 | 0 | 0 |
| `1230-223842-E-realtime-4c` | `f37bd39a` | Real clock, EditMode | 40 | 0 | 0 |
| `1230-224500-P-realtime-4c` | `f37bd39a` | Real clock, PlayMode | 40 | 0 | 0 |
| `1230-225124-E-fifteen-4c` | `f37bd39a` | 15 minutes of play, EditMode | 1 | 0 | 0 |
| `1230-230647-E-long-4c` | `f37bd39a` | Two long plays, EditMode | 2 | 0 | 0 |

All 17 groups together: **5,809 passed, 3 skipped as planned, 0 failed.** All 17 ran on `f37bd39a` first. There one screen test failed and led to `5fc302a8`, see below. After that the three groups that can reach the changed line ran again. The other 14 were not repeated, because none of them runs the controller of the screen with a dungeon.

**Nothing is missing.** Unity itself lists 2,386 tests in EditMode and 3,429 in PlayMode (`1231-000041-inventory-final`), 5,815 together. 5,809 passed. Three are skipped as planned: two that must not run on Windows and one that needs a Windows program of its own. Three long plays run only in EditMode. The tool also names six cases as "has not run", as in Review 7. They ran. Unity numbers cases with equal text in its list ("GeneratedTestCase2"), but not in its results.

**Two runs without a result (R1 of Review 8).** `1230-170423-E-rest-4c` was stopped by the author because the owner asked for a pause to install Git, and `1230-193657-E-screens-4c` stopped itself because somebody used the PC again. Both groups ran again from the start and are in the table above.

**Earlier wide runs**

| State | What | Result |
| --- | --- | --- |
| Part 1, `0987f428` (`1230-113038` to `1230-132026`) | Rest and native groups 1 to 4 in PlayMode, all groups with a real clock or a screen | 3,311 passed, 2 skipped, 0 failed. The other nine groups did not run on this state |
| Part 2 before the late change, `032cf7af` (`1230-142211` to `1230-163030`) | 12 of 17 groups | 5,582 passed, 3 skipped, 5 failed, see below. Stopped, because the late change made the rest useless |

**Failed first, and why**

| Run | What | Cause | Now |
| --- | --- | --- | --- |
| `1230-142211-E-screens-4b` | `MonsterTakesAClassInItsPanelAndLooksLikeIt`, `ClassWithoutItsResearchSaysWhatIsMissing`, `FormsAreHiredAndGrownIntoWithTheirOwnPictures(False)` | The lists of the panel now hold the two bosses as well. The tests did not expect them | Corrected in `7817f2bc` |
| `1230-152715-E-rest-4b` | `EverySymbolAndPictureIsItsOwnAfterZoomingInBothDirections` | It puts all pictures in one row and photographs it. With two more pictures the photograph was 16,512 points wide, and a texture may have 16,384. Only the test takes such a photograph | Two rows |
| `1230-144449-P-realtime-4b` | `H1FineManyQuickPausesCreditTheSameAsOneAbsence` | One of 60 absences was not credited, for the first time in 18 runs. **The game is not changed by this pull request here.** The test moves the clock by 7 seconds within microseconds. The save of the pause before can end the next pause too, and then the dungeon thread never sees it. In play somebody is gone for longer than one look of that thread, which comes at least every 20 milliseconds, and what is shorter counts as play | The test waits until the thread has looked twice |
| `1230-222206-E-screens-4c` | `MonsterTakesAClassInItsPanelAndLooksLikeIt` | **A small, old fault of the game**, not of this pull request. When the floor is drawn again while an item is selected, the mark became the coarse frame of the whole tile, which lay over the picture. It happens when somebody taps an item just after a change was saved, so the test failed only sometimes | Corrected in `5fc302a8`. The test now causes this moment each time. Without the correction it fails (`1230-232653-mark-without-fix`), with it it passes (`1230-232722-mark-with-fix`) |
| `1230-133604-bosses-fight-1`, `1230-133959` to `1230-134215` (dungeon) | New boss tests | Faults of their set-up while they were written: visitors who give up, a room without a way to its door | Passed since `6d89ce41` |

## Tests that were changed

| Test | Change | Reason |
| --- | --- | --- |
| `ActualLevelArithmeticTests`, `ActualLevelCombatTests`, `MonsterProgressionRulesTests`, `MonsterClassChangeTests` | "bugbear" as an example of a monster that does not exist became "nobody" | The Bugbear exists now |
| `MonsterClassSaveTests` | A form may be taller than its kind | Their bodies are 24 instead of the height of the kind. Size and speed stay |
| `FineActualCombatTests.Once`, `FineActualCombatTests` | The bytes of a fight contain the two new entries | Save format 6 |
| `FineRootLimitDerivationTests` | Counts the new entries, more names, and which forms one monster can pay for | Section 4 of the design |
| `H1F4RecoveryIntegrationTests` | The expected text of a research project has two more fields | "Any two of" |
| The five of `7817f2bc` | See the table above | |
| `H1F4RecoveryIntegrationTests.Bosses.cs` | Refusals outside a Large Chamber became tests that every room, storage and moving work | The late change |

## Previews

| Preview | State | Result |
| --- | --- | --- |
| 4a, part 1 | `0987f428` | Not tried by the owner, on purpose. 440 pictures compared, none wrong. The speed check F4 met all ten limits |
| 4b, both parts | `6d89ce41` | Tried by the owner, see above. 298 pictures compared, none wrong |
| 4c, with the late change | `5fc302a8` | Not tried by the owner, who was told that no test is needed. 297 pictures compared, none wrong |

The trials do not replace this review.

## Known and accepted

- **Rallying Order at a door.** The Warlord gives the order only when another Goblinoid would do more damage with its next hit (X2). In a fight at a door, a melee monster behind him reaches nobody, so there is no order. That follows the approved rule, and it is a question for the balance milestone.
- **F1 of Review 7** stays open until the second floor opens (Architecture).
