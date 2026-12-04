# Starter Monsterology owner UAT

This guide is for independent readiness review. Begin gameplay testing after independent approval.

## Launch and continue

Open `TestResults/phase8-3a2-owner-uat-review/Launch Starter Monsterology UAT.cmd` from the repository workspace. The launcher verifies the corrected Windows Development player, receipts, and starting saves. Select a numbered scenario to start from its prepared save or choose **C** to continue the current isolated session. Close the game normally before starting another scenario. Selecting a numbered scenario archives the current isolated session and installs the selected starting save.

The corrected kit uses the isolated profile `Dungeon Lord B3B2 Smoke H1F4 20261027 phase8-owner-3a200011`. Build and save hashes are recorded in the sealed manifest and the technical checkpoint.

- Windows x64 Development player source `fa7a1413739525acdbb674d1936f3c1255947753`
- Sealed manifest SHA-256 `1224b66d59254d243551b42b4e3f2ac432de29654203fcc42f5a2504efbd7bb0`
- Managed game assembly SHA-256 `7d1f3da573765538e9b4559ba0cdfe2a1c8275a2ba31082f1fb97c78364eab0d`

## Scenarios

| Menu item | Actions and expected observations |
| --- | --- |
| **1. Starter recruitment** | Enter Edit, choose **Monsters**, and inspect the recruitment level and price before placing a Goblin or Skeleton. A Level 5 Goblin costs 34 mana and has 11 maximum HP. Use Save Changes, then inspect the committed defender. Recruit a lower-level defender and save an advancement by itself. Check the updated condition, stats, reserve, and advancement price. |
| **2. Two Level 1 Goblins** | Observe an automatic expedition on the prepared layout, then inspect the outcome and both defenders. The two Goblins cost 40 mana in total. |
| **3. One Level 5 Skeleton** | Observe an automatic expedition on the comparable layout. The Skeleton cost 39 mana. Compare outcomes, injuries, usable mana, and the choices each investment leaves you. |
| **4. Injury and reserve** | Inspect the Level 1 Goblin and the mana reserve. Recovery can begin when the game opens and stops at its 6 HP readiness threshold. Check the usable mana and advance when the quote permits. Inspect the resulting HP and reserve. |
| **5. Retirement and replacement** | Inspect the paid Level 5 Goblin and its 31.2 mana retirement quote. Move it, or return it to custody and redeploy it, and check retained level, condition, and refund basis. Draft a replacement and use Discard. Repeat and use Save Changes. Check the replacement and net wallet change. |
| **6. Automatic expedition** | Watch the Level 4 Skeleton and cache layout admit an ordinary seeded Level 1 party. Follow the route and inspect the outcome, combat feedback, and defender condition. If the party withdraws, observe the walk back to the current floor entrance. |
| **7. Save and reopen** | Inspect the Level 2 Goblin and Level 3 Skeleton. Advance or move one, use Save Changes, and close normally. Relaunch with **C**. Compare the committed placement, level, condition, and refund basis. Elapsed-time production may change the wallet. |

## Observation limits

The injury scenario demonstrates ordinary recovery and reserve decisions. The exact Goblin and Skeleton revival rounding collisions and same-draft refund cases have deterministic automated fixtures. The automatic expedition uses an ordinary starter admission. A guaranteed withdrawal outcome is outside this scenario, and the return route and trap interruption are exercised in dedicated qualification fixtures.

Record the scenario and action sequence if anything is unclear. Focus on discoverability, price and reserve explanations, combat feedback, and the strategic differences you can observe during play.

## Starting save identities

| Scenario file stem | SHA-256 |
| --- | --- |
| `starter-recruitment` | `023b686366a152038aede5727490d67bc57e23325322a0080953d110be61ef63` |
| `investment-two-goblins` | `b999fecba112bf7a9ed6b286ea9430be0d38852fcfe3a2bda046940f80229440` |
| `investment-level-five-skeleton` | `8aab98719bdfe1e4730d932cb2800217a4f4a79053777fd55411bcf183b36961` |
| `injury-and-reserve` | `16b928d31a75b64440beaaea97f5ba655cee8d6f43ccdb5eee7d4dcabe4df023` |
| `retirement-and-replacement` | `fe77c4807251d24b73ab621b50298ea96f18e6a5ba0a9118bd5547a4251a6c9c` |
| `automatic-expedition` | `5329148db8e6ac1a8ba932c8e6cdb235df49fc0c22a40bcd38578e6473bb7deb` |
| `progress-and-reopen` | `1fc143377da3f778bef6d5047270df0450eb7577c2554bf72db266586037b5e6` |
