# Root format design, revision 3: corrections C1 to C10

**Status:** design only. No P1 code exists. Under owner decision 4 there is no second review round: the supervision chat checks that every correction is included. The implemented code still gets independent review before merge.

**Prepared:** 2026-12-18 by Claude Code, implementer of activation PR 1. Requested Opus 5.5 High; effective `claude-opus-5-5`, effort `high`, local Windows session. No fallback, no substitution. Classification: ambiguous and high risk (save format, atomic persistence, crash recovery).

**Inputs (SHA-256 verified before use):**

| File | SHA-256 |
| --- | --- |
| `Root-Format-Design-Revision-2-2026-12-18.md` (revision 2) | `1adc617e53210690d0683f16efd9423b810ac6e281aaa58e9f342e54f89c059d` |
| `Root-Format-Design-Revision-2-Check-2026-12-18.md` (the check) | `92ace10ed14f0a8f3be4bb0ec72fada00933d8355baae0e3b057027c3023c203` |
| `Owner-Decisions-Root-Format-2026-12-18.md` | `4cb6837c67ddab7c3e5716a3c851d21aa5f7edd61a39bebe3b1868c077087c13` |
| `Owner-Decisions-Root-Format-Revision-2-2026-12-18.md` | `cbaee6288f9d1aff21b0e3fb6fb7c139ae5d7414eab623d964163b64fcc7be67` |

**How to read it.** Revision 2 still applies, except for the sections this revision replaces or amends. Each such section below names the revision 2 section it changes. File and line references are at `ce2afb7b` (equal to `main` `54894c76` for every file cited).

**Implementation step 1 has run.** The partition survey (`Partition-Survey-2026-12-18.md`) is a **design stop**:
- `fineRoomPlacements`, `monsterContinuity` and `trapApparatus` cannot be split by floor byte for byte, because an assignment keeps its id when it moves floors and returned entries sit on no floor.
- Section 7 records what this revision settles and what waits for the owner.

## 1. Correction map

| Correction | Content | Resolved in |
| --- | --- | --- |
| C1 | Head check and pre-write sweep at step 3, inside the boundary; crash table; tests | 3.1, 3.2, 3.3, 10 (items 1 to 3) |
| C2 | `reconstruction.TryBind` covered by the disk-resolution rule and caller table; test | 4 and 10 (item 4) |
| C3 | Deletion: concurrency rule, line-15 validity rule, contained directory delete, quarantine clearing procedure | 5 and 10 (items 5 to 8) |
| C4 | Floor-page limit 24 KiB; expedition count 32; corrected reference sizes | 6.1, 6.2, 6.5 |
| C5 | ×4 margin for apparatus, continuity, runtime (64, 64, 80 KiB); continuity's source cap named | 6.1, 6.3 |
| C6 | 4 MiB closure bound stated as intentionally below the sum of limits; on-disk claim restated | 6.4 |
| C7 | P2 must amend authority condition 3 and the GC rule so ordinary publications can write records | 7.3 |
| C8 | Floor-key test extended to the runtime codec schema table | 7.2 |
| C9 | Owner's choice on apparatus and continuity recorded; both added to the survey | 7.1, 7.4; survey report |
| C10 | A2 measures the coordination boundary's duration against registry line 64 | 8 |
| Low: verifier | Verifier described as necessary, not sufficient; it also checks that the receipt pins the document's digest | 9 |
| Low: single process | Store session lock (instead of an assumption) | 3.4 |
| Low: F14 percentage | "about 73%" (KiB) and the review's 75% (KB) describe the same figure; no change | — |
| Low: primary reference base | Corrected | 6.5 |
| Owner decision 1 | Option A gated by the survey; survey stopped; fallback B and the alternatives | 7.1, 7.4 |
| Owner decision 2 | Limits approved with the check's corrections | 6 |
| Owner decision 3 | Deleting an unopenable save is not allowed for now | 5.1 |

## 2. Owner decisions applied (new)

| Decision | Effect |
| --- | --- |
| Decision 1 (apparatus and continuity): option A, gated by the survey; B if the survey stops it; C rejected | The survey stopped it (section 7). The owner now chooses, as section 7.4 sets out. |
| Decision 2 (limits) | Section 6 states the approved values with the check's corrections. The A2 rule stands: stop if any kind measures above half its limit. |
| Decision 3 (deletion) | The deletion primitive requires the folder set to validate first. Registry line 15 is unchanged. |
| Decision 4 (no second round) | This revision goes to the supervision chat for a checklist check only. |

The owner was told P1 is now about 4 to 6 weeks (section 11).

## 3. Root publication (replaces revision 2 section 7.2; amends 7.3 and 7.4)

### 3.1 Sequence

1. **Verify in memory first,** unchanged. The candidate restores from the in-memory `CandidateRecordResolver`. Nothing is written.
2. **Probe durability** (revision 2, 7.7). Refuse with `fine.store.durability_unavailable` before writing anything.
3. **Enter the publication coordination boundary.** Steps 4 to 10 run inside it.
4. **Head check (C1, N2a).** Confirm the candidate's predecessor receipt is still the committed head. If not, leave the boundary with nothing written and catch up through the existing lineage protocol (verify at the head, extend under lag, re-authorize rather than transplant).
5. **Pre-write sweep (C1, N1 and N2b).** If H1 shows a pending or prepared receipt, leave the boundary and let existing H1 recovery select exactly one receipt first; then retry from step 3. Otherwise delete:
   - every temporary file (`.tmp-*`);
   - every digest-named file outside the active document's closure.

   The deletion rules are those of GC (revision 2, 7.3): never a quarantined file, the session lock, any other name, a subdirectory or a reparse point; and nothing if the listing exceeds its cap. This is safe for the same reason GC is: no writer can run inside the boundary.
6. **Capacity check.** Enumerate the store. Refuse with `fine.store.capacity` if the file count after this publication's new records would exceed 512, or if the candidate closure exceeds 4 MiB. Nothing has been written.
7. **Write new records** (revision 2, 7.4). Temporary names cannot collide, because step 5 removed every stale temporary file.
8. **Re-read and hash every referenced record** in the candidate closure from disk.
9. **H1 as today:** stage, replace, validated readback resolving every record from disk (section 4), retire.
10. **GC** (revision 2, 7.3), unchanged.
11. Leave the boundary.

With step 4, a candidate that passes cannot be stale at H1's compare-and-swap. Orphans then arise only from crashes and failures, and step 5 clears them before step 6 counts them. Without step 5 the 512-file bound would be a deadlock threshold. The approved bound is conditional on step 5.

### 3.2 Crash and failure table (replaces revision 2's)

| Crash or failure during or after | Result |
| --- | --- |
| Head check finds a stale candidate | Nothing written; catch up |
| Pre-write sweep | Only unreachable files were deleted; the next attempt sweeps again |
| A record write | Temporary file only; removed by the next sweep or GC |
| Records written, before staging (crash, readback failure, capacity refusal) | Orphans; removed by the next attempt's sweep |
| Staged, before replace | Existing H1 recovery selects exactly one receipt; the next attempt waits for recovery (step 5) before sweeping |
| Replaced, before readback | Recovery resolves the selected document's records from disk (section 4) |
| After readback, during GC | Only unreachable files deleted; a GC failure records a diagnostic and never undoes the commit |
| Document absent, store present | Refused as unresolved evidence (revision 2, 7.6) |

### 3.3 Temporary names (amends revision 2, 7.4)

The names stay `.tmp-<publication sequence>-<n>`. Uniqueness comes from the sweep at step 5, not from randomness. A test reproduces N1: a failed root leaves temporary files with the same sequence number, and the retry succeeds.

### 3.4 Store session lock (low item; supports C3)

- A session that opens a native save opens `<save>.fine-records/.session.lock` with exclusive sharing (`FileShare.None`) and holds it until the session closes. A second process cannot open the same save; the first open refuses with `fine.store.in_use`, changing nothing.
- The lock is released by the operating system if the process ends.
- The lock file is part of the folder set (revision 2, 10.1). It has no content, is ignored by GC and the sweep, and counts as one file toward the 512 bound.
- A store with only the lock file in it is not evidence (revision 2, 7.6 counts "any file"; this revision amends that to "any file other than `.session.lock`").
- **Interface:** `ISpatialMigrationFileSystem` gains `OpenExclusive(path)` (returning a disposable handle) beside revision 2's `CreateDirectoryContained` and `DirectoryExists`.

## 4. Disk-resolved validation, including the readback binding (C2; amends revision 2, 7.5)

**The gap.** Native readback calls `ParseValidateNativeReadback` (`DetachedCompleteSaveContract.cs:228-231`) with a `FineNativeBootstrap.ColdValidation` that `DetachedCanonicalWriteAuthority` builds from the **in-memory candidate** (`:1041`, `:1129`). The bytes read from disk are then bound by `reconstruction.TryBind` (`DetachedCompleteSaveContract.cs:316-317`; `FineNativeBootstrap.cs:547-560`), which compares them with that candidate and does not restore the root. So the check's N3 is a real path, not a hypothetical one.

**Rule (replaces revision 2's rule).** Every validation of bytes read from disk ends with a **disk closure check**, whichever binding path validated the document bytes:
- resolve each referenced record from the store on disk through `DiskRecordResolver`;
- hash it and check kind and version;
- decode it strictly, applying the reference-table rule.

Any miss refuses. On the `TryBind` path the disk closure check runs after `TryBind` succeeds and before retirement. A `ColdValidation` built from candidate bytes may hold only a `CandidateRecordResolver`, and it never satisfies the disk closure check.

**Caller table, added rows:**

| Site | Change |
| --- | --- |
| `DetachedCompleteSaveContract.ParseValidateNativeReadback` (`:228-231`) and its `TryBind` branch (`:316-317`) | Run the disk closure check with a `DiskRecordResolver` for the path read back |
| `FineNativeBootstrap.ColdValidation.TryBind` (`:547-560`) | Unchanged in what it compares; documented as never sufficient on its own for disk bytes |
| `DetachedCanonicalWriteAuthority.cs:1041`, `:1129` (build the reconstruction from the candidate) | Pass the `CandidateRecordResolver`; the readback call supplies the `DiskRecordResolver` separately |

**Test (C2):** a root publication whose readback finds a record missing on disk refuses and does not retire. A fault-injecting file system deletes one new record between step 8 and readback.

## 5. Deletion primitive (C3; replaces the deletion part of revision 2, 7.6)

### 5.1 Rules

1. **Valid folder set first (owner decision 3).** Deletion runs only after the whole folder set validates: the document, the receipts and the disk closure check. An invalid or unopenable save cannot be deleted through this primitive. Registry line 15 is unchanged. A player-confirmed deletion of an invalid save may be proposed separately before public release.
2. **No recovery obligation.** Refuse if a pending or prepared receipt exists (unchanged).
3. **Concurrency.** Deletion must acquire the store session lock (3.4) and then enter the publication coordination boundary. If another session holds the lock, it refuses with `fine.store.in_use`. So no publication can write into a store being deleted.
4. **Order (unchanged):** rename the document to `<save>.deleting`; delete the receipts; delete the store's files; release and delete the lock; delete the store directory; delete the tombstone.
   - A crash leaves the tombstone. Open reports a resumable player-confirmed deletion, which only the explicit delete or reset workflow may finish, and creation refuses at that path.
   - Validity is checked before step 4 begins; a resumed deletion needs no new validity check, because the tombstone records a deletion that was valid when confirmed.

### 5.2 Interface

`ISpatialMigrationFileSystem` gains `DeleteEmptyDirectoryContained(path)`. It is contained, probed like `CreateDirectoryContained`, and refuses a non-empty directory or a reparse point. It is covered by the real Windows file-system test (section 10, item 8).

### 5.3 Quarantine clearing procedure

- Quarantined files (`<digest>.quarantine-<n>`) are diagnostic evidence of a corrupt write. The game never deletes them: GC, the sweep and the deletion primitive's normal path never touch them, except deletion of the whole valid folder set.
- **Who and how:** only the owner, with the game closed, using `fine_folder_set.py clear-quarantine <save>`. It is the tool's only writing command.
  - It first runs `verify` (the folder set must validate).
  - It takes the store session lock, so it fails if the game is running.
  - It lists the quarantined files with their hashes and deletes them only after the owner confirms the exact list (AGENTS rule 12).
  - It writes a receipt of what it deleted next to the evidence folder.
- At 16 quarantined files every root that would quarantine is refused (`fine.store.capacity`). Retention signals and gameplay continues, so the owner has time to clear them.
- Player-facing quarantine handling before public release is a carried item, listed for the release-blocker review with P2.

## 6. Limits (replaces revision 2 section 9; approved by owner decision 2)

These go into `Assets/_Project/Data/Production/Save/fine_store_limits.json`. The derivation rule of revision 2 9.1 stands:
- margins: ×2 for sizes measured at their cap, ×4 otherwise;
- rounding: up to the next 8 KiB;
- confirmation: A2 confirms every value before the merge candidate, and if any kind measures above half its limit I stop and bring revised numbers to the owner.

### 6.1 Per-record byte limits (approved values)

| Kind | Base and derivation | Limit |
| --- | --- | --- |
| `template` | 5.3 KiB measured, ×2 | **16 KiB** |
| `primary` | skeleton 3.2 × 2.5 = 8.0, plus references (6.5): about 1.4 at H = 10 and 13 at the format bound H = 100; ×2 at H = 10 | **24 KiB** (still covers H = 100: 8 + 13 = 21) |
| `primary-floor` | 3.4 → 6.8 adverse, ×4 | **32 KiB** |
| `primary-history` | 7.1 → 17.75 adverse, ×2 | **40 KiB** |
| `runtime` | 8.0 is the note's estimate, not measured at the cap → 20 adverse, ×4 | **80 KiB**. If A2 measures 8 KiB at the cap, 40 KiB applies, as the owner approved |
| `runtime-floor` | 3.4 → 6.8, ×4 | **32 KiB** |
| `history` | 7.1 → 17.75, ×2 | **40 KiB** |
| `floor-page` | structural: 64 entries × 256 B (6.5) + frame ≈ 16.1 KiB | **24 KiB** (kind-string references kept; 6.5) |
| `expedition` | 26 → 65 adverse, ×2 | **136 KiB** |
| `apparatus` | structural: 165 entries (6.3) × 96 B assumed ≈ 15.5, ×4 | **64 KiB** |
| `continuity` | structural: 165 entries (6.3) × 96 B assumed ≈ 15.5, ×4 | **64 KiB** |
| Manifest (inline) | about 3.7 KiB at 13 expeditions, about 6.4 KiB at 32 (6.5) | **8 KiB** |

### 6.2 Count limits

| Collection | Format bound | Checked at run time against |
| --- | --- | --- |
| `history` and `primary-history` references per record | 100 | configured `MaxRunHistoryEntries` (10) |
| Expedition references per manifest | **32** (C4) | party capacity + H + 1 (13 today) |
| Floor-page references per `primary` or `runtime` | 8 (512 floors) | ceil(`NativeFloorCapacity` / 64) = 1 |
| Entries per floor page | 64 | floors on that page |
| Codec collection fields | per field in the schema table (revision 2, rule 4.2.6) | per field |

### 6.3 Source caps for apparatus and continuity (C5)

Both lists are bounded by `MaximumCanonicalSpatialRecords` = 165 (`save_spatial_migration_limits.json`):
- continuity is validated by `MonsterContinuity.Valid(..., limits.Spatial.MaximumRecords)` (`DetachedCompleteSaveContract.cs:300`; read path `:560`);
- apparatus is read with the same limit (`:564`; `TrapApparatusState.cs:53`).

The schema table records this cap for both. The per-entry size of 96 B is an assumption that A2 measures. P2b measured both lists together at about 340 B at two floors.

### 6.4 Aggregate and on-disk bounds (C6)

- **Closure bound: 4 MiB**, checked at capture. It is **intentionally below** the sum of the per-record limits over a worst-case closure at today's caps, which is about 4,104 KiB with the corrected limits (revision 2's 3,872 KiB plus runtime +120, apparatus and continuity +64, pages +48). The per-record limits bound single records; the closure bound is a separate, tighter guard on the whole save. Expected use is about 0.24 MB normal and 0.56 MB adverse, roughly 7 times headroom.
- **On-disk bound (restated; revision 2's "about 8.5 MiB" is withdrawn):**
  - After the step-5 sweep the store holds at most the active closure, the quarantine and the lock file.
  - A publication then adds at most one candidate's new records.
  - So the store holds at most 2 × 4 MiB + 16 quarantined files × 136 KiB ≈ 10.1 MiB.
  - The hard cap is the file count: 512 files.
- **File count 512 and quarantine 16** apply only together with the step-5 sweep (3.1), as approved.

### 6.5 Reference sizes (C4)

A reference is a 4-byte length, the kind string, a 2-byte kind version and 32 digest bytes. It is stored twice (reference table and payload).

| Reference | One copy | Both copies |
| --- | --- | --- |
| `fine.record.primary-floor` or `runtime-floor` (25 characters) | 63 B | 126 B |
| `fine.record.primary-history` (27) | 65 B | 130 B |
| `fine.record.expedition` (22) | 60 B | 120 B |

Consequences:
- **Floor-page entry:** 4-byte ordinal plus two references in both copies, 4 + 2 × 126 = 256 B; a full page is about 16.1 KiB.
- **`primary`:** 10 history references (1.3 KiB) plus one page reference, about 1.4 KiB.
- **Manifest:** about 1.5 KiB of scalars, plus five fixed references (about 0.6 KiB), plus 120 B per expedition.

Revision 2's size tables move by under 2 KiB at two floors; no conclusion changes.

**Choice made:** keep the kind string in references and take the 24 KiB page limit, rather than a u16 kind code. One self-describing syntax keeps the offline verifier and GC free of a code table, and the page size matters only at large floor counts.

## 7. Segmentation after the survey (amends revision 2 section 5)

### 7.1 Survey result (C9)

Implementation step 1 ran on 2026-12-18, including apparatus and continuity as owner decision 1 requires. The report is `Partition-Survey-2026-12-18.md`. In short:
- **Clean:** `spatialFloors`, `structuralLifecycleAndOwnership.Floors`, `corridorContent`, `sharedBranchKnowledge`, `sharedFloorKnowledge`, and every list inside a floor element.
- **Clean only by an unenforced naming rule:** `structuralInvestment` (ids start with their floor's id, but nothing validates it).
- **Not clean (design stop):** `fineRoomPlacements`, `monsterContinuity` and `trapApparatus`. They are ordered by assignment id, an assignment keeps its id when it moves to another floor, and returned entries sit on no floor. This applies to the canonical primary's copies and to the coordinator's apparatus and continuity records.

Under owner decision 1 the survey's stop means option B for apparatus and continuity unless the owner decides otherwise. Section 7.4 lists what is still open.

### 7.2 Corrections that hold whatever the owner chooses

- **Per-member floor order (amends revision 2, 5.1).** Members order floors differently:
  - `spatialFloors` by floor index;
  - the members keyed by `FloorInstanceId` by the id compared ordinally.

  The schema table therefore declares, for each floor-keyed member, its floor order key: floor index, or floor id compared ordinally. Reassembly orders floor segments per member by that key. To make this possible without reading the floor records, each floor-page entry also carries the floor's `FloorInstanceId` (string) and `FloorIndex`. A page entry then grows by the id length (about 20 B) and 4 B, which stays within the 24 KiB page limit at 64 entries.
- **Declared-global members.** The schema table lists members that stay in the skeleton:
  - `structuralLifecycleAndOwnership.ReturnedContents` and `runHistory`, which are not floor members;
  - whichever of `fineRoomPlacements`, `monsterContinuity` and `trapApparatus` the owner's choice leaves global.

  The floor-key test fails on any floor-keyed member that is neither segmented nor declared global.
- **Floor-key test for the runtime (C8).** The same test runs over the runtime codec schema table. Any field of the global `runtime` record whose elements carry a floor key must either move to `runtime-floor` or be declared global with its reason. A declared-global runtime field must match a declared-global primary member or the coordinator's apparatus and continuity, so the global `runtime` record cannot grow with floors unnoticed.
- **`structuralInvestment`:** segmented by id prefix only if a new schema-24 validation rule requires every structure id to start with an existing floor id followed by `.`. Otherwise it is declared global. This is part of the owner choice in 7.4.

### 7.3 P2 and ordinary-publication writes (C7; adds to revision 2, 5.5)

P2 will make ordinary publications write records (the save primary's changed floor segments). Authority condition 3 ("records are written only inside an H1 root publication") and the GC rule ("only on the root publication path") forbid that today. P2 must therefore amend:
- condition 3, to "only inside an H1 publication, after that publication's verification";
- the GC and sweep rules, to run inside the boundary on whichever publication path writes records.

This is a store-rule change, not a root version. E3's "P2 without another root version" is not overstated by this point. However, section 7.4 shows that option B, which owner decision 1 names as the fallback, does need a root version in P2.

### 7.4 What waits for the owner

From the survey report's options:
- **B for apparatus and continuity** (owner decision 1's named fallback): they stay global records in PR 1 and are split in P2, before release, with a root version allocation and no migration.
- **The primary's own copies** of `monsterContinuity` and `trapApparatus`: recommended B as well, staying in the skeleton until P2.
- **`fineRoomPlacements`:** recommended R, a schema-24-only change of its canonical order to floor first, then assignment id (about 1 day). Alternatively it stays global (B).
- **`structuralInvestment`:** recommended the new validation rule (7.2).
- **A′** (codec split of the coordinator's records only, by current floor, with a global remainder for returned entries): possible in about 3 to 5 days. It makes the root writes floor-independent in PR 1 but does not fix the primary's copies.

Implementation step 2 does not start until the owner decides.

## 8. Coordination boundary duration (C10)

A2 measures the duration of the publication coordination boundary (3.1, steps 3 to 11) on the reference PC, in the Editor and in the Windows Development Player (A5's route). It reports, for normal and adverse content at two floors:
- the median and maximum duration;
- the split by step (sweep, write, re-read, H1, readback with the disk closure check, GC);
- the admission latency observed while the boundary is held.

These are compared with registry line 64's "brief". No threshold is assumed: the owner approves thresholds after seeing the numbers, as for A5.

## 9. Offline verifier (amends revision 2, 10.4)

- `verify <save>` also checks that the receipt pins the document's SHA-256 (and any pending or prepare receipt's document, where present).
- **Stated limit:** the verifier reads frame headers and reference tables without decoding payloads. It proves that every file is present and matches its hash, and that the receipt binds the document. It is **necessary, not sufficient**: full validity needs the game's strict decode and restore. Every consumer that needs full validity (UAT reopen checks) also opens the save in the game.
- `clear-quarantine` (5.3) is the only writing command.

## 10. Tests added (amends revision 2, 13.2)

All regular tier:
1. **N1:** a failed root leaves temporary files with the same publication sequence; the retry sweeps them and succeeds.
2. **N2:** orphans pushed past the file bound by repeated failed candidates; the next root sweeps them and passes the capacity check.
3. **Stale candidate:** the head moves between verification and the boundary; nothing is written and the catch-up succeeds.
4. **C2:** readback with a record deleted on disk after step 8 (fault-injecting file system) refuses and does not retire, on the `TryBind` path.
5. **Deletion validity:** deletion of an invalid folder set is refused, with every byte preserved; deletion of a valid set succeeds at every crash point, resuming from the tombstone.
6. **Deletion concurrency:** deletion while another session holds the lock is refused.
7. **Session lock:** a second open of the same save is refused (`fine.store.in_use`); a store holding only the lock file is not evidence.
8. **Real Windows file system:** `DeleteEmptyDirectoryContained`, `CreateDirectoryContained`, `DirectoryExists` and `OpenExclusive`, extending `Gd66WindowsSpatialMigrationFileSystemTests` (with revision 2's item 9).
9. **Quarantine clearing tool:** Python tests (refuses with the lock held; refuses an invalid set; deletes only the confirmed list; writes a receipt).
10. **Per-member floor order:** reassembly with floors whose index order differs from their id order.
11. **Runtime floor-key test (C8).**
12. **Verifier:** detects a receipt that does not pin the document.

## 11. Effort

| Part | Estimate |
| --- | --- |
| Revision 2's P1 total | 3.5 to 5.5 weeks |
| C1 to C10 (sweep and head check, the `TryBind` closure check, the session lock, deletion rules and directory delete, the quarantine tool, per-member order, runtime floor-key test, boundary measurement) | +3 to 5 working days |
| Owner's choice in 7.4 | B: 0. R for `fineRoomPlacements`: about 1 day. The `structuralInvestment` rule: about 0.5 day. A′: 3 to 5 days |
| **Total with the recommended choice (B, R, the investment rule)** | **about 4 to 6.5 weeks** |

The owner was told 4 to 6 weeks. With the recommended choice the top of the range rises by about half a week. With A′ it rises by about one more week.

## 12. Implementation order (amends revision 2 section 14)

Step 1 is done (stop). Step 2 onward is unchanged, starting only after the owner decides section 7.4. Step 3 includes the sweep, the head check, the session lock and the directory operations. Step 5 includes section 4's disk closure check on the `TryBind` path and section 5's deletion rules. Step 8 includes the quarantine tool. Step 10 (A2) includes section 8's boundary measurement.
