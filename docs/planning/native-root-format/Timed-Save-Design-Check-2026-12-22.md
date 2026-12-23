# Timed Save Design Check 2026-12-22

(Text copy, made by the supervision chat, of the project doc `claude/Timed Save Design Check 2026-12-22.md`. The project doc is authoritative if they ever differ.)

One read-only check of `docs/planning/native-root-format/Timed-Save-Design-2026-12-22.md`, by the same independent design review chat that reviewed the root format. Prepared 2026-12-22, 10:12 AM CT. No code, no pushes, no GitHub comments, no Unity.

## 1. Setup and inputs

| Item | Value |
| --- | --- |
| Effective model | Opus 5.6 (`claude-opus-5-6`). Earlier checks in this chat ran on Opus 5.5 |
| Effective effort | High, as stated by the owner. The chat does not show the label, so this is not independently confirmed |
| Classification | Independent design check, high risk (saves, crash recovery, threads). Not a merge verdict |
| Fallback, substitutions | None |

| Input | Verified |
| --- | --- |
| PR #290 head | `7cfa91c5551adcf439cad42e715551165031d828`, still the head on GitHub at the time of writing |
| Design | SHA-256 `fa8333ef504d632712ad5fdd591c7a4bd757010eb0b80657bbc49fc8da7ba27c`, the value recorded in the supervision chat's handover |
| Also read | Prototype source (both files), speed investigation, native registry, the 2026-10-24 rollback policy, the H2 eligibility amendment, Specs 17 and 28, and the current save, receipt, record store, draft, clock and simulation code |

Line references are at that commit. Unless stated otherwise, source files are in `Assets/_Project/Scripts/Gameplay/DungeonSpatial/`.

**Correction to my own earlier review.** My 2026-12-18 check called reading every record at every publication "fine now". The speed investigation showed it was a main cause of the slowdown. I had not measured it and should have said so.

## 2. Verdict

**Ready with listed corrections.** The direction is right: save the whole finished dungeon every few seconds, prove it by reloading it, and stop replaying history. It is simpler than today's path, and it protects the player better.

- **Seven text corrections before code** (M1 to M7). None needs a redesign or changes the save format.
- **One test correction inside PR 1** (M8).
- **One contract for the previous-save fallback** (M9), written now and built in PR 2.
- The most serious is M1: as written, one crash point would leave a save that refuses to open.

## 3. Must fix

### M1. The write order can leave a save that refuses to open

- **Where:** design section 3, steps 4 and 5. The new document is written under a temporary name first, and the pending receipt second.
- **Problem:** today's recovery refuses to open a save if it finds a staged document that no receipt names (`FineAcceptedInputReceipt.cs:221-228`, `:425-427`). An existing test requires that refusal (`H1FineInputReceiptRetainsUnrelatedCanonicalRecoveryEvidence`). Today's code avoids the case by writing the receipt first. With the new order and the existing file names, a crash between steps 4 and 5 leaves the old save intact but locked.
- **Fix:** write the pending receipt first, as today, then the staged document. The alternative is a temporary name that recovery knows and safely deletes. Also run the receipt's own check (that it follows the current one) before step 6, because opening requires it.

### M2. "The save failed" is not always true

- **Where:** section 3, "If the save fails, the action did not happen and the player is told."
- **Problem:** an error after step 6 means the new save is already on disk. If the game reports failure and continues from the old state, the action reappears after a restart, or the next save no longer follows the one on disk. This is the one path that could show an action or payment as undone when it was not.
- **Fix:** three results, not two. After any error at step 6 or later, read the document on disk:
  - It is the new one: the action succeeded. Finish the receipt.
  - It is the old one: the action failed. Tell the player.
  - It cannot be read: stop the dungeon, say so, and offer retry. Do not claim either result.
- Every retry must first settle a leftover pending receipt. The current code refuses to publish while one exists (`FineRecordStore.cs:482`).

### M3. Repairing a damaged record contradicts the current store code and rules

- **Where:** section 3 step 3 and section 7, "rewritten from memory".
- **Problem:** the current code first reads every record of the save on disk and stops on any damage (`FineRecordStore.cs:484`). If a damaged record belongs to the current save, it refuses to replace it (`:600-601`). One damaged file would therefore block every later save, and after 30 s stop the dungeon, although the correct bytes are in memory.
- **Fix:** state that when the correct bytes are in memory, the game replaces the damaged file and continues. **Drop the quarantine step for this case.** It keeps a copy that is useless to the player, and at 16 copies it blocks saving. Amend the registry's store text to match.

### M4. Open construction drafts would be lost at the next save

- **Where:** section 3 ("an unfinished construction draft keeps its own existing file"), section 4 and the section 7 test that an open draft still opens.
- **Problem:** native drafts are tied to the exact bytes of the save they started from (`DetachedCanonicalWriteAuthority.cs:831`, `:892`, `:958`, `:968`; `FileDungeonDraftStore.cs:344-345`; `FineNativeBootstrap.cs:1023`). Every timed save changes those bytes. A draft that is open for more than about 5 seconds becomes unreadable, and the only choice left is Discard. A crash has the same effect. The inactive native path already has this problem at every event, so the design did not cause it, but it relies on drafts surviving.
- **Fix:** tie a native draft to the dungeon's layout and placed content, which only player actions change. Schema 23 already works this way (`UI/ProductionDungeonController.cs:503`). The field stays a 64-character digest, so the draft format does not change, only what is hashed. Recheck price and vacancy when the draft is applied.

### M5. One owner for everything that is saved, and a watcher on the main thread

- **Problem 1:** the design says one thread changes the dungeon. The save also holds research, resources, heat and other values that main-thread code edits directly today (for example `Core/GameRoot.cs:1341`, `:2176-2182`). In the native path such a change would be missed or overwritten by the next background save. That is a lost player action.
- **Fix 1:** state that every change to a saved value goes through the dungeon thread as an action. PR 2's integration must list each main-thread write and route it or show it is not saved.
- **Problem 2:** the 30-second limit on unsaved play is described as part of saving. If the dungeon or saver thread itself fails or hangs, nothing enforces it, and play could continue unsaved with no limit.
- **Fix 2:** the main thread checks the age of the last completed save and whether both threads are alive. It stops play and shows the message. Say what the player sees if one event fails every time: the dungeon stops with a message, the last good save stays, and the game does not retry forever.
- **Fix 3:** correct section 10. `FineExactRuntime` already has a lock (`FineExactRuntime.cs:85`) and is not the unsafe part. The real points to check are the main-thread writes above, rule files loaded through `Resources.Load`, which must be loaded before the threads start, and the qualification counters in `Core/ForegroundQualificationMetrics.cs`, which are not thread-safe when enabled in development builds.

### M6. Clock changes and dropped time

- **Problem 1:** today's clock code refuses if the PC clock has moved backwards at all (`Services/TimeService.Foreground.cs:96-97`), and section 8 says the wall boundary may not move backwards. Windows adjusts its clock routinely. After even a small backwards step, every save and player action would fail until the clock catches up, and after 30 s the dungeon would stop.
- **Fix 1:** the saved wall time is the later of the last saved wall time and now. Play time comes from the steady internal clock. A clock change never blocks a save. No time can be earned twice, because the saved time never goes back.
- **Problem 2:** the design lets a slow PC drop time beyond 2 s. The registry says no eligible elapsed time may be lost (line 66). The design does not say what is saved for the dropped time.
- **Fix 2:** state that dropped time is gone: it is not simulated and does not come back later as absence. Save the real wall time with the simulated dungeon time. Amend the registry sentence.

### M7. Section 8 leaves conflicts in the rules

The proposed wording matches the design except where noted. These rows are missing or need a change:

| Where | Conflict | Change |
| --- | --- | --- |
| Registry lines 60 and 61 | "A root is captured from the causal coordinator and never from a fork" stays in force. The design saves from a copy. | "A timed save is captured from one complete copy of the running dungeon." |
| Registry line 35 | The receipt section also says that a root keeps its predecessor's identity, horizons and wall time | Same relaxation as the proposed "existing H1 authority" row |
| Registry lines 19 and 21 | Draft baseline and predecessor commit; "must preserve replay rights" | Match M4, and the no-replay decision |
| Registry line 64 | Replay may be unavailable only for runs admitted before a root | "Detailed playback of native runs is not available. Reports and Analysis stay." |
| Registry line 66 | The proposed row replaces "verify, catch up, compare and swap" but does not say what happens to the no-lost-time sentence | Match M6 |
| Registry store text (line 76) and revision 3 section 3 | Quarantine, refusal on damage and the old publication order | Match M1 and M3 |
| Spec 28, 5.1 | The new text replaces the only general interval rule with a native-only one | **Add** the native sentence and keep the existing one |
| Spec 17, section 4 | "Save scumming is prevented", while section 6 admits that closing the game by force can undo a few seconds | Add one sentence: up to one save interval of automatic play may be undone; player actions may not |
| Clock policy D6, `Docs/planning/h1-f2-time-provenance-paired-cuts.md` line 16 | Backward clock readings "fail closed" | Native exception, matching M6 |
| Design section 10, second row | "The comparison is against the running dungeon" | It is against a copy of it. See question 2 |

### M8. Two proofs are missing, and one number is too low

- **The "same gameplay" proof did not use threads.** In the prototype, the equality test ran on one thread (`Equal`). The threaded test (`Worker`) measured time only and never compared its final state. Add a test that runs the real threaded path, with saves and player actions, and compares the final state with a single-threaded run.
- **The action time never included waiting.** I replayed the prototype's schedule: in all six cases I ran, none of the 8 actions found a save already running. Correct "0.15 to 0.35 s" (see question 7), and measure an action requested just after a save starts.
- **Add these tests:** each crash point in M1's new order; an error after the replacement (M2); a damaged record that belongs to the current save (M3); a draft left open across several saves and a crash (M4); a clock moved back (M6); and a failed or hung background thread (M5).

### M9. Previous-save fallback: write the contract now, build it in PR 2

The owner made this required before activation. Section 9 calls it "one small file". It needs a few rules, because PR 1's cleanup already keeps the previous save's records:

1. **Files:** the previous document and its receipt, under fixed names reserved now, so the folder-set tools, deletion and cleanup know them. Write them completely before step 6 of the next save.
2. **Cleanup** keeps the records of both saves, also after a restart. An in-memory list is not enough.
3. **Never automatic.** It is offered only when the newest save cannot be opened, and only if the older one passes the full opening check. The refused files are kept.
4. **Honest message.** The older save can lack a confirmed player action. The player must be told that the last few seconds, including building, may be missing.
5. **Known limit.** Both saves share unchanged records. If a shared record is damaged while the game is closed, both fail. I do not ask for more than stating this. If the owner wants cover for it, one full copy made when a save opens successfully (about 0.25 to 0.6 MB) is the simple answer.

## 4. Answers to the questions

### Q1. Can a crash, power loss or failed write harm the save?

| Harm | Answer |
| --- | --- |
| Save will not open | **Yes, as written:** a crash between steps 4 and 5 (M1). With M1 fixed, I found no other crash point that causes it. Later damage to the disk still can, which is what M9 is for |
| Two saves mixed | No. The document names every record by its digest, and one atomic step switches saves |
| Reward duplicated or half applied | No. Rewards, runs and resources are in one document |
| Acknowledged player action lost | Not by a crash. **Possible** through a change that bypasses the dungeon thread (M5), or by choosing the fallback (M9). An uncertain result can be reported wrongly (M2) |

### Q2. Is reload and compare a safe replacement for replay?

**Yes.** Replay proved that history leads to the saved state. A save that never replays history does not need that. Reloading the exact bytes and running the opening check tests what the player depends on. What it can miss:

- **Something the copy itself drops.** Both sides of the comparison come from the same copy. This is acceptable: the running dungeon is copied the same way at every event, so a loss would show in play at once, and an existing test fails when a runtime field is not covered. No extra check during play is needed.
- **A wrong but consistent result,** for example from a rule bug or two threads touching the same data. It would be saved as it is. The threaded test in M8 is the protection.
- **Different behaviour after reload** from a value that is not compared. The 2, 5 and 10 s reload tests cover this. They must include building, room edits and opening the second floor.

### Q3. Is the background-thread plan sound?

**Yes on Windows, with M5.**

- **Copies and shared data:** the copies I read are complete, and what they share is not changed afterwards. I did not trace every type.
- **Pause:** sound. On phones the system allows only a few seconds, so the wait needs its own limit. Stopping the wait is safe, because only automatic play is lost.
- **Quit:** sound. Mark both threads as background threads, so a stuck save cannot keep the game's process alive. That matters because of the known Windows shutdown hang.
- **IL2CPP:** nothing in the plan is unsuitable, but it is unproved, since the prototype ran on Mono. Run the planned Player self-check on a background thread. The comparison reads fields by reflection, so the existing `link.xml` protection must stay.
- **Phones:** the native path cannot save there at all today. Only Windows has a supported file system (`WindowsSpatialMigrationFileSystem.cs:44`). That is existing scope, not a fault of this design.
- **Memory clean-up pauses** affect every thread. The prototype had little else in memory, so measure this in the real game.

### Q4. Is each removed or reduced check safe?

| Section 5 row | Ruling |
| --- | --- |
| Run every event twice | Safe to remove, kept as a test |
| Copy before each event | Keep |
| Read all record files | Safe at once per save and at open, with M3 |
| Full rules check | Safe at once per save, if it is the same check that opening runs, including the receipt (M1) |
| Build the save at every event | Safe |
| Verify a root by replay | Safe (Q2) |
| Capture both copies again | Safe |
| Read the document 17 times | Safe |
| Second copy of the old document | Safe for PR 1, which is inactive. **It must return as the M9 fallback before activation** |
| Drive, folder and path checks | Safe |
| Receipt, second-copy lock | Safe to keep |
| Rebuild the screens' data | Safe |

**Safeguards the design still has that do not protect a player:**

- **Quarantine of a damaged record** when the right bytes are in memory. It can block saving. Drop it (M3).
- **Drive and folder check at every save.** Once at open is enough. If the drive disappears, the write fails anyway.
- **Path check for every record at every save.** The same reasoning applies.
- **Comparing the same runtime data several ways.** The comparison uses JSON text, encoded bytes and a field-by-field walk (`FineDetachedForeground.cs:2532-2552`, `FineDetachedForeground.OccupiedRoot.cs:863-879`). The field walk covers the runtime part. Keep the others in tests, and measure the saving.
- **The receipt.** With one atomic switch and a document that names its records by digest, it adds little for a player. It costs about 5 ms. Removing it would reopen the approved recovery rules, so I recommend keeping it and not extending it.

### Q5. Does section 8 match the design?

Mostly. M7 lists what is missing. I searched the registry, Specs 17 and 28, the H2 documents and the development rules for conflicts, not every specification.

### Q6. Are the settings outside saves and rules hashes?

**Yes.** The rules hash is built from a fixed list of inputs (`RecoveryContextIdentity.cs:14-86`). A new file is not included unless someone adds it. Three notes:

- The interval has one indirect trace. A manually started run records the digest of the save before it (`FineDetachedForeground.cs:1490`), so that identity differs between intervals. It does not change gameplay: the party comes from the run number (`:1468`). The interval tests must allow that difference.
- The lag limit decides how much play a slow PC gets. It does not change any rule.
- Removing the old root threshold does change the rules hash once. Doing it now is right, and test saves must be regenerated.

### Q7. How long can a player action wait?

If a save has just started, the action waits for that save and then for its own.

| Dungeon | No save running | Save just started, worst case |
| --- | --- | --- |
| Early | about 0.15 s | about 0.34 s |
| Typical | about 0.19 s | about 0.41 s |
| Full | about 0.36 s | about 0.84 s |
| Five floors, estimate | about 0.5 to 1 s | about 1 to 2 s |

These are calculated from the prototype's medians and longest saves. Add up to about 0.08 s if a slow adventurer decision is running.

**Acceptable at two floors,** if the button shows a pending state at once. **Not good enough at five floors** without S1 below.

### Q8. What must be decided now for five floors or later?

**No additional save format change is needed in this PR.** I expect five floors to fit the current format with new limit values and a new capacity constant. Milestone 4 must measure that. To avoid a surprise:

1. **Keep the approved pre-release root version (P2)** and put every remaining format change into it. It is the last one that needs no conversion of player saves.
2. **Reserve the fallback file names** (M9) and **settle what drafts are tied to** (M4) now.
3. **Decide before public release how a game update opens older saves.** Today a native save opens only with exactly the same rules hash (`FineNativeBootstrap.cs:173`). Any balance change after release would make every player's save refuse to open. Finished-state saves make this much easier to solve, probably without new bytes, but someone must own it. Record it as a public-release blocker beside P2.
4. **Correct one expectation in section 2.** Splitting the save by floor is described as a cure for the five-floor time. P2 splits what is stored. The game would still build, reload, compare and check the whole dungeon at every save, and that is most of the time. Meeting the five-floor target needs separate work, such as checking only the records that changed. That should need no format change, because records are already named by their content.

## 5. Suggestions (not required)

- **S1. Let a player action cancel an automatic save that is still in step 1.** Nothing is on disk yet, and the action's own save contains everything. Most of the save time is step 1, so the worst wait drops to roughly one save.
- **S2. Save actions together** when several are waiting, so three quick clicks need one save instead of three.
- **S3. Retry a failed action save once or twice at once** before telling the player it failed. Virus scanners can briefly lock a file on Windows.
- **S4.** Stop both threads when play mode ends in the Unity Editor, so they do not keep running between test sessions.

## 6. The owner's five approvals

| # | Approval | Result of this check |
| --- | --- | --- |
| 1 | 5 s default | Supported |
| 2 | Section 8 wording | Supported with M7 |
| 3 | Results shown before they are saved | Supported. No harm beyond the accepted rollback |
| 4 | No detailed replay of finished native runs | Supported. Registry line 64 must say so (M7) |
| 5 | Fallback required in PR 2 before activation | Supported, with the M9 contract |

## 7. Limits of this check

- Reading only. Nothing was compiled or run in Unity. Times are the prototype's.
- M1, M3 and M4 come from reading the current code. They hold if the new save code reuses it, which the design implies but does not state.
- I did not trace every type shared between threads, and I did not read every specification.
- The design corrections do not need another full review round. The implementation still needs its own independent review before merge.
