# Partition survey (P1 implementation step 1), 2026-12-18

**Result: design stop.** The canonical primary, apparatus and continuity cannot all be split cleanly by floor. Three lists are ordered by assignment id, and an assignment keeps its id when it moves to another floor or is returned to the player's pool. All other floor-keyed members split cleanly. I stopped here as instructed and made no code change.

**Prepared by:** Claude Code, `claude-opus-5-5`, effort `high`. Read-only: source at `ce2afb7b` (branch `claude/phase8-native-activation-1`) and two native saves my own A1 campaigns left on disk. Unity was not used: the stop follows from source, so a Unity run would not change it.

## 1. Method

1. **Byte-level read of real two-floor native saves** with a read-only Python script (scratchpad, not retained as a tool). For each list in the canonical primary it reports whether the elements carry a floor key (directly or nested), the order of floors, and whether each floor's elements are grouped together (contiguous).
   - Saves read (owned by this session; the `a1-ie` product folder in `ARTIFACTS.md`):
     - `fine-bench-2344a8b5a7aa4d80a721b8f8545bba3c/save.json`, 200,165 B;
     - `fine-bench-1b9a2ac604894951ac3f043090d6055e/save.json`, 199,414 B.
   - Both have two floors: `compat.floor.00` (index 0) and `canonical.floor.01` (index 1).
2. **Source read of each list's canonical order and of every way an assignment id can come to sit on a floor other than the one its prefix names.** Two-floor fixtures cannot show movement between floors, so the source decides.

## 2. Results by member

| Member | Floor key | Canonical order (source) | Grouped by floor? | Verdict |
| --- | --- | --- | --- | --- |
| `spatialFloors` | `FloorIndex`, `FloorInstanceId` (direct) | `FloorIndex`, then id (`CanonicalSpatialSaveContracts.cs:288`) | Yes, one element per floor | Clean |
| `structuralLifecycleAndOwnership.Floors` | `FloorInstanceId` (direct) | id, ordinal (`:361`) | Yes, one per floor. **Order differs from `spatialFloors`**: `canonical.floor.01` before `compat.floor.00` | Clean, with a per-member order rule (2.1) |
| `corridorContent.Assignments` | `FloorInstanceId` (direct) | `FloorInstanceId` first (`PhaseFiveSaveContracts.cs:257`) | Yes | Clean |
| `sharedBranchKnowledge.Records` | `FloorInstanceId` (direct) | `FloorInstanceId` first (`:269`) | Yes | Clean |
| `sharedFloorKnowledge.Records` | `FloorInstanceId` (direct) | `FloorInstanceId` (`PhaseSixFloorKnowledge.cs:83`) | Yes | Clean |
| `structuralInvestment` | None. The floor appears only as the prefix of `StructureId` (room, edge and shell ids) | id, ordinal (`StructuralInvestment.cs:24-27`) | Yes in the fixtures. Structures do not move between floors, but no validator requires an id to start with its floor's id | **Clean only by an unenforced naming rule** (2.2) |
| `fineRoomPlacements` (schema 24 only) | `FloorInstanceId` (direct) | `AssignmentId`, ordinal (`FineNativeRoomContent.cs:191`) | Yes in the fixtures (all three on one floor). **Not in general** (2.3) | **Stop** |
| `monsterContinuity.Records` (shared with schema 23) | None | `AssignmentId`, ordinal, enforced by `Valid` (`MonsterContinuity.cs:154`, `:177`) | **No** (2.3); also holds entries on no floor (2.4) | **Stop** |
| `trapApparatus` (shared with schema 23) | None | `AssignmentId`, ordinal, enforced (`TrapApparatusState.cs:27`, `:54`) | **No** (2.3); also holds entries on no floor (2.4) | **Stop** |
| `structuralLifecycleAndOwnership.ReturnedContents` | None | — | Global by meaning: contents held in the player's pool, not on a floor | Global (skeleton) |
| `runHistory.*` | `FloorIndex` inside each outcome | — | History is segmented per entry, not per floor | Not floor-segmented (by design) |
| Lists inside one `spatialFloors` element (rooms, nodes, edges, fixed structures, room contents) | Inside their floor's element | — | Yes, by containment | Clean |

The coordinator's apparatus and continuity (today's envelope sections, revision 2's `fine.record.apparatus` and `fine.record.continuity`) are the same `TrapApparatusState` and `MonsterContinuityState` types, written by the same `ContractJsonWriter` code. Their order and contents follow the same rules, so the same verdict applies.

### 2.1 Different members order floors differently

`spatialFloors` orders by floor index, and the members keyed by `FloorInstanceId` order by the id string. With ids such as `compat.floor.00` and `canonical.floor.01`, the two orders differ. Revision 2's reassembly rule ("ascending floor ordinal" for every member) is therefore wrong for some members.

This is not a stop: each floor's elements are still grouped together, so each member can declare its own floor order key (floor index, or floor id compared ordinally). Revision 3 section 5 corrects the rule.

### 2.2 `structuralInvestment` relies on a naming rule

Structure ids are built as `<floor id>.room...`, `<floor id>.edge...` and `<floor id>.shell`:
- `NativeStructuralIdentity.cs:22`, `:139`;
- `StructuralInvestment.cs:23`;
- the compat ids follow the same pattern.

In an ordinal sort, all ids sharing the prefix `<floor id>.` are grouped together, so the list is grouped by floor. However, no validator checks that a structure id starts with its own floor's id (no such check found in the scripts). Splitting by that prefix is byte-exact only while the naming rule holds. It would need a new schema-24 validation rule ("every structure id starts with an existing floor id followed by `.`"). Structures cannot move between floors, so the rule matches their meaning.

### 2.3 An assignment keeps its id when it moves to another floor

An assignment's id records where it was first created, for example `canonical.floor.01.room.player.0000.content.trap.0001`. It keeps that id wherever it goes:
- **`DetachedCanonicalSpatialMutation.RedeployContent` and `PlaceOwnedRoomContent`** (`DetachedCanonicalSpatialMutation.cs:543-585`) place a returned item into a room on any target floor (the `floorInstanceId` argument), with `nativeRoomPlacement` supported.
- **`CorridorContentMutationService.Redeploy`** (`CorridorContentMutationService.cs:41-66`) does the same into a corridor on any floor, writing the original `AssignmentId` with the new `FloorInstanceId`.
- **`CorridorTrapDraft`** (`:170-195`) moves a trap between a room and a corridor and keeps the source id.

So a valid save can hold a trap or monster on floor 2 whose id starts with floor 1's id. The three lists ordered by assignment id then interleave floors by their **current** floor. Example with sorted ids:
- `canonical.floor.01...a` (now on floor 2);
- `canonical.floor.01...b` (on floor 1);
- `canonical.floor.02...c` (on floor 2).

Floor 2's elements are not grouped together. Splitting by current floor cannot reproduce the bytes without re-sorting, and re-sorting is re-rendering, which section 5.2 of the review rules out.

I did not confirm that a player-facing screen reaches a move between floors today. The validators accept such saves, and the save format must handle every save the validators accept.

### 2.4 Entries on no floor

`MonsterContinuity.Owned` and `TrapApparatusState.Owned` include `LifecycleAndOwnership.ReturnedContents` (`MonsterContinuity.cs` `Owned`; `TrapApparatusState.cs:93-97`). A returned monster or trap keeps its continuity or apparatus entry while it sits on no floor. Its only floor-like data is the prefix of its original id. Under the owner's criterion this is "no floor key" for those entries.

## 3. What can split cleanly, and what cannot

- **Clean now:** `spatialFloors`, `structuralLifecycleAndOwnership.Floors`, `corridorContent`, `sharedBranchKnowledge`, `sharedFloorKnowledge`, and every list inside a floor element, with the per-member order rule.
- **Clean with one new validation rule:** `structuralInvestment` (2.2).
- **Not clean, by the owner's criterion:** `fineRoomPlacements`, `monsterContinuity`, `trapApparatus`, in the canonical primary and in the coordinator's apparatus and continuity records.

## 4. Options (for the owner; I have not chosen)

| Option | What it means | Cost and risk |
| --- | --- | --- |
| **B, already named by owner decision 1 for apparatus and continuity** | Apparatus and continuity stay global records in PR 1, and are split in P2 before release with a root version allocation and no migration. | As in the check's section 6: about 1 week inside P2. Breaks "P2 without another root version", which owner decision 1 already accepts as the fallback. |
| **B applied to the primary's three members as well** | `fineRoomPlacements`, `monsterContinuity` and `trapApparatus` stay in the primary skeleton (global) under P1. P2 later splits them, together with apparatus and continuity. | The skeleton grows with the number of assignments. That is irrelevant at two floors, and P2 already needs a root version under B. No extra PR 1 cost. Section 5.3 item 3's "floor-key test" must list these three as declared-global exceptions. |
| **R: re-key by current floor in schema 24 now** | Change the canonical order of `fineRoomPlacements` (schema 24 only) to floor first, then assignment id. Give apparatus and continuity a schema-24-only canonical form grouped by current floor, with returned entries in a separate global list. | The `fineRoomPlacements` order change is cheap: about 1 day, schema 24 is unreleased, and production is unaffected. Apparatus and continuity are shared with schema 23 (production), so a schema-24-only form means a second writer and reader for both types plus parity tests: about 4 to 7 working days, higher review risk. |
| **A′: codec split of the coordinator's records only** | Store the coordinator's apparatus and continuity in the codec instead of today's `ContractJsonWriter` bytes. Group entries by **current** floor (found through the room or corridor that holds them) into `runtime-floor`, and put returned entries in a global remainder. On decode, merge by the enforced assignment-id order, then run codec re-encode identity and today's validators. Codec records are rendered from objects, so the byte-order problem of 2.3 does not arise. | About 3 to 5 working days. Makes revision 2's floor-independence of the root's record writes (D6) true in PR 1. **Does not fix the primary's copies** of the same lists, so P2 still needs a new `primary` kind version, and "P2 without another root version" still fails unless R is also applied to the primary's continuity and apparatus. Returned entries are, strictly, "no floor key", which the owner's criterion names as a stop. |
| **P: split by id prefix** | Assign every element to the floor named by its id prefix, with returned entries included. This needs a new enforced rule that every assignment id starts with an existing floor id followed by `.`. | Byte-exact and cheap (about 1 to 2 days). But the "floor" of an element is then where it was created, not where it is, so a change on one floor can rewrite another floor's record. The naming rule must also hold for ids that already exist. |

**My recommendation:**
- **B for apparatus and continuity**, as owner decision 1 already provides.
- **B for the primary's `monsterContinuity` and `trapApparatus`** too: they mirror the coordinator's lists and should split together with them.
- **R for `fineRoomPlacements` only:** a schema-24-only order change of about 1 day, after which the primary's floor partition is clean except for the two lists deferred to P2.
- **The 2.2 validation rule for `structuralInvestment`** in PR 1.

This needs the owner's decision, because it changes what "P2 without a new root version" means: under B it no longer holds, as owner decision 1 already anticipated.

## 5. Effect on the plan

- Implementation step 2 does not start until the owner decides.
- Revision 3 states the per-member order rule (2.1). It keeps section 5's segmentation design and leaves the choice between B, R and P open.
- Nothing was written to disk except this report. The two saves read are unchanged.
