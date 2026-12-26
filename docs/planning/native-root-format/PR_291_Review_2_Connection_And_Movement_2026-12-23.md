# PR 291 Review 2: connection of the game, walking monsters, and the list of differences

2026-12-23. Independent review, read only. Nothing was changed, pushed or commented on.

## 1. Short summary

| Part | Verdict |
| --- | --- |
| A. Connection of the game (steps 3, 3b, 5) | **Approved with corrections** |
| B. Design for walking monsters | **Approved with corrections**, all of them in the design text before step 8 |
| C. List of differences | **Approved with corrections.** It is not complete: four losses are missing |

**Step 6 can start now.** No correction has to be made before it.

The most important points in plain words:

1. **A visit can hang forever, and then the floor is dead.** If you put two Hidden Caches in front of the exit, or two monsters into the doorway, the game accepts it. Visitors can then never get past. They stay inside forever, no new visitors come, and the game refuses every change on that floor because somebody is inside. I found this by reading the code. It has not been tried in the game yet. **Please avoid both layouts in Preview 1c.**
2. **The same happens in some corners.** If two loot nodes stand around a monster so that visitors can see it but no hand weapon reaches it, a party without a ranger or mage waits there forever. In the trial 5 of 24 parties had neither. The list says such a monster "may be passed". The code does not do that.
3. **Time away is counted correctly.** I found no order of pause, save, crash, Retry and clock change that counts it twice.
4. **The normal game cannot reach the native system**, and its shared code behaves as before.
5. **A monster that is hit by somebody it does not see does nothing** under the design as written. It stands still or even walks back to its post and dies. With today's numbers this cannot happen, but it can as soon as the shooting distance is raised, which is already an open question for step 11. A simple rule solves it without new save data (B2).
6. **High Heat no longer makes visitors fail.** Today a dungeon with high Heat and little mana can stop a party. In native play it cannot. The list calls this approved, but the named source does not say it. You must decide it.

**Limit of this review:** I read code, tests and raw results. I did not run Unity or the game. For blocked doors and corners I used a small model of the rules that I wrote for this review. It is not the game's code and does not replace a test in Unity.

## 2. What was reviewed

| Item | Value |
| --- | --- |
| Repository, branch, PR | `gdg3417/Dungeon-Lord`, `claude/phase8-native-activation-2`, draft #291 |
| Head | `8767a9100278d796484274cb9cb3e866e3ed4c48`, confirmed on GitHub |
| Code | `6b5951c8337ce5837bc11944f81c2969afefbb41`. The commit after it changes three documents only, confirmed by comparison |
| Base | `main` at `41d8568b5b08ef1679b32aac503d97be4a9eae1b`, confirmed |
| Raw results | `monster-trial` complete, and the result files of the relevant folders in `runs`, read only |
| Task class | Ambiguous or High-Risk (saves, time, movement) |
| Recommended model | Opus 5.6 High. Fallback: Fable 5.2 High |
| Effective model | Opus 5.6 (`claude-opus-5-6`), no substitution |
| Effective effort | **Not fully confirmed.** The session setting `CLAUDE_EFFORT` says `high`, which matches your selection. The session also shows me a number, 8, without a scale, as in Review 1. I cannot tell how the two belong together |

## 3. Part A: connection of the game

**Verdict: approved with corrections.**

### 3.1 The questions

| Question | Answer |
| --- | --- |
| Can a player lose progress? | Only what the approved rules allow: a few seconds after a crash |
| Can a player be locked out? | **Of a floor: yes (A1).** Of a save: only in a rare case (A3) |
| Can a player get something twice? | I found no way |
| Can the game freeze? | The screen waits at most 4 s when the window loses focus and about 12 s when quitting. A2 wastes processor power but freezes nothing. A visit can hang (A1) |
| Can the normal game reach the native system? | No |

### 3.2 Corrections

| No. | Correction | When |
| --- | --- | --- |
| A1 | Refuse placements that close the way, and end visits that cannot go on | Placement check: a small commit of its own at the start of step 6. The rest: step 7 |
| A2 | No busy loop after play has stopped | Step 6 |
| A3 | A save must still open when a game event fails | Step 6 |
| A4 | A PC clock that was far ahead: tell the player, and decide it | Before step 13 |
| A5 | Keep the file retry until the dungeon really starts | Step 6 |
| A6 | Three gaps in the tests | Step 6 |

**A1. Closed ways and visits without an end.**

- `FineNativeRoomContent.Validate` checks space, overlap, and that each loot node can be reached. It never checks that a party can still get **from the entrance through every room to the exit**. Loot nodes are solid.
- The door of a room is five feet wide and an adventurer two feet. In my model of the first room, 30 positions of two loot nodes close the exit while both nodes can still be reached, for example at (5,18) and (7,18). A Basic room allows exactly two such nodes.
- Two monsters just inside a door close it in the same way. The visitors never see them, because nobody gets a foot into the room, so no fight starts.
- What follows: `CanResolveTerminal` (1879) waits for everybody at the exit. No time limit exists. The floor stays occupied, no visitor comes, and `RequireNativeVacantEdit` refuses every edit with `construction_occupied`. The state is saved, so a restart does not help.
- The current game does not have this problem. Its path goes over tiles with content.
- **Rule 1, placement:** after every change, a body of adventurer size must be able to walk from the entrance through each required room to the exit, with all loot nodes in place. With the monsters at their posts, it must be able to stand completely inside each room. Otherwise refuse with an own text. Renovation in step 9 needs the same check.
- **Rule 2, backstop:** step 7 already must handle a fight that reaches 32 rounds. The same rule must cover every way a visit can hang: `CombatStalled`, a fight that cannot begin (L12 in Part C), and `LandingBlocked`. Test: every visit ends.

**A2. Busy loop.** If play has stopped and the window then loses focus, `Pause` sets `flushWanted`, and nothing clears it while play is stopped. `Rest` (480) does not wait while `flushWanted` is set. So the dungeon thread runs without a pause and uses one processor core fully until Retry or closing. Nothing is lost. It was already in PR 1. Clear the flag when play is stopped.

**A3. A failing event can close the save.** After a failed event the last good state is saved, and it can still owe a part of a millisecond. Opening finishes that part first (`FineLiveDungeon`, 168, and `ComeBack`). If the same event falls into it and fails again, opening is refused with the general message. In play the player would see "The dungeon has stopped" and Retry. This needs a fault in the game rules plus an exact moment, so it is rare. Open such a save in the stopped state, so that backup and reset of step 6 work with it.

**A4. A clock that was far ahead.** The saved time never moves back. This is the approved rule (timed-save design 3.6), and it is milder than the current game, which refuses such a clock with `clock_invalid`. But if a PC clock was one year ahead during one save, no absence counts for a year. The text only says that the time "could not be counted", once for each start. At least say until when. Whether the game should forgive a clock that was wrong is your decision. Forgiving it also allows gaining time by moving the clock.

**A5. Retry ends too early.** `NativePlay.Open` ends the retry (104) before `BeginLive`, which reads the receipt once more. A short refusal there gives the general message and no reason, because `ReadCurrentFineReceipt` hides the error. End the retry directly before the threads start, and keep the reason.

**A6. Tests.**

- `H1FineManyQuickPausesCreditTheSameAsOneAbsence` proves "more than nothing and not more than the sum". It does not prove "the same". Require the exact sum for the pauses that were waited for.
- `H1FineClosingAfterAStop...` covers only failing saves. Add closing after an unknown save and after a failed event.
- Add a start with a clock far ahead that is then corrected.

### 3.3 The eight points of the packet

| Point | Result |
| --- | --- |
| 1. Exactly once | **Confirmed.** The absence is credited in memory, and `wall` moves with it. The next save carries both. A crash before it opens the whole absence again, a crash after it nothing. An unknown save is settled before anything else. One small effect: if play had stopped, the window was left and came back, the time until Retry also counts as absence. That is time in which nobody played, so I ask for no change |
| 2. Saves during a pause | **Confirmed** in every branch, also when play had stopped before. The time is taken when the dungeon thread notices the pause, so a running save can cost a moment |
| 3. Clock moved back | Gives nothing and blocks nothing. See A4 |
| 4. Order | Mana, research, healing and repair, as in `PublishRecovery` of the normal game. The copy is adopted only at the end |
| 5. Retry changes nothing | **Confirmed** for all five operations. Replacing and moving are tried again only while the source file still exists. Writing always creates a new file and is not tried again once that file exists |
| 6. Replaced reason | It cannot hide damage for good. Every refusal that was seen to the end makes that opening fail by itself. A damaged file shows its own reason at the next try, and the log always names the first reason |
| 7. Normal game | **Unchanged.** Without `BePatient` the first refusal counts. `SettleResearchAbsence` has the same rule in the same order. The scene file now contains five native data files. They are part of a normal build but nothing reads them |
| 8. Closing after a stop | Only the last good state is saved, after an open save has been settled. An action that was never confirmed is not added |

**The guard is good.** Without the preview symbol `IsAllowed` always answers no. The product name and `save_primary.json` match the real settings. Reading, creating, repairing and deleting through the old save service are refused in native play.

**Tests recounted from the raw files:** 200 passed and 1 skipped, as stated. The 15 minute test ran 901 s and passed. The full regular suite did not run on this code. That belongs to step 14.

## 4. Part B: monsters that walk

**Verdict: approved with corrections.** The idea is sound and follows your decision, Decision 52, DL-GAME-042 and Workshop 5. The numbers of the trial are right: I counted them again from the raw files. Step 8 is the right place. All corrections belong in the design text before step 8, and B1, B2 and B4 can change what is saved.

### 4.1 Your question: hit by somebody it does not see

**As written: nothing.** Rule 2.1 only counts sight, and rule 4 says nothing is remembered. The monster stands still. If it was on its way, it walks back while it is being shot. That is the fault you reported in Preview 1b.

**Today it cannot happen.** The code calculates the sight of adventurers as the largest reach of any adventurer (`FineDetachedForeground.cs`, 1114). Both are 15 feet, and walls and loot block sight in both directions. The design gives monsters an own value, also 15.

**It will happen if step 11 raises the reach to 4 tiles (L10).** Adventurers then see and shoot 20 feet, monsters still notice 15.

**Recommended rule (B2):**

1. While a fight in its room is running, a monster notices everybody it sees **and everybody who could strike it from where he stands now**.
2. While that fight is running, a monster that notices nobody waits. It walks back only after the fight.

Everything needed for this is already saved: positions, and which monsters are part of the fight. Rule 2 also stops a monster from walking to and fro when a loot node blocks its view for a moment. Monsters still do not tell each other anything.

### 4.2 Corrections

| No. | Correction |
| --- | --- |
| B1 | Doors: a monster must not block a party for good |
| B2 | Hit by somebody unseen, and no way back during a fight (4.1) |
| B3 | A way that is kept must not change the result after loading |
| B4 | Place of a monster when two parties have different floor plans |
| B5 | The way back is not always free |
| B6 | Size: count again |
| B7 | Sight of adventurers as its own value |
| B8 | Speed: count the searches of the adventurers too |
| B9 | More tests |

**B1. Doors.** A strike is allowed only when both bodies are completely inside the room (`FineActualCombat.Eligible`, 339). The design notices an adventurer as soon as one foot is inside. So a monster can walk up to somebody in the doorway, believe it can strike, and stay there. It cannot strike, and the adventurer cannot come in. In my model with two monsters at random places near the door and four adventurers with hand weapons:

| 400 starts each | Stuck |
| --- | ---: |
| Monsters stand, as today | 4 |
| Walking with the strike test of the trial | **14** |
| Walking, and a place counts only if the real strike rule allows it | 4 |

The trial could not show this, because its monsters stood in the back corners. Needed: the real strike rule for the target place, room for one body kept free inside a door in which an adventurer stands, and rule 2 of A1 as the last safety.

**B3. Kept ways.** Section 3 says that a target is not saved because "it follows from the positions". Section 4 keeps a way that was found until something blocks it. These contradict each other. Another body may have opened a shorter way since then. The running dungeon keeps the old way, a loaded one finds the new way, and the two dungeons differ. The comparison at each save would not notice, because it does not look at the kept way. Either search again after **every** change of a body in the room, or save the way.

**B4. Two floor plans.** The design needs the partner of C2 of Review 1:

- **Place on arrival:** if the post in the party's own plan is not the present post, the monster stands at the post of the party's plan.
- **Which place is stored:** only a party whose plan has the monster in the same room as the present dungeon may store a place. Otherwise two parties that met the same monster on two floors overwrite each other.
- **Renovation:** store the place relative to its room. If the room was moved, turned, replaced or removed, or if the cells are now taken, the monster is simply at its post. The test list mentions renovation, the rules do not.
- The identity of a landing contains the monsters' places (`DefenderIdentity`). It must use the real place.

**B5. Way back.** "Posts never overlap, so a free way exists in the end" is not true. Posts are placed by the editor and nobody checks a way to them. A monster that is home already can close the gap to a corner behind loot for good. Let a monster at its post step aside, or say plainly that the other one then stays where it is. Teleporting is excluded by Workshop 5.

**B6. Size.** The method is right and the limits are not in danger. Three points:

- The condition record is text, not binary. About 40 bytes for each monster are too few. With field names I expect 60 to 70, so about 34% instead of 31% of the limit.
- Each party also keeps a copy of that record from its admission (`AdmissionContinuity`). If the place is stored there, every party record grows too.
- Movement: with 36 monsters all walking or waiting I estimate about 12,000 bytes, against 6,000 when they stand. The 20,480 can hold, but as the design says, it must be calculated.

**B7. Sight.** Give adventurers their own value for sight in the data file. Today a change of the reach silently changes what they see, how they explore and when a fight starts.

**B8. Speed.** The table is right, 2.7 to 3.1 ms for each search. That is about 0.02 ms for each place looked at. A blocked monster in a full large room looks at up to 1,600 places, about 35 ms. The design wants at most 0.5 ms for one search. That is about 6 times faster than the average measured, and about 70 times faster than this worst case. Also, every step of a monster makes **all adventurers** search again. The trial did not measure that part. Set the goal for one second of play with a full room, for monsters and adventurers together.

**B9. Tests to add:** two monsters near a door; an adventurer shot from outside the sight of the monster; a loot node that hides a target on the way; a monster whose post was closed off; two parties and one moved monster; a room renovated during the way back; a monster on its way back neither delays nor stops a party that goes down (`CanResolveTerminal` waits for every movement on the floor, also that of monsters).

### 4.3 The six points of the packet

| Point | Result |
| --- | --- |
| 1. Owner's rule | Followed. They stay in their room and do not chase a retreat |
| 2. Noticing exact, with two parties | Exact. A floor holds only one party, so a monster never has to choose between two. The effects on its stored place are B4 |
| 3. Blocking a door | **Yes, possible.** B1 |
| 4. New saved data | Sound, numbers to be counted again. B6 |
| 5. Building while occupied | Not complete. B4 |
| 6. Cost | Goal is right in spirit and hard to reach. B8 |

**Small points for the text:** Workshop 3 asks for diagonal steps. Adventurers walk only in four directions today, and the design keeps that for monsters. Say so. Monsters also walk slower over bodies of the dead, as adventurers do.

## 5. Part C: the list of differences

**Verdict: approved with corrections.** I compared both systems in the code. L1 to L11 are real and described correctly, with two additions below. Four losses are missing, one row under "approved" has no approval, and two losses are planned too late.

### 5.1 Missing losses

| New | Current game | Native play | Step |
| --- | --- | --- | --- |
| **L12. Monsters that nobody can reach** | The party passes, and the visit goes on (`RecordBypass`). Approved: "A monster that cannot engage may be bypassed" | As soon as an adventurer sees such a monster, a fight is opened that never begins. From then on nobody goes to loot or to the exit (`Plan`, 2083). **The party stays forever.** The row "It may be passed" is wrong | 7, with A1. Walking monsters make it rarer, but do not remove it |
| **L13. Heat, crisis and mana decide whether a room is cleared** | Chance 0.6, minus 0.004 for each Heat, minus 0.3 in a crisis, plus 0.01 for each mana, plus content. Below 0.5 the party stops, gets no loot and does not go down | No effect at all. Heat still changes mana income and the number of visitors | Your decision by step 7. The numbers come in step 11 |
| **L14. Heat of loot** | A reached Glittering Hoard adds 0.5 Heat for each visit | Only traps that fired count (`ResolveCompletion`, 2706) | 7, with L5 |
| **L15. More empty fields in the report** | Chance and its parts, effects of the planned and of the cleared rooms | Empty. `GameRoot` and `MvpPlayerLoopSummaryPresenter` read them | 7, together with L7 |

**L13 in an example:** a Basic room with one Goblin and one Hidden Cache at Heat 75 in a crisis needs about 50 mana in the store. With less, the party fails today. In native play it succeeds.

### 5.2 Additions to L4 and L8

- **L4:** an untouched trap also prevents that later visitors learn about this floor (`learnable` in `ResolveCompletion`). C4 of Review 1 repairs both.
- **L8:** the difference goes both ways. By the shared formula, a Spike Trap alone in a Basic room has a strength of 0.06 today and 0.16 in native play. After a Goblin and a Skeleton in the same room it has 0.52 today and still 0.16 in native play. Traps in corridors use the same rule in both.

### 5.3 Does the named source really approve the difference?

| Row | Result |
| --- | --- |
| Who acts, own movement, gathering, targets, blocking, retreat, loot after the fight | **Yes** |
| Seeing and telling each other | Yes for the rule. The 15 feet are not approved, as with L10 |
| One round each second | Yes for rounds. The length of one second is a start value: the authoring file calls it "Initial round" and names 2 seconds for comparison |
| Trap: contact | Yes. **The one second stop is not in that text.** It comes from the authoring file |
| Start of a fight | The description is not exact. A fight begins when somebody is seen **and** one side can strike |
| Passing a monster | Yes that it gives no credit. That it works: no, see L12 |
| **Room cleared: Heat and mana do not decide any more** | **No.** Workshop 3 says only that passing a monster gives no credit. It says nothing about Heat, mana or crisis. See L13 |
| **Loot only from loot nodes** | **Only partly.** "No synthetic room bonuses/rolls" belongs to the paid loot system of Milestone 5. Decision 51 asks adventurers to reach a node, but does not remove today's roll. Please confirm it, because a dungeon with monsters only then gives no loot. The list should also say that two nodes give two rolls instead of one |

**Approved, but missing in the list:** whoever stands on the body of a dead fighter takes 5% more physical damage, and walking over bodies takes 25% longer (Workshop 3). So "damage" under "The same in both" is not fully right.

**Approved, but with a large effect:** a trap covers one or two feet of a corridor that is five feet wide. Today every trap on the path fires. In native play a party can walk past it. Step 11 should count how many traps fire for each visit.

### 5.4 Is each loss planned in the right step?

| Loss | Planned | My view |
| --- | --- | --- |
| L1 | 8 | Right |
| L2 | 9 | Right |
| **L3, loot left behind** | 11 | **Too late.** It is a plain loss and needs no measurement first. The rule changes the same function as L1. Build it in step 8, so that Review 3 sees it. Step 11 then only counts |
| L4 | 8 | Right |
| L5, L6, L7 | 7 | Right. Add L14 and L15 |
| L8, L11 | 11 | Right, your decision |
| L9 | 8 and 11 | Right |
| **L10, reach** | 11 | The decision is right in step 11. **Before that**, in step 8, sight needs its own value (B7) and unseen attackers a rule (B2). Otherwise this one number changes three things |
| L12 | missing | 7 |
| L13 | missing | Decision by step 7 |

## 6. All corrections by step

| Step | Corrections |
| --- | --- |
| **Before step 6** | **None** |
| 6 | A1 placement check first, as its own small commit. Then A2, A3, A5, A6 |
| 7 | A1 rule 2 with L12, L14, L15. Your decision on L13 |
| Before step 8, in the design text | B1 to B9 |
| 8 | Build B1 to B9, and L3 |
| 9 | The placement check of A1 also for renovation |
| 11 | How many traps fire, how much loot stays behind, the effect of L13. Your decisions on loot without nodes and on the start values: one second for a round, one second at a trap, 15 feet of sight |
| Before step 13 | A4 |
| Next change of the documents | Rows of 5.3. The comment at `NativePlay.BuildFirstRoom` says the first room costs mana, but it is free |

A second design review for Part B is not needed if B1 to B9 are taken over as written. Review 3 checks the code.

## 7. Decisions for you

1. **L13:** should high Heat and a crisis still make visitors fail? If yes, native play needs a rule for it. If no, it needs your written approval.
2. **Loot:** is it right that a dungeon without a loot node gives no loot?
3. **A4:** should the game forgive a PC clock that was wrong?

Only the first one is needed soon, by step 7.

## 8. What I did not check

- I did not compile or run the game, its tests or the trial.
- A1 and L12 come from reading the code and from my model. The first test of step 6 should show them in Unity.
- Sizes in B6 are estimates.
- The layout of the screens, phone sizes and the speed check program were not reviewed.
- This review does not say that PR 291 is ready to merge.
