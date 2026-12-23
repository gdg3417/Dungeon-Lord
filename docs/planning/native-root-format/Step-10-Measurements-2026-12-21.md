# Step 10 measurements

Measured on 2026-12-21 on the reference PC, in the Unity Editor (6000.3.2f1), with the production limits. Timings are measurements, not thresholds: the owner sets thresholds in A5 from the Windows player. The tests print these figures again on every run.

## 1. Record sizes at the content caps

Three saves, all at exactly 165 spatial records. "Full layout" is the fullest dungeon that native commands can build today: a basic room and a large chamber with every content slot filled, long corridors with three traps each, 113 stored items from rooms and corridors, two parties inside and full run history. The other two hold 143 stored items, nothing placed and one party inside.

| Record | Limit (B) | Full layout | Stored monsters | Stored corridor traps |
| --- | --- | --- | --- | --- |
| `primary` | 196,608 | 52,294 (27%) | 64,340 (33%) | 50,924 (26%) |
| `primary-floor` | 131,072 | 32,194 (25%) | 24,945 (19%) | 28,422 (22%) |
| `primary-history` | 40,960 | 10,982 (27%) | none | none |
| `runtime` | 81,920 | 18,298 (22%) | 21,448 (26%) | 23,034 (28%) |
| `runtime-floor` | 32,768 | 5,005 (15%) | 1,441 (4%) | 1,441 (4%) |
| `history` | 40,960 | 6,682 (16%) | none | none |
| `floor-page` | 24,576 | 611 (2%) | 611 (2%) | 611 (2%) |
| `expedition` | 139,264 | 31,469 (23%) | 44,166 (32%) | 14,086 (10%) |
| `apparatus` | 65,536 | 8,433 (13%) | 47 | 15,125 (23%) |
| `continuity` | 131,072 | 6,593 (5%) | 30,158 (23%) | 78 |
| `template` | 16,384 | 5,609 (34%) | 5,609 (34%) | 5,609 (34%) |
| Manifest | 8,192 | 2,619 (32%) | 1,136 (14%) | 1,136 (14%) |
| All records together | 4,194,304 | 362,239 (9%) | 231,593 (6%) | 194,097 (5%) |
| Files | 512 | 49 (10%) | 15 (3%) | 15 (3%) |
| Document | 1,376,846 | 175,292 (13%) | 104,058 (8%) | 108,472 (8%) |

**`expedition` was measured too low here.** These saves caught parties early. A party that has explored a full floor reaches 120,947 bytes, and the limit is 327,680 bytes since 2026-12-22 ([review fixes](Code-Review-Fixes-2026-12-22.md#3-f15-the-expedition-record-outgrew-its-limit)).

Every row is under half its limit. `primary` was measured against 96 KiB first, where it reached 65%. The owner raised it to 192 KiB on 2026-12-22. The [derivation](List-Counts-And-Stored-Items-2026-12-21.md#6-derivation) gives the worst cases.

**Behavior.** Every save compacted, reopened cold to the same bytes and continued exactly like a twin that never took the root. One more item over the record cap was refused with every file unchanged.

The full layout with full run history takes about 20 minutes, most of it to play ten runs, so it is a Soak case. Its figures come from its run on `4304f6b9`, before it was moved to Soak. That run passed every check except the half-limit check on `primary`. A shorter version with one finished run is in the regular tier.

## 2. Floor counts

**Five floors.** A real save with full floors was copied to five. The split reassembled exactly and every record stayed under half its limit; the largest share was `runtime-floor` at 16%. Stored items were not added here.

**500 floors.** With test-only limits, one changed floor rewrites the same five records at 5, 64 and 500 floors.

| Floors | Records rewritten | Bytes rewritten |
| --- | --- | --- |
| 5 | 5 | 29,415 |
| 64 | 5 | 46,348 |
| 500 | 5 | 48,028 |

The difference between 5 and 64 floors is the floor's page, which holds up to 64 floors. Between 64 and 500 floors it is 1,680 bytes of page references. Revision 2, section 9.6, estimated at most 1 KiB. The manifest does not grow with floors, because it holds no page list. The global monster and trap lists were left out: they grow with floors until P2 splits them.

## 3. How long a root publication holds the save (C10)

The coordination boundary covers revision 3, section 3.1, steps 3 to 11. Normal content: eight roots, 15 to 25 records.

| Phase | Normal, median ms | Normal, largest ms | Full layout, ms |
| --- | --- | --- | --- |
| Head check and sweep | 9 | 12 | 26 to 27 |
| Record writes | 20 | 33 | 7 to 28 |
| Re-read and hash | 8 | 10 | 20 |
| Candidate validation before staging | 64 | 82 | 222 to 250 |
| Stage and replace | 24 | 24 | 28 |
| Validated readback | 19 | 24 | 62 to 65 |
| Retirement of H1 evidence | 62 | 72 | 170 to 189 |
| Cleanup and new lease | 2 | 5 | 4 |
| **Whole boundary** | **210** | **about 250** | **570 to 580** |

- **Full layout** is the save with full run history and 49 records, two roots. With one finished run and 20 records it was about 305 ms.
- **Admissions.** An admission by itself took a median of 164 ms and at most 236 ms. The game runs publications on one thread, so an admission that arrives as a root starts waits for the whole boundary first.
- **Verification before the boundary** does not hold the save and is done in small steps. It took 0.8 to 2.1 s for normal content and 1.9 to 12.1 s for the full layout.
- **Not measured here.** The Windows player figures come from A5's route.

## 4. Play speed with a full layout, for A5

With the full layout, storage at the cap and two parties, processing one second of play took about 3.3 s in the Editor (ten publications of about 0.33 s each). With storage full, nothing placed and one party it took about 1.5 s, for five publications. At that rate the game cannot keep up with real time. This was recorded as an early warning for A5.

**Update, 2026-12-22:** the [speed investigation](Speed-Investigation-2026-12-22.md) measured this properly. An earlier version of this section said that the Editor is slower than a player build. That was wrong: a Windows player is about as fast.

## 5. Fork cost (D8)

Copying a coordinator's runtime through the codec took 0.26 ms, against 0.32 ms for a plain `JsonUtility` copy, which also leaves out the members Unity does not serialize.

## 6. Defect found: time stopped after a root while automatic visitors were scheduled

The first observation of a save with attractive content starts the automatic visitor schedule, and the transcript records that input. A root retires the transcript and keeps the schedule. The next observation looked for the recorded input, did not find it, tried to start the schedule again and was refused. From then on that save could never accept time.

Earlier root tests used light content that attracts no automatic visitors. The coordinator now answers whether its schedule runs. The defect is also on `main`, where the native path is inactive. Test: `H1FineARootWithARunningVisitorScheduleKeepsAcceptingTime`.
