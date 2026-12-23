# Owner decisions: root format design review (2026-12-18)

Recorded by the activation PR 1 supervision chat. The owner replied "approve all" at 10:28 PM CT on 2026-12-18 to the six decisions below, as presented in that chat.

Source review: `Root-Format-Design-Review-2026-12-18.md` in this folder (a text copy, made by the supervision chat, of the project doc `claude/Root Format Design Review 2026-12-18.md`; the project doc is authoritative if they ever differ). Section and finding numbers below refer to it.

| # | Decision | Owner answer |
| --- | --- | --- |
| 1 | Accept the independent design review as performed (effort below High, recorded in its section 1), without a rerun. | Approved. The implementation still gets its own independent review before merge. |
| 2 | **E3 = D1:** P1 now; P2 (segmenting the save primary) later, as a pre-release item that blocks public release. Condition: review section 5.3 items 1 to 4 are written into the v2 allocation before implementation. | Approved. |
| 3 | **D3:** sidecar record store, with findings F1, F2, F5, F6 and F10 fixed. | Approved. |
| 4 | Fix every High and Medium finding (F1 to F12) and the Low findings F13 to F15 in a revised design note before any P1 code. The same review chat checks the revision once before implementation. | Approved. |
| 5 | **D4 and limits:** keep 1,376,846 B for the active document. Do not reuse whole-save limits per record. The implementer proposes kind-specific byte limits, per-collection count limits, an aggregate store bound (or an explicit "none" with reasons) and a store file-count bound, derived from content caps per review section 5.8. The owner approves the numbers separately. | Approved (approach). Numbers pending. |
| 6 | **Folder-set save:** approve one-sentence clarifications to `development-storage-retention-2026-12-17.md` and the operations doc that "owner saves" and "migration fixtures" mean the whole folder set (save, receipts, `.fine-records/`). The storage tooling change in review section 5.7 goes **inside activation PR 1**, not a separate PR, after PR #289 merges. | Approved. |
| D2, D6 to D9 | As worded in review section 6 (D6 replaced by the review's wording). D5 already settled (Milestone 4). | Approved. |

Expected effort: P1 about 2.5 to 4 weeks plus 3 to 6 working days for the section 5.3 items, plus 1 to 2 days for the folder-set tooling. The owner was told the total is roughly 3 to 5 weeks.
