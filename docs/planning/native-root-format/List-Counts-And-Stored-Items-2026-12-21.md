# List counts and stored items (step 10, first part)

Required by the owner's conditions on deviation D-3 (2026-12-21): for each codec list, the largest count seen, the largest count two floors can reach with allowed content, and a five-floor projection. Work stops if a list could exceed 64 entries at two floors or 128 at five.

**Result.** Stored items pass 64 entries at two floors and would have made some saves impossible to compact. The owner chose option A on 2026-12-21: larger native limits (section 5). The largest other native list is 34 entries at two floors and 119 at five.

**Corrected 2026-12-21.** The first version of this document said that a run could list 184 loot items at five floors and that five full floors need 394 records. Both were too high: corridor loot is allowed only at the end of a dead-end branch, and a floor may have one branch. The correct figures are 116 items and 363 records.

## 1. How the counts were made

- **Seen.** The largest count in 194 native test saves and 286 of their `primary` records, and in the full saves built for step 10.
- **Two-floor and five-floor maximum.** An upper bound calculated from production content, not a layout that was built. It uses every tile of floor space (60 and 80 tiles), room sizes and content slots, up to three trap slots per corridor, the connection limits, and one dead-end branch per floor with one loot place. It ignores whether the rooms fit geometrically, so the real maximum is the same or lower.
- **Five floors.** Floors 3 to 5 have no content yet. The projection continues the step between floors 1 and 2: 100, 120 and 140 tiles.
- **Today's record cap.** A save may hold at most 165 spatial records in total (`MaximumCanonicalSpatialRecords`: floors, rooms, nodes, edges, fixed structures, placed items, stored items and others). Full content on five floors needs up to 363. Milestone 4 must raise that cap before five full floors are possible.

## 2. Counts

"Total" means the list adds up all floors.

| List | Total | Seen | Two floors | Five full floors |
| --- | --- | --- | --- | --- |
| **`ReturnedContents` (stored items)** | yes | 143 | **143, or 154 in a one-floor dungeon** | **grows with the record cap** |
| `GeneratedItemIds`, `ExtractedItemIds`, `LostItemIds`, per run | yes | 2 (light content) | 32 | 116 |
| Expedition rewards | yes | not extracted | 16 | 58 |
| `corridorContent.Assignments` | yes | 12 | 29 | 95 |
| Reached and composition effect lists, per run | yes | not extracted | 34 | 119 |
| `RoomResolutions`, per run | yes | 2 | 7 | 26 |
| Effect lists inside one room resolution | no | 4 | 13 (the room and its items) | 13 |
| Configured and cleared effect lists | yes | 0 | 0 (native runs leave them empty) | 0 |
| `LootBreakdown` | yes | 2 | 4 (distinct loot items) | 4 |
| `FeedbackTagKeys` | no | 0 | 5 | 5 |
| `RecentOutcomes` | no | 10 | 10 (configured) | 10 |
| Floors, floor lifecycle, floor knowledge | yes | 2 | 2 | 5 |
| Branch knowledge | yes | 0 | 2 (one branch per floor) | 5 |
| Rooms or room semantics, per floor | no | 1 | 4 | 8 |
| Nodes, per floor | no | 3 | 7 | 11 |
| Edges, per floor | no | 2 | 6 | 10 |
| Fixed structures, per floor | no | 2 | 2 | 2 |
| Room content, per floor | no | 12 | 24 | 48 |
| Tiles of one corridor | no | 6 | 6 | 6 |
| Completed research projects | no | 4 | 4 | 4 |
| Completed objectives | no | 0 | a few (fixed content) | same |
| Integrity flags | no | 0 | 0 (nothing writes them) | 0 |
| Legacy layout lists | no | 4 | fixed | fixed |

Each loot place gives exactly two items (`loot.table.run.basic`), and a run collects a place once.

## 3. Stored items: the problem as found

A player can withdraw a placed item into storage, buy another and repeat. Native play has no cap on stored items and no way to discard one. The only bound is the 165-record total, which leaves room for about 150 at two floors.

Stored items hit the native root's limits at different points. "Base" is the largest record seen in real saves, so with fuller floors every limit is reached earlier.

| Limit | Base | Cost per stored item | Half reached at | Full reached at |
| --- | --- | --- | --- | --- |
| `primary` record, 24 KiB | 9,108 B | about 205 B | about 15 items | **about 75 items** |
| `primary-floor` record, 32 KiB (items bought on one floor) | 4,418 B | 210 B in a room, about 320 B in a corridor | about 37 to 57 | **about 89 to 135** |
| Codec list limit, 128 entries | 0 | 1 entry | 64 | **129** |
| `continuity` record, 64 KiB (stored monsters) | 290 B | about 230 B or more | about 141 | not reached |
| `apparatus` record, 64 KiB (stored traps) | 143 B | about 105 B | not reached | not reached |

**What would happen.** The game would accept the withdrawal, because the native write path checks only the 165-record total. The 128-entry check runs only in the schema-23 session. From then on every new root is refused, with `fine.store.record_limit` or `fine.codec.invalid`. Nothing on disk is damaged and play continues, but the save's transcript can no longer be compacted. The document then grows toward its 1,376,846-byte limit, where writes are refused. The player could recover only by placing items again.

**Evidence level.** First found by reading the code and measuring real saves. Then reproduced: real saves filled to the record cap are refused under the former limits, with `fine.store.record_limit` or `fine.codec.invalid`. The native path is inactive, so no player is affected.

**Cause.** The approved limits were derived from placed content. Stored items were not counted. The assumed 96 B per continuity entry was also too low: a real entry is about 230 B.

## 4. Options

| | Option A: size the limits for what the game accepts | Option B: cap stored items |
| --- | --- | --- |
| Change | Native list limit of 256, set in `fine_store_limits.json`. The shared 128 stays for schema 23. `primary` 24 to 96 KiB, `primary-floor` 32 to 128 KiB, `continuity` 64 to 128 KiB | A configured cap and a localized refusal when a withdrawal would pass it. `primary` and probably `primary-floor` still need higher limits unless the cap is about 15 |
| Player effect | None | A new gameplay rule |
| Schema 23 | Not affected | Not affected if limited to native play |
| Save format | Unchanged. The limits are configuration | Unchanged |
| Five floors | 256 covers the projected 184. Milestone 4 checks the byte limits again when it raises the 165-record cap | Loot lists still need more than 128 |

**Recommendation at the time: option A.** The estimate that all worst cases stay under half of the new limits was wrong for `primary`, see section 6.

## 5. Owner decision (2026-12-21)

Option A: a native list limit of 256 in `fine_store_limits.json`, `primary` 96 KiB, `primary-floor` 128 KiB and `continuity` 128 KiB. Schema 23 and its shared limit of 128 stay unchanged. Work stops if a native list other than stored items could exceed 128 entries at two floors, or if any native list could exceed 256 at five floors. Under today's record cap neither is the case. Once the cap is raised above 267 records, stored items alone could pass 256, so the list limit must rise with the cap. The test in section 6 enforces this.

On 2026-12-22 the owner raised `primary` again, to 192 KiB, because its worst case passed half of 96 KiB.

## 6. Derivation

`FineRootLimitDerivationTests.TheNativeLimitsAdmitEveryStateUpToTheRecordCap` holds this derivation. It pins the record cap, the content rules and the native commands, computes the worst case with the production writers, and fails when any of them changes. **Milestone 4 must raise the 165-record cap, and must derive these limits again in the same change.**

The smallest dungeon that can hold content uses 11 records, so at most 154 items can be stored.

| Record | Worst case | Limit | Share |
| --- | --- | --- | --- |
| `primary` | 122,883 B: 426 B per stored monster, 8 KiB of fixed parts and the largest result of a visit | 262,144 B | 46.9% |
| `primary-floor` | 70,858 B: 341 B per item stored from a corridor, 36 placed items and 8 KiB of structure | 163,840 B | 43.2% |
| `primary-history` | 49,151 B: the largest result of a visit as text, 49,087 B, and its frame | 102,400 B | 48.0% |
| `runtime` | 66,042 B: 152 B per stored item, 2 KiB of fixed parts and the largest result | 147,456 B | 44.8% |
| `runtime-floor` | 12,288 B: measured 7,565 B with 24 things, 36 are possible | 32,768 B | 37.5% |
| `history` | 40,586 B: the largest result in the binary form | 81,920 B | 49.5% |
| `continuity` | 46,110 B: 222 B per monster, and the same list as a party found it | 131,072 B | 35.2% |
| `apparatus` | 16,388 B: 106 B per trap | 65,536 B | 25.0% |
| `expedition` | 158,697 B: a party that knows the whole dungeon and has a full map | 327,680 B | 48.4% |
| Save document, bytes | 655,148 B: eleven largest results, every item, and the measured rest | 1,376,846 B | 47.6% |
| Save document, values | 21,000 | 49,152 | 42.7% |
| Save document, list entries | 10,358 | 24,576 | 42.1% |
| Whole save | 5,494,738 B: every other record at its full limit | 6,815,744 B | 80.6% |

**Changed on 2026-12-25** (owner decision, activation PR 2, step 10). The size of a visit result had been assumed as half and a quarter of its limit and was never measured. `FineLargestVisit` now calculates the largest result from the content rules with the real classes: 3 and 4 rooms, 26 and 36 things, every one of them on the way. `H1FineTheLargestVisitResultFitsItsRecord` plays with both floors as full as a player can make them (7 rooms, 40 things) and fails when a real result is larger than the calculated one, or when any measured part passes the size that this derivation counts.

| Limit | Before | Now |
| --- | --- | --- |
| `MaximumPrimaryHistoryBytes` | 40,960 | 102,400 |
| `MaximumHistoryBytes` | 40,960 | 81,920 |
| `MaximumPrimaryBytes` | 196,608 | 262,144 |
| `MaximumRuntimeBytes` | 81,920 | 147,456 |
| `MaximumClosureBytes` | 4,194,304 | 6,815,744 |
| `MaximumDocumentNodes` (native only, new) | 10,256, shared with the current game | 49,152 |
| `MaximumDocumentRecords` (native only, new) | 5,392, shared with the current game | 24,576 |

The current game keeps its own values. The 1,376,846-byte limit of the document stays. The save format and the size of normal saves do not change. (The monster classes raised six limits on 2026-12-29; the present numbers are in the [step 2 design](../step-2-monster-classes-design-2026-12-28.md), section 3.3.) **Five floors need a new derivation, and need each thing written only once in a result.**

**`expedition` was added on 2026-12-22** after the code review, and its limit rose from 136 to 320 KiB. The numbers in this paragraph and the next are those of that day. The [review fixes](Code-Review-Fixes-2026-12-22.md#3-f15-the-expedition-record-outgrew-its-limit) give the parts. The same test checks that a whole save with two such parties fits the 4 MiB closure limit (87%).

**`primary` was raised twice.** Against the 96 KiB approved first, its worst case is 95.9%. That estimate counted 205 B per stored item. The `primary` record also holds each stored monster's and trap's own entry, until P2 splits those lists. The owner raised the limit to **192 KiB** on 2026-12-22.

`primary-floor` counts every item that fits on one floor since step 9 (36). The test pins the list of native commands, so a new building command also forces a new derivation.
