**System Spec 15: UI, Information Exposure, and Player Trust**

### 2026-12-10 Workshop successor precedence

Apply [bounded, attributable Analysis](../docs/planning/decisions/workshops-1-10-living-dungeon-and-ui.md#bounded-analysis-and-truthful-hud), [live observation](../docs/planning/decisions/workshops-1-10-living-dungeon-and-ui.md#map-live-observation-and-responsive-interaction) and [latest completed Return Summary](../docs/planning/decisions/workshops-1-10-living-dungeon-and-ui.md#confirmed-inspection-and-return). Preserve uncertainty, confirmed state and distinct captures. No detailed or unbounded report history requirement.

**Status: Locked (v1)**\
**Scope: MVP + forward compatible**

------------------------------------------------------------------------

**1. Information Philosophy**

The UI follows a layered information approach:

- Exact numbers are shown where meaningful

- Math is hidden behind clear cause and effect explanations

- Ranges and abstract trend indicators are not used

Advanced players may view full formulas:

- Only through optional advanced views

- Never forced on casual players

Early game opacity is allowed:

- Some systems are intentionally opaque during onboarding

- Transparency increases as systems unlock

------------------------------------------------------------------------

**2. Player Trust Principles**

The system guarantees that players can always understand:

- Why an outcome occurred

- Which system caused it

- How they could influence it in the future

Outcomes may feel surprising:

- Only if they are explainable after the fact

- Never arbitrary or unknowable

Trust is preserved through explanation, not simplification.

------------------------------------------------------------------------

**3. Alerts and Warnings**

Warnings are context sensitive and severity based:

- Early soft warnings for mild risks

- Escalating alerts for serious threats

- Critical alerts near irreversible outcomes

Players are never blocked from ignoring warnings:

- Free will is preserved

- The game respects player agency within system constraints

------------------------------------------------------------------------

**4. Automation vs Control**

Players may:

- Lock configurations

- Create presets

Automation:

- Is not required for MVP

- If implemented later, should be neutral in efficiency

- Will be a late game, post-MVP unlock

- Never replaces player decision making

------------------------------------------------------------------------

**5. Cognitive Load Management**

UI complexity philosophy:

- Simple on the surface

- Deep underneath

- Systems unlock visually and mechanically over time

This ensures:

- Early clarity

- Late game mastery

- Reduced overwhelm

------------------------------------------------------------------------

**6. Failure Visibility**

After failures, the UI should:

- Highlight root causes

- Suggest corrective actions

- Summarize results clearly

Historical graphs and deep analytics are optional enhancements, not required for MVP.

------------------------------------------------------------------------

**7. Anti-Deception Rules**

The game must never:

- Apply silent nerfs

- Change formulas without notice

- Hide penalties intentionally

Visible consistency is prioritized over perfect balance:

- Predictability builds trust

- Balance adjustments must be communicated
