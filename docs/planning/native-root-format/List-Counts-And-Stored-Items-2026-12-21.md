# List counts and stored items (step 10, first part)

Required by the owner's conditions on deviation D-3 (2026-12-21): for each codec list, the largest count seen, the largest count two floors can reach with allowed content, and a five-floor projection. Work stops if a list could exceed 64 entries at two floors or 128 at five.

**Result: both stop conditions are met.** One list passes 64 at two floors (stored items). The loot item lists can pass 128 at five floors. The stored items also exceed three record size limits. No limit has been changed.

## 1. How the counts were made

- **Seen.** The largest count in 194 native test saves and 286 of their `primary` records. Test layouts are small, so these are far below the bounds.
- **Two-floor and five-floor maximum.** An upper bound calculated from production content, not a layout that was built. It uses every tile of floor space (60 and 80 tiles), room sizes and content slots, one loot item place and up to three trap slots per corridor, and the connection limits. It ignores whether the rooms fit geometrically, so the real maximum is the same or lower.
- **Five floors.** Floors 3 to 5 have no content yet. The projection continues the step between floors 1 and 2: 100, 120 and 140 tiles.
- **Today's record cap.** A save may hold at most 165 spatial records in total (`MaximumCanonicalSpatialRecords`: floors, rooms, nodes, edges, fixed structures, placed items, stored items and others). Full content on five floors needs up to 394. Milestone 4 must raise that cap before five full floors are possible. The last column applies the present cap.

## 2. Counts

"Total" means the list adds up all floors.

| List | Total | Seen | Two floors | Five floors | Five floors, 165-record cap |
| --- | --- | --- | --- | --- | --- |
| **`ReturnedContents` (stored items)** | yes | 0 | **about 150** | **grows with the record cap** | about 150 |
| **`GeneratedItemIds`, `ExtractedItemIds`, `LostItemIds`, per run** | yes | 2 | 52 | **184** | **146** |
| Expedition rewards | yes | not extracted | 26 | 92 | 73 |
| `corridorContent.Assignments` | yes | 1 | 36 | 125 | 81 |
| Reached and composition effect lists, per run | yes | 1 | 34 | 121 | 88 |
| `RoomResolutions`, per run | yes | 2 | 7 | 26 | 26 |
| Effect lists inside one room resolution | no | 4 | 13 (the room and its items) | 13 | 13 |
| Configured and cleared effect lists | yes | 0 | 0 (native runs leave them empty) | 0 | 0 |
| `LootBreakdown` | yes | 2 | 4 (distinct loot items) | 4 | 4 |
| `FeedbackTagKeys` | no | 0 | 5 | 5 | 5 |
| `RecentOutcomes` | no | 2 | 10 (configured) | 10 | 10 |
| Floors, floor lifecycle, floor knowledge | yes | 2 | 2 | 5 | 5 |
| Branch knowledge | yes | 0 | 2 (one branch per floor) | 5 | 5 |
| Rooms or room semantics, per floor | no | 1 | 4 | 8 | 8 |
| Nodes, per floor | no | 3 | 6 | 10 | 10 |
| Edges, per floor | no | 2 | 7 | 11 | 11 |
| Fixed structures, per floor | no | 2 | 2 | 2 | 2 |
| Room content, per floor | no | 3 | 24 | 48 | 48 |
| Tiles of one corridor | no | 1 | 6 | 6 | 6 |
| Completed research projects | no | 1 | 3 (all that exist) | 3 | 3 |
| Completed objectives | no | 0 | a few (fixed content) | same | same |
| Integrity flags | no | 0 | 0 (nothing writes them) | 0 | 0 |
| Legacy layout lists | no | 4 | fixed | fixed | fixed |

Each loot place gives exactly two items (`loot.table.run.basic`), and a run collects a place once.

## 3. Stored items: the real problem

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

**Evidence level.** This comes from reading the code and from sizes measured in real saves. It has not been reproduced in a running save. The native path is inactive, so no player is affected.

**Cause.** The approved limits were derived from placed content. Stored items were not counted. The assumed 96 B per continuity entry was also too low: a real entry is about 230 B.

## 4. Options

| | Option A: size the limits for what the game accepts | Option B: cap stored items |
| --- | --- | --- |
| Change | Native list limit of 256, set in `fine_store_limits.json`. The shared 128 stays for schema 23. `primary` 24 to 96 KiB, `primary-floor` 32 to 128 KiB, `continuity` 64 to 128 KiB | A configured cap and a localized refusal when a withdrawal would pass it. `primary` and probably `primary-floor` still need higher limits unless the cap is about 15 |
| Player effect | None | A new gameplay rule |
| Schema 23 | Not affected | Not affected if limited to native play |
| Save format | Unchanged. The limits are configuration | Unchanged |
| Five floors | 256 covers the projected 184. Milestone 4 checks the byte limits again when it raises the 165-record cap | Loot lists still need more than 128 |

**Recommendation: option A.** It makes every state that the game accepts storable as a root, without a new rule for the player. At the 165-record cap the worst cases are estimated at 40 KB of 96 KiB, 62 KB of 128 KiB and 35 KB of 128 KiB, all under half. Step 10 would confirm these with an adverse save that has storage filled to the record cap, and with a test that such a save can be rooted and reopened.
