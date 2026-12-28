# Every action and every automatic event, old against new

Date: 2026-12-25. Written in step 11 of activation PR 2. The rows have the numbers of section 1 of the plan. "Test" names an automatic test that plays or checks the row in the new system. Where the rules of the current game are used directly, the tests of those rules count for both systems.

**Result:** every row works in the new system, except three. The detailed replay (P25) and the other old developer buttons (P28) are left out on purpose. The 30-second undo of the developer screen (P20, L23) is missing by mistake and waits for the owner's decision. Differences in fights and visits have their own list with numbers L1 to L25: [Fight-And-Visit-Comparison-2026-12-23.md](Fight-And-Visit-Comparison-2026-12-23.md).

## What a player can do

| Row | Action | New system | Test |
| --- | --- | --- | --- |
| P1 | New dungeon, open, continue | Yes | `NewDungeonIsBuiltFilledVisitedLeftAndReopened`, `H1FinePreviewCreatesPlaysClosesAndReopensItsOwnSave` |
| P2 | First room | Yes | `H1FineTheRunningDungeonStartsFromANewSaveAndBuildsItsFirstRoom` |
| P3 | Map, zoom, floors, inspect, text size | Yes. The screens are the ones of the current game | `NewDungeonIsBuiltFilledVisitedLeftAndReopened`. 101 older screen tests still need a native dungeon behind the screen ([Test-Migration-Table.md](Test-Migration-Table.md)) |
| P4 | Buy and place contents | Yes | `TwoMonstersAndTwoLootNodesGoIntoOneDraft`, `EveryKindOfTrapCanBePlaced`, `SecondMonsterAndLootNodeAreAddedInALaterEdit` |
| P5, P5a | Move, store, place again, also to another floor | Yes | `H1FineOneDraftMovesItemsBetweenFloorsAndChangesBoth`, `MonsterIsDraggedToItsNewPlace` |
| P6 | Replace with a refund | Yes | `H1FineLevelsAndRefundsFollowTheCurrentRules` |
| P7, P8, P19 | Several changes in one draft, undo steps, kept after a restart | Yes | `DraftIsUndoneKeptAcrossALeaveAndDiscarded`, `H1FinePreviewDraftHoldsSeveralChangesThroughUndoAndACrash`, `H1FineOneActionIsOneStepBack` |
| P9 to P12 | Buy with levels, upgrade, retire monsters and traps | Yes | `MonsterIsBoughtWithLevelsUpgradedAndRetired`, `H1FineLevelsAndRefundsFollowTheCurrentRules`, `H1FineAMonsterThatAPartyMayStillMeetIsNotRaised` |
| P13, P30 | Research, and the first goal | Yes | `ResearchIsStartedContinuedAndClaimed`, `H1FineResearchThatIsRefusedChangesNothing` |
| P14, P21 | Second floor: build, lay out, open, close | Yes | `SecondFloorIsBuiltLaidOutOpenedAndFilled`, `SecondFloorIsPlannedClosedAndOpenedAgain`, `H1FineTheSecondFloorClosesAndOpensAgain` |
| P15 to P18a | Rooms, hallways, side branches | Yes | `RoomsAreBuiltMovedAndRemovedOnTheScreens`, `RoomsAreAddedAutomaticallyWithOneFinger`, `SideBranchIsDrawnFilledAndTakenAway`, `H1FineRoomsAreAddedMovedTurnedAndRemovedAtTodaysPrices` |
| P20 | Undo the last saved room move or room exchange within 30 seconds, developer screen only (D4) | **No, left out by the owner's decision 16 (2026-12-26).** Found in step 11 (L23). It was reported as working since step 9, and that was wrong. The code exists only in the old save service, and the older developer screen shows no buttons on a native save | None |
| P22 | All of this while adventurers are inside | Yes | `H1FineBuildingAtRandomWhileAdventurersAreInside`, `H1FineAPartyKeepsItsFloorWhileRoomsAreRebuilt` |
| P23 | Prices, refunds and the amount held back | Yes | `TooLittleManaIsShownBeforePlacingAndWhenRefused`, `H1FineSeveralQuotesAreSummed` |
| P24 | Reports and analysis | Yes. The line for each trap came back in step 11 (L18) | `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame`, `H1FineTheResultTellsWhyAUsedTrapDidNothing` |
| P25 | Detailed replay | **No, approved by the owner on 2026-12-22** | None |
| P26 | Pause, resume, leave the window, quit | Yes | `TimeAwayIsReportedOnceAfterAPauseAndAfterAStart`, `H1FineClockChangesAndDroppedTimeNeitherBlockNorEarnAndPauseAndQuitSave` |
| P27 | Delete the save and start again | Yes, as "New dungeon" with a question first | `NewDungeonReplacesTheOldOneAfterAQuestion` |
| P28 | Other developer buttons | Hidden on a native save. Listed in the test table | `OlderScreenInformsAboutANewDungeonAndChangesNothing` |
| P29 | Information on the older screen | Yes | `OlderScreenInformsAboutANewDungeonAndChangesNothing` |

## What happens by itself

| Row | Event | New system | Test |
| --- | --- | --- | --- |
| E1 | Passive mana | Same rule, also by Heat tier | `H1FineNativeDungeonWithoutARoomSavesCreditsEveryTickOnceAndBuildsItsFirstRoom`, `H1FineEachHeatTierChangesManaAndVisitorsAsInTheCurrentGame` |
| E2 | Research time | Same rule | `ResearchIsStartedContinuedAndClaimed` |
| E3 | Recovery of monsters and traps | Same rule, same prices | Long comparison of step 11 |
| E4 to E6 | Time away: mana, research, recovery | Same rules | `H1FineTimeAwayIsCreditedExactlyOnce`, `H1FineAnAbsenceHealsRepairsAndContinuesResearch`, `H1FineResearchDuringAnAbsenceFollowsTheCurrentRule` |
| E7 | Visits | Yes, with the listed differences. Visitors who stayed away come back by themselves since step 11 (L24) | Long comparison of step 11 |
| E8 | Mana, loot, Heat and reports after a visit | Same rules for the same visit | `H1FineTheSameVisitGivesTheSameHeatAndResultsAsInTheCurrentGame` |
| E9 | Automatic saving | Every 5 seconds | `H1FineTimedSavesEveryTwoFiveOrTenSecondsGiveTheSameDungeon` |
| E10 | "While you were away" | Yes | `TimeAwayIsReportedOnceAfterAPauseAndAfterAStart` |
| E11 | Small values that the screens write | They never reach the save | `ValuesWrittenByTheMainThreadAreNeverSaved` |
