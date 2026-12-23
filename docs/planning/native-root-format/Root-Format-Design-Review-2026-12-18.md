# Root Format Design Review 2026-12-18

Independent design review of the activation PR 1 root format proposal (`fine.root.occupied.v2`, canonical codec `fine.codec.v1`, record store `fine.store.v1`). Prepared 2026-12-18, 09:52 PM CT, by the independent design review chat in this Project. Read-only: no code, no pushes, no GitHub comments, no Unity, no changes on the owner PC.

This review does not approve implementation. The owner decides D1 to D9, E3, per-record limits and the folder-set layout.

## 1. Configuration and classification

| Item | Value |
| --- | --- |
| Recommended | Opus 5.5, effort High (handover section 1) |
| Effective model | Opus 5.5 (`claude-opus-5-5`) |
| Effective effort | Below High. The chat does not expose an exact effort label, so this is reported as "below High, not confirmed". The owner was told at the start of the chat. |
| Classification | Independent design review, high risk (save format, atomic persistence, crash recovery). No merge readiness verdict. |
| Fallback | Rerun this review at effort High in a new chat from the same inputs if the owner wants the recommended configuration. |
| Substitutions | None. Repository read through an anonymous read-only clone; evidence read through the device bridge with read-only folder access. |

## 2. Inputs verified

| Input | Expected SHA-256 | Result |
| --- | --- | --- |
| `Root-Format-Design-Note-2026-12-17.md` | `5e4cb3a39a4324393d6f19304d4a03e0070636a16bb0160360258ba422c8f685` | Match |
| `Root-Format-Design-Note-Addendum-Two-Floor-2026-12-18.md` | `88c5e289318d9b06c07f95aef551cc3fb0fd5b4c9d36804a8a26db3293dd6042` | Match |
| Repository `main` | `54894c769a4c19109a216d4cd7ea9086a33d3eea` | Match (clone HEAD) |
| `P2b-Root-Growth-Diagnosis-2026-12-16.md` (read for Q10) | not pinned by the handover | `6a1214084e5065070e0205c5e447e858efedb988e8f93934f257222dfdac95a7` (recorded) |
| Open PR #289 | not pinned | head `766abbd756c88c9ef4dbfd7309a5042913ebd713`, parent `cfcf447` (PR #287 merge, before PR #288) |

All file and line references below are at `main` `54894c76` unless marked as PR #289 or as an evidence file.

## 3. Verdict summary

| Q | Topic | Verdict |
| --- | --- | --- |
| 1 | Registry conditions and lineage | **Preserved in principle, not yet in specification.** Records are neither a second writable authority nor a second ledger, under six conditions (section 5.1). Two conditions are missing from the note today (F1, F5). |
| 2 | Lines 15, 17, 27 and H1 recovery; orphan cleanup | **Compatible after corrections.** Orphan cleanup is **not** safe at every stage as written (F1, F2, F6). |
| 3 | E3: P2 without a new root version | **Yes, conditionally.** P2 changes the schema-24 document's `primary` member, not the root kind. The note does not yet guarantee it; four items must be fixed in v2 now, at a cost of roughly 3 to 6 working days inside PR 1 (F4). |
| 4 | v1 envelope coverage | **One gap.** The coordinator's apparatus and continuity sections have no record kind (F3). Everything else is covered. |
| 5 | Codec exactness and strictness | **Sufficient after six rule additions** (F11). The 54-type generator, golden vectors and engine pin are an adequate guard in the Editor; IL2CPP needs a Player-side check (F11, F12). |
| 6 | Floor count | **Root: confirmed. Active document under P1: not independent of F** (F7). The two-floor limit is code-only as the addendum specifies. |
| 7 | Folder-set save | **Not fully specified.** Section 5.7 lists what each consumer must change (F9). |
| 8 | Per-record byte limits | **Assumption-based, not measured.** Every per-record limit and the absence of an aggregate bound need owner approval (F8). |
| 9 | Sidecar versus inline | **Only the sidecar can meet the write-cost requirement, but under P1 it is necessary, not sufficient.** Addendum tables check out within rounding. |
| 10 | "v1 about 104% at two floors" | **Arithmetic reproduced exactly; basis is a formula extrapolation.** The result spans 97% to 105% across the measured history-entry range. It changes no decision. |
| 11 | Durability | **Acceptable on Windows as an extension of the already accepted H1 model, but the note mischaracterizes it, and the refusal rule must become normative** (F10). |
| 12 | Tests and soak | **Not sufficient as listed** (F12). The soak manifest update is identifier-only if no long workload is added; the addendum miscounts the affected cases (F13). |

## 4. Findings, ranked by severity

Severity: **High** means the design as allocated could lose or permanently lock a save, or fails a registry condition. **Medium** means a specification gap that implementation would otherwise have to decide. **Low** means accuracy or documentation.

### F1 (High). Garbage collection can delete records of an in-flight root candidate

- **Where:** note 4.9 steps 2 to 4 and its crash table ("collected at the next retirement"). Code: `FineNativeBootstrap.cs:48-55` (the root transition runs while "admission and elapsed time continue", catching up the moving head); `FineAcceptedInputReceipt.cs:239-296` (every ordinary publication ends in a recovery pass that retires evidence).
- **Failure:** a root candidate writes its new records (step 2). Before it stages H1, an ordinary publication completes and retires. If GC runs at that retirement, the candidate's records are unreferenced by the active document and by any staged candidate, so GC deletes them. The root candidate then stages and commits a document that names missing records. The H1 pair is valid; the save refuses to open from then on. The same happens to a record that step 2 found already present and accepted by byte equality.
- **Required:** GC and record writing must be mutually excluded. The simplest rule: write records, verify every referenced record, stage, replace, read back and run GC all inside the brief publication coordination boundary that registry line 64 already allows, and run GC only from the root publication path, never from ordinary publication or cold-open recovery. Before staging, re-read and hash every referenced record.

### F2 (High). A crash while writing a record leaves a partial file under its digest name

- **Where:** note 4.9 step 2 ("write with `WriteAllBytesDurable` (`CreateNew`) ... if the file exists, read it and require byte equality"). Code: `DetachedSpatialMigrationTransaction.cs:222-226` and `WindowsSpatialMigrationFileSystem.cs:156-180` write directly to the final path.
- **Failure:** power loss mid-write leaves a truncated file whose name is a digest it does not match. The next candidate needing the same record (history entries and unchanged floors recur) finds the file, fails byte equality, and the note gives no rule. If that refuses, every later root publication refuses and retention stalls until the transcript cap. If an implementer instead skips the check, a committed document can name a corrupt record.
- **Required:** write to a non-digest temporary name in the store, flush, then no-clobber move to the digest name (`MoveSameDirectoryAtomic` exists). A digest-named file whose bytes do not hash to its name, and that no selectable document references, is quarantined (not deleted) and rewritten. If a selectable document references it, open refuses fail-closed. Add this to the crash table and the interruption test.

### F3 (High). Coordinator apparatus and continuity have no record kind

- **Where:** note 4.3 (eight kinds), 4.4 (manifest references "apparatus and continuity"), D2 (allocates eight kinds). Code: v1 captures them as separate envelope sections, `FineDetachedForeground.OccupiedRoot.cs:199-200`, and restores them with canonical re-encode checks at `:502-509` and `:522-525`. `FineExactRuntime.cs:44-55` requires the runtime's own `monsterContinuity` and `trapApparatus` to be absent precisely because these envelope sections carry them.
- **Failure:** the v2 manifest references something no allocated kind can hold. The note's text "under the floor unit they move into the floor records" would require per-floor canonical encodings of `TrapApparatusState` and `MonsterContinuityState` that do not exist, and the runtime-floor kind does not list them.
- **Required:** allocate `fine.record.apparatus` and `fine.record.continuity` as global records holding today's exact `ContractJsonWriter` bytes inside the codec frame, with today's re-encode checks. Defer any per-floor split to P2. D2's count becomes ten kinds (or more if F4's option is taken).

### F4 (High for E3). The primary record is underspecified for P2 reuse

- **Where:** note 4.3 rows `fine.record.primary` and `fine.record.primary-floor`, and 4.12 ("P2 can later reuse them without a new root version"). Code: root restore compares the regenerated confirmed primary with the stored one by identity, `FineNativeBootstrap.cs:948-950`, which is registry line 47's byte-for-byte condition.
- **Problem:** the note does not say whether primary records hold canonical JSON byte segments or codec renderings, how segments reassemble byte-exact into the canonical primary, or whether the primary's history references point at the codec `fine.record.history` records. If they do, reassembly needs a codec-to-canonical-JSON renderer that must equal `JsonUtility` output, which reintroduces engine text into the root reader. Floor membership of each primary member is also deferred to implementation ("confirmed during implementation").
- **Required now (details in section 5.3).**

### F5 (High). Validated readback and recovery must resolve records from disk

- **Where:** note 4.9 step 3 ("read back and retire") and 4.8. Code: the H1 publisher and recovery validate with a byte-only callback, `FineAcceptedInputReceipt.cs:248`, `:371`; `FineNativeBootstrap.TryValidate` takes only bytes, `FineNativeBootstrap.cs:33-45`.
- **Failure:** if the readback validator resolves records from the in-memory candidate store of step 1, retirement happens without proof that the records on disk exist and hash correctly. That meets registry line 29 in form ("retirement follows validated readback") but not in substance.
- **Required:** state as a rule that every validation of an on-disk save (publication readback, `RecoverFine`, cold open, recovery in a new process) resolves each referenced record from the store on disk, hashes it, and refuses on any miss. Only the pre-write verification of step 1 uses the in-memory store. The validator API needs a record resolver argument; list every caller of `TryValidate` and `RecoverFine` as impacted.

### F6 (Medium-High). A missing save with a populated store looks like a clean missing path

- **Where:** `SpatialMigrationRecoveryEvidenceProbe.cs:45-50` enumerates files only (`EnumerateFiles`, top directory), so `<save>.fine-records/` is invisible; `FineAcceptedInputReceipt.cs:351-356` then returns `Missing`.
- **Failure:** if the document is moved away (owner backup, a test that copies the document out, an interrupted manual restore) and native creation runs at the same path, the first root's GC deletes the earlier save's records. Registry line 29 requires a clean missing path to be distinct from missing data with unresolved evidence.
- **Required:** a non-empty store directory counts as recovery-relevant evidence. Creation refuses at a path whose store is non-empty. The in-game delete or new-game path removes the folder set as one unit (save, receipts, store), in a defined order.

### F7 (Medium). D6's wording is not true under P1

- **Where:** note section 3 and D6 ("the active document and per-publication write are bounded"), versus note 4.12 ("Per-publication write = P(F) + about 1.5 KB + the transcript") and 7.1.
- **Effect:** under P1 the active document carries the whole canonical primary, so the document and every ordinary publication grow with F. Only the root manifest (plus a 32-byte digest per 64 floors) and the root-publication record writes are independent of F.
- **Required:** reword D6 before the owner confirms it (section 6).

### F8 (Medium). Per-record limits are reused, not derived; the store has no aggregate bound

- **Where:** note section 6 and D4. Limits file `save_spatial_migration_limits.json`.
- **Problems:** (a) applying 1,376,846 bytes to each record is about 20 to 400 times the estimated record sizes (8 KB runtime, 3.4 to 6.8 KB per floor record, 7 to 17.5 KB per history entry, 26 to 65 KB per expedition), so it guards almost nothing; (b) parsed nodes and string-character limits are JSON-parser limits with no meaning for binary records; (c) declaring no aggregate store bound moves most save bytes outside the only byte limit that exists today, which is in effect a save byte-limit change under the owner's 2026-12-17 rule; (d) `EnumerateFiles` throws above its cap (`DetachedSpatialMigrationTransaction.cs:239-249`), so GC enumeration with a 5,392 cap is an undeclared file-count bound, and the note's "345,000 floors" format capacity is not reachable through it (about 2,600 floors at two records per floor).
- **Required:** section 5.8.

### F9 (Medium). The folder set is specified in one line

- **Where:** note 8.4 ("The UAT preparation document needs one line for this"). Tooling: `development_storage.py:251` protects only the name `save_primary.json`; `:267` accepts only files as dependency rows.
- **Required:** section 5.7.

### F10 (Medium). Durability is mischaracterized and the refusal rule is not normative

- **Where:** note section 11 ("Windows has a real implementation"). Code: `WindowsSpatialMigrationFileSystem.cs:187-194` states that Windows has no directory-flush equivalent; `FlushDirectory` only revalidates that the path is a local, non-redirected NTFS directory. Durability comes from write-through creates (`:156-180`) and write-through renames (`:254-286`). The file-system interface (`DetachedSpatialMigrationTransaction.cs:205-216`) has no directory-creation operation at all.
- **Required:** section 5.11.

### F11 (Medium). Codec rule gaps

Six rules are missing from note 4.2 (details in section 5.5): reference aliasing (`FineDetachedForeground.OccupiedRoot.cs:68-71`), decode-time canonicalization of corridor content (`:134-135`), polymorphic types, flags enums, capture-side invalid UTF-16, and per-field collection bounds. `FineExactRuntime.Difference` uses runtime reflection (`FineExactRuntime.cs:87-95`), which IL2CPP stripping can weaken silently.

### F12 (Medium). Missing tests

Section 5.12 lists them. The most important omission is real Windows file-system evidence for the store, which registry line 31 requires for native qualification.

### F13 (Low). Addendum section 4.3 says six soak cases list `fine.root.occupied.v1`

Four of the six do (`Docs/testing/soak-dependencies.json`, cases at lines 69, 100, 130 and 184). The update is still identifier-only.

### F14 (Low). Estimate details

- Addendum and note 7.2: "9 KB pages" per root publication assumes two full pages. At two floors there is one page with two entries, about 0.15 KB. Conservative, no decision effect.
- Q10's figure is sensitive to inputs (section 5.10).
- The living-dungeon base-save cap (262,144 B) is the nearer bound for the save primary under adverse content: about 192 KiB, roughly 75% at two floors. The addendum does not mention it. No decision effect at two floors.

### F15 (Low). Registry text the note must also amend

D2 says "registry text to match". The amendment must cover, beyond the allocations: the "Exact runtime record (2026-12-16)" paragraph (`phase-8-fine-native-registry.md:60`), which describes the `JsonUtility` text plus bit table that v2 retires; the v1 allocation at `:59` (retired and refused); and it must keep two rules from `:60` unchanged: a root is captured from the causal coordinator, never from a fork (D8 does not relax this), and an engine upgrade that changes the canonical primary's `JsonUtility` text is a root format change (D7).

## 5. Answers to the questions

### 5.1 Q1. Registry conditions and the authority ruling

Condition by condition (`phase-8-fine-native-registry.md:45-64`):

| Condition | Assessment |
| --- | --- |
| Independent causal verification before publication (`:47`) | Preserved. Note 4.9 step 1 keeps both fresh instances and runs before any disk write. Add F5 so the post-write readback also proves the on-disk form. |
| Exact restoration (`:48`) | Preserved by design (strict reader, kind and version dispatch, re-encode identity, re-capture). Needs F11's codec rules, and the second independent decode that v1 performs (`OccupiedRoot.cs:515` and `:530`) should be kept. |
| Existing H1 authority, root-transition receipt (`:49`) | Preserved. The receipt pins the active payload; the root identity is the digest of the `RootPrimary` node (`FineNativeBootstrap.cs:148`), which in v2 contains every record digest, so the commitment is transitive through SHA-256. |
| Complete dependency preservation (`:50`) | **Not yet:** F3 (apparatus and continuity). |
| Equivalent future execution (`:51`) | Preserved through the twin, sustained and mixed tests rerun on v2. |
| Retired history not replayable; prohibitions (`:53-55`) | Unchanged. |
| Lineage protocol (`:64`) | Unchanged in sequence. **Not yet safe** in combination with GC (F1). A stale candidate's records become orphans, which is correct once F1 is fixed. |

**Ruling on authority.** Immutable, digest-named records under an H1-committed document are **not a second writable authority and not a second ledger**, provided all six of these hold:

1. **No independent read path.** A record has meaning only when reached through a reference in an H1-selected document. Directory enumeration is used only by GC and never affects validation outcomes.
2. **State only.** Records hold state, never inputs. The ordered transcript stays in the document. (Checked against 4.3: history entries are outcomes, expedition records are coordinator state.)
3. **Single write path.** Records are written only inside an H1 root publication, after independent verification (note 4.9).
4. **Disk-resolved validation.** Every validation of an on-disk save resolves and hashes its records from disk (F5).
5. **No reachable deletion.** GC never deletes a record that any selectable document references, and never runs concurrently with record writing (F1).
6. **Presence never authorizes.** A missing or invalid record makes the save invalid, never "missing"; it cannot authorize creation or a reset (F6, registry line 15).

Under these conditions the committed payload is the document plus its record closure, and the single H1 pair is the authority for that closure.

### 5.2 Q2. Lines 15, 17, 27, H1 recovery and crash safety

- **Line 15** (invalid save cannot authorize a reset): compatible once F6 is fixed. Refusals preserve the document and every store file, and GC runs only after validated readback.
- **Line 17** (no live capability from disk): unchanged. A root still restores only the detached validator's coordinator.
- **Line 27** (no second input ledger): satisfied by condition 2 above.
- **Line 29** (one prepared receipt; recovery selects exactly one; retirement after validated readback): unchanged in mechanism. With F5, readback covers the records too.

Crash stages, as written and as corrected:

| Stage | As written | After corrections |
| --- | --- | --- |
| During a record write | **Not covered.** Partial digest-named file (F2). | Temporary name, then no-clobber move. Safe. |
| Records written, before staging | Orphans. Safe **only if** no GC can run meanwhile (F1). | Safe under the coordination boundary. |
| Staged, before replace | Safe. Recovery selects the current receipt; candidate records are orphans. | Same. |
| Replaced, before readback | Safe if recovery resolves the new document's records from disk (F5). | Same. |
| After readback, before or during GC | Safe for files unreachable from the selected document. | Same, plus GC failure must not undo the commit; it records a diagnostic and retries at the next root. |
| Document absent, store present | **Unsafe** (F6). | Refused as unresolved evidence. |

### 5.3 Q3. E3: can P2 reuse v2 without another root version?

**Yes, conditionally.** P2 changes how the schema-24 document carries its `primary` member and redefines the confirmed identity (today the digest of the whole canonical primary, recomputed on each publication at `FineNativeBootstrap.cs:444`, `:461`, `:492`). Those are document and reference-transcript changes. The root kind is the shape of the `RootPrimary` member and its referenced records, and P2 does not need to change it, **if** the following are fixed in v2 now:

1. **Define `fine.record.primary` as the P2 segmented form:** the canonical primary skeleton (members outside floors and history) plus ordered references, with a byte-level reassembly rule (insertion points and separators) that yields the canonical primary byte for byte without re-rendering. P2 can then define the save's confirmed identity as the digest of this record and carry the save primary as a reference to it.
2. **Store canonical JSON byte segments, not codec renderings, for every part of the primary.** Floor segments (`fine.record.primary-floor`) and history segments (a new kind such as `fine.record.primary-history`) hold the canonical bytes. The runtime keeps its codec `fine.record.history`. This stores each history entry twice (once canonical, once codec; about 70 KB normal and 175 KB adverse at the cap, stored once each, not per expedition), but it keeps `JsonUtility` out of the root reader. The alternative, a canonical renderer from codec records, makes the root reader engine-dependent and is not recommended.
3. **Prove the floor partition in PR 1, not "during implementation".** A test segments the root's confirmed primary and requires reassembly to be byte-identical, and the schema table's floor-key test (note 4.3) fails on any floor-keyed member left in the skeleton. Because registry line 47 already requires the root's stored primary to match byte for byte, PR 1 exercises the same mechanism P2 will use.
4. **Define store reachability over every reference in the document**, with one reference syntax (kind plus digest), not only over the root manifest. P2 adds references in the `primary` member; GC must already find them.

With these, "without another root version" holds in the strict sense: no new root kind and no new version of any record kind allocated in PR 1. Without them, P2 would likely need a new version of `fine.record.primary` and `fine.record.primary-floor`, which the strict reader treats as a new allocation.

**Cost:** about 3 to 6 working days inside PR 1 (specification, one reassembly test, one partition test, one extra kind). Storage cost as stated in item 2. No change to the P1 estimate's Unity time.

**Recommendation for E3:** the planning condition is met **if** items 1 to 4 are written into the v2 allocation before implementation starts. On that basis, P2 later as a pre-release blocker is sound.

### 5.4 Q4. v1 envelope coverage (`FineDetachedForeground.OccupiedRoot.cs:178-455`)

| v1 envelope part | v2 home | Status |
| --- | --- | --- |
| Version, executable, manifest digest (`:188-190`) | Manifest fields | Covered |
| Opening sequence, opportunity predecessor, schedule seeded and profile (`:191-194`) | Manifest | Covered |
| Floor count (`:195`) | Derived from the floor-page list; checked against compiled visits as at `:521` | Covered; keep the check |
| Accepted and processed clock (`:196-197`) | Manifest | Covered |
| Runtime record (`:198`) | `fine.record.runtime`, runtime-floor and history | Covered |
| **Apparatus (`:199`)** | **None** | **Gap (F3)** |
| **Continuity (`:200`)** | **None** | **Gap (F3)** |
| Scalar state (`:201-206`) | Manifest | Covered |
| Per-floor counters (`:207-211`) | `fine.record.runtime-floor` | Covered |
| Expeditions (`:212-217`, body `:345-455`) | `fine.record.expedition` | Covered. `AdmissionContinuity` (`:366-370`) stays inline in the expedition; the note should say so, since 4.7 de-duplicates only the runtime. |

### 5.5 Q5. Codec rules, retiring the `FineExactRuntime` table, and the guard

The primitives, presence bytes, ordering, strict reading and re-encode identity are sufficient to make the bit and null table unnecessary. Retire it (D9) once these rules are added to note 4.2:

1. **Aliasing.** The schema table declares the two aliases (`canonicalSpatialAuthority`, `spatialFloors`), capture refuses any other shared reference in the graph, and decode rebinds the aliases. Today this is enforced by `RecordRuntime` (`OccupiedRoot.cs:68-71`).
2. **No decode-time normalization.** v1 canonicalizes corridor content on decode (`:134-135`). In v2, capture must require canonical corridor content and decode must not normalize, so re-encode identity is meaningful.
3. **Exact runtime types.** Capture refuses an object whose runtime type differs from the declared field type.
4. **Flags enums.** "Refused if not defined" wrongly refuses combined flag values. Validate flags by mask, from a generated table (no reflection).
5. **Capture-side strings.** A .NET string with a lone surrogate cannot be encoded as strict UTF-8. Capture must refuse with a stable reason, and the source of every string must be shown unable to produce one; otherwise a root can become unpublishable.
6. **Per-field collection bounds.** "The count is bounded" needs a stated bound per collection in the schema table, tied to content caps (F8).

Also specify that strings use the note's own i32 byte-length prefix, not `BinaryWriter.Write(string)`'s variable-length prefix, including the frame's kind string.

**Keeping `Difference`.** Correct to keep it as the codec-independent check. It walks fields by reflection (`FineExactRuntime.cs:87-95`). Under IL2CPP with managed stripping, a field reachable only by reflection can be stripped, which would make the comparison silently weaker, not wrong. Preserve the 54 types in `link.xml` and add the Player self-check below.

**Is the guard adequate?** In the Editor, yes: coverage, generator drift, golden vectors and the engine pin together catch schema drift and engine text drift. For IL2CPP, not yet: the first IL2CPP evidence is A5's Development Player run. Add a Player-side self-test that decodes and re-encodes the golden vectors and runs `Difference` on one restored runtime, as a gate before activation.

### 5.6 Q6. Floor count

- **Root manifest:** independent of F except one 32-byte digest per 64 floors. Confirmed.
- **Root publication record writes:** proportional to changed floors, pages, history and expeditions. Confirmed (note 7.2).
- **Active document under P1: depends on F.** It carries the whole canonical primary, `P = P0 + F·f + H·h`, rewritten on every publication (note 4.12, 7.1). At two floors this is moot; it is the reason P2 exists.
- **Two-floor limit:** the addendum's design is right. `NativeFloorCapacity = 2` is a code constant, checked at capture and at restore (replacing the literal at `OccupiedRoot.cs:501`). Nothing in the v2 format stores a floor cap. Also keep the expedition floor-ordinal check against compiled visits (`:568`).
- **Other de facto floor bounds**, none of them in the root format: the canonical limits on the save primary (165 spatial records, 64 materialized tiles, 1,376,846 bytes) and the GC enumeration cap (F8). Milestone 4's five floors fit under P1; 100 to 500 floors need P2 and new canonical limits, as the note states.

### 5.7 Q7. Folder-set save

The design must define one unit: `<save>`, `<save>.fine-input.receipt` (plus `.pending` and `.prepare` when present) and `<save>.fine-records/`. Required additions to the note:

- **Copy rule:** copy only while no publication is running (game closed), or copy the store first, then the receipt, then the document. A newer store with an older document still opens (records are content-addressed and a superset is harmless until GC); an older store with a newer document refuses.
- **Identity:** a folder-set identity is the document digest, the receipt digest and the sorted list of referenced record digests. Provide one offline verifier (Python, read-only) that resolves and hashes every reference, for use by every consumer below.

What each consumer must change:

| Consumer | Change |
| --- | --- |
| Owner saves and backups | Owner-facing instruction: back up and restore the whole save folder with the game closed; never restore the document alone. In-game delete or new game removes the whole set (F6). |
| UAT fixtures (`Docs/testing/owner-uat-preparation-and-artifact-lifecycle.md`, line 20 "starting save identity" and line 45 inventory) | Starting save identity becomes the folder-set identity; fixture copy steps copy the set; the reopen check verifies the set. More than one line. |
| `development_storage.py` (PR #287) | `snapshot()` protected-material rule (`:251`) extends from the name `save_primary.json` to its sibling set (`save_primary.json.*`, including the `.fine-records` directory and its contents) and to any native save name used by fixtures. `references()` (`:264-270`) accepts a folder-set dependency row (identity as above), not only a file. Fixture inventory (`fine-bench-*`, `fine-shell-*`, `fine-native-cuts-*`) treats each folder set as one retention unit: no manifest may retire a store or receipt without its document. |
| Retention decision (`development-storage-retention-2026-12-17.md:13-14`) and operations doc | "Owner saves" and "migration fixtures" explicitly mean the folder set. One sentence each; this is a clarification, but it edits an owner decision text, so it needs owner approval. |
| `qualification_supervisor.py` | The owner-save guard (`:215`) is name-based and still works. Evidence preservation and evidence reuse that include a native save must copy and hash the folder set. |
| Evidence and qualification scripts that copy or read `save_primary.json` (for example `qualify_h1_f4.py:226`) | Copy or verify the set where they handle a native save. |
| Open PR #289 | **No change inside #289.** Its residual-worktree recovery goes through the same `snapshot()` check (PR #289 `development_storage.py:271`, `:518-521`), so the protected-set extension made once in `snapshot()` after #289 merges covers it. #289 is based on `cfcf447` (before PR #288) and will be rebased anyway. To respect the one-PR-at-a-time preference, land the folder-set tooling change as its own small PR after #289, before activation PR 2 creates the first native folder sets on the owner PC. |

### 5.8 Q8. Per-record byte limits

- **Justification:** by stated assumption only. The note reuses whole-save values per record; no record size was measured (A2 measures them later).
- **Recommendation:** kind-specific byte limits and per-collection count limits, computed from content caps (H = 10, K, W = 11, per-floor authored maximum) times the adverse multipliers, with a stated margin, and confirmed against A2's measurements before the merge candidate. Parsed-node and string-character limits do not apply to binary records and should not be reused.
- **Needs owner approval:** (a) every per-record limit (new limits, as the note says); (b) the aggregate store bound, or an explicit decision that there is none, because moving bytes out of the only bounded file is in effect a save byte-limit change under the 2026-12-17 rule; (c) the store file-count bound (today implicit at 5,392 through `EnumerateFiles`). Keeping 1,376,846 bytes for the active document needs no new approval.
- **Soak effect:** adding these limits to `save_spatial_migration_limits.json` touches a path every soak case declares, so the soak tier runs fresh (it does anyway).

### 5.9 Q9. Sidecar versus inline (D3)

Recomputed from note section 7 and P2b inputs, at two floors:

| | Ordinary publication writes | Root publication writes | Grows with total state? |
| --- | --- | --- | --- |
| v1 (measured) | 559 to 611 KB | same | Yes, about 6 times P |
| v2 inline | about 343 KB normal, 760 KB adverse | same | Yes: every publication rewrites every record |
| v2 sidecar, P1 | about 98 to 115 KB normal, 226 KB adverse | about 155 KB normal, about 336 KB adverse (the addendum's "about 350" rounds up), plus the document | Root part: no. Document: yes, through P |

The addendum's figures reproduce within rounding (normal P = 80 KB, adverse P = 191.8 KB; inline = P + transcript + 4/3 of the record total). Only the sidecar bounds the root's write by changed state. Under P1 the save primary is still rewritten in full, so the sidecar is necessary but not sufficient for the owner's requirement; P2 completes it. Inline would fit comfortably at two floors and avoids F1, F2, F6 and F10, but it fails the stated requirement and would need a second layout change later. **Recommendation: sidecar**, with F1, F2, F5, F6 and F10 fixed.

### 5.10 Q10. "v1 is about 104% at two floors under adverse content"

- **Arithmetic:** reproduced exactly. With P2b's formula (`P2b-Root-Growth-Diagnosis-2026-12-16.md`, section 8), values in KiB, history entry h = 7.0 × 2.5 = 17.5, floor f = 6.8, party state X = 65, and retained shells also scaled by 2.5: S = 1,398.3 KiB against 1,344.6 KiB, 104.0%. The same method gives 1,535.7 KiB at five floors with h = 7.1, matching P2b's 1,537 KiB, which confirms the method.
- **Basis:** formula extrapolation. The multipliers are P2b's adverse assumptions, not measurements, and the formula was fitted at normal content only.
- **Sensitivity:** over P2b's measured h range (6.4 to 7.1 KiB before the multiplier) the result is 97.3% to 105.1%; without scaling the shells, 95.1% to 102.9%. Adding the transcript (16 to 33 KB) pushes most of the range over the limit.
- **Consequence:** fail-closed, not corruption: the oversize root is refused, retention stalls, and the transcript cap's player-facing capacity refusal eventually applies.
- **Decision effect: none.** It reinforces decisions already made (a new root before activation; production stays on schema 23 in PR 1). It does not bear on D1, since v2 with P1 fits at about 17% under the same assumptions.

### 5.11 Q11. Durability

- **Acceptable on Windows** as an extension of the model the project already accepted for H1 receipts and saves: write-through file creation and rename on a local, non-redirected NTFS volume, revalidated by the `FlushDirectory` probe.
- **Correct the note:** Windows does not have a "real" directory flush; `FlushDirectory` is a volume and path probe (`WindowsSpatialMigrationFileSystem.cs:187-194`). Directory creation has no write-through primitive and the file-system interface has no create-directory operation. Create the store directory once (at the first occupied root), probe it like the save directory (no reparse point, contained, NTFS fixed volume), and record the residual risk: power loss between directory creation and the first write-through file creation is covered only by fail-closed refusal (F5), not by a flush.
- **Hard rule:** the note states it only as a risk (section 11). Make it normative in 4.9 and in the registry text: "A platform whose injected file system cannot provide the H1 durability model refuses before writing any record, with a stable reason code." Today `RuntimeSpatialMigrationFileSystem.FlushDirectory` throws (`DetachedSpatialMigrationTransaction.cs:233-238`), so H1 already refuses on such platforms, but only after records would have been written. Probe first.

### 5.12 Q12. Tests and soak

The note's list (section 10) and the addendum's capacity tests are good but miss these, all regular tier unless the timing rule says otherwise:

1. GC against an in-flight root candidate with an interleaved ordinary publication (F1).
2. Crash mid-record write, then the next root needing the same record (F2).
3. Missing document with a populated store: refused, store untouched, creation refused (F6).
4. Readback and `RecoverFine` with a missing, truncated or wrong-hash record: refused, bytes preserved, no reset offered (F5).
5. Coordinator apparatus and continuity round trip and perturbation (F3).
6. Primary segmentation round trip and floor-partition test (F4).
7. Store directory as a junction or reparse point, and an uppercase or near-digest file name: refused or ignored, never deleted.
8. Per-record limit exceeded at capture: root refused, retention still signals, gameplay continues.
9. **Real Windows file-system case for the store** (extend `Gd66WindowsSpatialMigrationFileSystemTests` and the native file-system stage): registry line 31 requires Windows lifecycle evidence, and fault fixtures do not establish it.
10. Player-side codec golden self-check in A5 (section 5.5).
11. Codec rule tests for section 5.5's six additions.

**Soak manifest:** an identifier-only update is correct if no long workload is added. Replace `fine.root.occupied.v1` in the four cases that list it, and consider adding `fine.store.v1` and `fine.codec.v1` so impacted selection reaches those cases. The 500-floor synthetic test must stay short and must assert independence of F; if it only records sizes, it is a measurement workload and becomes a Soak membership change (supervisor two-tier section, "Soak membership"). The addendum's ordering (soak stage before the regular regression, run fresh on the same SHA) matches the policy.

## 6. Recommendations on D1 to D9

| # | Recommendation |
| --- | --- |
| D1 (E3) | **P1 now, P2 later as a pre-release blocker**, on the condition that section 5.3 items 1 to 4 are part of the v2 allocation before implementation. |
| D2 | **Allocate, amended:** add `fine.record.apparatus` and `fine.record.continuity` (F3); define the primary record and canonical segment kinds (F4); specify `fine.store.v1`'s temporary-name write, quarantine and reachability rules (F1, F2, F4); amend registry lines 59 and 60 as in F15. |
| D3 | **Sidecar**, with F1, F2, F5, F6 and F10 fixed. |
| D4 | Keep 1,376,846 B for the active document. **Do not** apply whole-save limits per record; approve kind-specific limits, an aggregate store bound (or an explicit "none") and a file-count bound separately (section 5.8). |
| D5 | Settled (Milestone 4). |
| D6 | **Do not confirm as worded.** Confirm instead: "The root manifest and each root publication's record writes are bounded by changed state and independent of total floors. Under P1 the active document and every ordinary publication still grow with floors through the save primary, until P2. The total store grows linearly with floors." |
| D7 | **Approve**, keeping the registry rule that an engine upgrade changing the canonical primary's text is a root format change; the root still stores canonical primary bytes and compares them on restore. |
| D8 | **Yes**, keeping "captured from the causal coordinator, never from a fork", and measuring fork cost against today's `JsonUtility` fork in A2. |
| D9 | **Yes**, with `link.xml` preservation of the 54 types and the Player self-check (section 5.5). |

Other pending owner items this review informs: per-record and aggregate limits (section 5.8); the folder-set layout and the retention-text clarification (section 5.7).

## 7. Limits of this review

- Effort was below the recommended High (section 1).
- Static reading only. Nothing was compiled or run. Record sizes and timing are the note's and P2b's figures, not new measurements.
- The note's 54-type schema table does not exist yet, so codec coverage was judged on the rules, not on a table.
- PR #289 was read at its head commit only for the storage paths named in section 5.7, not reviewed.
