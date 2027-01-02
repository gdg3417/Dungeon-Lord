# Native save root format: approved design record

The approved design behind Phase 8 native activation PR 1, step P1: the canonical record format and record store for the schema-24 native save root. Read in this order. Owner decisions bind. Revision 3 replaces or amends the revision 2 sections that it names, and revision 2 still applies elsewhere.

| # | File | What it is |
| --- | --- | --- |
| 1 | [Root-Format-Design-Review-2026-12-18.md](Root-Format-Design-Review-2026-12-18.md) | Independent design review of the original note (findings F1 to F15) |
| 2 | [Owner-Decisions-Root-Format-2026-12-18.md](Owner-Decisions-Root-Format-2026-12-18.md) | Owner decisions on the review |
| 3 | [Root-Format-Design-Revision-2-2026-12-18.md](Root-Format-Design-Revision-2-2026-12-18.md) | Design revision 2. Still applies where revision 3 does not replace it |
| 4 | [Root-Format-Design-Revision-2-Check-2026-12-18.md](Root-Format-Design-Revision-2-Check-2026-12-18.md) | Independent check of revision 2 (corrections C1 to C10) |
| 5 | [Owner-Decisions-Root-Format-Revision-2-2026-12-18.md](Owner-Decisions-Root-Format-Revision-2-2026-12-18.md) | Owner decisions on the check, including the approved limits |
| 6 | [Root-Format-Design-Revision-3-2026-12-18.md](Root-Format-Design-Revision-3-2026-12-18.md) | Design revision 3: the corrections and the implementation order |
| 7 | [Partition-Survey-2026-12-18.md](Partition-Survey-2026-12-18.md) | Implementation step 1: which save members split by floor |
| 8 | [Owner-Decisions-Root-Format-Revision-3-2026-12-18.md](Owner-Decisions-Root-Format-Revision-3-2026-12-18.md) | Owner decisions on the survey and revision 3 |

**Final review?** Start with [Final-Review-Packet-2026-12-22.md](Final-Review-Packet-2026-12-22.md).

**Reviewing the fixes?** See [Code-Review-Fixes-2026-12-22.md](Code-Review-Fixes-2026-12-22.md).

**Reviewing the code?** Start with [Review-Packet-2026-12-22.md](Review-Packet-2026-12-22.md): the exact commit, the reading order, the code by risk and the points to confirm.

**Scope since 2026-12-22:** where these documents mention A4 (connecting the game) and A5 (measuring in a Windows build), that work is in activation PR 2, not in PR 1.

[Requirement-Checklist.md](Requirement-Checklist.md) lists every required item and test from these documents, with the code and test that satisfies it, or its status.

[Step-11-Decisions-2026-12-25.md](Step-11-Decisions-2026-12-25.md) is the list of open owner decisions after the comparison of step 11.

[Test-Migration-Table.md](Test-Migration-Table.md) shows which old tests stay valid, move or are replaced in activation PR 2. Its last part lists the tests that went with the old code.

[List-Counts-And-Stored-Items-2026-12-21.md](List-Counts-And-Stored-Items-2026-12-21.md) holds the list counts for deviation D-3, the stored-items finding and the derivation of the native limits. [Step-10-Measurements-2026-12-21.md](Step-10-Measurements-2026-12-21.md) holds the record sizes, floor counts and save times. [Speed-Investigation-2026-12-22.md](Speed-Investigation-2026-12-22.md) holds the play speed, the comparison with `main` and the options, with its [harness](Speed-Investigation-Harness.cs.txt) and [table script](Speed-Investigation-Tables.py.txt) as text.

**Activation PR 2, design of step 4 (2026-12-23, version 2):** [Renovation-And-Occupied-Building-Design-2026-12-23.md](Renovation-And-Occupied-Building-Design-2026-12-23.md) covers renovation, building while adventurers are inside, the limits for full floors and the one format change of step 8. [Review 1](PR_291_Review_1_Design_2026-12-23.md) approved it with corrections, and version 2 contains them. Its reviewer started with [Review-1-Packet-2026-12-23.md](Review-1-Packet-2026-12-23.md).

**Activation PR 2, fights and visits (2026-12-23):** [Fight-And-Visit-Comparison-2026-12-23.md](Fight-And-Visit-Comparison-2026-12-23.md) lists every difference between the current game and native play as approved or as a loss. [Monster-Movement-Design-2026-12-23.md](Monster-Movement-Design-2026-12-23.md) is the design for monsters that walk, not reviewed yet.

**Review 2 (connection of the game, and the design of walking monsters)?** Start with [Review-2-Packet-2026-12-23.md](Review-2-Packet-2026-12-23.md). Result: [PR_291_Review_2_Connection_And_Movement_2026-12-23.md](PR_291_Review_2_Connection_And_Movement_2026-12-23.md), approved with corrections.

**Review 3 (the whole code of steps 6 to 11b)?** Start with [Review-3-Packet-2026-12-26.md](Review-3-Packet-2026-12-26.md). Result: [PR_291_Review_3_Full_Code_2026-12-26.md](PR_291_Review_3_Full_Code_2026-12-26.md).

**Review 4 (the switch-over)?** Start with [Review-4-Packet-2026-12-27.md](Review-4-Packet-2026-12-27.md). Result: [PR_291_Review_4_Final_2026-12-27.md](PR_291_Review_4_Final_2026-12-27.md), approved with eight small points.

**Review 5 (the clean-up after PR #291)?** Start with [Review-5-Packet-2026-12-27.md](Review-5-Packet-2026-12-27.md). Result: [PR_292_Review_5_Clean-Up_2026-12-28.md](PR_292_Review_5_Clean-Up_2026-12-28.md), approved with six small points.

**Review 6 (milestone 3, step 1: pictures, readable fights, the Zombie)?** Start with [Review-6-Packet-2026-12-28.md](Review-6-Packet-2026-12-28.md).

**Review 7 (milestone 3, steps 2 and 3: classes, levels, visitors that follow reports)?** Start with [Review-7-Packet-2026-12-30.md](Review-7-Packet-2026-12-30.md). Result: [PR_294_Review_7_Classes_Levels_Visitors_2026-12-30.md](PR_294_Review_7_Classes_Levels_Visitors_2026-12-30.md) for `40b6c7a4`: may be merged once F2 is explained, which it is. F1, F3 and F4 stay open.

**Review 8 (milestone 3, step 4: stronger forms and two bosses)?** Start with [Review-8-Packet-2026-12-30.md](Review-8-Packet-2026-12-30.md). Result: yes, at `9c85fe1f`. What stays open stands in the [plan](../milestone-3-monsterology-plan-2026-12-28.md#the-open-points-of-review-8).

**Review 9 (milestone 4, step 1: the Core and the second floor)?** Start with [Review-9-Packet-2027-01-01.md](Review-9-Packet-2027-01-01.md). Result: yes, merged as `9c521c9a`. What comes at the start of step 2 stands in the [plan](../milestone-4-architecture-plan-2026-12-31.md#step-2-floors-3-to-5).

**Review 10 (milestone 4, step 2: the save format for five floors, before it is built)?** Start with [Review-10-Packet-2027-01-02.md](Review-10-Packet-2027-01-02.md). Result: pass with corrections F1 to F5, and the owner said yes to building it.

**The old code:** [Old-Code-Table.md](Old-Code-Table.md) shows what was deleted after the merge, what stays and why.

**Timed saves (approved 2026-12-22):** [Timed-Save-Design-2026-12-22.md](Timed-Save-Design-2026-12-22.md) replaces a save at every event with one complete save every few seconds, and includes the corrections of its [independent check](Timed-Save-Design-Check-2026-12-22.md). For timed saves it supersedes revision 3 sections 3 and 4, revision 2 sections 7.2, 7.4 and 7.5, and the retention threshold. [Timed-Save-Early-Measurement-2026-12-22.md](Timed-Save-Early-Measurement-2026-12-22.md) holds the first measurement with the real screen. [Removed-Per-Event-Saving-2026-12-22.md](Removed-Per-Event-Saving-2026-12-22.md) records what the timed saves replaced and maps every removed test to the one that proves it now. The prototype is published as text ([1](Timed-Save-Prototype.cs.txt), [2](Timed-Save-Prototype-Core.cs.txt)).

Later owner-approved deviations found during implementation (D-1, D-2, D-3 and the native-only evidence probe) are recorded in the pull request description. D-3 is also in the checklist.

## About these copies

The files cite each other by the SHA-256 of the original working files. These published copies are text-identical except that the owner's name was replaced with "The owner" in the three owner-decision files. "This folder" and `ARTIFACTS.md` inside them refer to the private working folder, which is not published. The original design note (2026-12-17) and its two-floor addendum are not published here. Revision 2 replaces the note's sections 4, 6, 9 and 10 and corrects sections 3, 7 and 11. The note's other sections still apply where revision 2 does not mention them.

| File | SHA-256 of the original, as cited | SHA-256 of this copy |
| --- | --- | --- |
| Root-Format-Design-Review-2026-12-18.md | `ca773b1a93446cca895f9223388189b77ab691e01b2474fce4f40cce53c0d44c` | identical |
| Owner-Decisions-Root-Format-2026-12-18.md | `4cb6837c67ddab7c3e5716a3c851d21aa5f7edd61a39bebe3b1868c077087c13` | `0e8b9fb84ffcb184c0e5e2dabbfa67f6b7c0baa801b757bb668cf41cd0b35c28` |
| Root-Format-Design-Revision-2-2026-12-18.md | `1adc617e53210690d0683f16efd9423b810ac6e281aaa58e9f342e54f89c059d` | identical |
| Root-Format-Design-Revision-2-Check-2026-12-18.md | `92ace10ed14f0a8f3be4bb0ec72fada00933d8355baae0e3b057027c3023c203` | identical |
| Owner-Decisions-Root-Format-Revision-2-2026-12-18.md | `cbaee6288f9d1aff21b0e3fb6fb7c139ae5d7414eab623d964163b64fcc7be67` | `994ad7d11e6ba5814677a8be2bf569b200bee123b9260c17871f43629154b201` |
| Root-Format-Design-Revision-3-2026-12-18.md | `31743c3d348209b4f1694a503798e400adee40466b9695810f782ff738bc5d78` | identical |
| Partition-Survey-2026-12-18.md | `cefb95fcec4a8664ffaef43572bb0a49d3b6c1b031408d0e06240132e6840b02` | identical |
| Owner-Decisions-Root-Format-Revision-3-2026-12-18.md | `f677cef2503e27d0b4860ccab31868be83233a320bf8a8bae7d775206f49d165` | `d9a6d4a81d7727cfe44ef7144fabe1e724ef78e541b3c679a8d00c43efd247fd` |
