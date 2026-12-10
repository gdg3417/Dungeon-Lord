# Starter Monsterology recovery retest

The prior four targeted Monsterology owner retests passed. The owner accepted this isolated recovery retest with a live combat observability limitation. The instructions below record the tested procedure and expected behavior. [Owner observation and preservation record](phase-8-starter-monsterology-checkpoint.md#owner-acceptance-and-final-qualification)

## Launch

From the recovery implementation checkout, open `TestResults/phase8-3a2-revival-owner-uat/Launch Starter Recovery Retest.cmd`. Select **Revival restoration and protected mana**. Close normally before launching again, then choose **C** to continue the same isolated save. This package uses `Dungeon Lord B3B2 Smoke H1F4 20261027 phase8-owner-3a200014`.

## Targeted observations

1. Look at the two Level 1 Skeletons and the Snare on the starter floor. The starting save has both Skeletons defeated, an expended Snare, and 32 mana. On a vacant active floor, both Skeletons must reach 7/10 HP before either receives optional healing. The Snare is restored before the first optional HP is purchased.
2. Check contextual condition and the map bars. With no elapsed-time award, the first restoration leaves one Skeleton at 8/10 and the other at 7/10, both combat-ready and awaiting full restoration, with 14 mana protected. Passive income can move the opening condition past this point. The report's native checks confirm the ordering invariants and that optional spending protects the 14-mana reserve.
3. Wait for usable mana to accumulate, or close normally and choose **C** to observe recovery continuing. At the baseline 180 mana per hour, each additional mana takes about 20 seconds of ordinary foreground income. The optional phase buys whole HP and the readiness reserve remains 14.
4. Check that **Full health** replaces the pending text when each individual reaches 10/10. Moving an injured defender within the room retains its HP, identity and pending condition, subject to any recovery that the elapsed time funds.

This package covers production's usable-mana-only policy. The total-remaining-mana alternative and expiry on authenticated combat participation have focused automated cases.

## Qualified identities

| Artifact | Identity |
| --- | --- |
| Windows x64 Development source | `4ec4431a14603dc93cc8feb236b697edb6a4d1a5` |
| Readiness campaign | `e30e62018d2549cd931e5348df647b3a` |
| Isolated seed SHA-256 | `bdd6667431c58ba9d328e68e4bac1c101d3e01765ed787888d212b58d0f37b3c` |
| Sealed manifest SHA-256 | `a14b5abf206da35ac805f76d6a7f85bbcdb27558ab5195d6438175cc5edf8e7d` |
| Managed runtime SHA-256 | `a191453afe14fc4880341cb619ebf9f168a568a3511928b3b14fe55b617df7f1` |
| Native open/reopen receipt SHA-256 | `81213bebcb4d3bd53fe3cc7c4916a130887f3442ded7463f72f7582f454713ef` |
| Production policy asset SHA-256 | `a864e9c6bbb2f2c570e6c0865fc8c68b14f8882f4cf712bd3c4b93f6ac37f9a8` |
