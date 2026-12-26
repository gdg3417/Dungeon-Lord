# Review 1: design of limits, save format and building while occupied

For an independent reviewer. The review decides whether step 8 may be built. **It is a design review:** no code of this design exists in the repository.

## The question

Are renovation, building while adventurers are inside, and the numbers behind the new limits sound?

Please answer with one of: approved, approved with corrections (list them), or not approved (with the reason).

## Exact state

| Item | Value |
| --- | --- |
| Repository, branch, draft PR | `gdg3417/Dungeon-Lord`, `claude/phase8-native-activation-2`, #291 |
| Base | `main` at `41d8568b5b08ef1679b32aac503d97be4a9eae1b` |
| Code that was measured | `19a2b1a5e78fe03924cc622676a033a23928f6b2`, plus the throwaway trial patch |
| This packet and the design | The next commit on the branch. It changes documents only |
| Author's model | Opus 5.6 (`claude-opus-5-6`), High. Class: Ambiguous or High-Risk |

## Reading order

1. [Renovation-And-Occupied-Building-Design-2026-12-23.md](Renovation-And-Occupied-Building-Design-2026-12-23.md), the design. Start with sections 1, 3 and 4.
2. [Requirement-Checklist.md](Requirement-Checklist.md), section 11.
3. `Docs/planning/decisions/phase-8-fine-native-registry.md`: the later root version that splits the save by floor.
4. `docs/planning/phase-7a0-graphical-dungeon-editor-design-lock.md`, Decisions 57, 62 and 63.
5. [List-Counts-And-Stored-Items-2026-12-21.md](List-Counts-And-Stored-Items-2026-12-21.md), section 6, and [Code-Review-Fixes-2026-12-22.md](Code-Review-Fixes-2026-12-22.md), section 3: how today's limits were derived.

## Code to compare with

Folder `Assets/_Project/Scripts/Gameplay/DungeonSpatial/` unless a path is given.

| Topic | File |
| --- | --- |
| One shared floor plan today, `RequireNativeVacantEdit`, combat damage, landing, room clearing | `FineDetachedForeground.cs`, `FineDetachedForeground.Running.cs` |
| What a party's record holds, strict reading | `FineDetachedForeground.OccupiedRoot.cs` |
| Trap hits that stay in the record | `FineTrapContacts.cs` (`Reach`), `FineMotion.cs` (`CanonicalProjection`) |
| Damage as a debit in the current game | `LivingDungeonForegroundReconciliation.cs` |
| Knowledge after a redesign | `FloorKnowledgeApplicability` |
| Renovation services to reuse | `Structural*Service.cs`, `OptionalBranchStructuralEditService.cs` |
| The limits | `Assets/_Project/Data/Production/Save/fine_store_limits.json` |
| How the limits are derived and pinned | `Assets/_Project/Tests/EditMode/FineRootLimitDerivationTests.cs` |

## Points to check with care

1. **Damage with two floor plans.** Is the debit rule complete for a monster that is moved, stored, retired, upgraded, healed, or met by two parties at once?
2. **Closing a floor while a party is inside.** This part was read in the code and not tried. Are the counters for closed floors enough?
3. **Trap notes without effect.** The design stops keeping them. Does anything else need them, such as the order of events at one moment or a report?
4. **The compact form.** Is it strict, with exactly one byte form for each set? Does it really carry over to about 100 floors?
5. **The limits.** Are the assumptions for full floors right: rooms, corridor tiles, items, members, sets?
6. **Upgrades while a party is inside.** Refusing them follows the current game. Is the condition for native play stated exactly enough?
7. **Moves inside one tile** do not change what adventurers remember. Is it acceptable to leave that as it is?

## Evidence

The trial patch, its tests and the raw results are in the private evidence folder `PR-activation-2/step-4-trial`. The owner can attach them. The results that matter are in the design, sections 3, 5 and 9.

## What the author could not show

- No long play of many hours on full floors.
- No Windows build and no editor screen for renovation.
- Closing a floor, removing a room and undo were not tried.
- The new upper bound for the movement part of a party's record (design, section 3.1) follows from the code. No test proves it yet.
