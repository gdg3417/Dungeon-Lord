# System Spec 19: Content Pipeline and Data Authoring

### 2026-12-10 Workshop successor precedence

Source art, configuration, stable IDs and exports for the qualified successor from approved authored rows. Review [spatial profiles and time](../docs/planning/decisions/workshops-1-10-spatial-and-ecology.md#architecture-profiles-and-movement-exposure) and [Iron/Bronze position crosswalk](../docs/planning/decisions/workshops-1-10-blueprints-and-loot.md#equipment-crosswalk-and-catalog). Preserve historical identifiers, literal commodities and actual paid provenance. No blanket conversion, legacy guesses or runtime publication by the adoption.

**Current repository status (2026-09-18):** Phase 3 is closed through merged PR #200. Phase 4 packets #201 through #207 are merged. Current main is PR #207 at `cf9ff2a261f6776bbd9f2d3939ca9db346488ca4`; canonical spatial state is active writable route/content authority, and save schema is 9.

**Historical Phase 2B3 status (2026-08-02), superseded by later Phase 2 packets:** Phase 2B3 adds detached, inactive canonical-spatial byte serialization, pinned migration-descriptor and identity contracts, pure relative sidecar naming, and migration-journal validation. Live save schema remains **6**. No whole-save serializer or raw interception exists; no migration or filesystem transaction executes; no canonical spatial reader, writer, or runtime authority is active. The next dependency is raw-envelope classification and lossless whole-save candidate construction using these pinned contracts, before any filesystem execution or activation.


**Historical GD65B5 final status, superseded by later activation and migration packets:** Implementation and required owner validation passed at `c5eefae61e9bf3b7bf0a200e343f383f0122743b` in PR #186. PR #186 is merged; GD65B is closed and GD66 was subsequently approved in merged PR #187. At that recorded point, the production spatial catalog remained inactive, existing runtime/save authority was unchanged, and save schema remained 6.


Status: Locked v1 (GD65B2A authoring-source amendment approved 2026-07-25)

Scope: MVP plus forward compatible

1\. Purpose

This specification defines how game content is authored, validated, exported, versioned, and loaded at runtime. The goal is fast balance iteration, safe live updates, and strong forward compatibility.

2\. Engine and Runtime

2.1 Engine

The project uses Unity.

2.2 Data driven runtime

Core gameplay data is loaded from externalized tables so that balance and content can change without code changes when feasible.

3\. Authoring Source of Truth

3.1 Version-controlled authoring package

Normalized UTF-8 text tables and machine-readable schemas committed to Git are the canonical production authoring authority. Flat and relational records use CSV; package metadata and schema definitions use JSON. Each production value has exactly one writable owner. Generated runtime data, workbooks, cloud editors, code records, duplicate assets, fixtures, caches, and unreviewed imports are not authoring authority.

The approved Dungeon Spatial package is implemented at `ContentAuthoring/DungeonSpatial/`, outside Unity's `Assets` tree, and is the single logical writable production content and English-localization authority. Its exact contract is [GD65B production authoring source contract](../docs/planning/gd65b-production-authoring-source-contract.md). Historically, the GD65B2A documentation packet approved the path and contract without itself creating package or authoring files; GD65B2B subsequently implemented them.

3.2 Solo authoring

In MVP, only the primary developer edits content. The pipeline still supports future collaborator workflows through validation and id stability.

4\. Export Format

4.1 Export target

The explicitly assigned version-controlled authoring package is strictly validated and exported to deterministic generated JSON for runtime loading. Export may be manually invoked or scripted, but runtime and player builds never read Excel, Google Sheets, a live database, a CMS, or another cloud authoring service. Workbooks and cloud editors are optional adapters only: proposed changes must become normalized, validated, Git-reviewable source-package changes before export.

4.2 Schema

All tables use stable string ids. Localization uses the same ids or dedicated localization keys that map to glossary terms.

4.3 Content version

Every export produces a content version string that is embedded in the build and stored in saves.

5\. Runtime Loading and Caching

5.1 Load order

Load constants first, then foundational types (tiles, room archetypes), then monsters and loot, then research and events.

5.2 Save resolution

Saves store ids and player progress, not numeric balance snapshots. On load, ids are resolved against the current content tables so balance updates apply to existing saves.

5.3 Missing id handling

If an id referenced by a save is missing in the current content build, the game must either map it through an explicit migration table, or replace it with a safe fallback that does not break the economy.

6\. Room and Tile Granularity

6.1 Tile grid model

Dungeon construction is a modular tile grid. Tiles can host traps, monsters, and room modifiers, within placement rules.

6.2 Room instances

A room is an instance defined by a set of tiles. Room instance data includes a per instance loot table, trap lethality score, and monster threat score.

6.3 Difficulty estimate

Room difficulty is computed from trap lethality plus monster threat. This estimate is used to seed expected adventurer level band and to constrain player loot table choices.

7\. Loot Table Authoring Rules

7.1 Per room instance loot table

Each room instance owns its own loot table configuration. Two rooms with similar monsters may still differ due to levels, modifiers, and player tuning.

7.2 Player editability

The content pipeline defines the available loot entries and constraints. The player edits per room loot tables in game within those constraints.

8\. Build Validation and Linting

8.1 Linter requirement

A data linter runs before every build and can fail the build if validation rules are violated.

8.2 Must never ship broken

The linter must detect and block: circular research prerequisites, negative upkeep values, and loot value ranges that break the economy.

8.3 Additional recommended checks

Recommended checks include missing ids, duplicate ids, unreachable research nodes, and invalid probability sums in loot tables.

9\. Live Updates and Offline Rules

9.1 Offline allowed

The game is playable offline.

9.2 Offline restrictions

While offline: events, leaderboards, and purchases are unavailable; research cannot be started or completed.

9.3 Content freshness

When online, the client checks for content updates and applies them. The player should not be able to run seasonal or leaderboard features on outdated content.

10\. Tuning Workflow

10.1 Iteration speed target

A few minutes per balance change is acceptable. The workflow prioritizes correctness and safety over instant hot reload.

10.2 Normalized constants table

All key coefficients are centralized in an explicitly schema-owned normalized constants table so balance tuning does not require editing multiple tables. This amendment approves the concept, not a constants package, filename, schema, or value.

11\. Forward Compatibility

11.1 Migration tables

Support explicit migration tables that map old ids to new ids when content is renamed or split.

11.2 Deprecation policy

Content removal should be rare. Prefer deprecating entries and mapping them to safe alternatives rather than deleting outright.

12\. Production Dungeon Spatial pipeline ownership (approved; GD65B closed through PR #186)

12.1 Paths and writable authority

GD65B0C6 approves `Assets/_Project/Data/Production/DungeonSpatial/` as the sole initial production Dungeon Spatial directory. The generated, committed JSON `TextAsset` outputs implemented through PR #184 are `dungeon_spatial_content.json`, `string_table_en.json`, and `content_manifest.json` in that directory. The separately authored configuration is `validation_limits.json` in the same directory and is read, never generated or replaced, by export. The catalog is one complete deterministic generated domain output; no per-definition or parallel writable source is approved. This does not weaken §3.1: the implemented `ContentAuthoring/DungeonSpatial/` package is the single logical writable authority for production Dungeon Spatial catalog records and production English spatial localization. Its `authoring_manifest.json`, `authoring_schema.json`, and manifest-listed normalized CSV tables are canonical. Its `authoring_manifest.json` will solely own the selected authoring-package schema identity/version; `authoring_schema.json` will own the structural and validation rules applicable to that manifest-selected version without duplicating the selected identity/version, and validation will reject an unsupported selection. No workbook, cloud service, generated JSON, C# source, ScriptableObject, editor asset, Bootstrap data, fixture, or cache may duplicate that authority. `validation_limits.json` remains separately authored configuration authority outside both the generated set and authoring package.

12.2 Format, manifest, and registration

Future generated outputs are deterministic pretty JSON, Unity-imported `TextAsset` files, UTF-8 without BOM, LF-only, and terminated by exactly one newline. They are reproducible committed artifacts, not manually edited output. The domain manifest has `schema = "content_manifest"`, `schemaVersion = 1`, and current `contentVersion = "0.2.0"`; its ordinal `requiredSchemas` entries are `dungeon_spatial_content` v1 and `string_table` v1. The initial Floor 1 production release was `0.1.0`; Phase 6A2 advances only the content release version for additive compatible Floor 2 records. That collection is the single production schema registry for these files. Bootstrap manifests/schema maps and `Assets/_Project/Data/Schemas/` remain non-authoritative, with no Bootstrap fallback.

12.3 Loading, assignment, and validation gates

`ContentService.LoadProductionSpatialContent(...)` owns dedicated loading from an explicitly injected manifest, catalog, read-only collection of production string-table `TextAsset`s, limits configuration, and diagnostics. It parses every table, ordinally validates each serialized `language`, rejects null/blank/duplicate entries, requires exactly one `language = "en"` mandatory fallback, validates catalog keys against English and every additional pack, and publishes no partial collection. Future packs append by serialized assignment without changing `GameRoot`, `ContentService`, the loader signature, spatial IDs, or localization keys. `GameRoot` owns four logical serialized inputs—manifest, catalog, language-table collection, and limits—and passes them to that loader; editor fallback assignment, runtime discovery, `Resources`, `StreamingAssets`, path guessing, and Bootstrap lookup are prohibited. One shared validation service gates export before and after serialization, every player build without regeneration, and defensive runtime loading.

12.4 Canonical recoverable transactional publication boundary

PR #184 implemented the editor command `Tools/Dungeon Lord/Content/Export Production Spatial Content` and its Unity command-line-callable editor entry point. It canonicalizes via `SpatialContentCanonicalizer.TryCanonicalize`, orders stable definition IDs and approved nested collections canonically, and orders localization keys and manifest schema IDs ordinally. It reparses and revalidates generated bytes, stages all three generated outputs on the target filesystem, preserves complete backups, and durably writes and flushes a journal identifying every target, staged file, backup, expected content version, and phase before installing any target. It refreshes the asset database only after installation, validates the installed matching set, marks completion, and only then removes recovery material. Pre-install failures leave targets unchanged; after installation begins, journaled recovery deterministically restores the complete old set or completes the fully validated new set. Before later export or build, an unfinished journal blocks mixed-set use until recovery and revalidation succeed, failing closed if neither complete set is recoverable. No single OS operation is claimed to replace all files. Generated catalog, language-table outputs, and manifest are reviewed and committed together; a mixed working tree is not a published release. Identical authoritative input and approved limits must produce byte-identical output, without culture, timestamp, random, discovery, dictionary, filesystem, hash, or source-row ordering authority.

12.5 Historical implementation boundary

**Historical PR #184–#185 status, reconciled by PR #186:** PR #184 / GD65B3B merged at `04515d5c7c5a35d869bb725cd76d2a7c317403ee`, and PR #185 subsequently completed strict inactive loading and explicit composition. The former PR #184 evidence gaps are fully reconciled in `docs/testing/evidence/gd65b/validation-evidence.md`. GD65B5 implementation and required validation passed at `c5eefae61e9bf3b7bf0a200e343f383f0122743b`; PR #186 is merged; GD65B is closed and GD66 was subsequently approved in merged PR #187. The catalog remains inactive, runtime/save authority is unchanged, and save schema remains 6.

12.6 GD65B0C7 approved workload and test gate

GD65B0C7 completes the 72-row GD65B0 approval register without implementing the production pipeline. The sole production workload-limit configuration authority is the separately authored Unity-imported `Assets/_Project/Data/Production/DungeonSpatial/validation_limits.json` `TextAsset`, with `MaximumTopLevelRecords = 128`, `MaximumNestedRecords = 512`, `MaximumMaterializedTiles = 4096`, `MaximumIssues = 256`, and `MaximumStringCharacters = 32768`. Export, pre-build, runtime loading, validation, and canonicalization must consume the same explicitly supplied parsed configuration. No compiled/build-tool/static/constructor/test/Bootstrap fallback, second writable asset, schema/catalog/save copy, or generated replacement is permitted. Missing, malformed, incomplete, nonpositive, overflowing, ambiguous, stage-inconsistent, or exceeded configuration fails closed and publishes no partial catalog or language collection.

The bounds are validation safety envelopes, not schema, save, gameplay, progression, floor-count, floor-space, content-capacity, remote-payload, or permanent ceilings. Future increases normally update configuration, rerun evidence, and ship the updated imported content asset; they do not by themselves require code/schema/save migration, new stable IDs, canonical ordering, or validation reasons. Under the current Unity `TextAsset` pipeline a deployed update requires a content/application release; remote or independently downloadable limits are not approved.

The future **Production Spatial Content Pipeline EditMode Suite** owns focused workload tests plus deterministic export, recoverable journal/transaction, production loading, every-entry-point pre-build, and scalability stages. Required responsibilities remain identifiable as `ProductionSpatialContentWorkloadLimitTests`, `ProductionSpatialContentExportTests`, `ProductionSpatialContentRecoveryTests`, `ProductionSpatialContentLoadingTests`, `ProductionSpatialContentBuildGateTests`, and `ProductionSpatialContentScalabilityTests`. Export evidence must include repeated byte hashes and canonical diff/no-diff; recovery evidence must cover deterministic interruptions throughout journal/staging/backup/install/validation/cleanup. QA owns matrix, evidence, verdict, and release gate; Engineering owns tests/seams/failure injection; Data owns production fixtures and canonical expectations; the primary developer runs Unity validation and supplies evidence at `docs/testing/evidence/gd65b/`.

The gate is build-blocking: missing tests/evidence, changed limits, fallback authority, nondeterministic or invalid generated bytes, unresolved localization, mismatched manifest/schema/content versions, mixed sets, ignored journals, lossy recovery, bypassable pre-build checks, partial publication, Bootstrap fallback, generated limits, or a scalability fixture requiring code/schema changes blocks merge. **Historical PR #186 closeout snapshot:** workload, scalability, deterministic export, recoverable publication/recovery, invocation, committed-output, inactive loading, and every-entry-point pre-build responsibilities had implementation and passing validation. At that recorded point, save schema remained 6, the catalog remained inactive, and runtime/save authority was unchanged; later activation and migration packets supersede that status.


<!-- P8-00-2026-10-20 -->

### Phase 8 owner-approved design precedence (2026-10-20; after merged PR #245)

Phase 8 expands **future authored domains**, not the permitted number of writable owners. The approved existing `ContentAuthoring/DungeonSpatial/` package remains sole logical production Dungeon Spatial authority; other future Monsterology, loot, research, environmental opacity/timing, trap restoration and Ward/security content must have **one expressly reviewed canonical normalized authoring owner per value** before implementation (D90–D143, D144–D201). Bootstrap config and workbook-export research tables are **existing/historical artifacts**, not automatically authorized to become duplicate production writable sources. Define validated referenced IDs, actual paid costs, rarity/focus eligibility, class prerequisite counts, versioned ability rules, floor ranks and localization ownership in typed source/config; derive generated runtime content deterministically with retained manifests, atomically published English/localizations, parser workload limits, and required pre-build verification. This addendum selects **no paths, new schemas or output filenames** for absent content packages. Existing frozen GD65B package/export and old migration contracts remain untouched until reviewed extensions are implemented. See [Phase 8 owner lock](../docs/planning/decisions/phase-8-owner-design-lock.md).

## 2026-12-01 Phase 8 workshop reconciliation

The M6/A5/L7 workbooks linked by [workshop traceability](../docs/planning/decisions/phase-8-decision-traceability-index.md#workshop-source-traceability) are immutable authoring evidence. Dated approvals govern which values are provisional. Keep original proposal labels, illustrations and unselected gates as evidence. Future production uses validated versioned repository authoring with independent editable configured inputs and stable IDs. Do not assign IDs from workshop labels or load workbooks as runtime config. Any permanent retuning requires owner approval and applicable requalification.

[Canonical workshop decisions](<../docs/planning/decisions/gameplay-decision-log.md#2026-12-01-phase-8-workshop-adoption>).

## 2026-12-02 Adventurer and Combat successor

The Adventurer and Combat v0.1 and Recruitment v0.1 workbooks are immutable approved initial test inputs within the dated AP scope. Retain original earlier review labels. Earlier combat Population presets are superseded only by the recruitment workbook. M6 reference, example opportunity inputs, future sensitivities and arithmetic tests are not production defaults. Use the existing versioned canonical content authoring and approved IDs. [Source and sheet mapping](../docs/planning/decisions/phase-8-decision-traceability-index.md#adventurer-and-combat-supplement-traceability).

[Canonical supplement decisions](../docs/planning/decisions/gameplay-decision-log.md#2026-12-02-adventurer-and-combat-progression-adoption).
