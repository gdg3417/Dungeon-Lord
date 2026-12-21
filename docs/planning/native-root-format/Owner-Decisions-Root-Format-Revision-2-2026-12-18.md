# Owner decisions: root format revision 2 check (2026-12-18)

Recorded by the activation PR 1 supervision chat. The owner replied "approve all" at 11:41 PM CT on 2026-12-18 to the four decisions below, as presented in that chat. These add to `Owner-Decisions-Root-Format-2026-12-18.md` (SHA-256 `4cb6837c67ddab7c3e5716a3c851d21aa5f7edd61a39bebe3b1868c077087c13`), which still binds.

Source check: `Root-Format-Design-Revision-2-Check-2026-12-18.md` in this folder (a text copy, made by the supervision chat, of the project doc `claude/Root Format Design Revision 2 Check 2026-12-18.md`; the project doc is authoritative if they ever differ). Section and correction numbers below refer to it.

| # | Decision | Owner answer |
| --- | --- | --- |
| 1 | **Apparatus and continuity (check section 6): option A.** Split them per floor now, reusing the primary's segmentation, gated by implementation step 1's partition survey (add both to the survey). If the survey finds they cannot be split cleanly (no floor key, or not contiguous by floor), stop and report; the owner then chooses option B (split in P2, before release). Option C (after release) is not chosen. | Approved |
| 2 | **Limits (check section 5.4):** all limits in the left column as is, and the right column with the corrections shown: `floor-page` 24 KiB (or shorter references), `apparatus` 64 KiB and `continuity` 64 KiB after naming continuity's source cap, `runtime` 80 KiB unless A2 measures 8 KiB at the cap, expedition references per manifest 32 (or manifest 24 KiB). Closure bound 4 MiB, stated as intentionally below the sum of per-record limits. File count 512 and quarantine 16 only together with the C1 pre-write sweep. The A2 rule stands: if any kind measures above half its limit, stop and bring revised numbers. | Approved |
| 3 | **Deleting an unopenable save (check 4.3 rule 2):** not allowed for now. The deletion primitive requires the folder set to validate first (registry line 15 unchanged). A player-confirmed deletion of an invalid save may be proposed separately before public release. | Approved |
| 4 | **No second review round on revision 3.** The supervision chat confirms that each correction C1 to C10 (and the low items) is included, as a checklist check, not a design judgment. The implemented code still receives independent review before merge. | Approved |

Effort: the owner was told P1 is now about 4 to 6 weeks.
