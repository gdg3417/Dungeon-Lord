# PR 291, Review 4: final review before the merge

Date: 2026-12-27. Independent and read only. I did not build this PR and did not supervise it. I changed nothing in the code, on GitHub or on the PC.

## 1. Result

**May PR #291 be marked ready and merged? Yes.** Nothing has to be corrected first.

I found no way to lose a whole save, no way back to the old save, and no test unlock in the normal game. I accept the test runs as the combined assessment. The official runner does not have to run the whole suite again.

I have eight findings. All of them can wait. One matters to you directly after the merge: **the game does not start when you press Play in the Unity Editor** (R1).

| No. | Finding | Seriousness | When |
| --- | --- | --- | --- |
| **R1** | Play in the Editor is refused under the normal name, and there is no finished build step for the real game | Low to medium, affects only you | First work after the merge |
| **R2** | A damaged save of other rules has no way out, even if its older copies are whole | Low, rare | List for the first public release |
| **R3** | If putting the old save aside fails, the player is not told why, and each try can leave one more folder | Low, rare | List for the first public release |
| **R4** | F2 is wider than the packet says: several numbers change, not one | Low, only in the old system | With the deletion of the old code |
| **R5** | The own runner does not record which code it tested | Low, process | Before its next use |
| **R6** | The list of known places does not find every way to write a file | Low, tests only | With the deletion of the old code |
| **R7** | The special file test inside a Windows program was not run | Low, missing proof | Next larger Windows check |
| **R8** | Small inaccuracies in the packet | Low, documents | With the next document change |

## 2. What was reviewed, and how

- Repository `gdg3417/Dungeon-Lord`, draft PR #291, head `6e773ab5c69bfb0ec03efdf78a18126334c80838`. Code from `5437041b7c9598a9eebd2a2d004aaaa4527340a5` to `6ce1dffbf91e6e15a4b1b4b75ba0d39e4da8bd0e`. Confirmed: the later commit changes five documents only. `main` has not moved since the branch began, and GitHub reports no merge conflict.
- **Model:** Opus 5.6 (`claude-opus-5-6`). **Effort:** you selected High. I see no named effort level in this session, so I cannot confirm it. Task class: Ambiguous or High-Risk. Recommended: Opus 5.6 High. No substitution that I can see.
- **Method:** I read the changed game code and its tests, and the code around them where a claim depended on it. With your permission I opened the evidence folder read only. I compared every test name with the inventory myself, and the fingerprints of all project files with the commits.
- **Not done:** I have no Unity here. I ran none of the game's tests and did not play. R2 and R3 were found by reading and were not tried in the game.

## 3. The six questions of the packet

| Question | Answer |
| --- | --- |
| 1. K6: is a whole save of other rules always kept? Can a damaged one be taken for it? | **Yes, it is kept. No, a damaged one is not taken for it.** R2 and R3 can wait |
| 2. The switch-over | **Yes.** R1 can wait |
| 3. The proof about the old writer | **Yes.** The result is right. The proof has one gap (R6), which I closed by hand |
| 4. N1, N2, N3, K8 and the readable messages | **Yes.** All are right. I found no new fault from a correction |
| 5. Are the tests enough? | **Yes.** R5 and R7 can wait |
| 6. May it be marked ready and merged? | **Yes** |

## 4. K6: can a whole save be lost?

**No.** I followed `SetOtherRulesAside` step by step:

1. Before anything is copied, the save is checked again, and a file that does not belong there stops everything.
2. Every file is copied to a new folder and read back. The main document comes last. So a folder without the main document is a copy that was not finished.
3. Until then nothing was deleted. If the game ends here, the old save is whole at its place.
4. Then an unfinished last step of the old save is completed. After each of these steps the save is still whole at its place, and the copy is whole too.
5. Only then does the normal deletion begin. If it is interrupted, the copy is whole, and the game offers to finish.

**Can something be deleted that was not copied?** No. Everything that the deletion removes was in the copy. The only file left out is the lock file, which is empty.

**Can a damaged save be taken for a whole one?** No. The document must match the fingerprint in its receipt. The receipt, the document and the inner reference must name each other, and every record must match its own fingerprint. Two entries of the receipt name the save before. They cannot be proven, and they do no harm. Even a mistake here would cost nothing, because the save is kept and not thrown away.

**The tests fit this.** One test ends the game at every single step, in three starting situations. Another one tries about 50 kinds of damage. All passed on the final code. The Windows program showed the message and the question correctly in the pictures.

### R2. A damaged save of other rules

After an update with new rules, the older copies cannot be opened either. So if the newest save is also damaged, the player only gets "Try again", even when both older copies are whole. The known limit in the packet says that all three must be damaged. **After an update one damaged save is enough.** It needs damage and an update together, so it is rare. **Please add this to the first entry of the list for the public release.** The same solution fits both.

### R3. Putting the old save aside fails

If the disk is full or Windows refuses a file, the save stays whole. But the screen shows the same message as before, without a reason (`ReopenNativePlay` returns before it shows one). Every new try starts another folder `.old-N`, up to the size of a whole save. **Correction:** say that it did not work and why, and remove or reuse an unfinished folder. For the same list.

## 5. The switch-over

**Everything for players is there.** Preview and normal game use the same code for start, play, saving and closing. The differences that I found are the name, the file name, the test unlock, the two measuring tools and one safety rule for automatic runs. The 300 mana, the message during the last save, the question after a failed save and the certain end of the program apply to both.

**The test unlock is not there.** It is compiled only into the Editor and into previews. I also looked into the built Windows program of the normal game: the speed check, the crash check and the start of the old system are not in it. The settings file of the preview is still packed into it, but nothing uses it. The picture of the program shows the second floor as locked.

### R1. Starting the real game after the merge

- **Pressing Play in the Unity Editor no longer works under the normal name.** The game says that it cannot start here. This is intended, to protect the real save folder (`NativePlay.IsAllowed`). The packet does not say that this affects you.
- The preview build refuses the real name. The menu of the project makes a development build. It would start the new dungeon, but Windows may ask about the network.

**No player is affected, so this does not block the merge.** But without a small build step you have no clean way to start the merged game. **Do it as the first work after the merge.** Please also decide whether Play in the Editor should work again, with its own name and its own save.

## 6. Nothing reaches the old save or the old clock

**The statement is right.** These locks work independently of each other:

- The old save service is told the new file name. The old one is refused by name.
- It is locked directly after it is created, before anything is loaded.
- Every place in it that writes, moves or deletes a file refuses during play.
- The start returns before the old clock is made, and the clock cannot be set later.
- A release build does not contain the start of the old system.

The limits named in the packet are honest. 65 of the 277 methods end early, but the locks lie deeper than these methods.

### R6. A gap in the list of known places

`EveryPlaceWhereTheOldWriterOrClockBeginsIsKnown` searches for some ways to write a file, but not for `new FileStream` or `File.Open`. A new place of that kind would not be noticed. **I searched for these by hand.** They are only in the shared file system and in test tools that need a test product name. So the present statement holds. Add these forms if the test stays after the old code is deleted.

## 7. F2: the last digit of a number

**It cannot affect the new save.** The reasons:

- The new save writes and reads every decimal number in its own form. Unity's text of a decimal number is always replaced before anything is saved or hashed (`SaveNumber`, `SaveJson`).
- The data files for rooms, floors, limits and saving contain no decimal numbers. So their fingerprints cannot change this way.
- The calculation of the dungeon uses no functions such as sine, power or logarithm, whose last digit can differ. They appear only in drawing and zooming.
- The Editor and the Windows program still produce the same bytes in all 47 and 48 parts of the save.

A few places compare two texts from Unity directly. They do this within one running game. If Unity changed its text in the middle of a session, the game could at worst refuse an action or a start. It would write nothing wrong. I found no sign that this happens.

### R4. It is not only one number

The test `AnObjectIsWrittenAndReadWithItsOwnNumbers` prints how many of 3,999 numbers Unity does not read back exactly from its own text. The old results show:

| Run | Numbers |
| --- | --- |
| 2026-12-25, all 9 runs that I found | 964 |
| 2026-12-27, 09:49 and 09:57 | 961 |
| 2026-12-27, 13:15 | 968 |

So Unity's text changes for several numbers, and it even changed within one day. The counts for .NET were the same in every run. The cause is still unknown. **This is a property of Unity's text, not of this one number,** and it shows that the own number form was the right decision.

**Is the wider check right? Yes.** It treats exactly two texts as the same, and both mean the same number. I checked that separately. Every other character is still compared, and the other two fingerprints of the test never changed. It hides nothing else.

The test may fail again one day with another number. That would then not be a fault of the game. Correct the comment in the test, or delete the test together with the old code.

## 8. The tests: accepted as the combined assessment

**Decision: I accept the parts as the combined regression assessment under section 2 of the build promotion policy, for exactly `6ce1dffb`. The official runner does not have to run the whole suite once more.**

There is a reason to hesitate. The author's own runner says in its first line that it is "Not qualification evidence", and it does not record the commit. So I did not rely on the packet and checked this myself:

| Check | Result |
| --- | --- |
| Every test in the inventory against every result | Edit mode 3,420: 3,419 passed, 1 skipped as named. Play mode 4,887: 4,882 passed, 2 skipped as named, 3 long tests that run only in edit mode |
| Same tests on `543123e3` and `6ce1dffb` | Yes, both inventories are identical |
| Which code was tested | The official runs recorded the fingerprint of 1,826 project files at `cae6cd02`, `543123e3` and `6ce1dffb`, between the own runs. I compared all of them with the commits. Apart from line endings, only the settings file with the test product name differs |
| Game code between these commits | Unchanged. Only six test files differ |
| Complete results | Every result file is complete, no crash, no compile error. The end code of each run fits its result |
| Tests that failed first | Every one passed later. The causes in F1, F3, F4 and F8 fit the results. For F2 see section 7 |
| Official runs | 10 of 10 passed, with their own checks before and after |

One test name appears twice with the same text in the result files, once in each mode. I matched these by their number. Both passed.

**Why the parts are enough.** All tests ran fresh on this game code, nothing was taken over from earlier days, and no result is unexplained except the cause of F2, which I judged above. Three more hours would repeat the same tests on the same code.

**The three long tests** ran once on this game code and passed. The check of the list of long tests passes too, I ran it myself. `H1FineTheFullestFloorFitsWhatTheLimitsCount` may stay a regular test: it guards the limits of the save.

**GitHub** has no automatic checks for this repository, so there is nothing to wait for. **Your play test** was skipped by your decision.

### Other results that I opened

- **Speed:** all limits passed in both runs, with the numbers in the packet.
- **Forced ends:** 120 ends, 88 in the middle of writing. 41 changes completely there, 79 completely missing, no problem. All 21 changes reported as saved were there.
- **Tool tests:** 228 ran. The failures passed when they were repeated alone.

### R5. The own runner

It should write the commit and the fingerprints of the files into each run folder. This time the official runs in between closed the gap. **Correct it before it is used for a merge again.**

### R7. The file test inside a Windows program

`WindowsStandalonePreflightAndNativeFilesystemQualification` runs only inside a Windows program and was skipped. The file code did change in this PR, before this review. The 120 forced ends, the speed runs and the reopened saves used exactly this code in a Windows program, so I do not expect a fault. Run it with the next larger Windows check.

## 9. The other corrections

| Point | Answer |
| --- | --- |
| **N1** | Right. A room that is gone is forgotten and its numbers are left out. The test failed on the old code and passes now |
| **N2** | Right. Without "Try again" there is a text of its own |
| **N3** | Right. During closing a change of the window starts nothing. The test failed on the old code |
| **K8** | Right. The limits are written down, a shorter list of buttons is an error, and longer texts are there from the start. On 11 combinations longer texts do not fit yet. That is named and waits for the new screen |
| **Readable messages** | Right. The pictures from the Windows program show light text on a dark background, and the test measures the contrast |

### R8. Small inaccuracies in the packet

- "10 forced ends" of the normal game: the folder holds 9 logs of them.
- "89 of 90 files kept": I found the list from before (90 files), but no list from after. The automatic test proves the same, so nothing is missing for the decision.
- "9 tool tests failed first": these are 9 messages from 5 tests.

## 10. What happens next

1. Mark PR #291 as ready and merge it. Both are your steps.
2. First work after the merge: the build step for the real game, and the decision about Play in the Editor (R1).
3. Then the small pull request that deletes the old code. R4 and R6 can go with it.
4. Add R2 and R3 to the list for the first public release.

**Going back:** the switch-over is one commit. The corrections of its tests are separate commits. If you ever want to go back, let it be done with a test run and not only with one click.

## 11. What I did not check

- I did not play the game or run its tests.
- The parts that Review 1 to 3 approved were read again only where this change touches them.
- A power cut, phones, other systems and IL2CPP.
- The cause of F2.

All six questions and your five points are answered. No part is left open.
