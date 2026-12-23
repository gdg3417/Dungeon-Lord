# Root Format Design Revision 2 Check 2026-12-18

(Text copy, made by the supervision chat, of the project doc `claude/Root Format Design Revision 2 Check 2026-12-18.md`. The project doc is authoritative if they ever differ.)

One read-only check of `Root-Format-Design-Revision-2-2026-12-18.md`, by the same independent design review chat that wrote `claude/Root Format Design Review 2026-12-18.md` (owner decision 4). Prepared 2026-12-18, 11:05 PM CT. No code, no pushes, no GitHub comments, no Unity, no changes on the owner PC.

## 1. Configuration and inputs

| Item | Value |
| --- | --- |
| Recommended | Opus 5.5, effort High |
| Effective | Opus 5.5 (`claude-opus-5-5`), effort below High, not confirmed (same as the review; accepted by owner decision 1) |
| Classification | Independent design check, high risk (save format, persistence, recovery). Not a merge readiness verdict. |
| Fallback, substitutions | None |

| Input | Expected SHA-256 | Result |
| --- | --- | --- |
| `Root-Format-Design-Revision-2-2026-12-18.md` | `1adc617e53210690d0683f16efd9423b810ac6e281aaa58e9f342e54f89c059d` | Match |
| `Owner-Decisions-Root-Format-2026-12-18.md` | `4cb6837c67ddab7c3e5716a3c851d21aa5f7edd61a39bebe3b1868c077087c13` | Match |
| Repository `main` | `54894c769a4c19109a216d4cd7ea9086a33d3eea` | Unchanged since the review (checked with `ls-remote`) |

File and line references are at `main` `54894c76`.

## 2. Verdict

**Ready to implement with the corrections listed in section 7.** The revision resolves most findings well and adds no unsafe structure. Two new problems can permanently stall root publication (section 4, N1 and N2), one validation path that the F5 fix must cover is missing from its caller list (N3), and the limits table has arithmetic and rule-consistency errors (section 5). All corrections are text changes to the revision; none needs a redesign. One item needs an owner decision: whether apparatus and continuity are split per floor now (section 6).

The corrections should be made in a revision 3 (or an addendum to revision 2) before step 2 of the implementation order. Step 1 (the partition survey) can start now, because it changes nothing on disk and its result also informs section 6.

## 3. Q1: resolution of F1 to F15 and section 5.3 items 1 to 4

| Item | Status | Note |
| --- | --- | --- |
| F1 | **Resolved, with one gap** | GC only at step 9 inside the boundary is correct. Gap: no check that the candidate is still at the current head before writing (N2). |
| F2 | **Resolved, with one gap** | Temporary name plus no-clobber move is correct. Gap: stale temporary files can block every later root (N1). |
| F3 | Resolved | Eleven kinds; today's re-encode checks kept. Whether they stay global is section 6. |
| F4 | Resolved | See items 1 to 4 below. |
| F5 | **Not fully resolved** | The caller table misses the reconstruction binding path (N3). |
| F6 | **Resolved, with corrections** | Probe and creation refusal are right. The deletion primitive needs three rules (section 4.3). |
| F7 | Resolved | D6 wording replaced. |
| F8 | **Partly resolved** | Structure is right; numbers need corrections (section 5). |
| F9 | Resolved | Definition, copy rule, identity, verifier, consumer table. See the low note on the verifier in section 7. |
| F10 | Resolved | Correct description, probe-first refusal, recorded residual risk. Add a directory-delete operation (section 4.3). |
| F11 | Resolved | All six rules plus the string prefix rule, generator-enforced. |
| F12 | Resolved | All eleven tests, plus reference-table and `StoreReferences` tests. Add tests for N1 to N3 and section 4.3. |
| F13 | Resolved | Verified: `fine.root.occupied.v1` appears at lines 87, 115, 147 and 200 of `soak-dependencies.json`. |
| F14 | Resolved | (8.3 says "about 73%"; the review said 75%. Both round 192 KiB against 262,144 B with different KB conventions. No effect.) |
| F15 | Resolved | Registry amendment text is complete and keeps both rules from line 60. |
| 5.3 item 1 | Resolved | Skeleton, insertion table and byte-level reassembly rule are specified and checked at capture and restore. |
| 5.3 item 2 | Resolved | Canonical segments only; `primary-history` added; the root reader never renders JSON from codec data. |
| 5.3 item 3 | Resolved | Partition and floor-key tests in PR 1, with contiguity as an explicit design stop. **Extend the floor-key test to the runtime schema table** (correction C8), so the global `runtime` record cannot silently grow with floors either. |
| 5.3 item 4 | Resolved, **with one statement missing** | `StoreReferences` plus the reference-table rule meet item 4. But P2 will also need ordinary publications to write records, which authority condition 3 and the "GC only in root publication" rule currently forbid. That is a store-rule amendment, not a root version, and the revision's 5.5 should say so (correction C7), so E3 is not overstated. |

The revision's own section 16 questions: (1) yes; (2) yes after section 4.3's corrections; (3) yes, see section 4.2; (4) not as stated, see section 6.

## 4. Q4: new things the revision introduces

### 4.1 Problems that can stall root publication

**N1 (High). Stale temporary files can block every later root.** Temporary names are `.tmp-<publication sequence>-<n>` (7.4) and are written with `CreateNew`. GC removes them only at step 9 of a *successful* root (7.3). If a root fails after writing temporaries (crash, readback failure, capacity refusal) and the retry uses the same publication sequence, `CreateNew` on the same name throws, the retry fails, GC never runs, and every later root fails the same way. Retention then stalls until the transcript cap refuses admission.

**N2 (High). The file-count check can deadlock against GC.** The step-4 capacity check refuses before writing if the store would exceed 512 files. GC runs only after a successful root. Orphans from failed or stale candidates (7.2's crash table) accumulate between successful roots. Once they push the store past the bound, every root is refused at step 4, so GC never runs again: permanent stall. Separately, step 3 enters the boundary without checking that the candidate's predecessor is still the committed head, so a candidate that went stale between step 1 and step 3 writes all its records before H1's compare-and-swap rejects it at step 7, producing exactly those orphans.

**Fix for both (one rule):** at step 3, inside the boundary, (a) confirm the candidate's predecessor receipt is the current head, else leave the boundary and catch up with nothing written; (b) run a **pre-write sweep**: if H1 shows no pending or prepared receipt, delete every temporary file and every digest-named file outside the active document's closure, with the same rules as 7.3. Both are safe for the same reason step-9 GC is: no writer can run inside the boundary. With (a), a candidate that passes cannot be stale at step 7, so orphans arise only from crashes and failures, and (b) clears them before the capacity check counts them.

**N3 (Medium-High). The F5 caller list misses the reconstruction path.** `DetachedCompleteSaveContract.cs:316-317` calls `FineNativeBootstrap.TryValidate` **or** `reconstruction.TryBind(bytes, ...)`. `TryBind` (`FineNativeBootstrap.cs:547-560`) binds by comparing the bytes to an in-memory candidate and does not restore the root. If root-publication readback reaches this path, records are never resolved from disk and F5 is not met. The revision must either route this path through `DiskRecordResolver` whenever the bytes came from disk, or show (and test) that it never validates on-disk bytes. I did not trace every caller of the reconstruction path; this is a gap in the specification, not a confirmed defect in the design.

### 4.2 Per-record reference table and floor pages out of the manifest

- **Reference table: safe.** The table must equal the payload's references, the strict reader refuses any difference, and by the time GC runs the active closure has been strictly decoded during readback (7.5), so GC never relies on an unverified table. The Python verifier trusts the table without decoding payloads, so it proves file presence and hashes, not full validity; say that it is necessary, not sufficient. Cost: every reference is stored twice (table and field position), about 60 to 65 B each time. This was missed in the size estimates (section 5).
- **Floor pages out of the manifest: safe and better.** Pages remain committed through the `primary` and `runtime` digests, the identical-list check at restore prevents divergence, and the manifest becomes truly floor-independent. Admission bases keep their own page lists, which is correct.

### 4.3 Rename-first delete marker

The order (refuse on a recovery obligation, rename the document to `<save>.deleting`, delete receipts, store files, store directory, then the tombstone) is crash-safe: every intermediate state contains the tombstone, open reports a resumable deletion, and creation is refused. Existing H1 recovery will not remove the tombstone, because owned evidence is limited to `.canonical-write-*` names (`ExactCompleteSaveAtomicPersistence.cs:93-110`). Three rules are missing:

1. **Concurrency.** Deletion must run with no session open on that save, or inside the publication coordination boundary. Otherwise a running root publication can write records into a store being deleted.
2. **Registry line 15.** "An unknown save, invalid save or outstanding recovery obligation cannot authorize a reset." The primitive checks only the recovery obligation. If the new-game path can call it on an invalid or unopenable save, that is an invalid save authorizing a reset. Either require the folder set to validate first, or have the owner explicitly allow player-confirmed deletion of an invalid save as a separate workflow, recorded in the registry. This is an owner decision if the second option is wanted.
3. **Interface.** The file-system interface has `DeleteFile` but no directory removal (`DetachedSpatialMigrationTransaction.cs:205-216`). Add a contained empty-directory delete alongside `CreateDirectoryContained` and `DirectoryExists`, and include it in the real Windows file-system test.

Also add a procedure for clearing quarantine (who may delete `*.quarantine-*` files, with what tool), since at 16 files every root that needs to quarantine is refused.

### 4.4 Lower-risk notes

- **Boundary length.** Registry line 64 allows a *brief* coordination boundary. Steps 4 to 9 now include record writes, a full re-read and hash, H1, readback with a full root restore, and GC. A2 should measure the boundary's duration on the reference PC and report it against admission latency, so "brief" is evidence, not assumption.
- **Per-publication reads.** Disk-resolved validation reads and hashes the whole closure on every ordinary publication's readback (about 0.24 to 0.56 MB at two floors). Fine now; under P2 at hundreds of floors a verified-digest cache will be needed. No action in PR 1.
- **Single process.** GC and record writing are excluded only within one process. State the assumption that one game process opens a save at a time, or hold an exclusive lock file in the store while a session is open.

## 5. Q2: the limits table (section 9)

### 5.1 Arithmetic errors

- **Floor page.** The derivation uses 72 B per entry. A reference is a 4-byte length, the kind string (25 bytes for `fine.record.primary-floor` or `fine.record.runtime-floor`), a 2-byte version and 32 digest bytes, so 63 B, and each one appears twice (table and payload). One entry is 4 + 2 × 63 × 2 = 256 B; a full page of 64 entries is just over 16 KiB, **above the proposed 8 KiB limit**. At two floors (about 0.5 KiB) nothing fails, but the limit contradicts the format's fixed fan-out of 64. **Correct to 24 KiB**, or shorten references (for example a u16 kind code instead of the kind string). A shorter reference is cheap now and impossible later.
- **Manifest and expedition count.** The revision estimates 46 B per expedition. An expedition reference is 60 B, stored twice: about 120 B. At the proposed format bound of 128 expedition references the manifest is about 16.5 KiB, **above its 8 KiB limit**. At today's 13 it is about 3 KiB. **Lower the expedition count bound to 32** (party capacity plus H plus 1 is 13 today; 32 leaves room for Milestone 4), or raise the manifest limit to 24 KiB.
- **Primary references.** "References 0.4" is low: about 1.3 KiB at H = 10, and about 13 KiB at the format bound of 100 history references. Still within 24 KiB, so no change, but correct the base.

### 5.2 The revision's own margin rule is not applied consistently

Section 9.1 says ×4 for sizes not measured at their cap, and names "apparatus and continuity entries" explicitly. The table uses ×2 for them.

- **Apparatus and continuity:** 15.5 KiB assumed × 4 = 62, so **64 KiB**. Also, the 165-entry bound comes from the canonical spatial record cap. That fits apparatus (traps sit in rooms) but is unverified for continuity, whose entries are per monster. Name the source cap for continuity in the schema table before approval. P2b measured apparatus plus continuity at about 340 B together at two floors, so real use is tiny either way.
- **Runtime:** the 8 KiB base is the note's estimate (note line 373), not a measurement at the content cap. Under 9.1 that is ×4: 20 × 4 = **80 KiB**, unless A2 shows 8 KiB is the measured value at the cap.

### 5.3 Aggregate and file-count bounds

- With the corrections above, the worst-case closure at the per-record limits rises from 3,872 KiB to about 4,104 KiB (runtime +120, apparatus and continuity +64, pages +48), slightly above the proposed 4 MiB. That is acceptable if stated: the aggregate bound is a separate guard set below the sum of the per-record limits, with expected use of 0.24 MB normal and 0.56 MB adverse (7 times headroom). Otherwise use 5 MiB. Either is defensible; I recommend **keeping 4 MiB** and stating that it is intentionally below the sum.
- "At most two closures on disk, about 8.5 MiB" holds only when GC succeeds. After N1 and N2's fix, the file-count bound is the real on-disk cap; state the on-disk byte bound as 512 files at their kind limits, or simply drop the 8.5 MiB claim.
- 512 files and 16 quarantine files are sound once the pre-write sweep (N2) exists. Without it, 512 is a deadlock threshold.

### 5.4 What the owner can approve as is

| Approve as is | Approve after the correction shown |
| --- | --- |
| `template` 16 KiB | `floor-page` 8 KiB → **24 KiB** (or shorter references) |
| `primary` 24 KiB | `apparatus` 32 KiB → **64 KiB**, after naming continuity's source cap |
| `primary-floor` 32 KiB | `continuity` 32 KiB → **64 KiB**, same condition |
| `primary-history` 40 KiB | `runtime` 40 KiB → **80 KiB**, unless A2 measures 8 KiB at the cap |
| `runtime-floor` 32 KiB | Expedition references per manifest 128 → **32** (or manifest 8 KiB → 24 KiB) |
| `history` 40 KiB | |
| `expedition` 136 KiB | |
| Manifest 8 KiB (with the expedition count corrected) | |
| History references 100; floor-page references 8; entries per page 64 | |
| Closure bound 4 MiB (stated as below the sum of limits) | |
| File count 512 and quarantine 16 (only together with the N2 pre-write sweep) | |

None is too tight for the two-floor scope. The loosest is `expedition` at 136 KiB, which also applies to 1.35 KiB shells; the closure bound covers that, so no split is needed. The A2 "stop if any kind exceeds half its limit" rule is sound.

## 6. Q3: apparatus and continuity, per floor now or later

**First, a correction to the revision's reasoning.** A record exceeding its limit is fixed by raising a value in `fine_store_limits.json`, not by a format change. The real reason to split is write cost: a global apparatus or continuity record is rewritten whenever any floor's traps or monsters change, which is most roots. At two floors that is about 340 B (P2b). At 500 floors, scaling linearly, it is on the order of 85 KB per root, a floor-count-dependent term inside "root publication writes independent of total floors" (approved D6). So the split matters for the D6 claim and for write cost, not for limits.

**Second, the timing matters more than the revision says.** "Milestone 4 or later" covers two very different cases:
- **Before public release** (with P2, or at Milestone 4): the pre-release save policy allows a root version change with no migration. Cost is the split itself plus a root version allocation.
- **After release**: a root version change needs a migration of real player saves. That directly contradicts the owner's goal of 100 to 500 floors after release without another save format change.

At five floors the global records are about 850 B, so Milestone 4 does not force the split. The need appears only at large floor counts, which is post-release work. So "later" in practice means "after release", the expensive case.

| Option | Cost | Effect on goals |
| --- | --- | --- |
| **A. Split now**, reusing section 5's segmentation (skeleton, insertion table, per-floor canonical segments, byte reassembly, then today's canonical re-encode check on the whole). Per-floor segments go into `runtime-floor`; a global remainder keeps the two existing kinds. | About 2 to 4 working days, if the partition survey (implementation step 1) finds apparatus and continuity entries floor-keyed and contiguous in canonical order. Adds two members to the survey. | Keeps E3's condition (P2 needs no new root version), makes D6 literally true, and meets the post-release goal. |
| **B. Split in P2, pre-release** | About 1 week inside P2, plus a root version allocation; no migration. | Meets the post-release goal. Breaks E3's "P2 without another root version" condition, which the owner approved on that basis, so it needs an explicit owner decision. |
| **C. Split after release** (revision as written) | About 1.5 to 3 weeks: the split, a root version, a v2-to-v3 migration on player saves and its qualification. | Contradicts the post-release goal; adds migration risk to real saves. |

**Recommendation: A**, gated by the partition survey. Add apparatus and continuity entries to step 1's survey. If they carry a floor key (directly, or derivable from data in the same record) and are contiguous by floor, split now. If not, that is a design stop like the primary's contiguity stop: report to the owner, who then chooses B. Option C should not be chosen, because it trades a few days now for a post-release migration.

## 7. Corrections required before implementation step 2

| # | Correction | From |
| --- | --- | --- |
| C1 | Head check and pre-write sweep at step 3, inside the boundary; add both to the crash table and to tests (stale temporaries with the same sequence; orphans past the file bound; stale candidate writes nothing) | N1, N2 |
| C2 | Cover `reconstruction.TryBind` (`DetachedCompleteSaveContract.cs:316-317`, `FineNativeBootstrap.cs:547-560`) in the F5 rule and caller table, with a test that a root-publication readback with a missing record on disk refuses | N3 |
| C3 | Deletion primitive: concurrency rule, line-15 validity rule (or an owner decision allowing deletion of an invalid save), contained directory delete in the interface and Windows test, and a quarantine clearing procedure | 4.3 |
| C4 | Floor-page limit 24 KiB (or shorter references); expedition count bound 32 (or manifest 24 KiB); correct reference sizes in the primary and manifest estimates | 5.1 |
| C5 | Apply 9.1's ×4 margin to apparatus, continuity and runtime (64, 64, 80 KiB) unless measured at the cap; name continuity's source cap | 5.2 |
| C6 | State that the 4 MiB closure bound is intentionally below the sum of per-record limits; drop or restate the 8.5 MiB on-disk claim | 5.3 |
| C7 | In 5.5, add that P2 must amend authority condition 3 and the GC rule so ordinary publications can write records (a store-rule change, not a root version) | Section 3 |
| C8 | Extend the floor-key test to the runtime codec schema table | Section 3 |
| C9 | Record the owner's choice on apparatus and continuity (section 6); if A, add them to the step 1 partition survey | Section 6 |
| C10 | A2 measures the coordination boundary's duration and reports it against registry line 64's "brief" | 4.4 |

Low, may be folded in: the verifier is described as necessary, not sufficient, and also checks that the receipt pins the document's digest; state the single-process assumption or add a store lock (4.4).

## 8. Owner decisions this check raises

1. **Apparatus and continuity (section 6):** option A (split now, gated by the survey), with B as the fallback if the survey stops it. Recommended: A.
2. **Limits (section 5.4):** approve the left column now; approve the right column with the corrections shown.
3. **Deleting an invalid save (section 4.3, rule 2):** only needed if player-confirmed deletion of an unopenable save is wanted; otherwise the primitive requires a valid folder set.
