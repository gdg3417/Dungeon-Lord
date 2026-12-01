# Phase 8 Trapcraft economy assessment

## Method

The EditMode cases drive the production foreground scheduler and canonical save writer with the authored run, active mana, passive mana, acquisition and restoration inputs. Each paired comparison starts from the same legal dungeon, saved progression, time boundary and run-ID sequence. The comparison windows use 600 eligible seconds and sample every 5 seconds. Actual visit trajectories and throughput may diverge with trap effects, Heat, or insufficient recovery funds. The fixtures use a stationary test clock outside the evaluation window and normalize working mana after purchasing the traps. Acquisition remains a separate investment.

The economy cases reconcile ending wallet against credited active and passive income less the recorded trap restoration and monster recovery debits. Gross active consists of the Heat-adjusted death and damage contributions before wallet capacity. Net recurring below uses credited active less both operating expenses. Passive income is shown separately. Trap effects are counted from reached events in settled run prefixes. Running parties at the end of the window are counted separately. Sampled unready apparatus time estimates elapsed time from sample endpoints. Vacant unready samples indicate the apparatus was still unaffordable at an observed fully vacant boundary. They do not count every internal restoration opportunity.

## Starter route

The common one-floor layout has a Basic Room, a Goblin and a Hidden Cache. Each variant uses the first legal reached room tile for one trap. The starting wallet was 80 mana. In each variant, 19 parties were admitted, 18 cleared the route, one was still active at the cutoff and no adventurers died. Gross and credited damage mana matched throughout, and all 30 passive mana reached the wallet.

| Trap | Triggered / suppressed | Adventurer HP lost | Active mana | Trap restoration | Monster recovery | Acquisition | Net recurring | Delta from baseline |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| None | 0 / 0 | 0 | 16.50 | 0 | 108 | 0 | −91.50 | 0 |
| Snare | 12 / 6 | 12 | 13.80 | 33 | 90 | 15 | −109.20 | −17.70 |
| Spike | 11 / 7 | 14 | 12.90 | 40 | 82 | 20 | −109.10 | −17.60 |
| Chilling Sigil | 11 / 7 | 0 | 12.90 | 40 | 82 | 20 | −109.10 | −17.60 |

Snare completed 11 resets. Spike and Chilling Sigil completed ten restorations each. They were sampled unready for an estimated 320, 340 and 340 seconds respectively. There were 24, 28 and 28 vacant unready samples. Chilling Sigil produced 11 authorized zero-HP activations. The current combat kernel has no separately authenticated skill-use mechanic. The case measures authored effects through encounter and outcome evidence. The trap variants reduced both payable monster recovery and damage mana. Their end wallets fell below one mana, which limits attribution of those reductions to trap effects alone. The baseline ended with 18.50 mana. No payout came from a reset or an activation itself.

Source `e6c67871af2398c55fb63a9cb2abab47ece37dc8`, `TestResults/qualification-supervisor/02e1b66109584d959b3a6872b572b185/research-editmode/results.xml` in the managed worktree. The eight-case EditMode stage passed with zero skips. The campaign retains its failed verdict because the later PlayMode fixture was rejected at boot. The isolated input restoration receipt is `TestResults/phase8-corridor-draft-02/failed-campaign-restoration/recovery-receipt.json`.

## Two-floor route

The shared route has a Floor 1 Goblin and a Floor 2 Skeleton plus existing loot nodes. It uses the validated six-tile bent Floor 2 completion corridor and the same Capacity II starting permission in every variant. The fixture seeds completed research for comparative testing. Separate production Research cases qualify the actual Start and Claim path. All trap purchases and recurring consequences in this comparison go through ordinary canonical transactions. The starting operating wallet was 300 mana, so these cases also show behavior away from the starter fixture's scarcity. The second and third variants share a Spike in the Floor 2 entrance corridor. The mixed variant adds a Floor 1 room Snare and two Spikes plus one Chilling Sigil on the six-tile exit corridor.

| Layout | Admitted / settled / incomplete | Deeper visits / clears | Individual deaths | Triggers / suppressions | Adventurer HP lost | Death mana | Damage mana | Active credited | Passive credited | Trap restoration | Monster recovery | Acquisition | Net recurring |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Baseline | 18 / 17 / 1 | 16 / 16 | 0 | 0 / 0 | 0 | 0 | 32.85 | 32.85 | 40 | 0 | 208 | 0 | −175.15 |
| Entrance Spike | 18 / 17 / 1 | 16 / 16 | 0 | 16 / 0 | 21 | 0 | 32.85 | 32.85 | 40 | 64 | 208 | 20 | −239.15 |
| Mixed Capacity II | 15 / 14 / 1 | 13 / 13 | 3 | 46 / 20 | 45 | 15 | 23.85 | 38.85 | 40 | 157 | 126 | 95 | −244.15 |

Each variant had one other surviving terminal outcome and zero wipes. The recorded aggregate combines voluntary exit and retreat in that outcome group. The mixed variant recorded 14 Snare, 24 Spike and eight Chilling Sigil activations. Its 20 suppressions were 15 Spike and five Chilling Sigil encounters. All eight sigil activations were authorized with zero HP damage. No variant showed a gap between gross and credited active or passive income from wallet capacity. No unready apparatus was observed at a sample with both floors vacant. Overlapping visits and close endpoints make these sample counts unsuitable as per-floor scarcity receipts.

The entrance Spike dealt real damage with unchanged throughput, damage income and monster recovery. Its 16 resets account for its entire 64-mana deficit against the baseline. The mixed composition earned 15 more death mana and nine less damage mana. Damage mana also fell per settled run, from 1.93 to 1.70. The window had three fewer settlements, and the aggregate cannot identify how much of the remaining reduction came from shorter combat, skipped combat, or changed monster continuity. Its 82-mana savings on monster recovery offset part of the 157-mana restoration bill. Total operating expense rose by 75 mana for six more active mana, a 69-mana deficit against the baseline. End wallets were 164.85, 100.85 and 95.85.

Source `30abd89d34098c7f4da33b0a4bde71362e12ada6`, campaign `080f2e78b6844fa182c087b883de9ced`. The two production PlayMode and three paired economy EditMode cases all passed with zero skips. Final preservation verified the owner state, frozen inputs and exact restoration of temporary Unity settings. Evidence is in `TestResults/qualification-supervisor/080f2e78b6844fa182c087b883de9ced/`, including `research-editmode/results.xml`, `research-playmode/results.xml` and `preservation/preservation.json`. The EditMode XML SHA‑256 is `767c8a610b992bae66b5a1a631c673107881ab960f62a35e33dd527b3084ef81`. The PlayMode XML SHA‑256 is `a46f5e96ad05b7bdad96bfa8c8f406efa3b6f3ab0bc1a38ec2ca3ba384202b98`.

## Independent balance review

The sampled layouts demonstrate authentic damage, deaths and wallet credits. None of the tested trap layouts covered its incremental recurring expense, including the composition that changed casualties and reduced monster recovery. This is a credible failure to demonstrate the approved economic objective under current tuning. It does not establish that every possible layout loses mana. The economic gate remains open and owner UAT is pending independent review.

The first follow-up is a matched-run trace of first-contact and post-combat placement using the same legal layouts, including the common run IDs, combat HP delta, surviving outcomes, per-floor vacancy, suppression reason and restoration receipt. That would separate the effect on the damage-mana source from changes in traffic and monster continuity. Evaluate targeted restoration tuning and existing encounter effectiveness against those receipts if the paired deficit persists. The reported mixed layout would break even against its paired baseline at 88 mana in total trap restoration, assuming unchanged visits, gross credits and monster recovery. That threshold describes this sample and does not prescribe prices. Changes to recovery costs would affect the baseline as well, so evaluate any such change as its own comparison. Keep the authored reward sources and production values unchanged pending a decision.

- [Economy cases](../../Assets/_Project/Tests/EditMode/H1F4RecoveryIntegrationTests.cs)
- [Active mana values](../../Assets/_Project/Resources/active_mana.json)
- [Restoration values](../../Assets/_Project/Resources/trap_restoration.json)
- [Monster recovery values](../../Assets/_Project/Resources/monster_recovery.json)

## 2026-11-30 owner disposition

The current results are accepted as temporary development balance debt. For PR #279, economic correctness and functional recovery from temporary shortages are required before merge. Demonstrating profitable trap configurations and sustainable baseline margins is deferred. The tested layouts, source commits, evidence and observed deficits above remain the comparison baseline.

After Monsterology, Architecture and the relevant durable Core Level capability are available, remeasure no-trap sustainability, incremental trap income and restoration, affected monster recovery, progression affordability and early recovery. Keep passive affordability separate from incremental trap income. Revisit matched-run traces and targeted tuning if the deficits persist. Final acceptance incorporates the later Blueprint, loot and Living Dungeon systems at MVP completion. [Owner decision](../../docs/planning/decisions/gameplay-decision-log.md#2026-11-30-owner-amendment--trapcraft-economy-acceptance), [roadmap](../../docs/planning/phase-8-dependency-roadmap.md).
