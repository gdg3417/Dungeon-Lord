# Dungeon Lord: Production Dungeon Mobile UI Vision

### 2026-12-10 Workshop successor precedence

Apply the [production player experience amendment](decisions/workshops-1-10-living-dungeon-and-ui.md#map-live-observation-and-responsive-interaction) for selection, inspector orientation, actual live evidence and replacement of transitional manual/replay surfaces. Apply [bounded Analysis](decisions/workshops-1-10-living-dungeon-and-ui.md#bounded-analysis-and-truthful-hud) and the distinct [latest Return Summary](decisions/workshops-1-10-living-dungeon-and-ui.md#confirmed-inspection-and-return).

**Status:** Owner-reviewed directional design reference, not an implementation specification or replacement for locked design decisions.  
**Captured:** 2026-10-07  
**Reference image:** [Five-screen mobile UI concept](assets/production-dungeon-mobile-ui-concept-2026-10-07.png)  
**Context at capture:** Phase 7A5 room movement merged as PR #227; production Dungeon UI functional but visually provisional. Later development should verify current repository state rather than assume this snapshot remains current.

## Purpose and authority

Keep a durable, discoverable reference for the intended **portrait-first production Dungeon interface** across future chats, Codex implementation prompts, PR reviews, and owner UAT. The goal is to make incremental capability work converge on an understandable, attractive dungeon-building game instead of accumulating unrelated prototype controls.

This document captures **owner-reviewed direction**, not pixel-perfect approval. The concept image illustrates composition and player interactions. It is **not** a screenshot of the game, a source of gameplay rules, a production-ready sprite sheet, or approval of the specific room list, floor list, names, prices, combat statistics, resource totals, capacities, color-coded outcomes, mechanics, or fantasy art details shown. Only repository-authored content, current domain authorities, approved specs, and localized tables define real game behavior and text. Do not hardcode mockup values or invent mechanics to reproduce the image.

In a conflict, the existing locked specifications, especially `docs/planning/phase-7a0-graphical-dungeon-editor-design-lock.md`, canonical gameplay invariants, and latest approved repository decisions take precedence. Escalate contradictions rather than silently redefining a lock. This reference may evolve through explicit owner review.

## Five reference states

1. **Regular Dungeon: floor overview.** Dungeon dominates the viewport; resource HUD at top; vertical floor navigation on left; no edit grid. A collapsible lower sheet displays selected-floor information when no specific object is selected.
2. **Regular Dungeon: selected object.** Tapping a room, monster, trap, or loot node selects it. The same lower sheet changes from the floor summary to that object's details. Selection does not automatically zoom the camera. Room selection reveals a **Focus Room** action.
3. **Edit Mode: room category.** The canonical floor grid becomes visible. A horizontally scrollable category bar remains visible above the changing lower-panel content. Rooms is the first fully realized building category for the next capability packet; the content area shows currently available, authored room options and their relevant information.
4. **Edit Mode: placement preview.** Category bar remains visible while a selected room is positioned. Clearly distinguish valid anchors, invalid attempts, proposed footprint, and current committed geometry. Tapping a location previews it, then **Confirm Placement** adds the proposed construction to the non-authoritative draft. **Save Changes** is a distinct, final, atomic commit, not the same action as placement confirmation.
5. **Focused room: Normal Mode inspection and future Edit Mode editing.** In Normal Mode, an existing room can be selected and deliberately focused, zooming/centering the camera for inspection of its contents, details, and any available read-only configuration information. A visible **Fit Floor / Exit Room View** affordance returns to the overview. The eventual room-focused surface represents actual monsters, traps, and loot as distinguishable game objects rather than identical geometric placeholders. Focus Room is a camera/navigation operation only: it never enters Edit Mode or changes gameplay state. Any future gameplay-affecting placement, assignment, or configuration change requires an explicit Edit Mode transition and belongs to the existing non-authoritative, whole-dungeon transactional draft.

## Information architecture

- **Top:** persistent, legible, localized key-resource HUD, including Total Mana, Usable Mana, Mana per hour, and Heat when these are the correct canonical values for the view.
- **Center:** the dungeon is visually primary. Keep the viewport large enough for floor-level layout choices and support close focus for content-level choices. Respect phone safe areas and portrait size constraints; check landscape and long localized labels.
- **Left (owner-confirmed PR #230 correction):** the vertical descending floor selector floats **over** the full-width dungeon viewport inside its safe area. It does not reserve a permanent side column or opaque strip. Buttons intercept world input; noninteractive transparent padding and empty regions pass through pan, zoom, selection and placement. Collapse reduces occlusion without resizing the camera viewport. Existing camera controls allow access to temporarily covered legal areas. Its role is **navigation**, not lifecycle actions. Floor lifecycle actions belong in the floor context, per the A0 lock. Show floor states explicitly, without color as the only signal.
- **Bottom in Normal Mode:** one **collapsible contextual inspection sheet**. Default content is a floor summary; selecting a room, monster, trap, or loot item switches to its detail view, including read-only configuration information when available. Normal Mode inspection cannot place, assign, or change gameplay configuration. The player can collapse it to reclaim dungeon space and expand it again. Returning to floor information should be discoverable.
- **Bottom in Edit Mode:** one **collapsible shared editing sheet** with a **persistent category bar** and a content area that switches between option selection, selection details, placement preview, and errors. For the MVP, Rooms supports floor-level construction; Monsters, Traps, and Loot are room-context categories available only after an explicit room selection. With no room selected, those tabs may remain visible but must be disabled or direct the player to select a room, and must not enable floor-level content placement. The category bar does **not** disappear during room-construction placement preview. Horizontal scrolling should indicate that more categories exist and keep selection stable.
- **Global navigation:** long-term Dungeon / Research / Analysis / More-style information architecture is illustrative, not a requirement to implement incomplete destinations or permit unsafe departure from a pending edit draft. An edit session must respect existing Save/Discard/recovery rules.
- **Editing action hierarchy:** distinguish an immediate local action (Cancel or Confirm Placement) from session-level actions (Discard Draft or Save Changes). Display affordability and consequences at the appropriate decision boundary without flooding the screen with implementation diagnostics.

## Selection and camera behavior

- Tap an existing room to **select** it first. In Normal Mode, selection reveals **Focus Room**, rather than instantly zooming; the player deliberately focuses the room for inspection. Focus Room does not enter Edit Mode. In Edit Mode, room focus remains a camera/navigation operation within the active edit session.
- Focus Room centers/zooms to the selected room within usable viewport bounds without creating a second spatial or gameplay authority. Existing pan, pinch zoom, and floor focus remain available; the player can clearly return to the floor overview.
- Room-level camera focus is a presentation/navigation tool. It must not make draft changes, mutate canonical state, spend mana, change active runs, or implicitly alter assignments. Any future gameplay-affecting content placement, assignment, or configuration mutation requires an explicit Edit Mode action and participates in the existing non-authoritative, whole-dungeon transactional draft.
- Detailed intra-room monster/trap/loot placement is a **future capability**; the focused-room screen is a target interaction state, not proof the capability already exists.

## Building categories and inspector details

**2026-12-10 successor precedence.** W8 U2.02 supersedes the historical room-first catalog restriction retained below. In the successor, players can choose monster, trap or loot content before selecting a room and deliberately target an eligible destination on the shared map. Room context and all placement constraints still govern the resulting edit. [Decision 39 predecessor and successor scope](phase-7a0-graphical-dungeon-editor-design-lock.md#decision-39---adding-room-content) · [Governing successor clause](decisions/workshops-1-10-living-dungeon-and-ui.md#map-live-observation-and-responsive-interaction).

Intended visual category paradigm: **Rooms, Monsters, Traps, Loot**, presented in the persistent, horizontally scrollable category strip. For MVP content management, this does not make the categories peers at floor scope: Rooms may be browsed for floor-level construction, while Monsters, Traps, and Loot follow the room-first flow—select a room, then manage its contents in that room's context, in accordance with Phase 7A0 Decision 39. When no room is selected, the content tabs may stay visible but are disabled or direct the player to select a room; they never enable unscoped floor-level placement. The category strip may later accommodate **Floors**, environmental hazards, decorations, or other authored categories without a new layout, but none of these are automatically approved new game systems. If a Floors category is eventually used, its functions should be distinct from the side floor navigation selector. Do not prematurely build a generic category plugin framework.

In Normal Mode, the selected-object inspector may show available configuration information as read-only. Future Edit Mode surfaces could expose suitable canonical configurations, such as monster attack/route preferences, trap settings, or the loot table belonging to a loot node, only if those configurations are supported and approved; any gameplay-affecting change must be an explicit edit in the unified transactional draft. These are **potential UI homes for future mechanics**, not approval to implement new behavior, alter rules, or imply that unsupported configuration systems already exist.

## Visual object identities and art direction

The long-term production dungeon should present a **visually identifiable sprite/icon for each authored monster, trap, and loot type that appears on the floor**, not uniform anonymous boxes. Examples expressly requested by the owner:

- Skeleton: recognizable skeleton creature sprite.
- Glittering Hoard: recognizable treasure-hoard / chest sprite.
- Spike Trap: recognizable spike-trap sprite.

These should be legible at mobile viewing sizes, distinct under selection and zoom, and support localized labels/accessibility cues where relevant. Actual assets must follow the project's art, import, attribution/licensing, performance, content-ID, and build conventions. The composite illustration is **not** an importable game sprite atlas or a license to invent content not present in production data. Placeholder upgrades may be phased; do not make full artwork production a hidden dependency of room construction.

The mockup suggests a dark-fantasy stone-and-metal treatment, restrained luminous accents, recognizable room/corridor silhouettes, and stronger selection/validity hierarchy. Fidelity to that exact palette or decoration is not locked. Ensure readability and interaction clarity before ornamentation; avoid reducing dungeon visibility just to match a decorative mockup.

**Owner-confirmed first-pass readability direction (PR #230):** each room retains a continuous masonry outline even when another room physically touches it. Open doorway/threshold frames and corridor transitions resolve only from verified saved graph edges and transformed authored sockets; selection outlines retain the same openings. These are noninteractive presentation visuals, not collision, routing or door state. Compact room cards use resolved authored footprint cells at a shared thumbnail scale, so square/rectangle/chamber silhouettes and relative sizes differ. Text, cost and dimensions have their own regions; all authored options remain reachable by horizontal browsing at accessible hit sizes. No copied concept dimensions or prices become authority.

Entrance relocation/rotation, additional floor size/capacity and interactive door mechanics remain separate gameplay/design work pending review. This presentation direction does not approve or implement them. Straight-corridor versus future segment/bend authoring and reservation economy retain their separately documented dependencies.

## Next implementation boundary and sequencing

The **approved next implementation direction** is **transactional graphical room construction in production Dungeon Edit Mode**, using existing native construction, validation, economics, localization, draft persistence, and save authorities. Scope only enough UI to make the capability discoverable: an understandable Rooms category, authored room selection, legal anchor discovery, visible draft placement, invalid reasons, local placement confirmation, cost/consequence review, and atomic Save/Discard. Preserve the working A4/A5 features and current schema/migration discipline.

A minimal selection-to-Focus Room interaction and shared-panel/collapse behavior should be assessed for fit against this PR's regression risk. Do not quietly expand it into full content placement, all-category completion, loot-table editing, monster behavior authoring, or full visual redesign.

**After room construction, the next lifecycle/floor PR boundary is provisional.** Reinspect the merged baseline, dependency graph, owner UI findings, and remaining Bootstrap parity before choosing the next capability. A dedicated Phase 7 UI composition pass remains expected before broad Phase 7 closeout, but its placement must be reassessed rather than precommitted now.

## UAT and review prompts for future chats

Evaluate progress against the vision incrementally, not by demanding pixel-perfect imitation of a generated picture. Ask:

1. Can an unfamiliar player distinguish Normal view from Edit Mode, select a room, and deliberately focus it without accidental camera movement?
2. Does collapsing the lower sheet recover meaningful dungeon space, and can the player restore floor/object details?
3. Is the category bar still present during room-placement preview, and is its current category unmistakable?
4. Can the player locate a valid placement visually, understand why an invalid placement fails, preview costs, and distinguish Confirm Placement from Save Changes?
5. In focused-room presentation, can the player identify a skeleton, spike trap, and Glittering Hoard by their own visual identities rather than identical boxes, when these authored objects are available?
6. Are buttons reachable, text legible, floor geometry dominant, and critical states understandable in phone portrait and landscape, with long localized labels?
7. Are all displayed costs, behaviors, IDs, content inventories, and save outcomes sourced from canonical authorities rather than copied from the concept art?

Implementation PRs should only be blocked by the **capability-relevant** acceptance criteria assigned to them. Broader visual convergence can be tracked separately, rather than inflating each feature PR.

## Maintenance

Treat this guide and the linked image as a **versioned repository reference**. When the owner approves a substantive change, update this document, date the change, and retain or replace visual references deliberately. Future Codex prompts and chat handoffs working on production Dungeon UI should explicitly read this guide **alongside** the current A0 design lock, relevant current specs, AGENTS.md, and latest merged PR evidence. Do not assume the UI image or document alone determines the next PR.

## Owner-approved responsive editing clarification — PR #242 (2026-10-18)

The earlier concept and bottom-sheet descriptions above remain the historical portrait-first direction. After actual UAT, the owner approved the existing contextual editing surface on the **right during active landscape construction/content work**, and **at the bottom in portrait, which remains preferred**. The [dated Phase 7A0 addendum](phase-7a0-graphical-dungeon-editor-design-lock.md#owner-approved-responsive-editing-clarification--pr-242-2026-10-18) explicitly refines Decision 5; this is not an implied change inferred from the concept image.

During starter Monsterology UAT for PR #283, the owner recorded a preference for contextual details and actions to sit to the right of the map in landscape, including Normal Mode inspection. In portrait, retain the vertical stack with the details below the map. Apply this direction during the broader responsive layout work.

One responsive information architecture, configured Large text, reachable scrollable choices, distinct placement/whole-draft actions, safe areas and canonical gameplay ownership remain required. This does not authorize a general-purpose side inspector or changes to Normal mode, ordinary inspection, floor management, room movement or replay. Historical PR #231 exclusions of a future side inspector remain accurate for that packet; the narrow PR #242 owner approval is the later decision for active construction/content editing.

Editor and requested Windows standalone owner usability checks passed at **1280×720/Large**. Broader automated coverage is recorded separately; physical touch, native mobile/performance and further hardware/resolution usability are not established by this approval. [Final qualification and preservation closeout](../../Docs/testing/evidence/pr242-usability/final-closeout.md). PR remains Draft pending independent final merge review.

## Owner-approved gameplay-first sequencing clarification (2026-11-19)

The current production interface is functionally useful for gameplay, but is not the final or visually approved experience. Owner-reported needs for later redesign include excessive blockiness, panels that appear disconnected, too many prominent buttons, a technical-looking presentation, and an outdated visual style. The earlier concept and this vision remain directional references; they are not pixel-perfect requirements or visual acceptance.

Continue Phase 8 gameplay with temporary production UI where it enables real interaction and verification. Such UI must remain functional, understandable, localization-backed and accessible. A major visual redesign or finished artwork is not a prerequisite for the next Research slice. Substantial visual modernization is intended for late Phase 8 or early Phase 9, guided in part by family/friend gameplay feedback. Small earlier playtests may inform mechanics and usability. Complete visual acceptance is still required before release qualification, alongside functional experience, accessibility, mobile, save-integrity and gameplay-understanding gates.

The next recommended gameplay slice from the 2026-11-19 verified baseline is Phase 8 Research, subject to latest-main and dependency review. The independent Research slots, configured upfront usable-mana cost, eligible elapsed/offline progress, durable lifecycle, and exactly-once claim model remain approved future behavior; this clarification does not claim it has shipped. See the [dated sequencing decision](decisions/mvp-execution-sequencing-2026-11-19.md).


## Starter Monsterology owner follow-up (2026-12-04)

For future construction UX, the owner prefers dragging monsters directly from the recruitment catalog onto the map and opening the monster, trap, and loot catalogs before selecting a specific room. Retain the preference for contextual actions to the right of the map in landscape and stacked below it in portrait.

### Live combat readability

During PR #283 recovery UAT, the owner needed completed replay to see individual attacks and defeats. B3B2 shows live movement and activity, with individual combat actions available in completed replay. Ordinary live gameplay should expose authenticated attacks, damage, HP changes, defeat and recovery through the existing combat evidence. Retain replay, combat timing and the existing simulation and persistence authorities.

Review this as a candidate dependency before advanced Monsterology abilities. The work remains outside the starter Monsterology milestone.
