# Fine geometry feasibility fixture

The CSV contains the initial calibration authorized for Milestones 1 and 2. The isolated editor export writes one catalog below `Data/Production/DungeonSpatial/FineGeometry`. Current production catalog loading, gameplay admission and saves have no dependency on it.

The column meanings are fixed per row kind.

| Kind | A | B | C | D | E | F | G |
|---|---|---|---|---|---|---|---|
| Actor | Initial width, feet | Initial height, feet | Dry feet/second | Body height, quarter-feet | Aim height, quarter-feet | | |
| Melee, Projectile, Manifested | Range, quarter-feet | Origin height, quarter-feet | Target height, quarter-feet | Stable profile ID, defaults to ordinary | | | |
| Monster, Trap, Loot | Category weight | Placement width, feet | Placement height, feet | Occupies static placement cells during fixture fit | Contact upon fixture overlap | Cardinal interaction access | |
| Trigger | Width, feet | Height, feet | | | | | |
| Room | Monster budget | Trap budget | Loot budget | | | | |
| Timing | Cardinal distance, millionths of a foot | Diagonal distance, millionths of a foot | Initial round, ms | Comparison round, ms | Corpse movement time, percent | Eligible incoming damage, percent | Expedition subunits per outer unit |

The approved Spike, Snare and Chilling Sigil trigger dimensions have independent rows. A reached step records positive-area swept contact separately from the final pose and schedules the one-second hold for the contacting adventurer. Contact is separate from placement exclusion and movement blocking. Target heights and manifested delivery remain fixture choices where the owner has not set a production profile. They grant no access, effect, recipient, action, new variant or ability in the live game. The confirmed initial physical and accommodation numbers apply to the retained content only. The feasibility code admits larger masks independently of these authored sizes. Wealth effects from requiring two points for Glittering Hoard remain an owning economic-calibration item.

To reproduce, invoke `DungeonBuilder.M0.Editor.DungeonSpatial.FineGeometryAuthoring.ExportForFeasibility` in the pinned Unity Editor. The focused export test rebuilds twice from the source and compares exact checked-in bytes. This catalog and its version are authoring inputs for feasibility only. They are independent of any native save format, add no live resource lookup and retain the coarse exporter and its previous input selection.

## Input hash and line endings

The exported catalog records `SourceSha256`, the SHA-256 of `fine_geometry.csv` read as UTF-8 text. The hash covers every byte, including line endings, so the repository fixes them. `.gitattributes` pins `fine_geometry.csv`, this README and the exported `fine_geometry_content.json` to LF (`text eol=lf`). A Windows checkout with `core.autocrlf=true` then reproduces the repository bytes and the same hashes. Without the pin, a CRLF working copy hashes differently from the committed blob and the exact-bytes export check fails.

When recording an input hash as evidence, hash the committed blob (`git cat-file -p HEAD:<path>`). For the pinned files the working copy is byte-identical to it. This note adds no production behavior.
