# Development storage operations

Use the [December 17 retention decision](../planning/decisions/development-storage-retention-2026-12-17.md)
at campaign, owner UAT and development closeout. Keep private manifests,
original private evidence and receipts outside Git. Use the same Python 3.12+
environment as the Windows qualification supervisor.

## Capacity and closeout

Run `python -B Tools/Presentation/storage_budget.py <existing-project>` before
opening another warm checkout or planning a large build. Inventory the roots
that account for the project with
`python -B Tools/Presentation/development_storage.py inventory <absolute-root> ...`.
The tool collapses overlapping roots, reports logical sizes and marks omissions.
Include the approved Unity installation, repository, project worktrees and
evidence/build locations. Actual free space is separate from project size.
Warnings are advisory at 150 GiB, 120 GiB and 80 GiB of available drive space.
Record estimated incremental scratch and a stability margin before a large
campaign. Use 25 GiB above the forecast incremental requirement as the initial
planning margin. The supervisor and applicable legacy preflights report
available space without altering qualification verdicts.

At closeout use `development_storage.py closeout <draft.json> <new-closeout.json>`
to record the original verdict and retained references. Use an ISO 8601
timestamp with timezone. Keep the permanent records in reviewed durable
locations. A closeout input has `schema: 1`, a stable `id`, `status: "reviewable"`,
`source`, `owner`, `closeout_basis`, `closed_utc`, and a `verdict` of
`PASSED`, `FAILED`, `INCOMPLETE` or `DEVELOPMENT_ONLY`. Provide `entries` and
`retained`. Pin the original verdict by a retained reference with the role
`original-verdict` for campaign closeout. A reference requires an exact local
`path`, `sha256` and `role`. An unavailable original needs a separate reviewed
historical disposition before claiming reuse. Record each open hold's exact path,
`reason`, `owner` and `review_utc`.

Use `classify <manifest.json>` to identify active, retained, protected, expired,
regenerable and redundant artifacts. A retired disposition in planning uses
`"disposition": "retire"` and the applicable basis date. Use
`worktrees <primary-repository> --closeout <closeout.json>` to compare completed
records with current Git registrations, lock state and heads. A closeout candidate
can still have dirty source, ignored assets, a newer session or a binding lease.

## Preserve implementation and continuing evidence

1. Disposition exact original verdicts, current gate evidence, owner saves,
   fixtures, application uses, and any material findings or restoration needs.
   A native save or fixture is its whole folder set: the save, its receipts and
   its `.fine-records/` directory. Preserve, copy and retire it only as a whole.
   Identify it with `python -B Tools/Presentation/fine_folder_set.py identity <save>`.
   Use a single verified retained copy where equivalent bytes suffice. Keep an
   independently necessary exact build or container for live use.
2. For a worktree, verify primary Git registration, app ownership, exact head,
   branch, index, working files and ignored material. A durable ref that contains
   the exact head usually suffices for committed work. Assess exact tree and
   patch equivalence when history diverges. Inspect ignored assets for scenes,
   authored data, fixtures, logs with material findings and saves. Where needed
   preserve a verified ref or Git bundle, binary-capable staged and unstaged
   patches separately, and a restricted hash-listed copy of required local
   files. Verify restoration with the same base in a disposable checkout,
   including staged and working identities. Preserve save and recovery inputs
   in their designated locations. Keep existing app sessions and Git stashes
   until their own material applicability has been resolved.
3. Close and release the exact worktree through its supported application
   lifecycle. Some archive actions remove files and require the same exact
   owner authorization as retirement. The tool uses Git's non-force worktree
   removal for registered linked worktrees with clean tracked and untracked
   state, verified preserved ancestry, and exact inventoried, explicitly
   reviewed ignored scopes. It rejects nested repositories, hidden index state,
   unknown assets and the main worktree. Standalone clones, stale registrations
   and unsupported app-owned cases require the corresponding supported lifecycle.
4. Verify preservation of the actual underlying archive payload and the original
   receipt. A metadata/index match is preliminary. If a historical exact
   container was superseded, keep the receipt, original digest, reviewed scope,
   retained location and restoration method. Retiring a reference requires
   review of both the referencing and referenced scope. Resolve material
   dependencies before retiring both sides of an archive chain.

## Seal and retire exact paths

A candidate register is a planning input. Select one nonoverlapping batch of
reviewed scopes. Use `deduplicate <absolute-path> ...` for accounting only.
Choosing a parent directory still requires review of every retained child.
Use `status: "reviewable"`, `schema: 1`, an `id`, exact `entries`, and a
`dependency_register` with the exact `path` and `sha256` of the common private
register. Reconcile all batches against the same register. A version 1 register
contains `protected` paths with a `reason` and `retained` identity references.
The default protection covers the entire scope. Use `mode: "exact-target"`
for an independently protected parent whose separately reviewed children may
retire. Register changes require resealing affected manifests. Pin archive
carriers, required original records and preservation artifacts before sealing
any consuming or overlapping batch. Each entry has the following fields.

| Field | Purpose |
| --- | --- |
| `id`, `path`, `allowed_root`, `project`, `head` | Stable ID, exact absolute target, local allowed ancestor, owning Git project and current full commit |
| `kind`, `disposition`, `closed_utc` | One of `generated`, `archive`, `success`, `failure`, `build`, `worktree`. Use `retire` and the applicable verified closeout, resolution, abandonment, supersession or preservation date |
| `owner`, `reason`, `ownership_release` | Responsible owner, artifact purpose or retirement rationale, and verified application, process and lease release |
| `material_preservation`, `dependency_disposition`, `retained` | What was reviewed and why continuing use is safe, with exact hash-pinned references where applicable |
| `repository`, `preserved_ref`, `preserved_commit`, `reviewed_ignored_scopes` | Extra worktree fields for the primary repository path, durable full ref and exact current tip, and allowed exact ignored files/subtrees within the linked worktree |

Files whose name starts with `save_primary.json` are always protected. Any other
native save retires only as its complete folder set. The tool refuses a target
that is only the document, a receipt or the records of a native save, and any
target that contains a native save that `fine_folder_set.py verify` refuses.
That includes test saves of an older format, which need a separate reviewed
disposition. To retain a native save, use a reference with its document `path`,
its `folder_set_identity` (from `fine_folder_set.py identity`) and a `role`, in
place of `sha256`.

For a redundant archive include a retained `original-receipt` or reviewed
`evidence-disposition` reference. For every target that contains a
`campaign.json` or `historical-abandonment.json`, pin an exact surviving copy
outside the batch and set `original_path` to the exact retiring source.
Use `original-campaign` or `original-verdict` for the first and
`abandonment-receipt` for the second. Ordinary output scopes cannot retire
registered worktrees or trees that contain nested Git or copied Unity projects.
Use the applicable implementation-preservation procedure for those projects.

1. Enter a maintenance window with the target applications, Unity and players
   closed and no legacy supervisor dispatches or writes in progress. Verify
   GUI session ownership and saved-game dependencies separately from the OS
   process sample. The process guard fails closed on unavailable inspection.
   Current supervisors and retirement share a project mutex. Existing
   execution lock files and reservations remain binding. Older tools and
   manual writers require operational exclusion during the window.
2. Run `development_storage.py seal <reviewable.json> <new-sealed.json>`. This
   is read-only against the targets and takes a content and file identity
   snapshot. The output stays private. The command hashes only the selected
   batch and retained dependencies. Keep authorized roots local and exact.
   Reparse points, aliases, alternate streams on target files and hard-linked
   targets block sealing. Purge eligibility never overrides a save or other hold.
3. Run `development_storage.py retire <sealed.json>` for a dry run. Independent
   review verifies the exact scopes and operations. The owner authorizes the
   sealed manifest ID and file SHA-256, along with a bounded execution window.
   Record the owner's decision in a private authorization JSON object containing
   `manifest_id`, `manifest_sha256`, `owner`, `approval_record`, `approved_utc`
   and `expires_utc`. This file records the actual owner decision. Editing the
   manifest invalidates authorization even if the intended path is unchanged.
4. Only with that authorization run
   `development_storage.py retire <sealed.json> --execute --authorization <approval.json> --receipts <existing-private-dir>`.
   Keep the manifest, authorization and receipt location outside every target.
   The tool revalidates exact content and stores before/after drive measurements
   per entry. An ordinary artifact is moved within the same directory to an
   exact staging name before removal. At retry the receipt and surviving file
   identities must agree with the same sealed manifest. A new file or changed
   identity stops the affected target. If the authorized window closes, renew
   approval for the same digest. The tool checks the deadline before each
   staged removal and rechecks dependencies, reservations and active use before
   each destructive operation and retry. The staged receipt remains available
   when the deadline interrupts a batch. Worktree sealing hashes reservation
   lock files through the handles that hold the exclusive locks. The inventory
   still binds their exact contents and file identities. Git commands enable
   Windows long-path support per invocation without changing repository configuration.

   If Git interrupts a non-force worktree removal, review its registration,
   the prepared receipt and the surviving files. A worktree that remains
   registered must pass the normal clean-worktree checks. When Git has
   unregistered the worktree and removed its Git pointer, the same sealed
   manifest and prepared receipt can support an exact residual retry. The tool
   verifies the durable source ref, original root identity and every surviving
   file against the sealed snapshot, then revalidates the authorization,
   dependencies, ownership and absence of a Git registration or pointer before
   removal. A changed or additional residual file blocks recovery. Renew the
   exact authorization if the previous window expired. Do not force removal or
   prune all registrations.

Read the actual free-byte delta from receipts. Concurrent host activity,
filesystem allocation and released handles can affect recovery timing. Report
logical snapshots separately from the observed free-space change.

## Historical abandonment

Use `qualification_supervisor.py abandon <campaign-dir> <request.json>` to
check a request without creating a lock file, editing the campaign or releasing
its reservation. The result distinguishes request structure from live release
readiness and reports current and legacy reservation dispositions and individual
blockers. When independently approved
and authorized, add `--authorization <approval.json>` using the same exact
digest and execution window format. The request needs `schema: 1`, `id`,
`operation: "historical-abandonment"`, `campaign`, `campaign_sha256`,
`recorded_status`, `reason`, `ownership_review`, `descendant_review`,
`restoration_disposition`, `material_findings`, `continuing_dependencies`, and
`retained` references. Include a byte-identical `original-campaign` and a
reviewed `quiescence-record` with the process/job, descendant and ownership
inspection, both outside the historical campaign. The quiescence record has
`schema: 1`, the exact `campaign` and `campaign_sha256`, the reviewed
`process_evidence` map of relative paths to SHA-256, `descendants_clear: true`,
and the verified `descendant_basis`. Reconcile the process evidence against the
dry-run observations and complete the independent descendant review before
requesting release. Exact retained dependencies
are verified by their hashes. Preserve a copy of the separate abandonment
receipt before later retirement of the campaign directory.

The supervisor acquires the existing lease, checks the reservation's exact
campaign, checks current and recorded dispatch, host, child and job identities,
and releases only the matching reservation. The positively verified descendant
review is required alongside tool checks. A vanished job name alone is
insufficient. An unavailable or mismatched record blocks only that campaign.
Legacy or uncertain holds require their own reviewed recovery. Expiry stops
reservation release even after the pending receipt has been written. Renew
authorization for the same request hash to resume. An abandonment receipt is
recoverable across a partial release and confers no
qualification credit. Preserve any historical failed or incomplete verdict in
its original form.

## Prevent archive growth

The B3B1/B3B2 adapter family records immutable prior archive paths and digests
and keeps a scoped loose-file rollback archive. Before dispatch compare the
reference and rollback manifests against the original inventory, and verify
each rollback member against its original SHA-256. Output redirections, source checks, exact loose rollback inputs,
owner fixture preservation and after-run verification remain mandatory. If a
future workload must change historical container bytes, declare and pin an
independent exact rollback copy in its reviewed preparation. For B3A incident
preservation, pass `backup-historical-current <copies.json>` with a mapping of
historical relative archive paths to independently retained exact local copies.
Changed archives without such a copy block incident preparation. Unchanged
archives remain references. Use the original
source-pinned tool for frozen historical recovery and preserve old manifests.
