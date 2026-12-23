# Development storage retention · 2026-12-17

The owner sets a 50–100 GiB development footprint, including the required Unity
installation, with approximately 75 GiB or less in steady state and at least
150 GiB free on C:. Budget incremental qualification scratch separately. This
decision takes effect on owner merge after independent review. Exact retirement
and exceptional reservation release require later authorization.

## Retention

Permanently preserve canonical code, assets, specifications and implementation
history, material owner decisions and acceptance, original qualification verdicts
and concise supporting records, unique implementation, material regression and
migration fixtures, owner saves and explicitly required recovery assets. For a native save,
"owner saves" and "migration fixtures" mean the whole folder set: the save, its
receipts and its `.fine-records/` directory (owner decision 2026-12-18).

| Category | Default retirement eligibility begins |
| --- | --- |
| Routine successful output and raw logs | 14 days after approved closeout |
| Historical failure diagnostics | 30 days after resolution or formal abandonment |
| Superseded development builds | 14 days after verified supersession |
| Temporary Unity Libraries and equivalent generated data | Completed campaign closeout and verified release |
| Completed development worktrees | At verified preservation and release, with retirement review and disposition within seven days |
| Redundant historical archives | As soon as continuing dependencies are resolved |

Current owner UAT, supported promotion and release artifacts, active qualification
inputs, protected save data, and exact recovery or rollback dependencies retain
their own controls. A scoped exception records the exact identity, continuing
need, responsible owner, and next review or expiry. A continuing material need
can support a renewed review date. Expiry establishes eligibility for review.

This decision supersedes blanket historical raw-output retention in development
closeout and the requirement for successful qualification before any cleanup.
It also supersedes proposed 30-day successful-output and 90-day build windows.
Exact identity and evidence preservation still apply to active qualification,
reuse, promotion, rollback and restoration. Keep original verdicts and receipts
unchanged, including failed and incomplete campaigns. Record intentional archive
retirement separately with its identity, digest and surviving evidence scope.

After closeout, Unity Libraries are regenerable by default. Historical preferences,
undo, raw build reports and generated profile state merit continued retention
only for an identified material need. Verify the exact project, source, package
and Editor prerequisites, active-use release and exclusion or preservation of
manual and material data. This disposition applies to CLEAN-001 and the rest of
the generated cache population.

## PR #269

PR #269 was closed unmerged after owner UAT and review. Its onboarding work
remains deferred. This updates only the local retention provision of the
[November 19 decision](mvp-execution-sequencing-2026-11-19.md).

The six historical worktree scopes are the primary checkout's `Temp` children
`phase7-first-session-guidance`, `phase7-first-session-qualification`, and
`phase7-first-session-qualification-r2` through `-r5`. Generated children and
whole worktrees may become eligible after verified preservation of unique
committed and local implementation, material onboarding feedback, owner
decisions, required fixtures and continuing dependencies. Preserve the original
outcomes, protected saves and required recovery evidence. Preserve branch and
review history in a verified durable location before retiring any sole checkout.

## H1-F4 historical evidence

Preserve the committed [narrative](../../../Docs/testing/h1-f4-historical-retention-qualification-20261029.md)
and [machine record](../../../Docs/testing/h1-f4-historical-retention-qualification-20261029.json).
The documented hm01, hm02, compile diagnostics 03/04, and native B2 original
files were unavailable at the documented paths during the targeted December 17
checks. Permanent loss has not been established. The surviving records preserve
their reported outcomes, with fresh applicability and qualification credit
limited to what can actually be verified. No broad search or unrelated hold is
required. Keep a hold only on a verified recovery copy or a concrete current
dependency that another development gate identifies.

## Historical abandonment and repeated archives

Historical abandonment ends the affected campaign's development use and keeps
its original verdict intact. Release reservations only through the existing
supervisor after positive quiescence, exact ownership and lease verification.
A reservation whose ownership cannot be proved remains an individual hold.

Apply reviewed content and dependency dispositions to CLEAN-507 and the wider
archive set. An exact digest in a historical receipt establishes original
identity. Once review confirms that no continuing dependency requires those
container bytes, record the intentional retirement and retained payload mapping
separately. Preserve any exact container still required by an active seal,
recovery or rollback. Keep archive references out of recursive backups by
default. Never rewrite old receipts to point at replacement bytes.
