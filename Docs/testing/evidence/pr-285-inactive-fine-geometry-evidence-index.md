# PR #285 inactive fine-geometry evidence index

This index covers the inactive delivery of PR #285 recorded in the [2026-12-15 owner decision](../../../docs/planning/decisions/gameplay-decision-log.md#2026-12-15-pr-285-inactive-fine-geometry-delivery). It lists the merge-candidate qualification. It also preserves every original failed, adverse and incomplete verdict exactly as found. No verdict below is revised by a later pass.

Evidence roots on the owner PC:

- **Codex evidence:** `C:/Users/gdg34/.codex/visualizations/2026/12/10/01a260de-4ad3-7032-8da3-d99830506db5/`. Paths in the Codex tables are relative to this root.
- **Claude Code focused attempts:** `C:/Users/gdg34/ClaudeCode-Evidence/PR285-placement-root/`.
- **Claude Code final campaign adapter and preparations:** `C:/Users/gdg34/ClaudeCode-Evidence/PR285-final/`.
- **Supervisor campaigns:** `TestResults/qualification-supervisor/<campaign>/` in the PR worktree.

## Merge-candidate qualification

The supervised merge-candidate campaigns run at the head that contains this index. Adding their results here would change that head. So the campaign IDs, totals, results SHA-256 values and any failed attempts are recorded in two places instead:

- the PR #285 description's acceptance matrix;
- the independent-review evidence bundle at `C:/Users/gdg34/ClaudeCode-Evidence/PR285-final/`.

Each campaign keeps its own manifest under `TestResults/qualification-supervisor/<campaign>/`. A failed or incomplete campaign keeps its original verdict there and in the bundle.

## Claude Code focused attempts

| Attempt | Source | Result | Results SHA-256 |
| --- | --- | --- | --- |
| EditMode-C01 | `60026e89` placement-root reader | 11/11 passed | `8edce32ed576dadedeb176157c763431e87f4ad30f82de869fbc8f8276ff8b4d` |
| EditMode-C02 | `fbafe5c9` corridor-edge real save | 11/11 passed | `5577f1a592a13b72153f18c742c4a466c42ac148c7bc0a355398d23c1da5e768` |
| EditMode-C03 | `88e096f0` test corrections | 280/280 passed | `3fb824c5b203f2c26bc288be1f6fa0c2db74f6becceeb54c3aff58a8aebbac65` |
| EditMode-R01 | `fbafe5c9` unfiltered EditMode | **Adverse, preserved:** 3,157 total, 2,991 passed, 166 failed, exit 8 | See `EditMode-R01/STATUS.txt` |
| EditMode-C04 | `88e096f0` + inactivity tests | **Adverse, preserved:** 4 cases, 2 passed, 2 failed (test construction; see `EditMode-C04/STATUS.txt`) | `e5afedd5f588c7e283631204946766f5cac0755f24fa36e624ff71c403294ed9` |
| EditMode-C05 | `88e096f0` + corrected inactivity tests (committed as the inactivity-proof commit) | 4/4 passed, 1,019.1 s. The real-limit case filled 5,392 records (10,784 publications, 687,270 of 1,376,846 bytes), refused the next record twice without effect, and cold-reopened twice. | `0aef34ba06e7f2cb1e4e9bf801ea961141f23233e3d0c717b50841e2a3db5765` |

R01 ran outside the qualification harness. Of its failures, 164 came from harness gates: 124 `PhaseSevenA4ProductionScene`, 32 `PhaseSevenA2WindowsSpatialMigration`, 7 isolation-gated two-floor cases and 1 B3B1 product-name check. Those tests did not execute. The other two were real failures from before the takeover, corrected test-side in `88e096f0` and qualified by C03. R01 is the accepted baseline for unchanged code. Its verdict stays failed.

## Preserved Codex adverse verdicts

### Failed NUnit results

Each XML below recorded failures. The original verdict stands against its original input. Exported copies under `phase8-m4-native-replay/PR285-*` duplicate some of these and carry the same result.

| Result | Outcome | SHA-256 |
| --- | --- | --- |
| `phase8-m3-concurrent/EditMode-E02/results.xml` | 0/8 passed, 8 failed | `0a6d78091b33df0de1bc1ef94ea253610327a8d6ed332e0a2d5265abd04226db` |
| `phase8-m3-concurrent/EditMode-E05/results.xml` | 12/13 passed, 1 failed | `c293b68ad7bc8c74080cdb008bb819be12339d719c38c0ad8c3b715562fcb93b` |
| `phase8-m3-concurrent/EditMode-E06/results.xml` | 12/13 passed, 1 failed | `01334cbac1ca9bc3e16eccaa16d93557b5a7716bd30aa48a28e2630d0277b054` |
| `phase8-m3-concurrent/EditMode-E07/results.xml` | 0/1 passed, 1 failed | `5ca083e1016b87e2b7103615992ef7e4697f3af405c68366b9b387625675c443` |
| `phase8-m3-corrections/EditMode-E02/results.xml` | 18/20 passed, 2 failed | `fda30dcd940e3328df91084befafa5fc3503dac5261abb6d58eb4c958f013fcb` |
| `phase8-m3-corrections/EditMode-E03/results.xml` | 19/21 passed, 2 failed | `1f8ec08c6e97d975d9ecdbb986f61f83a2935b49dcf19a1c28afb80ca821adf1` |
| `phase8-m3-corrections/EditMode-E04/results.xml` | 19/21 passed, 2 failed | `899f08aa58c579f1a24e43269dbd078534a3e282ca3a0f3f54c5f7daa77e381f` |
| `phase8-m3-corrections/EditMode-E08/results.xml` | 36/37 passed, 1 failed | `e1ab7af05e9a1bbb40f08ee95aef19c817adb7c823a05c4a930122e801271168` |
| `phase8-m3-detached/focused-02.xml` | 0/2 passed, 2 failed | `91437f57244293862b9643dddf565e32de3aaedaed95836255fabe4a3a45be51` |
| `phase8-m3-detached/focused-03.xml` | 0/2 passed, 2 failed | `c3087c29666245a9565aa490ea7917fc12f362298da69996dc3bf5f98ba21253` |
| `phase8-m3-detached/focused-08.xml` | 6/7 passed, 1 failed | `e4fdbe7871c7794ba939f9d34c19421b28645ee8e638cb8275c57282b624c58c` |
| `phase8-m3-detached/focused-13.xml` | 5/6 passed, 1 failed | `08fb5fabd99b7461640bab28268f302a1fb12c500ce067d721b5de5ba95ecd50` |
| `phase8-m3-starter/EditMode-E03/results.xml` | 0/2 passed, 2 failed | `70b440fba3fb17655757e6022feb1d3af1c19f4095f63947c05945dc74238811` |
| `phase8-m3-starter/EditMode-E04/results.xml` | 0/2 passed, 2 failed | `72c5f55fbe58c1a26be9a74ddabac3f2ce2e7da191a12b653e45b5831ba942f2` |
| `phase8-m4-native-content/EditMode-E14/results.xml` | 9/10 passed, 1 failed | `29e0310414bad9883a4401879c1d21e7732dda47af61f05c8ae4a43f9676e9c7` |
| `phase8-m4-native-content/EditMode-E15/results.xml` | 0/1 passed, 1 failed | `dc184abfe915fe87f7965cb545cefa6272f6b03922b8a64d55c48e74d45e70a8` |
| `phase8-m4-native-edit-continuation/EditMode-E30/results.xml` | 2/3 passed, 1 failed | `6ef37ff6dd71d968593020d6eed1700083b46c123fda85177b08192cf60a2b2d` |
| `phase8-m4-native-occupied/EditMode-E21/results.xml` | 0/1 passed, 1 failed | `94ceb6cedaf3cb29bbd561325ea589a9bfe7c29fb9a7aec6e990a7405fcb084d` |
| `phase8-m4-native-occupied/EditMode-E22/results.xml` | 0/1 passed, 1 failed | `3f736d487abbfd880a3e7aa924f06fdeae2ca83475ee2eec6547a072655b4fa3` |
| `phase8-m4-native-occupied/EditMode-E25/results.xml` | 0/1 passed, 1 failed | `0a679404a3b36a50bc93fe126b7fef8c688d9b7fa1997c3958e15027f93f6f8f` |
| `phase8-m4-native-replay/E57-recovery-evidence/results.xml` | 1/2 passed, 1 failed | `e3d4be9d89466ab7f71102a8b593d29efecc96f987720bb009d20fa3c1f24bdd` |
| `phase8-m4-native-replay/EditMode-E37/results.xml` | 3/4 passed, 1 failed | `387eba1563bad6809c1eadac5d168dda8f59982f3ec37f15df8acef6641ccdf2` |
| `phase8-m4-native-replay/EditMode-E41/results.xml` | 2/3 passed, 1 failed | `2b7a6ca9ee5eedf53f5afc688c3be35f1257a0058010ea8bbe179e363a513e4c` |
| `phase8-m4-native-replay/EditMode-E43/results.xml` | 5/6 passed, 1 failed | `194b05ed6863290b8f47423c719250d08f44435083877da96838bb4d44d9f9e8` |
| `phase8-m4-native-replay/EditMode-E44/results.xml` | 4/5 passed, 1 failed | `405e748d03d26cc7534185d5a603bb41fc0fa80d6e8692895be788096f17207e` |
| `phase8-m4-native-replay/EditMode-E46/results.xml` | 4/5 passed, 1 failed | `21020e91fe64b4258f8248feefaa4001edaddc951eecb6efd181a60549773081` |
| `phase8-m4-native-replay/EditMode-E61/results.xml` | 0/1 passed, 1 failed | `4d71e9c5b142c25a0962eb876e4b4c984ae303eaaf2dd02258752fd4849bf3de` |
| `phase8-m4-native-replay/EditMode-E75/results.xml` | 0/2 passed, 2 failed | `fff9c4331053ffab39aed59be746cb5e714b80094bd55e788f726a7a243a653d` |
| `phase8-m4-native-replay/PlayMode-E53/results.xml` | 0/2 passed, 2 failed | `63796d5da5e948359ce34d284ab49ca389c192a029104cb7103db31f96fb9a9c` |
| `phase8-m4-native-replay/PlayMode-E54/results.xml` | 0/2 passed, 2 failed | `294f65663551475560ef11e83db840590f18a8577f75856af9412b76de4c7cb3` |
| `phase8-m4-native-replay/PlayMode-E56/results.xml` | 0/2 passed, 2 failed | `3856284a092fa74a764300d177e5fcb7ce64e579852f41de7e4de7d58f1727a6` |
| `phase8-m4-registry/EditMode-E02/results.xml` | 1/2 passed, 1 failed | `aa2512ca78dc8e99526b18a288bcb163bf6dd8cb62f239b9f459b2bb274dcf5b` |
| `phase8-protected-retreat/focused-02.xml` | 34/36 passed, 2 failed | `2a5fdf07ec1d404da2e3ff44cbaa5a1c7e482e09ce474558e083ef1269a0a0f4` |
| `phase8-protected-retreat/focused-03.xml` | 36/41 passed, 5 failed | `7c5af4abb7c847992c29bee86ed6d8a2a5ef11129865692ebe9e241c45f9b79a` |
| `phase8-protected-retreat/focused-05.xml` | 43/44 passed, 1 failed | `6f4dd39e61e25a37a83bf6c60616c55087a97891477368924435cba4d20dad1e` |
| `phase8-station/focused-02.xml` | 33/35 passed, 2 failed | `18e7af2470b20c9fd18935313214f66f10243bf35a886cd035dd15ad17d4ef08` |
| `phase8-station/focused-03.xml` | 32/35 passed, 3 failed | `d67110c2b8113259c82f8debf82ef6113357ccd5b6b15d3798ea552b3bcda4f3` |
| `phase8-station/focused-04.xml` | 35/36 passed, 1 failed | `12fb56ff41822c4c175e262d9cfaca74f3d3da0a6cbf164078b8b055cc9372c4` |
| `phase8-station/focused-05.xml` | 34/36 passed, 2 failed | `ac9cecf449e529d431861d59bbaf8f0e83cf1914ab3bf5f962bded85ca23eeb5` |

### Attempts with no NUnit result

| Attempt | Exit | Disposition as recorded |
| --- | --- | --- |
| `phase8-m3-concurrent/EditMode-E01`, `E03` | 6 | Stopped before XML. |
| `phase8-m3-corrections/EditMode-E01`, `E06` | 6 | Compiler stop before XML. |
| `phase8-m4-registry/EditMode-E01` | 6 | Stopped before XML. |
| `phase8-m4-native-content/EditMode-E18` | 6 | Stopped before XML. |
| `phase8-m4-native-occupied/EditMode-E26` | 14 | Timed out before XML. |
| `phase8-m4-native-replay/EditMode-E48`, `E51` | 6 | E51 is the recorded compiler stop. |
| `phase8-m3-detached` A01 | n/a | Compiler failure; required explicit existing serialization limits. |
| `phase8-protected-retreat` attempt 01 | n/a | Stopped on compiler errors before XML. Attempts 08 and 09 selected zero tests because of incorrect filters. |
| `phase8-station` attempt 01 | n/a | Ended before XML on a test syntax issue. |

### Other adverse, incomplete and diagnostic verdicts

| Item | Recorded verdict |
| --- | --- |
| Supervisor campaign `757523729fa74705a562651b95179f0a` (E57) | **INCOMPLETE.** An owner-approved exception restored only the archived settings bytes and released its reservation. See `phase8-m4-native-replay/E57-exceptional-recovery-receipt.json`. |
| Supervisor campaign `f84861c30c5e4760a059d0350272e4d7` (E68) | **FAILED,** supervised historical PlayMode 1/2. `f308e840` restored the entry point and E69 (`c6be0a4536824d5095fd358d7ab3df63`) passed separately. |
| E65 candidate-seal split | Functional pass with an **adverse performance** result: grant count rose from 986 to 1,529 with no demonstrated benefit. The experiment was not committed. |
| E61 | **Failed** 0/1. Its 32-unit grant did not pause within the fixture. |
| E75 | **Failed** 2/2 cases. The initial fixture clock ignored its fractional wall updates; corrected E76 passed separately. |
| `phase8-m3-detached` A08, A11, A13 | A08 6/7 preserved the genuine pending trap-hold refusal. A11 92/92 exercised stale bytes (`cb9bd27e`) because staging copied old bytes. A13 preserved the transfer-waiting refusal. |
| `phase8-m3-detached` P01 | NUnit 2/2, but the **preservation wrapper failed** on a PlayMode-only applicationIdentifier reorder. The settings were restored exactly. |
| Protected Retreat feasibility (`phase8-station`) | **Feasibility gate failed.** Fixed-resource continuation saturated at 4,096 retained nodes. There is no all-states or activation claim. |
| Observation folding counterexample | **Failed** its exact predecessor proof under the current contract. The record is `phase8-m4-native-replay/PR285-continuation-evidence/ROOT-TRANSITION-PROPOSAL.md`, SHA-256 `f66b74e85447bcf9353e72c06bfe9ac821a35e81c0cf7d820a493d391f02d2f1`. Folding is not adopted. |
| Windows graceful shutdown after AppQuit save | **Failed, unresolved.** The player can stay alive after a successful AppQuit save. See [functional qualification](phase7-production-analysis/functional-qualification.md). The graceful-shutdown gate is not passed. |

## Owner UAT applicability

**Not applicable to this PR.** The reasoning comes from its actual production impact:

- **No new reachable player-facing behavior.** Every new player-facing element is gated on a native continuation lease, which production cannot open. That includes all 18 new localization keys, fine placement previews and grids, fine room editing, fine replay and fine expedition status. The proof is `ProductionAuthorityCannotReachTheInactiveNativeSuccessor`, the static production-caller guard and the production-scene teardown assertion.
- **Shared code that production does reach was refactored without changing its schema-23 results.** That code covers:
  - active-mana credit extraction and death-mana summation;
  - the attack resolver, which applies a zero tactical penalty on the non-spatial path;
  - trap-damage mitigation extraction;
  - route projection over explicit state and corridors;
  - preview and grid clearing in the world view.

  Full EditMode and PlayMode and the Windows Development Player schema-23 open/reopen scenarios qualify that code at the merge candidate.
- **Save format unchanged for players.** Saves stay at schema 23. No player save is migrated or rewritten into a new format.

Under the test-stage matrix, UAT applies to player-facing capability changes. This PR changes none that a player can reach. Owner gameplay UAT of the fine-geometry experience belongs to the next dedicated PR, which owns the single production activation. No UAT handoff is prepared here.
