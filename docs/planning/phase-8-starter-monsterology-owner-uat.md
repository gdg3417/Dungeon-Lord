# Starter Monsterology targeted owner retest

This guide is for independent readiness review. Begin targeted gameplay retesting after independent approval. The original owner session and its seven observations remain recorded in the technical checkpoint.

## Launch

From the repository workspace, open `TestResults/phase8-3a2-owner-uat-followup/Launch Starter Monsterology UAT.cmd`. Select the numbered scenario to install its starting save in the isolated follow-up profile `Dungeon Lord B3B2 Smoke H1F4 20261027 phase8-owner-3a200013`. Select **C** after a normal close to continue that isolated session. Starting a numbered scenario archives the current isolated session. Close the game before changing scenarios.

## Targeted retests

| Menu item | Actions and expected observations |
| --- | --- |
| **1. Starter recruitment** | Enter **Edit**, select a room and open **Monsters**. Check that each card shows the name, selected shared level and price. Change the shared level, select Goblin or Skeleton, and choose a tile. The placement view shows price, wallet, reserve and any placement restriction. After saving the placement, inspect the individual for level, HP and combat stats. In Edit Mode, click **Advance** and wait for **Save Changes** to become available. Click **Save Changes** without moving the defender. Verify the level, identity, position and mana expense. Draft an additional advance and **Discard**, then check that the earlier published level remains. In Normal Mode, inspect the defender and click **Advance**. Check the destination level, cost and reserve in the confirmation. Cancel once, then confirm a new quote. Verify that the confirmed purchase applies immediately. |
| **4. Injury and reserve** | Inspect the two deployed Level 4 defenders and the HUD's 16-mana protected reserve. The seed has zero mana. Passive production can affect affordability on launch or while the game is open. Either Level 4→5 quote costs 5 mana and raises the reserve to 17, so the purchase needs 22 mana before payment. In **Edit**, select the starter room, open **Monsters → Owned**, and select the wounded Level 1 Goblin. It stays at 4/8 HP and awaiting revival in custody, so there is time to inspect it. To fund and make room for redeployment, retire one paid Level 4 defender and save, then place the owned Goblin in a free slot and save. Observe recovery on the vacant active floor toward 6 HP, the bar above the Goblin, and the HUD. When ready, advance the Goblin in Normal Mode. At 6/8 HP it advances to 7/9 HP for 2 mana. The Goblin's reserve remains 6. |
| **7. Save and reopen** | Enter **Edit**, drag a monster by its sprite to another valid tile in its room and save. The room stays in place. Check that the bar follows the same individual. Try dragging outside the room and releasing, then confirm the placement remains unchanged. Try a valid drag and **Discard** to confirm that the original published position returns. Purchase one contextual Normal Mode advance, close normally, then use **C**. Verify the committed position, level and condition, allowing ordinary recovery or passive generation over elapsed time. |

Use a mouse or a touch screen for item 7 if available. Check that ordinary tap selection still works and that dragging an unoccupied part of a room retains structure movement. Try at least one map inspection in portrait if convenient. The right-side landscape preference is recorded for future interface work.

## Prior passing scenarios

Items **2. Two Level 1 Goblins**, **3. One Level 5 Skeleton**, **5. Retirement and replacement**, and **6. Automatic expedition** preserve their previous fixtures and observations. Use items 5 and 6 for quick checks of health bars after replacement and combat if needed. A comparison of mana earned is qualitative. Other results may vary with the expedition and elapsed time.

The automated revival collision, capture and atomic failure fixtures exercise exact rejection paths. The injury retest is a playable recovery and affordability scenario. The ordinary seeded adventurer provides an opportunity to view withdrawal when it occurs.

## Qualified artifacts

- Tested and built source `a0e15bd0bbfc00464cf2fc2e275bb2d23e406e85`
- Windows campaign `9178b6241b51418a86c825b52c7302cd`
- Sealed manifest SHA-256 `69a728bd815f66182e34be1b2f1e39ddcebbbab779002712174bdc1d9b5eb5c1`
- Managed game assembly SHA-256 `9500e7cff6e760ba1dc672caa92b5bfd82f6178fbd90759d84b9d973fba24a6e`

| Scenario file stem | Starting save SHA-256 |
| --- | --- |
| `starter-recruitment` | `023b686366a152038aede5727490d67bc57e23325322a0080953d110be61ef63` |
| `investment-two-goblins` | `b999fecba112bf7a9ed6b286ea9430be0d38852fcfe3a2bda046940f80229440` |
| `investment-level-five-skeleton` | `8aab98719bdfe1e4730d932cb2800217a4f4a79053777fd55411bcf183b36961` |
| `injury-and-reserve` | `05f9293aaec5ba5b151e39174efc69e40f47b31a7071a0c28e960f3f8fb1fa23` |
| `retirement-and-replacement` | `fe77c4807251d24b73ab621b50298ea96f18e6a5ba0a9118bd5547a4251a6c9c` |
| `automatic-expedition` | `5329148db8e6ac1a8ba932c8e6cdb235df49fc0c22a40bcd38578e6473bb7deb` |
| `progress-and-reopen` | `1fc143377da3f778bef6d5047270df0450eb7577c2554bf72db266586037b5e6` |

## Owner disposition

The owner reported all four targeted follow-up retests passed. The revised recovery policy has its own [targeted retest guide](phase-8-starter-monsterology-recovery-uat.md).
