# Speed investigation, 2026-12-22

Owner request of 2026-12-22, before the review packet. Measurement only: no optimization, and no production code change. It follows up the warning in section 4 of [the step 10 measurements](Step-10-Measurements-2026-12-21.md).

## 1. Result

- **No dungeon keeps up with real time on this branch**, not even an early one. A Windows release player needs 1.31 s of processing per second of play for the early dungeon, 1.60 s for the typical one and 4.05 s for the full one.
- **This PR made play slower than `main`:** by 62% (early), 59% (typical) and 42% (full). Before a save's first root the two are about the same (within 10% over a 5-second warm-up).
- **`main` does not keep up either.** It needs 0.81, 1.00 and 2.86 s, before root verification and with nothing left over for drawing frames.
- **Main cause of the slowdown:** each publication re-reads and re-checks every record file of the root about 13 times. Records exist only on this branch.
- **Main cause overall:** the game does a complete, separately verified save at every event, 6 to 11 times per second of play.
- **A player build is not faster than the Editor.** The step 10 document assumed it would be. That was wrong.

No player is affected, because the native path is inactive.

## 2. What was measured

| Dungeon | Layout | Play measured |
| --- | --- | --- |
| Early | One floor, one room, one monster, one trap, one loot item, one party at a time | 90 s |
| Typical | Two floors, two basic rooms, 8 placed items, 4 stored, up to two parties | 120 s |
| Full | The step 10 adverse layout: two full floors, 30 placed, 113 stored (165-record cap), one finished run, two parties | 60 s |

Each run starts after the save's first root, so records exist on this branch. This branch is `66adb81b` and `main` is `5f26b1a4`. Both ran the same scenarios and made the same number of publications.

- **Machine:** the reference PC (i7-12700KF, 32 GB, NVMe SSD), Unity 6000.3.2f1, Mono backend.
- **Builds:** Editor (Release code optimization), Windows release player and Windows development player. The tables use the release player unless they say otherwise.
- **Repeat:** the early and typical player runs were repeated. The means agreed within 2%.

## 3. Processing time per second of play

"Per second of play" is all publications in that second, without root work. A root happened about every 45 s, and its cost is spread over the play before it.

| Dungeon | Side | Publications per second | Mean time per publication | Per second of play: mean | 95th percentile | Maximum | Root work, spread | Total |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Early | This branch | 6.0 | 217 ms | 1,307 ms | 1,695 ms | 1,870 ms | 151 ms | **1,458 ms** |
| Early | `main` | 6.0 | 134 ms | 807 ms | 1,013 ms | 1,073 ms | 162 ms | **969 ms** |
| Typical | This branch | 5.9 | 271 ms | 1,601 ms | 2,258 ms | 2,418 ms | 219 ms | **1,821 ms** |
| Typical | `main` | 5.9 | 170 ms | 1,004 ms | 1,384 ms | 1,489 ms | 229 ms | **1,232 ms** |
| Full | This branch | 11.2 | 363 ms | 4,054 ms | 6,177 ms | 6,757 ms | 380 ms | **4,434 ms** |
| Full | `main` | 11.2 | 256 ms | 2,856 ms | 4,381 ms | 4,789 ms | 417 ms | **3,273 ms** |

A total of 1,000 ms uses all of one processor core. The game also has to draw, so the real budget must be well below that. The owner sets that number in A5.

**Mean per second of play in each build, without root work**

| Dungeon | Editor: branch / `main` | Development player: branch / `main` | Release player: branch / `main` |
| --- | --- | --- | --- |
| Early | 1,259 / 752 ms | 1,326 / 835 ms | 1,307 / 807 ms |
| Typical | 1,515 / 932 ms | 1,623 / 1,039 ms | 1,601 / 1,004 ms |
| Full | 3,794 / 2,646 ms | 4,155 / 2,983 ms | 4,054 / 2,856 ms |

**Visible stutter.** Writing one publication is a single uninterrupted step. Its median on this branch is 212 ms (early), 238 ms (typical) and 308 ms (full), against 101, 118 and 187 ms on `main`. Several happen each second, so play would visibly stutter even if the totals fitted.

**Roots.** Verifying a root takes 6 to 17 s of work on both sides and can be spread over frames. Publishing it cannot: that takes 300 to 408 ms here and 104 to 208 ms on `main`.

## 4. Where the time of one publication goes

Median of each part, in ms, for one event publication. These are from the development player, because the release player has no counter for validation time. Each part is its own median, so a column does not add up exactly to its total.

| Part | Early: branch | Early: `main` | Typical: branch | Typical: `main` | Full: branch | Full: `main` |
| --- | --- | --- | --- | --- | --- | --- |
| Simulation, including the second execution that checks it | 15 | 20 | 30 | 35 | 18 | 24 |
| Codec and building the save document | 22 | 25 | 22 | 26 | 34 | 42 |
| Validation | 40 | 28 | 48 | 36 | 79 | 75 |
| Readback: save document | 12 | 13 | 12 | 13 | 13 | 13 |
| **Readback: record files** | **48** | 0 | **54** | 0 | **45** | 0 |
| **Path safety checks** | **54** | 4 | **59** | 5 | **51** | 5 |
| File writes and moves | 6 | 6 | 6 | 7 | 6 | 8 |
| H1 evidence (receipt) | 7 | 7 | 7 | 8 | 8 | 8 |
| Drive and folder checks | 20 | 21 | 20 | 21 | 20 | 21 |
| Other processing while publishing | 23 | 22 | 32 | 31 | 91 | 66 |
| **Whole publication** | **243** | **142** | **288** | **181** | **372** | **266** |

- **File writes are not the problem.** The smaller save document makes simulation and codec work faster on this branch.
- **The added cost is the disk closure check** (design revision 3, section 4). It runs at every readback, about six times per publication, and reads each record twice each time. The early dungeon has 24 records, which gives 312 record reads and 670 path checks per publication.
- The check of revision 2 noted these reads and accepted them as "fine now". They had not been measured then.

### What grows

| As this grows | Time per publication | Which parts |
| --- | --- | --- |
| Record files (run history and expeditions add them) | About 4 ms per record. This branch only | Record reads, path checks |
| Placed content, 0 to 30 items | 122 to 148 ms, idle dungeon | Validation, codec, other processing |
| Stored items, 0 to 113 | 156 to 226 ms, idle dungeon | Validation, codec, other processing |
| Transcript, 6 to 186 inputs | 76 to 82 ms, idle dungeon without roots | Slight: 0.04 ms per input, the same on `main` |
| Nothing: fixed cost, even in an empty dungeon | About 70 ms on both sides before a root | Drive checks, document and receipt reads |

- **Transcript length is not a cause.** The slope is close to the earlier estimate of 0.055 ms per record, and roots keep the transcript short.
- **More floors will make this branch slower**, because each floor adds records. The five-floor MVP was not measured.

## 5. Does each dungeon keep up?

| Dungeon | This branch | `main` |
| --- | --- | --- |
| Early | No: 1.46 times the time available | Only just: 0.97, with almost nothing left for drawing |
| Typical | No: 1.82 times | No: 1.23 times |
| Full | No: 4.43 times | No: 3.27 times |

## 6. Options

The figures are estimates calculated from the recorded publications. Nothing was built or tried. Totals include root work.

| | Early | Typical | Full |
| --- | --- | --- | --- |
| Today | 1,458 ms | 1,821 ms | 4,434 ms |
| Option 1 | about 990 ms | about 1,240 ms | about 3,370 ms |
| Option 1, one check per publication | about 1,070 ms | about 1,340 ms | about 3,550 ms |
| Options 1 and 2 | about 830 ms | about 1,080 ms | about 3,050 ms |
| Options 1 and 3 | about 450 ms | about 620 ms | about 1,180 ms |

**Option 1. Check the record files only when they can have changed.** Run the full disk check when a save opens and when a root is published. An ordinary publication does not change the root or its records, so it would check the document only.
- **Gain:** back to about `main`'s speed. The estimate removes only file reads and path checks. The check also hashes and decodes each record, so the real gain should be larger.
- **Cost:** small. It changes the readback callers and their tests, and needs an impacted stage.
- **Risk:** low to medium. Record files never change once written, and the session lock keeps a second copy of the game out. If a disk fault or another program damages a record during play, the game would notice at the next root or the next open instead of the next event. The save is equally damaged either way, but more play could be lost.
- **Safer variant:** one full check per publication instead of about six. It still notices damage at the next event, and keeps most of the gain. Its cost still grows with the number of records.
- **Save format:** no change. **Code going to review:** yes. It also amends revision 3, section 4, so the design needs a short independent check.

**Option 2. Remove repeated work inside each publication.** Each publication checks the drive about ten times and reads the save document 17 times. Many of these repeat the same check.
- **Gain:** about 28 ms per publication, assuming four fifths of the drive checks and three fifths of the document and receipt reads can go. That share is an assumption and needs a caller-by-caller study.
- **Cost:** medium. **Risk:** medium to high. This is the shared H1 recovery code, which schema 23 also uses, and each repeat guards a point where a crash could happen.
- **Save format:** no change. **Code going to review:** yes, and it widens the review to shared code.

**Option 3. Publish less often.** Group the events of up to one second of play into one publication. Player actions would still be saved at once.
- **Gain:** the largest, and the only option that brings normal dungeons clearly under real time. The estimate keeps all simulation and codec work and removes only the repeated publishing.
- **Cost:** large. It needs its own design, because H1 today verifies and publishes each event separately.
- **Risk:** high. A crash could lose up to about a second of play, or recovery would have to replay it. It changes a durability rule that the owner approved.
- **Save format:** probably no change, to be confirmed by the design. **Code going to review:** not in this PR's current scope. It fits A4, where the publication timing is decided.

Moving publishing to a background thread would remove the stutter, but not on its own fix the speed: the work already exceeds one core.

**No option makes the full dungeon keep up.** It is a deliberate worst case, and would also need cheaper validation of large content.

## 7. Recommendation

1. **Option 1 now, before the review packet.** It removes a slowdown that this PR introduced, and it changes code that the reviewer would otherwise review twice.
2. **Option 3 as a design question in A4**, before any activation. Option 1 only returns this branch to about `main`'s speed, and that is not enough.
3. **Option 2 only if A5 still needs it.**

## 8. Method and limits

- **Harness:** [Speed-Investigation-Harness.cs.txt](Speed-Investigation-Harness.cs.txt) (test-only, published as text, not part of the build). It wraps the file system, times each call and drives the real native code. [Speed-Investigation-Tables.py.txt](Speed-Investigation-Tables.py.txt) makes the tables and estimates from its output.
- **Player route:** this worked with no production code change on this branch. The harness and the test code it needs were compiled into players built from two throwaway copies, under a separate product name and save folder. The inactive-path guards and the build gate were not changed. These players are not shippable builds, and A5 still needs a proper development-only route.
- **One change in the `main` copy:** the one-line visitor-schedule fix from `052abbb4`. Without it, `main` refuses all play after a root while visitors are scheduled, so nothing could be compared. It is one small lookup, so I do not expect it to affect speed.
- **Play cadence:** the harness observes once per second of play. Production's cadence is decided in A4. Most publications come from events inside the simulation, not from this setting.
- **Not included:** drawing, UI, other game systems, IL2CPP, slower drives, low-end PCs and mobile. All would leave less time, except IL2CPP, which may help.
- **Editor timings** come from a separate run and are 4 to 7% faster than the release player's. The file access times are the same in both.
