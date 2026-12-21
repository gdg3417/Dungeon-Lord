# Root format design, revision 2: `fine.root.occupied.v2`, codec `fine.codec.v1`, store `fine.store.v1`

**Status:** design only. No P1 code exists. This revision goes to the design review chat for one check before implementation (owner decision 4). It does not edit the original note or the addendum.

**Prepared:** 2026-12-18 by Claude Code, implementer of activation PR 1.
- Requested configuration: Opus 5.5 High. Effective: `claude-opus-5-5`, effort `high`, local Windows session. No fallback, no substitution.
- Classification: ambiguous and high risk (save format, atomic persistence, crash recovery).

**Inputs (SHA-256 verified before use):**

| File | SHA-256 |
| --- | --- |
| `Root-Format-Design-Note-2026-12-17.md` (the note) | `5e4cb3a39a4324393d6f19304d4a03e0070636a16bb0160360258ba422c8f685` |
| `Root-Format-Design-Note-Addendum-Two-Floor-2026-12-18.md` (the addendum) | `88c5e289318d9b06c07f95aef551cc3fb0fd5b4c9d36804a8a26db3293dd6042` |
| `Root-Format-Design-Review-2026-12-18.md` (the review) | `ca773b1a93446cca895f9223388189b77ab691e01b2474fce4f40cce53c0d44c` |
| `Owner-Decisions-Root-Format-2026-12-18.md` (owner decisions, binding) | `4cb6837c67ddab7c3e5716a3c851d21aa5f7edd61a39bebe3b1868c077087c13` |
| `P2b-Root-Growth-Diagnosis-2026-12-16.md` (size inputs) | `6a1214084e5065070e0205c5e447e858efedb988e8f93934f257222dfdac95a7` |

**Source base:** `main` `54894c769a4c19109a216d4cd7ea9086a33d3eea`. Branch `claude/phase8-native-activation-1` at `ce2afb7b` (PR #286 docs corrections and A1; neither touches the root). File and line references are at that base. PR #289 is **open** (head `766abbd7`), checked 2026-12-18.

**How to read this revision.** It replaces the note's sections 4, 6, 9 and 10 and corrects sections 3, 7 and 11. Where a section of the note is not mentioned, it still applies. Section 2 maps every finding to the text that resolves it.

---

## 1. Owner decisions applied

| Owner decision (2026-12-18) | Applied in |
| --- | --- |
| 1. Review accepted without rerun; the implementation gets its own independent review before merge | Section 13 |
| 2. E3 = D1: P1 now, P2 later as a pre-release item that blocks public release; review 5.3 items 1 to 4 written into the v2 allocation before implementation | Section 5 |
| 3. D3: sidecar record store with F1, F2, F5, F6 and F10 fixed | Sections 6, 7, 8 |
| 4. Fix F1 to F15 in a revised note before any P1 code; the review chat checks once | This document; section 2 |
| 5. Keep 1,376,846 B for the active document; kind-specific byte limits, count limits, an aggregate store bound and a file-count bound, derived per review 5.8; numbers approved separately | Section 9 (limits table for owner approval) |
| 6. "Owner saves" and "migration fixtures" mean the whole folder set; the 5.7 storage tooling change goes inside activation PR 1, after PR #289 merges | Sections 10 and 11 |
| D2, D6 to D9 as worded in review section 6; D5 settled (Milestone 4) | Section 12 |

Scope reminders that still bind: production stays on schema 23 in this PR; native play stays at two floors in both activation PRs (floors 3 to 5 are Milestone 4); no migration from `fine.root.occupied.v1`.

## 2. Finding resolution map

| Finding | Severity | Resolution | Where |
| --- | --- | --- | --- |
| F1 GC can delete an in-flight candidate's records | High | GC runs only on the root publication path, inside the publication coordination boundary, mutually excluded with record writing; re-read and hash every referenced record before staging | 7.2, 7.3 |
| F2 Partial file under a digest name | High | Write to a temporary name, flush, no-clobber move to the digest name; quarantine (never delete) a digest-named file that does not hash to its name; open refuses if a selectable document references it | 7.4 |
| F3 Apparatus and continuity have no record kind | High | New global kinds `fine.record.apparatus` and `fine.record.continuity`, holding today's exact `ContractJsonWriter` bytes inside the codec frame, with today's re-encode checks | 4.3 |
| F4 Primary record underspecified for P2 | High | Review 5.3 items 1 to 4 in full | Section 5 |
| F5 Readback and recovery must resolve records from disk | High | Normative rule; separate resolver types so an on-disk validation cannot receive the in-memory store; every caller listed | 7.5 |
| F6 Missing document with populated store | Medium-High | A non-empty store is recovery-relevant evidence; creation refuses; folder-set delete in a defined order with a tombstone | 7.6 |
| F7 D6 wording not true under P1 | Medium | D6 replaced by the review's wording; section 3 of the note corrected | 3, 12 |
| F8 Per-record limits reused; no aggregate bound | Medium | Derived limits table, aggregate closure bound, store file-count bound, page-count bound; the "345,000 floors" claim withdrawn | Section 9 |
| F9 Folder set specified in one line | Medium | Definition, copy rule, identity, offline verifier, consumer changes | Section 10 |
| F10 Durability mischaracterized; refusal rule not normative | Medium | Corrected description; directory created once and probed; normative probe-first refusal with a stable reason | 7.7 |
| F11 Codec rule gaps | Medium | Six rules plus the string-prefix rule; `link.xml` for the 54 types; Player self-check | 4.2, 4.5 |
| F12 Missing tests | Medium | Review 5.12 items 1 to 11, added to the note's list | Section 13 |
| F13 Soak cases miscounted | Low | Four cases list `fine.root.occupied.v1` (identifier lines 87, 115, 147 and 200 of `Docs/testing/soak-dependencies.json`; case entries at the review's lines 69, 100, 130 and 184) | 13.4 |
| F14 Estimate details | Low | Page write corrected; Q10 sensitivity recorded; base-save cap stated | 8.4 |
| F15 Registry text | Low | Amendment text for registry lines 59 and 60 | 12.2 |

## 3. Bounded-cost reading (replaces note section 3)

This is D6 in the review's wording, which the owner approved:

> The root manifest and each root publication's record writes are bounded by changed state and independent of total floors. Under P1 the active document and every ordinary publication still grow with floors through the save primary, until P2. The total store grows linearly with floors.

The note's earlier claim that "the active document and per-publication write do not grow with total floors" is withdrawn for P1. It becomes true only with P2.

## 4. Codec `fine.codec.v1` (replaces note 4.2)

Unchanged from the note: `BinaryWriter` and `BinaryReader` primitives only; no `JsonUtility`, no runtime reflection, no culture-sensitive formatting, no Unity API; little-endian two's complement, IEEE-754 bit patterns, strict UTF-8; a checked-in schema table `fine_codec_schema_v1` and an Editor generator whose C# output is checked in; strict reading with re-encode identity.

### 4.1 Record frame (revised)

| Part | Encoding |
| --- | --- |
| Magic | 4 bytes `DLFR` |
| Codec version | u16 = 1 |
| Kind | string (i32 byte length, strict UTF-8; rule 4.2.7) |
| Kind version | u16 |
| Reference table | i32 count `n`, then `n` references in order of appearance in the payload |
| Payload length | i32 |
| Payload | bytes |

**Reference** (one syntax everywhere, review 5.3 item 4): kind string, kind version u16, 32 raw SHA-256 bytes. Inside the payload a reference is written in the same form at its field position.

**Reference table rule.** The table must equal, element for element, the references met while decoding the payload in field order. The strict reader refuses any difference. The table exists so that GC, the offline verifier (section 10.4) and the closure computation can walk references without kind-specific decoding. It carries no information the payload does not.

### 4.2 Codec rules

The note's primitive rules stay (bool strictly 0 or 1; raw float and double bits; `decimal.GetBits` with invalid flags refused and scale preserved; a presence byte for every reference-typed position; collection count then elements; lists and arrays in source order; dictionaries and sets in ordinal key order, strictly ascending). Added (review 5.5):

1. **Aliasing.** The schema table declares exactly two aliases, `canonicalSpatialAuthority` and `spatialFloors`, each with its alias target. Capture walks the object graph with a reference-identity set and refuses any other shared reference (reason `fine.codec.shared_reference`). Decode creates one object and rebinds the declared aliases to it. This replaces the enforcement in `RecordRuntime` (`FineDetachedForeground.OccupiedRoot.cs:68-71`).
2. **No decode-time normalization.** Corridor content is required to be canonical at capture (refused otherwise, `fine.codec.noncanonical`). Decode never normalizes. v1's decode canonicalization (`OccupiedRoot.cs:134-135`) is removed with the v1 reader, so re-encode identity compares what was written.
3. **Exact runtime types.** Capture refuses an object whose runtime type differs from the declared field type (`fine.codec.type_mismatch`). No polymorphic positions are allowed in the schema table; a declared polymorphic field fails generation.
4. **Enums.** A plain enum is refused if its value is not a defined member. A `[Flags]` enum is validated by mask: the value must have no bit outside the union of defined members. Both checks use tables emitted by the generator, not reflection.
5. **Capture-side strings.** Capture refuses a string that contains a lone surrogate (`fine.codec.invalid_string`), so strict UTF-8 is always possible. The schema table records, for every string field, its source (content id, localization key, generated identifier or player text). The generator fails on a field without a recorded source. Implementation shows for each source that it cannot produce a lone surrogate, or adds the refusal at that source's own validation. A root that cannot be encoded is refused like any other capture refusal (retention signals, gameplay continues), never written partially.
6. **Per-field collection bounds.** Every collection field in the schema table carries a maximum count and the content cap it comes from (section 9.2). The generator fails on a collection without one. The reader refuses a count above the bound before allocating.
7. **String length prefix.** Every string, including the frame's kind string, uses the codec's own i32 byte-length prefix, never `BinaryWriter.Write(string)`'s variable-length prefix.

### 4.3 What the codec covers

Inside the root: the runtime records (4.4), expedition rewards (today `RunLootSummary` text at `OccupiedRoot.cs:429` and `:702-709`), and the reward text inside `NativeExecutionIdentity` (`FineDetachedForeground.cs:910-931`, `:1000`). The identity definition changes; schema 24 is unreleased, so no migration.

Not covered: the canonical primary. It stays canonical JSON bytes (D7). Apparatus and continuity stay `ContractJsonWriter` bytes inside a codec frame (F3), because per-floor canonical encodings of `TrapApparatusState` and `MonsterContinuityState` do not exist; a per-floor split is deferred (section 5.5).

### 4.4 Record kinds (all `fine.codec.v1`, kind version 1)

| Kind | Content | References | Changes when |
| --- | --- | --- | --- |
| `fine.record.template` | Floorless template primary, canonical JSON bytes | none | Never within a save |
| `fine.record.primary` | P2 segmented form of the root's confirmed primary (section 5): skeleton bytes, insertion table, page and history references | floor pages, `primary-history` | Every root |
| `fine.record.primary-floor` | One floor's canonical JSON segments, one per floor-keyed member (section 5) | none | That floor changed |
| `fine.record.primary-history` | One run-history element's canonical JSON bytes | none | Never |
| `fine.record.runtime` | Global runtime (`SaveData` outside floors and history) in the codec | floor pages, `history` | Every root |
| `fine.record.runtime-floor` | One floor's runtime members (spatial floor, floor knowledge, corridor content, and the coordinator's per-floor counters: vacancy episode, condition revision, maintained triple) in the codec | none | That floor changed |
| `fine.record.history` | One `RunOutcomeRecord` in the codec | none | Never |
| `fine.record.floor-page` | Up to 64 entries: floor ordinal, `primary-floor` reference, `runtime-floor` reference | floor records | A floor on that page changed |
| `fine.record.expedition` | One expedition: today's `WriteRootExpedition` content with rewards in the codec; `AdmissionContinuity` stays inline (review 5.4); admission basis as a reference | one `runtime` | The expedition changed (live ones every root; retired shells never) |
| `fine.record.apparatus` | Coordinator trap apparatus: today's exact `ContractJsonWriter` bytes | none | Apparatus changed |
| `fine.record.continuity` | Coordinator monster continuity: today's exact `ContractJsonWriter` bytes | none | Continuity changed |

Eleven kinds. Apparatus and continuity keep today's restore checks: decode, canonical re-encode equality (`OccupiedRoot.cs:502-509`, `:522-525`), and the runtime's own `monsterContinuity` and `trapApparatus` required absent (`FineExactRuntime.cs:44-55`).

**Two history encodings.** Each history entry is stored twice: canonical (`primary-history`, used to reassemble the primary byte for byte) and codec (`history`, used by the runtime). This keeps `JsonUtility` out of the root reader (review 5.3 item 2). Cost: about 70 KB normal and 175 KB adverse at the cap, once each in the store, not per expedition.

### 4.5 Retiring the `FineExactRuntime` table (D9), IL2CPP

- The bit and null side table is retired; presence bytes and raw bits replace it.
- `Difference` (`FineExactRuntime.cs:87-95`) is kept as the codec-independent check at capture, at admission and in the independent proof.
- `Difference` walks fields by reflection. A `link.xml` entry preserves all 54 runtime types and their fields, so IL2CPP stripping cannot silently weaken it.
- **Player self-check (gate before activation):** a Development Player build decodes and re-encodes every golden vector and runs `Difference` on one restored runtime. It runs in A5's Windows Development Player session through the development-only route that both inactive-successor guards accept unchanged. Its pass is a precondition for activation in PR 2.

## 5. Primary segmentation for P2 reuse (review 5.3 items 1 to 4)

### 5.1 Item 1: `fine.record.primary` is the P2 segmented form

Payload, in order:
1. **Skeleton:** the canonical primary's bytes with every floor-keyed element run and the run-history element run removed. Everything else (members outside floors and history, all JSON punctuation, the empty brackets of each removed run) stays.
2. **Insertion table:** i32 count, then for each insertion point: byte offset into the skeleton (strictly ascending), source (`floor-member m` or `history`), and the member index `m`.
3. **Floor-page references**, in page order.
4. **`primary-history` references**, in history order (at most H).

**Reassembly rule** (byte level, no re-rendering): walk the insertion points in offset order. At a `floor-member m` point, take segment `m` of each floor's `primary-floor` record in ascending floor ordinal (floors from the page entries), drop empty segments, and join the rest with one `,` (0x2C). At a `history` point, take the `primary-history` records in order and join with `,`. Copy skeleton bytes between points unchanged. The result must equal the stored canonical primary byte for byte (registry line 47's condition), checked at capture (split, reassemble, compare) and at restore.

**Segment rule.** A segment is the exact bytes of a contiguous run of array elements, inner separating commas included, outer commas excluded. A `primary-floor` record holds one segment per floor-keyed member, in member order, each possibly empty.

P2 can then define the save's confirmed identity as the digest of this record and carry the save primary as a reference to it. No new kind or kind version is needed for that.

### 5.2 Item 2: canonical byte segments, never codec renderings

Every part of the primary is stored as canonical JSON bytes: skeleton, floor segments, history segments. The runtime keeps its own codec `history` records. The root reader never renders canonical JSON from codec data, so it stays independent of `JsonUtility`.

### 5.3 Item 3: the floor partition is proved in PR 1

- The schema table lists the floor-keyed members of the canonical primary. Candidates from a static read: spatial floors, room placements, monster continuity entries, apparatus entries, floor knowledge, corridor content.
- **Partition test (PR 1):** segment the root's confirmed primary from real two-floor captures and from the synthetic five-floor state, reassemble, and require byte identity.
- **Floor-key test (PR 1):** fails if any member whose elements carry a floor key is left in the skeleton.
- **Contiguity requirement:** each floor-keyed array's elements must appear in the canonical bytes grouped by floor in ascending floor order. If any floor-keyed member is not contiguous by floor in canonical order, segmentation cannot be byte-exact without re-rendering. That is a **design stop**: I report it to the owner and the review chat before continuing, rather than choosing a workaround. This check is P1's first implementation step (section 14), so a stop costs little.

### 5.4 Item 4: reachability over every reference in the document

- **Reachability roots** are (a) the manifest's reference table and (b) a fine-owner document member `StoreReferences`: an ordered list of references the document makes outside the manifest, in the 4.1 syntax (base64 of the concatenated references). Under P1 it is present and empty, and the reader requires it to be empty. P2 fills it (for example with the save primary's reference). Readers and GC already treat it as a root, so P2 adds references without a store or GC change.
- **Closure** is computed by walking reference tables from the roots. GC, the offline verifier and the aggregate bound (9.3) use the same closure function.

### 5.5 What P2 still changes, and one honest limit

P2 changes the schema-24 document (carrying `primary` as a reference, filling `StoreReferences`, redefining the confirmed identity) and the canonical limits for a logical primary above 165 spatial records. It does not need a new root kind or a new version of any record kind in this table.

**Limit:** `fine.record.apparatus` and `fine.record.continuity` are global and grow with floors. Within this PR's caps they are small (section 9). If a future floor capacity makes them exceed their limit, splitting them per floor needs a new record kind and a manifest change, which is a root version change. That decision belongs to the N-floor coordinator work (Milestone 4 or later), not to P2.

## 6. Root manifest and layout (replaces note 4.1, 4.4 and 4.5)

**Layout (the folder set, section 10):**

```
<save>                        active document (H1 commit point)
<save>.fine-input.receipt     H1 receipt (+ .pending and .prepare when present)
<save>.fine-records/          record store, fine.store.v1
    <64 lowercase hex>        committed record, name = SHA-256 of the bytes
    .tmp-<seq>-<n>            record being written (7.4)
    <64 hex>.quarantine-<n>   bytes that did not hash to their name (7.4)
```

**Manifest** (`fine.root.occupied.v2`): a codec frame of that kind, embedded in the document as one base64 string at today's `RootPrimary` position.
- Scalars, unchanged from the note: `Executable`, `ManifestSha256`, `PriorRoot`, `PriorTranscript`, `Funding`, `ReplayableFrom`, `OpeningSequence`, `OpportunityPredecessor`, `ScheduleSeeded`, `ScheduleProfile`, the accepted, processed and closed horizons, and the scalar `State` fields (`RestorationSpent` as bits).
- References: template, primary, runtime, apparatus, continuity, then expeditions in sequence order.
- **No floor-page list in the manifest** (changed from the note). Pages are reached through `primary` and `runtime`, which must reference the identical page list (checked at restore). The manifest is therefore floor-independent: about 1.5 KiB plus about 46 B per expedition.

**Floor count.** Derived from the page entries. Restore checks it against the compiled visits as v1 does (`OccupiedRoot.cs:521`) and against `NativeFloorCapacity = 2`, a code constant (replacing the literal at `:501`). Capture refuses beyond capacity. The expedition floor-ordinal check against compiled visits (`:568`) stays.

**Floor index capacity** is now a limit, not a format claim: at most `MaximumFloorPages` pages per record (section 9). The note's "about 345,000 floors" is withdrawn.

## 7. Store, publication and recovery (replaces note 4.8 and 4.9)

### 7.1 Authority conditions

The six conditions of review 5.1 are normative for this design and go into the registry text (12.2):
1. No independent read path: a record has meaning only through a reference reachable from an H1-selected document. Directory listing is used only by GC and the capacity check and never affects a validation outcome.
2. State only: records hold state, never inputs; the ordered transcript stays in the document.
3. Single write path: records are written only inside an H1 root publication, after independent verification.
4. Disk-resolved validation (7.5).
5. No reachable deletion, and GC never runs concurrently with record writing (7.3).
6. Presence never authorizes: a missing or invalid record makes the save invalid, never missing, and cannot authorize creation or a reset (7.6, registry line 15).

### 7.2 Root publication sequence

1. **Verify in memory first,** exactly as today: a fresh validator replays the committed predecessor; a second fresh instance restores the candidate from the **in-memory** resolver; the restored state must equal the causal state; the confirmed primary is compared byte for byte. Nothing is written before this passes.
2. **Probe durability** (7.7). Refuse before writing anything if the platform cannot provide the H1 model.
3. **Enter the publication coordination boundary** (the brief boundary registry line 64 already allows). Steps 4 to 9 run inside it. Ordinary publications and cold-open recovery cannot interleave.
4. **Capacity check:** enumerate the store (cap from section 9); refuse with `fine.store.capacity` if the file count would exceed the bound after this publication's new records, or if the candidate closure exceeds the aggregate bound. Nothing has been written.
5. **Write new records** (7.4). A record whose digest-named file already exists is re-read and hashed; equal is accepted, unequal is handled by the quarantine rule.
6. **Re-read and hash every referenced record** in the candidate closure from disk.
7. **H1 as today:** stage the prepare record and the receipt, replace the save atomically.
8. **Validated readback** of the save and receipt pair, resolving every record from disk (7.5). Then retire.
9. **GC** (7.3).
10. Leave the boundary.

Crash table (review 5.2, corrected form):

| Crash during or after | Result |
| --- | --- |
| A record write | Temporary file only; the digest name never holds partial bytes; temporary files are removed by a later GC |
| Records written, before staging | Orphans; safe because GC cannot run outside the boundary |
| Staged, before replace | Existing H1 recovery selects exactly one receipt; candidate records are orphans |
| Replaced, before readback | Recovery resolves the selected document's records from disk (7.5) |
| After readback, during GC | Only files unreachable from the selected document are deleted; a GC failure records a diagnostic, never undoes the commit, and is retried at the next root |
| Document absent, store present | Refused as unresolved evidence (7.6) |

The existing 18-stage interruption test gains each new stage above, each followed by a cold open in a new process context.

### 7.3 GC

- Runs only at step 9 of a root publication, never from ordinary publication, cold-open recovery or any other path.
- Computes the closure from the active document and from every candidate that H1 recovery could still select (a pending or prepared receipt's document).
- Deletes only: (a) digest-named files outside that closure; (b) temporary files matching `.tmp-<seq>-<n>` exactly (safe because no writer can run inside the boundary).
- Never deletes a quarantined file, a file with any other name, a subdirectory, or anything reached through a reparse point. Uppercase or near-digest names are ignored.
- If the store listing exceeds its cap, GC stops with a diagnostic and deletes nothing.

### 7.4 Record writing and quarantine (F2)

1. Write the bytes to `.tmp-<publication sequence>-<n>` with `WriteAllBytesDurable` (`CreateNew`, write-through).
2. No-clobber `MoveSameDirectoryAtomic` to the digest name.
3. If the digest name already exists: read and hash it.
   - Hash equals the name: accept (same record); delete the temporary file.
   - Hash differs and **no selectable document references it:** move it to `<digest>.quarantine-<n>` (never delete), then move the temporary file into place. Quarantine is bounded (section 9); at the bound the root is refused with `fine.store.capacity`, nothing deleted.
   - Hash differs and **a selectable document references it:** that document is invalid. Open refuses fail-closed (`fine.root.occupied_invalid`) with every byte preserved; this publication is refused.

### 7.5 Disk-resolved validation (F5)

**Rule:** every validation of an on-disk save resolves each referenced record from the store on disk, hashes it, checks kind and version, decodes strictly, and refuses on any miss. This covers publication readback, `RecoverFine`, cold open and recovery in a new process. Only step 1 of 7.2 uses the in-memory store.

**API:** the validator takes a record resolver. Two types: `DiskRecordResolver`, constructed only from the save path and the injected `ISpatialMigrationFileSystem`, and `CandidateRecordResolver`, constructed only by the root capture. On-disk validation entry points accept only `DiskRecordResolver`, so the type system prevents passing the in-memory store.

**Impacted callers** (at `ce2afb7b`):

| Site | Change |
| --- | --- |
| `FineNativeBootstrap.TryValidate` (`FineNativeBootstrap.cs:33`) | Takes a `DiskRecordResolver` |
| `DetachedCompleteSaveContract.cs:316` (the only production call of `TryValidate`) | Passes the resolver for the path being validated |
| `FineAcceptedInputReceipt.RecoverFine` overloads (`:298`, `:302`, `:332`) and their calls (`:256`, `:291`, `:311`) | Build the resolver from `activePath` and `files`; the readback and recovery validate callbacks (`:248`, `:371`) use it |
| `DetachedCanonicalWriteAuthority.cs:1060`, `:1125` | Same, through `RecoverFine` |
| `H1F4RecoveryIntegrationTests.cs:5626` and every test helper that validates on-disk native bytes | Updated; the review's test 4 (section 13) covers missing, truncated and wrong-hash records |

### 7.6 Missing document, creation and deletion (F6)

- `SpatialMigrationRecoveryEvidenceProbe` (`:45-50`) also checks `<save>.fine-records/`. A store directory that holds any file is recovery-relevant evidence. `RecoverFine` then returns an unresolved-evidence state, not `Missing` (`FineAcceptedInputReceipt.cs:351-356`).
- Native creation refuses at a path whose store holds any file (`fine.store.unresolved_evidence`), with every file preserved. An empty store directory does not block creation.
- **Folder-set deletion primitive** (implemented and tested inactive in PR 1, wired to the in-game delete and new-game paths in PR 2):
  1. Refuse if an H1 recovery obligation exists (a pending or prepared receipt), per registry line 15 and the carried-forward rule.
  2. Rename the document to `<save>.deleting` (atomic, write-through).
  3. Delete the receipts, then the store's files, then the store directory.
  4. Delete the tombstone.
  - A crash leaves `<save>.deleting`. Open sees the tombstone and reports a resumable player-confirmed deletion, which only the explicit delete or reset workflow may finish. It never creates a new save over it.

### 7.7 Durability on Windows (F10)

- **Correct description:** Windows has no directory flush. `FlushDirectory` (`WindowsSpatialMigrationFileSystem.cs:187-194`) only revalidates that the path is a local, non-redirected NTFS directory. Durability comes from write-through file creation (`:156-180`) and write-through rename (`:254-286`). This extends the model the project already accepted for H1 receipts and saves.
- **Directory creation:** the file-system interface (`DetachedSpatialMigrationTransaction.cs:205-216`) gains `CreateDirectoryContained(path)` and `DirectoryExists(path)`. The store directory is created once, at the first occupied root, then probed like the save directory: no reparse point, contained, NTFS fixed volume.
- **Residual risk (recorded):** power loss between directory creation and the first write-through file creation is covered only by fail-closed refusal on the next open (7.5), not by a flush.
- **Normative rule** (also in the registry text): "A platform whose injected file system cannot provide the H1 durability model refuses before writing any record, with a stable reason code." Reason `fine.store.durability_unavailable`. Today `RuntimeSpatialMigrationFileSystem.FlushDirectory` throws (`DetachedSpatialMigrationTransaction.cs:233-238`) only after records would have been written; step 2 of 7.2 probes first.

### 7.8 Restoration

As the note's 4.8, with: records resolved from disk (7.5); kind and version dispatch per reference; strict decode with the reference-table rule; re-encode identity; the second independent decode that v1 performs (`OccupiedRoot.cs:515`, `:530`) kept; apparatus and continuity checks (4.4); primary reassembly compared byte for byte (5.1); the floor and expedition checks (section 6); strict re-capture of the same manifest and record set. Any failure refuses with `fine.root.occupied_invalid`, preserves every byte, and offers no reset.

### 7.9 Versions and refusal

Unchanged from note 4.10: `fine.root.empty.v1` kept; `fine.root.occupied.v2` accepted; `fine.root.occupied.v1` retired and refused with no migration; anything else refused. Also refused: unknown codec version, record kind or kind version; a reference whose kind does not match its record; a reference table that differs from the payload's references; a non-empty `StoreReferences` under P1.

## 8. Sizes (corrects note section 7 and the addendum)

Inputs are P2b's Editor measurements at two floors (KiB): P0 = 3.2, f = 3.4 (adverse 6.8), h = 7.0 (range 6.4 to 7.1; adverse 17.5), K = 2, X = 26 (adverse 65), W = 11 shells of 1.35, g = 8 (adverse 20 assumed at ×2.5). The codec's saving over JSON text is not assumed. New in revision 2: each history entry is stored twice (canonical and codec).

### 8.1 At two floors (the scope of both activation PRs)

| | Normal | Adverse |
| --- | --- | --- |
| Active document (every publication) | 98 to 115 KB | about 226 KB (17% of 1,376,846 B) |
| Root publication: new records | about 210 KB | about 500 KB |
| Root publication: total write | about 310 to 325 KB | about 726 KB |
| Store on disk (one generation) | about 240 KB | about 560 KB |
| v1 today, for comparison | 559 to 611 KB measured per publication | about 104% of the limit by formula |

Root publication records (normal): primary 4, primary-floor 6.8, primary-history 60 (about 8.5 new runs), runtime 8, runtime-floor 6.8, history 60, page 0.15, live expeditions 52, new shells 11, manifest 1.5.

### 8.2 Synthetic floor counts (format check only; gameplay stays at two floors)

| Floors | Manifest | Root write when one floor changes | Store, normal / adverse |
| --- | --- | --- | --- |
| 5 | about 2 KiB | about 210 KB normal | about 0.26 MB / 0.6 MB |
| 100 | about 2 KiB | same + about 0.1 KiB of page references | about 0.9 MB / 1.9 MB |
| 500 | about 2 KiB | same + about 0.6 KiB of page references | about 3.6 MB / 7.3 MB |

Under P1 the active document grows with floors through the save primary (section 3): about 108 to 125 KB at five floors, and 100 floors exceed the canonical limits (165 spatial records). P2 removes that growth.

### 8.3 Limits on the active document

The 1,376,846 B limit for the active document is kept (owner decision 5). The living-dungeon base-save cap (262,144 B) is the nearer bound for the save primary under adverse content: about 192 KiB, roughly 73% at two floors. No change is proposed.

### 8.4 Corrections (F14)

- Root publication page write at two floors is one page with two entries, about 0.15 KB, not "9 KB".
- Q10 (v1 at about 104% adverse at two floors) is a formula extrapolation; over P2b's measured h range it spans 97% to 105%. No decision depends on it.
- The base-save cap is stated in 8.3.

## 9. Limits for owner approval (review 5.8)

Nothing in this section is approved yet. The numbers go into a new typed config file, `Assets/_Project/Data/Production/Save/fine_store_limits.json` (AGENTS rule 4), loaded and validated like `save_spatial_migration_limits.json`. That file is new, so the soak tier runs fresh (it does anyway).

### 9.1 Derivation rule

- **Base:** P2b's measured normal size of the matching content (KiB).
- **Adverse multiplier:** P2b's: floor content ×2, history entry ×2.5, party and expedition state ×2.5.
- **Margin:** ×2 over adverse for sizes measured at their content cap. ×4 for sizes whose maximum-content value is not measured yet (per-floor content at maximum authored content; apparatus and continuity entries).
- **Rounding:** up to the next multiple of 8 KiB.
- **Confirmation:** A2 measures each kind's actual maximum on the synthetic adverse state before the merge candidate. If any measured size exceeds half its limit, I stop and bring revised numbers to the owner before the merge candidate.
- Parsed-node and string-character limits are JSON-parser limits and are not applied to binary records.

### 9.2 Per-record byte limits

| Kind | Base (normal) | Adverse | Margin | Limit |
| --- | --- | --- | --- | --- |
| `template` | 5.3 KiB (5,441 B measured) | ×1 (authored, not outcome-dependent) | ×2 | **16 KiB** |
| `primary` | skeleton 3.2 + references 0.4 | ×2.5 on the skeleton = 8.4 | ×2 | **24 KiB** |
| `primary-floor` | 3.4 | 6.8 | ×4 | **32 KiB** |
| `primary-history` | 7.1 (top of range) | 17.75 | ×2 | **40 KiB** |
| `runtime` | 8.0 | 20.0 | ×2 | **40 KiB** |
| `runtime-floor` | 3.4 | 6.8 | ×4 | **32 KiB** |
| `history` | 7.1 (codec assumed no smaller) | 17.75 | ×2 | **40 KiB** |
| `floor-page` | structural: 64 × 72 B + frame ≈ 4.6 | ×1 | none | **8 KiB** |
| `expedition` | 26 (live; shells 1.35) | 65 | ×2 | **136 KiB** |
| `apparatus` | structural: 165 entries × 96 B assumed ≈ 15.5 | ×1 | ×2 | **32 KiB** |
| `continuity` | structural: 165 entries × 96 B assumed ≈ 15.5 | ×1 | ×2 | **32 KiB** |
| Manifest (inline in the document) | about 2 | ×1 | ×4 | **8 KiB** |

Apparatus and continuity are bounded by the canonical spatial record cap (165), times an assumed per-entry size of 96 B. The per-entry size is an assumption; A2 measures it.

Exceeding a per-record limit at capture refuses the root (`fine.store.record_limit`). Retention keeps signaling, gameplay continues, and nothing is written. Exceeding it at restore refuses the save (`fine.root.occupied_invalid`).

### 9.3 Count limits per collection

| Collection | Format bound (limit file) | Checked against at run time | Source cap |
| --- | --- | --- | --- |
| `history` and `primary-history` references per record | 100 | ≤ configured `MaxRunHistoryEntries` (10 today) | Config validation allows 1 to 100 (`BootstrapConfigValidationService.cs:110`) |
| Expedition references in the manifest | 128 | ≤ party capacity + H + 1 (13 today) | `GameplayPartyCapacity` 2 (`LivingDungeonForegroundConfig.cs:37`); retained shells = history window + 1 (P2b) |
| Floor-page references per `primary` or `runtime` | 8 (512 floors) | ≤ ceil(`NativeFloorCapacity` / 64) = 1 | Lore target of 500 floors; a limit, not a format bound |
| Entries per floor page | 64 | ≤ floors on that page | Fixed fan-out |
| Floor-keyed member segments per `primary-floor` | number of floor-keyed members in the schema table | exact | Schema table |
| Insertion points per `primary` | floor-keyed members + 1 | exact | Schema table |
| Codec collection fields inside records | per field in the schema table (rule 4.2.6) | per field | For example rooms ≤ 165 spatial records, materialized tiles ≤ 64, history ≤ H |

### 9.4 Aggregate store bound

**Proposed: a bound on the reachable closure, not "none".** Reason: moving bytes out of the only bounded file without a new bound would in effect remove the save byte limit for most of a native save.

Worst-case closure at today's caps (two floors, H = 10, party capacity 2, 11 shells), at the per-record limits:

| Records | Count | × limit | KiB |
| --- | --- | --- | --- |
| template, primary | 1 + 1 | 16, 24 | 40 |
| primary-floor | 2 | 32 | 64 |
| primary-history | 10 | 40 | 400 |
| runtime (current + 2 admission bases) | 3 | 40 | 120 |
| runtime-floor (current + 2 per basis) | 6 | 32 | 192 |
| history (current + bases' older entries, ≤ 3H) | 30 | 40 | 1,200 |
| floor-page | 3 | 8 | 24 |
| expedition (2 live + 11 shells) | 13 | 136 | 1,768 |
| apparatus, continuity | 2 | 32 | 64 |
| **Total** | **71 files** | | **3,872 KiB** |

- **Proposed closure bound:** **4 MiB (4,194,304 B)**, checked at capture before any write (refuse `fine.store.capacity`). Expected use: about 0.24 MB normal, about 0.56 MB adverse.
- **On disk** at most two closures (the active one and one generation awaiting GC) plus temporary files and quarantine: at most about 8.5 MiB at the limits.
- This bound is for two-floor capacity. Raising floor capacity (Milestone 4) means new limit values in the config file, not a format change.

### 9.5 Store file-count bound

- **Proposed:** **512 files** in `<save>.fine-records/`. That is two worst-case closures (142) plus quarantine (16) plus temporary files, with about 3× headroom.
- Enforced by the step-4 capacity check (refuse before writing) and by GC's listing cap (stop, delete nothing).
- **Quarantine bound:** 16 files. At the bound, a publication that would quarantine refuses instead.
- `EnumerateFiles` throws above its cap (`DetachedSpatialMigrationTransaction.cs:239-249`). The cap is now this declared bound rather than the canonical 5,392.

### 9.6 The 500-floor synthetic test

It uses **test-scoped limits** (clearly scoped in the test, AGENTS rule 4), because 500 floors exceed the two-floor closure and file bounds by design. It asserts that the manifest size and the root write for one changed floor differ between F = 5 and F = 500 only by the page references (≤ 1 KiB). It is short and asserts independence of F, so it stays regular tier (review 5.12).

## 10. Folder-set save (review 5.7)

### 10.1 Definition

A native save is one unit: `<save>`, `<save>.fine-input.receipt` (plus `.pending` and `.prepare` when present), `<save>.deleting` when present, and `<save>.fine-records/` with all its contents.

### 10.2 Copy rule

Copy only with the game closed (no publication running). If a copy must be taken while it might run: copy the store first, then the receipts, then the document. A newer store with an older document opens (records are content-addressed; a superset is harmless until GC). An older store with a newer document refuses. Restore the whole set, never the document alone.

### 10.3 Identity

A folder-set identity is: the document's SHA-256, the receipt's SHA-256 (and any pending or prepare receipt's), and the sorted list of digests in the document's closure (5.4). The identity's own digest is the SHA-256 of a canonical JSON object holding those three.

### 10.4 Offline verifier

`Tools/Presentation/fine_folder_set.py`, read-only. Commands:
- `identity <save>`: prints the identity.
- `verify <save>`: parses the document, decodes the manifest frame and `StoreReferences`, walks reference tables, hashes every closure file, and requires each name equal to its hash.

It reads only the frame header and reference table (4.1), so it needs no kind-specific decoder. It never writes or deletes. It has unit tests with golden frames shared with the C# golden vectors. Every consumer below uses it.

### 10.5 Consumers

| Consumer | Change in PR 1 |
| --- | --- |
| Retention decision (`development-storage-retention-2026-12-17.md:13-14`) and operations doc | One sentence each: "owner saves" and "migration fixtures" mean the whole folder set (owner decision 6 approved) |
| Owner saves and backups | Owner-facing instruction in the UAT preparation document: back up and restore the whole save folder with the game closed; never restore the document alone |
| UAT fixtures (`Docs/testing/owner-uat-preparation-and-artifact-lifecycle.md` line 20 "starting save identity" and line 45 inventory) | Starting save identity becomes the folder-set identity; copy steps copy the set; the reopen check runs the verifier. The first native fixtures for the owner appear in PR 2, but the rules land with the format |
| `development_storage.py` | `snapshot()` protected-material rule (`:251`) extends from the name `save_primary.json` to its sibling set (`save_primary.json.*`, including the `.fine-records` directory and contents) and to native save names used by fixtures. `references()` (`:264-270`) accepts a folder-set dependency row identified as in 10.3. Fixture inventory (`fine-bench-*`, `fine-shell-*`, `fine-native-cuts-*`) treats each set as one retention unit; no manifest may retire a store or receipt without its document. |
| `qualification_supervisor.py` | Owner-save guard (`:215`) is name-based and still works; unchanged. Evidence preservation that includes a native save copies and hashes the set |
| Scripts that copy or read `save_primary.json` | Of the 18 tool files that name it today, only those that handle a native save change. Candidates: `qualify_h1_f4.py` (`:226`) and `qualification_inputs.py`. Each is confirmed by test, and the list is recorded in the PR |

## 11. Storage tooling change and PR #289 (owner decision 6)

**Dependency.** The `development_storage.py` change goes inside this PR, after PR #289 merges. PR #289 is open (head `766abbd7`, based on `cfcf447`, before PR #288). Its residual-worktree recovery goes through the same `snapshot()` check, so one protected-set change in `snapshot()` after #289 merges covers it. I make no change inside #289 and never touch its branch.

**Plan:**
1. Everything that does not touch `development_storage.py` proceeds in the order of section 14: the verifier (10.4), the docs (10.5), and the other script changes.
2. The `development_storage.py` change is the last implementation step before the merge-candidate campaigns. When I reach it, I fetch `origin/main`:
   - **#289 merged:** rebase this branch onto `main`, make the change on #289's version of the file, and add its tests.
   - **#289 still open:** I do not base on #289's branch, do not copy its code, and do not make the change against the pre-#289 file (that would conflict with #289 and bypass the owner's ordering). I stop and report to the owner, with the rest of P1 complete and its impacted stage run.

   The merge candidate waits for the owner's direction, because the folder-set protection is part of this PR's scope. Until then no native folder set exists on the owner PC outside test fixtures, because production stays on schema 23.

## 12. Decisions as the owner approved them

### 12.1 D-texts (review section 6 wording)

| # | Text |
| --- | --- |
| D1 | P1 now, P2 later as a pre-release blocker; section 5 is part of the v2 allocation |
| D2 | Allocate `fine.root.occupied.v2` (v1 retired and refused, no migration), codec `fine.codec.v1` and store `fine.store.v1`, amended: add `fine.record.apparatus` and `fine.record.continuity` (F3); define the primary record and canonical segment kinds (F4); specify `fine.store.v1`'s temporary-name write, quarantine and reachability rules (F1, F2, F4); amend registry lines 59 and 60 as in F15. Eleven kinds (4.4) |
| D3 | Sidecar, with F1, F2, F5, F6 and F10 fixed |
| D4 | 1,376,846 B for the active document; per-record, count, aggregate and file-count limits per section 9, pending owner approval of the numbers |
| D5 | Settled: Milestone 4 |
| D6 | "The root manifest and each root publication's record writes are bounded by changed state and independent of total floors. Under P1 the active document and every ordinary publication still grow with floors through the save primary, until P2. The total store grows linearly with floors." |
| D7 | Approved, keeping the registry rule that an engine upgrade changing the canonical primary's text is a root format change; the root still stores canonical primary bytes and compares them on restore |
| D8 | Yes, keeping "captured from the causal coordinator, never from a fork", and measuring fork cost against today's `JsonUtility` fork in A2 |
| D9 | Yes, with `link.xml` preservation of the 54 types and the Player self-check (4.5) |

### 12.2 Registry amendment (F15)

In `Docs/planning/decisions/phase-8-fine-native-registry.md`:
- **Line 59 (`fine.root.occupied.v1`):** mark it retired and refused fail-closed as an unsupported kind, with no migration (pre-release save policy), dated 2026-12-18 by owner decision.
- **New allocation entry:** `fine.root.occupied.v2`, `fine.codec.v1`, `fine.store.v1` and the eleven kinds, with the six authority conditions (7.1), the normative durability refusal (7.7), and the folder-set definition (10.1).
- **Line 60 ("Exact runtime record (2026-12-16)"):** mark the `JsonUtility` text plus bit-table description superseded by the codec. Keep two rules unchanged and restated:
  - a root is captured from the causal coordinator, never from a fork (D8 does not relax this);
  - an engine upgrade that changes the canonical primary's `JsonUtility` text is a root format change (D7).
- The decision log gets a dated entry recording owner decisions 1 to 6.

## 13. Tests

### 13.1 From the note (kept)

Codec golden vectors (nulls, empty versus null, −0.0, subnormals, decimal scales, non-BMP strings, maximum lengths); strict refusals (trailing bytes, bool 2, invalid UTF-8, count over the bound, unsorted or duplicate keys, unknown enum, truncation); re-encode identity, coverage and generator drift; store refusals (name and hash mismatch, missing record, wrong kind; bytes and files preserved); unknown files ignored; root v2 round trip and byte-exact re-capture; version gate (empty.v1 and occupied.v2 accepted; occupied.v1, occupied.v3, codec v2 and unknown kinds refused); write set (an unchanged floor and a retired shell are not rewritten); history de-duplication; the addendum's capacity tests (synthetic three-floor manifest refused, capture refuses beyond capacity, floors 1 and 2 unchanged); the five-floor adverse budget guard against every canonical limit; engine pin; the two inactive-successor guards unchanged.

### 13.2 Added (review 5.12), all regular tier

1. GC against an in-flight root candidate with an interleaved ordinary publication: candidate records survive; the commit opens (F1).
2. Crash mid-record write, then the next root needing the same record: temporary file collected, record written, nothing quarantined; and a planted wrong-content digest file is quarantined, not deleted (F2).
3. Missing document with a populated store: refused as unresolved evidence, store untouched, creation refused (F6). Plus the deletion primitive: each crash point, tombstone handling, refusal with an outstanding recovery obligation.
4. Readback and `RecoverFine` with a missing, truncated or wrong-hash record: refused, bytes preserved, no reset offered (F5).
5. Coordinator apparatus and continuity round trip and perturbation (F3).
6. Primary segmentation round trip, partition test and floor-key test (F4, section 5.3).
7. Store directory as a junction or reparse point, and an uppercase or near-digest file name: refused or ignored, never deleted.
8. Per-record limit exceeded at capture: root refused, retention still signals, gameplay continues. Also the closure bound and the file-count bound.
9. **Real Windows file-system case for the store:** extend `Gd66WindowsSpatialMigrationFileSystemTests` and the native file-system stage (registry line 31).
10. Player-side codec golden self-check in A5 (4.5); a gate before activation, not a merge-candidate test of this PR.
11. Codec rule tests for each of 4.2's rules 1 to 7.

Plus: the reference-table rule (4.1); `StoreReferences` present and empty under P1, non-empty refused; the probe-first durability refusal writes nothing (7.7); the offline verifier's Python unit tests against shared golden frames.

### 13.3 Impacted existing tests

As in note section 10, now selected mechanically by `impacted_tests.py` on each slice's diff. Additions: every `TryValidate` and `RecoverFine` test caller (7.5); `Gd66WindowsSpatialMigrationFileSystemTests`.

### 13.4 Soak

- Identifier-only update in `Docs/testing/soak-dependencies.json`: replace `fine.root.occupied.v1` in the four cases that list it, and add `fine.store.v1` and `fine.codec.v1` so impacted selection reaches them. `check_soak_manifest.py` must pass.
- No new long workload is planned. The 500-floor test is short and asserts independence of F, so it stays regular tier (9.6). If any added test turns out to be a measurement workload, it becomes a Soak membership change with independent review.
- The soak tier runs fresh at the merge candidate, before the regular tier, on the same SHA.

## 14. Implementation order (P1, after this revision passes the review chat)

1. **Partition survey first:** floor-keyed members, the contiguity check and the segmentation round trip on real captures (5.3). A contiguity failure is a design stop.
2. Limits config file and loader (section 9); codec schema table, generator, generated codec, golden vectors, the 4.2 rule tests and `link.xml`.
3. Store: frame and reference table, the temporary write, move and quarantine, resolver types, interface additions (`CreateDirectoryContained`, `DirectoryExists`), the durability probe, GC inside the boundary, capacity checks.
4. Root v2 capture and restore with the eleven kinds; v1 reader removed; floor capacity constant.
5. Disk-resolved validation through every caller (7.5); unresolved-evidence probe, creation refusal and the deletion primitive (7.6).
6. Rewards and `NativeExecutionIdentity` in the codec; forks through the codec; the `FineExactRuntime` table retired.
7. Benches and fixtures regenerated; soak manifest identifiers; registry and decision-log amendments; retention and operations doc sentences; UAT document folder-set rules.
8. Offline verifier and script changes (10.4, 10.5).
9. `development_storage.py` folder-set change, gated on PR #289 (section 11).
10. A2 size measurements against section 9; stop for the owner if any kind exceeds half its limit.
11. Then the A3 wave 1 review packet (stop), A4 and A5 per plan C.

Commits stay local until the owner authorizes a push.

## 15. Effort estimate for P1

| Part | Estimate |
| --- | --- |
| P1 core as in the note (codec over 54 types, store, root v2, benches and fixtures) | 2.5 to 4 weeks |
| Review 5.3 items 1 to 4 (segmented primary, canonical history kind, partition and reassembly tests, reachability roots) | 3 to 6 working days |
| Folder-set tooling (verifier, `development_storage.py`, scripts, doc sentences) | 1 to 2 days |
| **New in revision 2:** resolver plumbing through every validation caller (F5), the deletion primitive and evidence probe (F6), the frame reference table, the limits config and its tests, the directory operations and probe-first refusal | 3 to 5 working days |
| **Total** | **about 3.5 to 5.5 weeks** |

That is about half a week above the 3 to 5 weeks the owner was told; the difference is the last row.

**Unity time per iteration:** focused tests about 15 minutes; impacted stage about 40 to 60 minutes (the A1 impacted PlayMode stage alone took 26.5 minutes); the soak tier about 3 to 4 hours once at the merge candidate; plus the real Windows file-system stage.

**Not included:** waiting on PR #289 (section 11), review turnaround, and a design stop from the partition survey (5.3).

## 16. Questions for the review chat

1. Does the reference-table rule (4.1) with `StoreReferences` (5.4) satisfy review 5.3 item 4, including P2's later use?
2. Is the tombstone deletion (7.6) consistent with registry line 15 and the carried-forward reset rule?
3. Is the "no floor-page list in the manifest" change (section 6) acceptable, given that `primary` and `runtime` must reference the identical page list?
4. Is the 5.5 limit (apparatus and continuity stay global, so a future per-floor split is a root version change tied to N-floor coordinator work) acceptable as stated?
