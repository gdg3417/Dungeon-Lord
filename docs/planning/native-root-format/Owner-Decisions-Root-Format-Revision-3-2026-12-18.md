# Owner decisions: partition survey and revision 3 (2026-12-18)

Recorded by the activation PR 1 supervision chat. The owner replied "approve" at 11:53 PM CT on 2026-12-18 to the recommendation below, as presented in that chat. The earlier decision files still bind:
- `Owner-Decisions-Root-Format-2026-12-18.md` (`4cb6837c67ddab7c3e5716a3c851d21aa5f7edd61a39bebe3b1868c077087c13`)
- `Owner-Decisions-Root-Format-Revision-2-2026-12-18.md` (`cbaee6288f9d1aff21b0e3fb6fb7c139ae5d7414eab623d964163b64fcc7be67`)

Inputs: `Root-Format-Design-Revision-3-2026-12-18.md` (`31743c3d348209b4f1694a503798e400adee40466b9695810f782ff738bc5d78`) and `Partition-Survey-2026-12-18.md` (`cefb95fcec4a8664ffaef43572bb0a49d3b6c1b031408d0e06240132e6840b02`).

## Checklist check of revision 3 (owner decision 4 of the revision 2 decisions)

The supervision chat confirmed that revision 3's correction map (section 1) assigns every correction C1 to C10 and each low item to a section that exists in the file, and that the key content is present (head check and pre-write sweep, `TryBind` coverage, session lock, contained directory delete, quarantine procedure, corrected limits including 24, 64, 64 and 80 KiB, expedition count 32, the 4 MiB bound stated below the sum, the P2 condition 3 amendment, the runtime floor-key test, the boundary duration measurement). This is a presence check, not a design judgment.

## Decisions (revision 3 section 7.4)

| Item | Owner decision |
| --- | --- |
| `monsterContinuity` and `trapApparatus` (coordinator records and the primary's copies) | **B:** stay global in PR 1 (declared global in the schema table with reasons); split in P2, before public release, with a root version allocation and no migration. |
| `fineRoomPlacements` | **R:** schema-24-only change of canonical order to floor first, then assignment id, so it segments by floor in PR 1. |
| `structuralInvestment` | Add the new schema-24 validation rule that every structure id starts with an existing floor id followed by `.`; then segment it by floor. |
| A′ | Not chosen. |

Consequences the owner was told: the goal of 100 to 500 floors after release without a save format change still holds provided P2 completes before public release (it is a release blocker); E3's earlier condition "P2 without another root version" no longer holds for apparatus and continuity (one root version change in P2, pre-release, no player save conversion); P1 is now about 4 to 6.5 weeks.

Implementation step 2 may start.
