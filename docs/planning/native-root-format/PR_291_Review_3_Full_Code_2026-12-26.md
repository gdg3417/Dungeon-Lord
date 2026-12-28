# PR 291, Review 3: full code review before the play test

Date: 2026-12-26. Independent and read only. I did not build this PR and did not supervise it. Nothing was changed in the code, on GitHub or on the PC.

## 1. Result

**May the play test (step 12) begin? Yes, with corrections.** Do K1 to K5 below first. They are small. No finding damages a save or loses a change that the game confirmed.

| No. | Correction | Seriousness | Step |
| --- | --- | --- | --- |
| **K1** | Changing or storing a ready trap on the closed second floor cannot be saved while a party is still inside | Medium | Before 12 |
| **K2** | A slow save can still be reported as a failed thread in two rare cases | Low | Before 12 |
| **K3** | Closing on a drive that hangs: a long frozen window, and the program can end before everything is saved without telling the player | Low to medium | Before 12 |
| **K4** | Run the three long tests on the corrected code | Medium (missing proof) | Before 12, after K1 to K3 |
| **K5** | Prepare a new dungeon for the play test. A Preview 3b dungeon should not open in the new version, and the game offers no way out | Medium for the test, no work in the code | Preparation of 12 |
| **K6** | A whole save that is refused because the rules changed needs a "start a new dungeon" choice | Medium | Before 13 |
| **K7** | Complete the list of differences. The owner decides each new entry | Low | Before 13 |
| **K8** | Correct the table of old tests and the general screen test | Medium for the claim, tests only | Before 13 |
| **K9** | Repeat the comparison "same bytes in the Editor and in the Windows program" on the final code | Low (missing proof) | 14 |
| **K10** | Small corrections in the packet | Low | With the next document change |

K2 and K3 change the saving code that the long tests check. That is why they come before K4: otherwise the long tests have to run twice.

After K1 to K3 a short check of only those changes is enough. A second full review is not needed.

## 2. What was reviewed, and how

- Repository `gdg3417/Dungeon-Lord`, branch `claude/phase8-native-activation-2`, draft PR #291, head `a1f3dddc7303ef244babaad8b7e1c23a20d96d94`. Code from `a1a47f1037d9bb03316540eab7aecf481a601eea` to `385450e9147f20848160f7341be4901a789d1077`. Confirmed: the later commit changes two documents only.
- **Model:** Opus 5.6 (`claude-opus-5-6`). **Effort:** the session setting that I could read says High, as you selected. The session also shows the number 8 without a scale. I cannot tell how the two belong together. Task class: Ambiguous or High-Risk. Recommended: Opus 5.6 High. No substitution.
- **Method:** I read the code, the tests and the documents, and opened the raw test results on the PC. There is no Unity here, so I ran none of the game's tests. **K1, K2, K3, K5 and K6 were found by reading and were not tried in the game.**
- One calculation of my own: a copy of the number rules, tried with about 600,000 numbers. Every number came back exactly.

## 3. Answer for each part and each point

| Part | Answer | Corrections |
| --- | --- | --- |
| A. Safety of the save | Approved with corrections | K6 |
| B. Progress and visits that always end | **Approved** | |
| C. Save format, own floor plan, walking monsters | Approved with corrections | K1 |
| D. Renovation, closing a floor, automatic rooms | Approved with corrections | K1 |
| E. Numbers, limits, closing the program | Approved with corrections | K3 |
| F. Comparison with the current game | Approved with corrections | K7, K9 |
| G. Small changes, hints, slow saves, screen tests | Approved with corrections | K2, K3, K8 |
| S1. Building code shared with the normal game | **Approved** | |
| S2. Number form | **Approved** | |
| S3. Raised limits | **Approved** | |
| S4. Older save copies | Approved with corrections | K6 |
| S5. Table of old tests | Approved with corrections | K8 |
| The normal game | **Approved** | |
| Extra 1. Three long tests | Approved with corrections | K4 |
| Extra 2. Differences that nobody listed | Approved with corrections | K7 |
| Extra 3. The general screen test | **Not approved as a full replacement.** It does not hold back the play test | K8 |
| Extra 4. Slow drive | Approved with corrections | K2, K3 |

## 4. The five questions of the packet

1. **Safety of the save: yes, with corrections.** I found no way to lose a confirmed change, or to get mana or items twice. K1 is the one case where a dungeon and its reopened copy differ. The check before each save catches it, so nothing wrong is written. K6 is the one way to be locked out.
2. **Correctness: yes, with corrections (K1).** Building, closing a floor, walking monsters, side branches and results follow the approved rules.
3. **Nothing lost: yes, with corrections (K7).** The rules of visits and results are compared well. Some differences of the screens are missing from the list.
4. **The normal game: yes.** It cannot reach the new system, and it builds, charges and saves as before. One visible difference: some refused building steps now give a more exact reason.
5. **May the play test begin? Yes, with corrections:** K1 to K5 first.

## 5. The corrections in detail

### K1. A trap on the closed second floor

**What happens.** The second floor may be closed while adventurers are still on it, and it may be edited after that. The player then moves, stores or gives up a trap that is ready, or moves its room. The game tries three times and says: "Your change could not be saved, so it was not made. Please try again." This goes on until that party has left.

**Why.** Each party keeps a list of traps that can do nothing any more. After an edit the game renews this list only if the edited floor is open (`FineDetachedForeground.ApplyNativeRoomContent`: `FindIdleTraps` is inside `if (ordinals.Length > 0)`, and a closed floor gives -1). Reopening the save always renews it (`RestoreOccupiedRoot`). The running dungeon and its copy differ, and the check before the save refuses.

**Damage.** None to the save. The draft stays. The message gives no useful advice.

**Why no test found it.** `H1FineTheSecondFloorClosesAndOpensAgain` edits the closed floor only after everybody has left, and adds only loot. The test that builds at random never closes a floor.

**Correction.** Renew the list for all parties after every change. Add a test with a party inside a closed floor in which a ready trap is moved, stored and given up, and its room is moved. The test must fail on the present code.

### K2. A slow save that is still reported as a failed thread

1. The saving thread ends its "I am waiting for the drive" mark before it gives its next sign of life. The check in between uses the short limit of 10 seconds. After a write of more than 10 seconds, one unlucky frame can stop play with "a problem", although the save worked (`FineLiveDungeon.SaverLoop` and `Watch`).
2. After a confirmed change the dungeon thread deletes the draft file and gives no sign of life meanwhile (`Adopt`). If that takes more than 10 seconds, play stops too.

Nothing is lost in either case, and Retry helps. **Correction:** give the sign of life first and end the mark afterwards. Read the mark before the signs of life. Cover the deletion of the draft in the same way.

### K3. Closing on a drive that hangs

- The window waits up to 30 seconds with a message. After that the game waits up to 30 seconds more, and in that time the window is frozen (`CloseFinished`, then `Close` with `QuitWaitSeconds`).
- Then Windows ends the program 3 seconds later, **also when the last save did not work** (`GameRoot.QuitNativePlay` ignores the answer of `Close`). So the packet's question "Can that ever happen before everything is saved?" has the answer yes, but only on a drive that hangs for about a minute.
- The save on the disk stays whole. What can be lost is play since the last save, and a change that was never confirmed. The text says "Saving your dungeon. The game then closes by itself", and nobody tells the player that it did not work.

**Correction:** use one waiting time for both steps. If the last save did not work, say so, now or at the next start.

### K4. The three long tests

| Test | Last run in PR 2 | What changed since |
| --- | --- | --- |
| Long play, saved every second | 2026-12-25, 07:50 UTC, passed | Limits, combat, sight, trap rules, saving thread |
| Fifteen minutes on the real threads | Same run, passed | The same. Its own subject, the saving thread, changed on 2026-12-26 |
| Full layout, storage and history at their limits | **No run in the evidence of PR 2** | Save format, limits and everything above |

**What does cover the final code.** The Windows program played twice for 36 minutes, with 822 and 824 saved changes and 79 visits each. Memory did not grow and all speed limits held. The shorter version of the third test passed too. So I do not expect a failure.

**Why they must run all the same.** The rule of the repository asks for each long test once in a PR, and again when the code under it changed. Nothing else shows every state of a visit saved each second on the final rules, or both floors, the storage and the history full at the same time.

**Correction:** run all three after K1 to K3, in edit mode as they require. The first two took 9 and 15 minutes. I found no time for the third. If the code they check changes again after the play test, run them again before the merge.

### K5. The dungeon for the play test

Sight and reach changed on 2026-12-26 in the file `fine_geometry_content.json`. Its fingerprint is part of every new save. So a Preview 3b dungeon should be refused by the next version, and the screen then offers neither a copy nor a new dungeon.

**Correction:** prepare a new dungeon in a clean save folder for step 12. Keep the Preview 3b dungeon as it is, and say in the start sheet that it cannot be continued.

### K6. A good save that the game refuses

This is the general form of K5. A save that is whole but was made with other rules gets the general message "The dungeon could not be opened". Only saves of the current game are recognised as "older version". `NativePlay.Examine` offers no new start in this case.

The packet says that the policy allows "a refusal with a new start". That is right, but the game does not offer the new start. After the switch-over every balance change would lock the player out until files are moved by hand.

**Correction:** recognise this case, give it its own text, set the refused save aside untouched, and offer a new dungeon.

### K7. Differences that are not in the list

The list L1 to L25 covers visits and results well. For the screens it is not complete:

| | Current game | New system | Where it is written |
| --- | --- | --- | --- |
| a | Opening Analysis or Research with changes: save, discard or continue | Only the message "Save or discard your changes first" | Only as a remark in the table of old tests |
| b | Marks on every allowed place when a room or item is moved | The answer comes only for the place that was tapped | Only as a remark in the table of old tests |
| c | While editing: "Monsters: 1 / 2 in this category" and "Corridor traps: 1 of 1 placed" | Not shown while editing. Room numbers are shown when a room is only looked at | Nowhere |
| d | A full hallway says which research gives another trap place | Missing | Nowhere |
| e | An invalid place for a room can be kept in the draft and corrected later (only while a floor has one room) | Not possible. The player chooses another place | Only indirectly |

None of these loses anything. I recommend bringing back c and d, because the player needs them to plan. a, b and e can stay as they are.

**Correction:** give each a number in the list and record your decision.

### K8. The general screen test

`EveryScreenWorksOnEverySize` is a useful test. It checks that buttons can be reached, are large enough and are not covered, on six sizes. But 17 rows of the table name it as a replacement, and it covers less than the old tests did:

- **Sizes left out.** On the smallest phone (360 x 640) only the display, Analysis and Research screens are checked. On the upright tablet with large letters editing is left out. At 1024 x 600 with large letters the map and the floors are left out. A comment in the test says so, but the packet and the table do not. Small letters are never checked. The old tests did check editing on the upright tablet with large letters.
- **Screens left out.** Hallways and side branches, monster upgrades, moving something, the questions before saving, and all screens for trouble, closing and time away. Other tests use some of these, but only in one size.
- **What it does not notice.** Text that is cut off or overlaps, a map that becomes too small, or a button list that becomes shorter during the check (the test then simply stops checking that screen).
- **Longer texts.** They are put in after the screen has started. Fixed buttons get their text only at the start, so by my reading they keep the short text.

You redo these screens later, so this does not hold back the play test.

**Correction:** write the limits into the table, put the longer texts in before the screen starts, and make a shorter list an error. Add the missing screens, or list them for the new screen. Please also decide whether editing on a tablet with large letters may stay unsupported until then.

### K9. Same bytes in the Editor and in the Windows program

The last comparison that I found is from 2026-12-25. The combat, sight and trap rules changed after it. **Correction:** repeat it on the final code in step 14.

### K10. Small mistakes in the packet

- "All on the final code `385450e9`" is not exact. The two large runs were made on `50e892ac`, the commit before it. The only difference is one expected value in a test file, so the game code is the same.
- `IsGone` does not exist in the code. The function is `FindIdleTraps`.
- `ProductionDungeonPresenter.cs` and `NativePreviewSettings.cs` are in other folders than the packet says.

## 6. Extra point 4: can a player lose a change or be told something wrong?

**Lose a confirmed change: no.** "Done" is reported only after the save is on the disk.

**Lose something else: yes, in rare cases.** On a drive that hangs, up to about 30 seconds of play can be lost, or a change that was never confirmed. If the game is closed after "a thread failed", it does not wait for a last save.

**Told something wrong: yes, in three rare cases.**

1. While a change is being saved, the dungeon stands still. After 30 seconds the player reads that the dungeon stopped and the last saved progress is kept. The change can still reach the disk a moment later. Retry then shows the truth.
2. The wrong report of a failed thread (K2).
3. The closing text when the last save did not work (K3).

A thread that has really failed is still found. During a write this takes up to 30 seconds instead of 10.

## 7. What I checked and found right

- **Older copies (S4).** At every point of a crash either the old or the new save is whole. A copy is offered only when the newest save does not open, or stopped at once after opening. The player has to choose it, it is checked again first, and the replaced files are kept. I found no way for it to replace a newer good save. A refused copy does not stop the dungeon. The kept files are never cleaned up, so they add up slowly.
- **Visits always end.** Closed exits, fights without a winner, monsters that nobody can reach and a full landing place all have an end and a test.
- **Results of a visit.** I compared the calculation of Heat, loot, deaths and reports with the current game step by step. L5, L6, L7, L14 and L15 are really back. L13 is left out as approved.
- **Own floor plan.** What a party meets comes from its own plan. Damage is charged to the real monster once, wherever it is now.
- **Reach and arrows.** 20 feet, allies do not block, walls and enemies do.
- **No permanent dead end.** I looked for a third way to get stuck and found only K6. Heat stops at 49 in ordinary visits, so the lock on building at 100 cannot happen there.
- **Automatic rooms and drafts.** The automatic plan uses the ordinary building steps and rules, and each draft step has one exact form on the disk.
- **Limits (S3).** Each calculated worst case is at most half of its limit. The whole save is about 5.5 MB, below 8 MB. Some parts are measured and not calculated.
- **Normal game.** The start of the new system exists only in the preview version. The names of its program and its save file are protected too.

## 8. Test results that I opened myself

| Claim | What I saw |
| --- | --- |
| 627 in play mode | 626 passed, 1 failed first (the expected save text). It passed after the update |
| 130 in edit mode | 127 passed, 3 failed first. The first failure shows "Dungeon: Paused", which fits the explanation. All 3 passed in the repeat |
| 757 of 757 | Confirmed in this way: 753 at once, 4 in the second run |
| Two runs of 30 minutes | Confirmed. All 11 limits passed in both. A third run between them was interrupted because the PC was used, and it is marked as not valid |
| Both floors full | All 10 limits passed. In this run only building changes were measured, because the 20 attempts to move an item were refused |
| Official runner, 124 and 3 | **Not confirmed.** I saw the preparation for `385450e9`, but the results are not in the evidence folder |
| Tool tests, 224 | **Not confirmed.** I saw no result file |

## 9. What I did not check

- I did not play the game or run its tests.
- I read the most important files completely, and the others as changes or in part. The tests for walking monsters, progress, easy building and touch I checked by purpose and in samples, not line by line.
- The full regular test suite did not run on the final code. That is planned for step 14.
- Phones, other systems, and a real crash of the Windows program.

All parts A to G, S1 to S5 and the four extra points are answered. No part is left open.

## 10. Decisions for you

1. **Before step 13:** which differences in K7 may stay? My advice: bring back c and d, accept a, b and e.
2. **Before step 13:** may editing on a tablet with large letters stay unsupported until your new screen?
3. **In step 12, as planned:** is the pause of about half a second after a building change acceptable (F12)?

This review is no approval to merge. The play test, the switch-over, the full tests and your own merge decision still follow.

## 11. Check of the corrections (2026-12-27)

Read only. Checked: only the changes from `385450e9147f20848160f7341be4901a789d1077` to `ea7531941db7ecfb4c52124d9d5539316938315c`, and the documents in `5437041b7c9598a9eebd2a2d004aaaa4527340a5`. That last commit changes documents only. Model: Opus 5.6 (`claude-opus-5-6`). The effort setting that I could read says High. I read the code and opened the raw test results on the PC. I ran nothing in Unity.

### Result

**The play test may begin with Preview 4 as it is.** K1, K2, K3 and K10 are complete. K4 and K5 are done too. K7 c and d work, but they brought one new small fault (N1). It damages no save and no draft. It must be fixed before step 13, not before the play test.

### 11.1 Is each correction complete, and does its test fail on the old code?

| Point | Complete? | Test on the old code |
| --- | --- | --- |
| **K1** `19780afb` | **Yes.** The list of traps is now renewed for every party after every change | **Yes, all 4 cases failed** with `save.timed.reload_differs`, the fault I described (`1226-212524-k1old2`). All 4 pass on the new code. An earlier run failed for another reason, a mistake in the test, and does not count |
| **K2, end of a slow save** `8c91e7ea` | **Yes.** The sign of life now comes before the mark ends, and the check reads the mark first | **Yes,** it failed with "thread failed" (`1226-213006-k2old`) |
| **K2, deleting the draft** `8c91e7ea` | **Yes.** It has its own mark and the longer limit, and the player sees the message about slow saving | **Yes,** in its final form (`1226-213231-k2oldc`). The two earlier failures came from the test itself |
| **K2, extra case** `8c91e7ea` | Yes, as a precaution | It fails, but it does not show a fault of the old game. See 11.3 |
| **K3** `76b5fa2c` | **Yes.** One waiting time. If the last save fails, the window says so and asks | **Partly shown.** "No answer" failed on the old code: 6.0 seconds instead of less than 3.5 (`1226-213422-k3old`). "Refusal" also passes on the old code, so it only guards against a later mistake. The tests for "Try again" and "Close without saving" use functions that did not exist before, so they cannot run on the old code |
| **K7 c and d** `ea753194` | **Almost.** The numbers and the research hint are back. N1 is new | No run on the old code found. By reading, the test must fail there, because the text did not exist. For the normal game the text stays the same |
| **K10** `5437041b` | **Yes.** The author also found and corrected more mistakes than I had named | Documents only |

### 11.2 Did a correction cause a new fault?

**Closing, trying again and closing without saving: no serious fault.** I followed every way through the code:

- **Closing normally:** the program ends only when everything is saved, or when the player chose to close without saving.
- **Try again:** starts the last save again, or waits longer if it is still under way. If a late save works after all, the game closes by itself.
- **Close without saving:** ends at once and does not wait again. The save on the disk stays whole.
- **Emergency end after 3 seconds:** it now starts only after a complete save or after the player's choice.

Three small faults remain:

**N1. The numbers while editing can stop the editor screen. Low to medium, before step 13.**

- **How it happens:** add a room, tap **Monsters**, take the room back with **Undo**, and tap **Monsters**, **Traps** or **Loot** again. The editor still remembers the room that is gone. The new code looks for it and breaks off (`FineRoomEditor.RoomUse`, called by `FineCapacityText`). The screen is then only half updated.
- **Other ways:** starting to edit with a kept draft that belongs to the other floor. For a moment it can also happen after a save that failed.
- **Damage:** none to the save or the draft. Tapping a room that exists, or discarding the draft, helps. Before `ea753194` this did not happen.
- **Correction:** leave the line out when the room is not there, and forget the room when Undo removes it. Add a test with exactly these steps.
- I found this by reading. It was not tried in the game.

**N2. A text names a button that is missing. Low, before step 13.** If a thread has really failed, the closing window offers only "Close without saving", but its text still says "Try again". Correction: a text without "Try again" for this case.

**N3. Changing to another window while the question is shown. Low.** The game then tries the last save again by itself. If the drive does not answer, the window can freeze for up to 4 seconds, and the question is gone for up to 30 seconds. Nothing is lost, and the question comes back. Correction: do not start a pause while the game is closing. It can go together with N2.

### 11.3 K2, extra case: who is right?

**The author is right.** The case could not stop the old game, and the failed run does not contradict that.

- An unknown save is settled only while play has already stopped. During that time the game does not judge the threads at all (`Watch` ends at once). Play starts again only after everything is saved.
- A second reason to stop also cannot replace the first one (`Stop`).
- The test failed on the old code at one line only: it asks whether the internal mark "waiting for the drive" is set. The old code did not set it. The player could not notice that.

So this test protects the new mark. It is no proof of an old fault. The mark is still useful, in case somebody later changes when the threads are judged.

### 11.4 Did the long tests run on the final game code?

**Yes. All 3 passed on 2026-12-27, from 05:09 to 05:39 UTC** (`1226-230930-r3longE`), in edit mode as they require:

| Test | Time |
| --- | --- |
| Full layout, storage and history at their limits | 4 min 46 s |
| Long play, saved every second | 9 min 24 s |
| Fifteen minutes on the real threads | 15 min 1 s |

The result files do not name the commit, so I checked it in another way. The run started after `ea753194` and before the document commit. Unity's own logs show that the game code for the Editor was last built just before `ea753194` was recorded. The two large runs directly after the commit did not have to build it again, and neither did the long tests. Only a helper script for the Editor changed in between, to prepare your dungeon. So K4 is done.

The two large runs also passed at the first try: 640 of 640 and 132 of 132. No earlier test is missing from them.

**Correction to section 8:** the official runner on `385450e9` (124 and 3) and the tool tests (224) are now in the evidence folder. I opened them, and all passed. The repeat of the official runner on `5437041b` is **not confirmed**: I saw its preparation, but no result in the folder.

### 11.5 What else must be done before step 13?

Besides K6, K7 and K8:

1. **N1 and N2 with their tests.** N3 fits in the same change.
2. **Your play test:** your result, your decision about the pause (F12), and any corrections that follow from it.
3. **A short independent check of K6** when it is built. It moves whole saves aside and offers a new dungeon, so a mistake there could cost a player the old dungeon.

K7 itself is settled: c and d are back, a, b and e are recorded as L26, L27 and L30 with your decision. Only N1 is left of it.

**Inside step 13, not before it:** the question about a failed last save and the certain end of the program exist only in the preview today. The plan already says that the normal game takes over the certain end and the message during the last save. Please add the new question with its two buttons to that list, and test closing in the Windows version of the normal game.

**In step 14:** K9, the full tests, and the three long tests once more if code that they check changes again.
