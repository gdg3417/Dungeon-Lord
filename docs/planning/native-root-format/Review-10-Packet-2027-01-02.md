# Review 10: milestone 4, pull request B, the save format for five floors

For one independent reviewer. **This check comes before the format is built.** Nothing of it exists in the game yet. After the check the owner decides whether it may be built. The whole of pull request B gets its own review before the merge.

**Result on 2027-01-02: pass with corrections.** Part 1 may be built, and the owner said yes to it. The corrections F1 to F5 are part of this text now and marked with their number. Section 10 has the whole answer. This is not an approval to merge.

**Before you start, please confirm that you run at High effort, and say where you read it.** The class of work is High-Risk, because the save format changes.

## The questions

1. **Is the split right?** Every thing in exactly one part, and every part with one clear content (section 1).
2. **Does a party keep everything that its visit still needs,** now that it no longer keeps the whole dungeon (section 2)?
3. **Is the shorter visit result exact?** Nothing lost, and the screens unchanged (section 3).
4. **Are the limits right?** Please check the way of counting too: it differs from today in one point (section 4, open question A).
5. **Is the room for steps 3 and 4 enough,** and is it right to add no fields for them now (section 5)?
6. **Is it safe to leave out what section 6 names** when a save is read back?
7. **Is every damaged save refused,** with a fixed reason (section 7)?
8. **Are older dungeons treated rightly** (section 8)?
9. **Is the proof planned for part 1 enough** to show that play with two floors does not change (section 9)?
10. **May it be built?**

Please answer each question with yes, yes with corrections (list them, and say if each must be done before building), or no (with the reason).

**Not a question of this review: balance** (owner, 2026-12-30).

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/architecture-floors-three-to-five`, [#298](https://github.com/gdg3417/Dungeon-Lord/pull/298) |
| Start (`main`) | `9c521c9a8c44322c830a899a18ea786a8961cda4` (merge of PR #297) |
| **Code to look at** | **`27a58ad3`**: part 0 and the calculation of the sizes. Later commits change documents only |
| The calculation | `Assets/_Project/Tests/EditMode/FineFiveFloorLimitTests.cs`, test `TheSaveOfFiveFullFloorsStaysBelowTheLimitOfTheOwner` (runs in PlayMode) |
| Approved basis | [Design of step 2](../step-2-floors-three-to-five-design-2027-01-02.md), sections 5 to 7 and 14, and the [decision log](../decisions/gameplay-decision-log.md) |
| Today's format | `FineRecordKind.Version` 7, root `fine.root.occupied.v4` |
| New format | Version 8, root `fine.root.occupied.v5` |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: High-Risk |

**How a save works today and tomorrow:** one document (`save.json`) with the complete dungeon as text, and beside it a folder of records. Each record is named after its content, so equal content is stored once. A list in the document, the manifest, names every record that belongs to the save. This does not change.

## 1. The records

| Record | Today | New |
| --- | --- | --- |
| `template` | The dungeon without floors | The same |
| `primary` (text) | Everything that is on no floor, all stored things, all monsters and traps, and the latest visit | Everything that is on no floor, the achievements of the monsters, and the latest visit |
| `primary-floor` (text), one for each floor | Rooms, hallways, prices paid, contents and their places | The same, **and the monsters and traps of this floor** |
| `primary-storage` (text) | Does not exist | **New:** every stored thing with its condition and its price |
| `primary-history` (text), at most 10 | One visit | One visit in the shorter form |
| `runtime` (binary) | Everything that is on no floor, and the stored things | The same, without the list of floor knowledge |
| `runtime-floor` (binary), one for each floor | The floor with its contents, and the counters of the floor | The same **without the counters.** So a party and the dungeon can share one record while nothing was changed |
| `floor-condition` (binary), one for each floor | Does not exist | **New:** condition of each monster and trap of this floor, and where monsters stand that are away from their place |
| `history` (binary), at most 10 | One visit | One visit in the shorter form |
| `floor-page` | The records of up to 64 floors | The same, with `floor-condition` and the counters of each floor |
| `expedition`, one for each party | The party, and a reference to a complete copy of the dungeon | The party, and references to **its** floors only (section 2) |
| `continuity` (binary) | All monsters, places away, what visitors tell | Achievements, condition of the stored monsters and traps, what visitors tell |
| `apparatus` (binary) | All traps | **Goes away.** Traps are in `floor-condition` and `continuity` |

**Rules for the order, so that one dungeon always gives the same bytes:** floors in the order of their number, things on a floor and in storage in the order of their names (ordinal). Lists of the whole dungeon are put together floor by floor and then storage.

**A thing belongs to the part where it is now.** Its name can come from another floor, because a moved thing keeps its name.

**What leaves the save:** the old, empty list of floor knowledge (`sharedFloorKnowledge`).

## 2. What a party keeps

| Part | Content |
| --- | --- |
| Fixed from the entry | Number, members with level and elite, goal and its floor, what it had heard of each deeper floor, mana and heat at that moment, **whether there was a heat crisis (F2)**, the finished research, the time, and the floors that were open then (Z1). **For each of these floors the number of its rooms, and the kinds of things room by room in their order (F2).** The number decides if a visit is a full success, and the sums of the result are made for each room |
| Its floor versions | For each floor that is fixed for it and not finished: a reference to `runtime-floor`, a reference to `floor-condition`, and the exact place of each thing |
| The visit itself | Movement, fight, way back, map, loot and rewards, as today |
| Each finished floor | For each reached room: number, entered, left, cleared. For each thing: name, kind, class, level, what it was worth, and whether it was reached and beaten. The decision at a side branch and at the stairs. **The fingerprint of the floor, and for its side branch what was known of it at the entry and its fingerprint (F2).** They are compared before the dungeon learns from the visit |
| A finished party | Only its short report, as today |

**No longer in it:** the other floors, the stored things, the visits of the past.

**How many floor versions?**
- **Part 1** keeps today's play. A floor is still fixed at the entry, so a party has up to two versions.
- **Part 2** brings the new rule. Then it has one version, and for the second of the crossing both the old and the next floor. Both floors are then taken by this party, so **each floor is counted for at most one party.**
- **The rule for part 2 (F3):** when a party sets out for a floor, the facts of that floor replace those from the entry. Floors that it never reaches keep the facts from the entry. A test rebuilds a deeper floor with another number of rooms while the party is above it. The party clears everything, and the visit is a full success.

## 3. A visit result

Today a result names every room and every thing up to five times, each time with its explanation. The new form has a list of names, each name once, in ordinal order. Every other list holds numbers that point into it.

- It concerns the lists of things and explanations in the five summaries, and the found, carried out and lost loot.
- The order of each list and repeated entries stay. Reading gives back exactly the same object, so the screens show the same.
- A name that no list uses, a name twice, a wrong order or a number without a name is refused.
- The older way of playing keeps its form and its bytes.

## 4. The limits

**Counted for:** five floors of 60, 80, 115, 150 and 210 space, five parties with five members, ten past visits, 640 parts (Z2), 256 hallway tiles, and 320 things that visitors tell (`MaximumThings`, 154 today; the owner asked for at least 288).

**How it is counted**
- The entries are made by today's writers with the longest names and the highest values, where the new format keeps an entry.
- On each floor monsters, traps and loot each count at their own maximum. Together that is more than fits.
- All parts that a floor does not need count as rocks on this one floor, or as stored monsters, whichever is larger for the record.
- The measured movement and fight of a party grow with the floor and count twice.
- **Each limit of a record is at least twice its largest case.** For the whole save the owner decided that one and a half times is enough (F1).
- **Every version that a party keeps counts on its own (F1),** whatever stands in the dungeon now. The player may build while parties are inside. So five parties can each keep a full old floor while everything lies in storage.

| Record | Largest case, bytes | New limit | Today |
| --- | ---: | ---: | ---: |
| `template` | 5,413 (measured) | 16,384 | 16,384 |
| `primary` | 72,766 | 147,456 | 475,136 |
| `primary-floor` | 460,593 | 925,696 | 163,840 |
| `primary-storage` | 923,628 | 1,851,392 | |
| `primary-history` | 64,046 | 131,072 | 102,400 |
| `runtime` | 136,566 | 278,528 | 147,456 |
| `runtime-floor` | 129,025 | 262,144 | 32,768 |
| `floor-condition` | 43,876 | 90,112 | |
| `history` | 34,975 | 73,728 | 81,920 |
| `floor-page` | Below 3,000 for five floors, about 30,000 for a full page of 64 | 65,536 | 24,576 |
| `expedition` | 445,901 | 892,928 | 557,056 |
| `continuity` | 620,607 | 1,245,184 | 360,448 |
| `apparatus` | | | 65,536 |
| Manifest | About 3,000 with five parties inside and eleven finished ones | 8,192 | 8,192 |
| **The whole save** | **5,104,454** | **7,798,784**, 1.52 times | 6,815,744 |
| The document | 1,721,360 | 3,473,408 | 1,572,864 |
| Values in the document | 142,653 | 294,912 | 65,536 |
| List entries in the document | 75,730 | 163,840 | 32,768 |

| Number | New limit | Today |
| --- | ---: | ---: |
| Parts of a dungeon | 640 | 165 |
| Hallway tiles | 256 | 64 |
| Entries of one list | 640 | 256 |
| What visitors tell | 320 | 154 |
| Floors, parties inside | 5, 5 | 2, 2 |
| Past visits, parties, floor pages, floors on a page that a save may name | 100, 32, 8, 64 | The same |
| Files in the store | 512 (the largest case has 68 records, and the save before as many) | 512 |

**The whole save, counted again after F1.** Five parties are inside, and each keeps its own full floor. The table shows what else can stand in the dungeon at that moment. All other parts are stored monsters, which need the most room.

| Floors full now | Stored | With 185 rocks in each version | With every possible rock in each version | The limit is |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 605 | 4,642,454 | **5,104,454** | 1.52 times as large |
| 1 | 567 | 4,591,216 | 5,053,216 | 1.54 |
| 2 | 515 | 4,523,449 | 4,985,449 | 1.56 |
| 3 | 437 | 4,434,285 | 4,896,285 | 1.59 |
| 4 | 334 | 4,319,429 | 4,781,429 | 1.63 |
| 5 | 185 | 4,155,666 | 4,617,666 | 1.68 |

- **The column with 185 rocks** is the case that the reviewer named (about 4.6 million). There the limit is 1.67 times as large.
- **The last case is stricter.** The versions come from different moments. So each of them can hold every rock that the dungeon may own beside one full floor: up to 551 on floor 1 and 440 on floor 5.
- **Stored** is a little more than the 585 of the reviewer, because closed floors can lose their last room too.
- **A rock in a version** counts with its measured size in the binary record, 199 bytes, and with its place. My first count used the longer size of the text, 282 bytes. With that size the strictest case would have been just below one and a half times.
- **Owner decision (F1):** the limit 7,798,784 stays. For the whole save, and only for it, one and a half times the largest case is enough. If the count falls below that while building, I stop and report.

**Larger than one list:** stored things can be up to 629. That is why a list may hold 640 entries. The longest list of one floor has 101 things without rocks.

**Only for the dungeon that the player plays.** The numbers for parts and hallway tiles stand in `save_spatial_migration_limits.json` today, which the older way of playing shares. They move into `fine_store_limits.json` for the new format. The limit for the raw bytes of a document (2,753,692 today) is also shared and smaller than the new document limit, so the new format gets its own. The older way of playing keeps all its numbers.

## 5. Columns, rocks and floor reports

| What | Included in the format now? | Counted in the limits? |
| --- | --- | --- |
| **What visitors tell of each thing** | **Yes,** as today, with up to 320 things | Yes |
| **Columns and low rocks** (step 3) | **No fields of their own.** They will be owned things like the others. An owned thing already has a place, a direction and a price paid. Step 3 adds their kinds | **Yes.** Each is one of the 640 parts. Up to 440 of them on floor 5 beside its full contents |
| **Floor reports** (step 4): visits, deaths, retreats, loot carried out, reasons for going on or leaving | **No.** The design of step 4 says exactly what is saved | **Yes,** 1,216 bytes for each floor: eight numbers, and sixteen reasons with a name and a number |
| Intermediate Chamber, Flooded Basic Room | No. A room is saved with the name of its kind | Yes. The chamber was part of the search for the fullest floor |
| The second family | No new fields known | Yes, 64 names of 64 letters in each visit result |

**Why no fields now:** the owner decided on 2026-12-28 to save only what can be named exactly, and that another change of the format is allowed during development. Each step needs a new dungeon anyway, because its rules change.

## 6. What is left out when a save is read back

**Never left out, in every save:**
- Each new or changed record is written, read back from the disk and compared byte for byte.
- The document is written, read back and compared byte for byte, and only then replaces the old one. The save before is kept.
- Each new or changed part is decoded and compared with the running dungeon.
- The manifest is read back, and every record that it names must exist.
- All checks between the parts (section 7) run on the whole dungeon.

**Left out while playing, only for a part whose bytes did not change since it was proved in this session:**

**What "unchanged" means (F4):** the bytes that this save has freshly written from the running dungeon equal the proved bytes. A mark that a floor was not touched is never enough. In all tests the complete check of today runs as well.

| Left out | Why it is safe |
| --- | --- |
| Decoding an unchanged floor, storage or party again | The same bytes give the same content. They were decoded and compared when they were new |
| Decoding old visits again | A visit never changes after it is saved |
| Checking the same content a second and third time within one save | Today one save decodes its records more than once |
| Comparing the unchanged **files** before the save counts | It moves **behind** that moment. Then each unchanged file is compared as today, and a damaged one is replaced from memory. **The conditions of F4:** a missing file is still found before the save counts. The later comparison ends before the next save counts and before the game closes. If a file cannot be repaired, the list of proved parts is emptied and the player is told, as with a failed save |

**A part counts as proved** only after the full check when the game was opened, or after it was written, read back and compared in this session. This list lives only in memory. After any failed or unclear save it is empty, and the next save checks everything.

**Nothing is left out when the game is opened.** Every record is read from the disk and checked.

**What gets measured first:** which part of today's pause takes how long (design, section 7). A row of this table is built only if it saves noticeable time.

## 7. Damaged saves

Refused as today, and the save before is offered. New checks, each with its own fixed reason:

| Damage | Reason |
| --- | --- |
| A thing on two floors, or on a floor and in storage. **Also inside each version of a party (F5)** | `fine.root.thing_twice` |
| A thing with a condition or price, but on no floor and not in storage, or the other way round. **Also inside each version of a party (F5)** | `fine.root.thing_missing` |
| A record of another floor | `fine.root.floor_mismatch` |
| More than five floors, a gap, or a different number in two places | `fine.root.floor_capacity` |
| A party that **stands** on a floor that does not exist, two parties that stand on one floor, or a party on a floor that was closed at its entry **(F5)** | `fine.root.party_floor` |
| A finished floor of a party without its facts, or facts of a floor that it never reached | `fine.root.party_facts` |
| A wrong list of names in a visit | `fine.root.visit_names` |
| More parts, tiles, entries or bytes than allowed | The reasons of today |

**What `fine.root.party_floor` does not refuse (F5):** it looks at where parties stand, not at the versions that they keep. In part 1 a party on floor 1 and a party on floor 2 both keep a version of floor 2, and that is valid. A floor that was closed meanwhile still exists for the party that stands on it.

## 8. Older dungeons

There is no upgrade, as in every step before. Formats 3 to 7 are recognised, kept byte for byte, and a new dungeon is offered. For format 7 a real dungeon is kept as test data (`native-save-format-7.zip`): two floors, 12 finished visits, a stored Skeleton and running research, once empty and once with two parties inside. Today's game opened both copies again after they were written. It joins `H1FineADungeonOfTheFormatBeforeIsKeptAndANewOneStarts` when the number becomes 8.

## 9. How part 1 will be proved

1. **Unchanged play:** the same dungeon plays once with saving and opening every second and once without. Both must be equal at each step, as in today's tests, with two floors, two parties and changes while they are inside.
2. **The same results:** the fixed comparison visits and screens of today must not change. The one fixed save text changes, and its difference is explained line by line.
3. **Each part alone:** a change on one floor rewrites only the records of this floor, the page, and what names them.
4. **Every refusal of section 7,** with a damaged save for each.
5. **The limits:** this calculation moves into `FineRootLimitDerivationTests`, with the real writers of the new format. If a number is then larger than in section 4, I stop and report it.
6. **Five artificial full floors** go through writing and reading before floor 3 is switched on. The same dungeon measures memory first, as the owner asked. If one of the ten limits is missed, the owner hears it before pull request B is finished.
7. **After F1:** every party keeps its full version, then all floors are emptied, and the game saves and opens the save again. First with two floors in the game and with five artificial floors in the records, and with five real floors in part 3.
8. **A missing list and an empty list** in a visit result stay different, or a missing one is refused when it is written (answer to question 3).

## Open questions of the author

| | Question | My recommendation |
| --- | --- | --- |
| A | **Counting the whole save.** Today every record except the parties counts at its full limit. A part is either on a floor or in storage, so that counts the same parts several times. With the new limits that would be more than 14 million, although such a dungeon cannot exist. May I count the 640 parts only once and then double the sum? | Yes. Each limit still stands at twice its largest case, and so does the sum |
| B | **Comparing unchanged files after the save counts,** instead of before. For a short moment a save could name a file that another program damaged. It is then repaired from memory. May it move? | Yes, if measuring shows that it saves noticeable time. Otherwise it stays where it is |
| C | **The 2.5 percent to the owner's limit.** Is that enough? | Yes. The count already holds more than can stand in a dungeon. If step 3 or 4 needs more, the texts for each room in a visit result can become shorter |

## Tests of this state

Part 0 and the calculation, at `27a58ad3`:

| Run | What | Passed | Skipped | Failed |
| --- | --- | ---: | ---: | ---: |
| `0102-083844-s2keep7` | Writing the kept dungeon and opening it again, E | 1 | 0 | 0 |
| `0102-084505-s2part0e` | Three of the four new tests of part 0, E. The fourth passed in the run before | 3 | 0 | 0 |
| `0102-084834-s2limits3` | The calculation of section 4, P | 1 | 0 | 0 |
| `0102-084933-P-rest-s2part0` | Everything in no other group, P. The four new tests and the calculation again | 3,050 | 2 | 0 |
| `0102-085723-E-rest-s2part0` | The same group, E. The four new tests of part 0 again | 2,075 | 1 | 0 |

The first three runs started before the commit, so `inputs.json` names the commit before it and lists the changed files. After the third run only a comment in the calculation changed.

**Failed first:** the new tests of part 0, twice (`0102-083655-s2part0c`, `0102-083943-s2part0d`), and the calculation once (`0102-084800-s2limits2`). All were mistakes in the new tests. The game showed no fault.

**Not run again:** the other groups. Part 0 changes one line of the game, in the older way of playing, and the two general groups cover it. All groups run before the review of the whole pull request.

E is EditMode, P is PlayMode. Every run folder is in `PR-architecture/runs` of the author's evidence folder, outside the repository.

## 10. The answer of the review, 2027-01-02

**Pass with corrections. Part 1 may be built.** No new review round is needed for the corrections. Each of them stands in this packet and in the design before its part is built.

| Question | Answer |
| --- | --- |
| 1, 5, 8, 10 | Yes |
| 2 | Yes, with F2 and F3 |
| 3 | Yes. A missing list and an empty list stay different, or a missing one is refused when it is written |
| 4 | Yes for each record. For the whole save with F1 |
| 6 | Yes, with F4 |
| 7 | Yes, with F5 |
| 9 | Yes, and the tests of F1 and F3 |
| A | Yes for what stands and is stored now. The versions that parties keep count separately (F1) |
| B | Yes, only if it saves noticeable time, with the conditions in F4 |
| C | Yes, but see F1 |

The reviewer ran on Opus 5.6 and cannot see an effort setting, so High is not confirmed. The owner said yes to building the save format with these corrections. That is not an approval to merge.
