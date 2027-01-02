# Step 2 of milestone 4: floors 3 to 5, the design

Written on 2027-01-02. **Approved by the owner on the same day, with Z1 to Z3 as recommended and five additions.** The additions are part of this text and listed in section 14. Part 0 is done. **The save format passed its check with five corrections (Review 10), and the owner said yes to building it on the same day.** The corrections are listed in section 15. It follows the [plan](milestone-4-architecture-plan-2026-12-31.md#step-2-floors-3-to-5) and the [decisions of 2026-12-31](decisions/gameplay-decision-log.md#2026-12-31-milestone-4-architecture-and-five-floor-progression).

Z1 to Z3 in section 4 were the open values. Everything else follows from approved texts or is technical.

## 1. What the player gets

- **Floors 3, 4 and 5**, each with a research permit and a price, and **Core 4, 5 and 6**.
- **Up to five parties at once**, at most one on each floor.
- **More freedom to build.** A party keeps its own version only of the floor it is on or has set out for. Changes on every other floor count for it too, also changed monsters. You can still build on its floor as well, as today.
- **A shorter pause** after building. The goal is half a second, also with five full floors.

A new dungeon is needed again. The older one is kept, as always.

## 2. The order of work

Each part is finished and tested before the next one starts.

| Part | What | The player sees |
| --- | --- | --- |
| 0 | What is left over from step 1 | Nothing |
| 1 | The new save format, still with two floors and unchanged play | Nothing, apart from a shorter pause |
| 2 | The new rule for changes | More freedom to build on two floors |
| 3 | Floor 3, then floors 4 and 5 | Previews 2a and 2b |

**Part 0:**
- `RunSimulationService.Branches.cs`, line 27, uses the dungeon's own Core level.
- New tests: visits, refunds and time away at a full store of Core 2 and of Core 3.
- A real dungeon of today's save format is kept as test data, before the format changes.
- New test: a member falls before the next floor, and the party decides with the average of the others.

**An independent reviewer checks the save format before it is built** (the packet for it is written after this design is approved), and the whole of pull request B before the merge.

## 3. Approved values

They stay as starting values (DL-GAME-031, A5). They go into data files. Floor 2 already works this way.

| Floor | Size in tiles | Space | Permit | Price of the floor |
| --- | --- | ---: | --- | ---: |
| 3 | 16 x 16 | 115 | 350 mana, 45 minutes | 800 |
| 4 | 18 x 18 | 150 | 650 mana, 90 minutes | 1,400 |
| 5 | 22 x 22 | 210 | 1,100 mana, 180 minutes | 2,300 |

| Core | Research | Needs | Mana that fits | Mana per minute |
| --- | --- | --- | ---: | ---: |
| 4 | 450 mana, 60 minutes | Floor 3 built | 3,200 | 8 |
| 5 | 800 mana, 120 minutes | Floor 4 built | 4,500 | 10 |
| 6 | 1,200 mana, 180 minutes | Floor 5 built | 6,000 | 12 |

- A permit needs the permit before it, and the floor before it built and open.
- Before buying, the player sees the price and the conditions. The exact size shows only afterwards.
- Each open floor earns 1 mana per minute and allows one side branch.
- **Core 4 belongs to this step,** because floor 5 costs more than Core 3 can hold. Core 5 and 6 come with it.
- **Goals of the parties** stay as they are: 20 percent the first floor, 50 percent a deeper one, 30 percent the deepest. With five floors, the 50 percent are shared equally by floors 2 to 5.
- **Closing floors** is settled in [Decisions 105 and 106 of Phase 7](phase-7a0-graphical-dungeon-editor-design-lock.md#decision-105---deactivation-confirmation-threshold). Closing the deepest floor happens at once. Closing a higher one also closes all floors below it and asks first. "Open all" appears when several floors can be opened.
- **Up to five parties** follows from "one party per floor" in the [Living Dungeon lock](decisions/living-dungeon-owner-design-lock.md). Today the data allows two.

The permits of floors 3 to 5 have no entry in the research data yet. They get new, fixed names there. `ac_200` stays unused.

## 4. Open values, decided on 2027-01-02

No approved text covered these three. The owner decided all of them as recommended.

| | Question | Recommendation | The other way |
| --- | --- | --- | --- |
| Z1 | A new floor opens while a party is already inside. May this party go down to it? | **No.** It counts from the next party on. The party inside heard nothing about this floor when it chose its depth. **This also counts for a floor that was built but closed when the party came in** | Yes, and the floor counts as unknown to it |
| Z2 | How much may one dungeon hold, stored things included? Today 165 parts. Floors, rooms, hallways and their contents all count | **640.** Five completely full floors need up to 455. The other 185 are for stored things, and for columns and rocks in step 3 | Fewer make a smaller save. Below about 500, step 3 gets too little room |
| Z3 | How do the previews start? | **Shortly before the new part.** 2a: floors 1 and 2 are furnished and open, Core 3 is done. You research, buy, build and open floor 3. 2b: the same with floors 1 to 4 and Core 4, so that only floor 5 is missing. The test buttons stay | From an empty dungeon, as in preview 1. That takes much longer |

**About Z2:** the limit never stops the player from storing something, because a stored thing counted before as well. It only stops buying and building. Then the player uses something from storage or sells something.

## 5. When a floor is fixed for a party

Decided on 2026-12-31: a floor is fixed for a party from the moment the party **sets out** for it. This section says what that means exactly.

**Setting out** is the start of the crossing of one second that leads to the next floor. Coming into the dungeon is setting out for floor 1.

**You can always build on every floor, also where a party is, as today.** What is fixed is only the party's own version of its floor: it goes on in the floor as it was when it set out. The next party meets the new floor. What is refused today because of the moving bodies stays refused, for example closing a way in which somebody stands.

| The party | A change of its own floor | A change of the next floor |
| --- | --- | --- |
| Is still exploring | Does not count for it | Counts for it |
| Waits, because the next floor is occupied | Does not count for it | **Counts for it.** Waiting is not setting out |
| Is crossing | Does not count for it, it has left | Does not count for it |

**While a party waits:**
- **The floor is changed:** the party meets it as it is when the crossing starts, also with new monsters and levels.
- **The floor is closed:** the party leaves the dungeon normally, with its loot.
- **The floor is closed and opened again** before it becomes free: the party goes down as planned.
- **There is no room at its entrance:** the party goes home, as today.
- It does not decide again. What it heard when it came in still counts.

**Which floors a party may reach** is fixed when it comes in: the floors that are open at that moment (Z1). It never goes to a floor that was closed then, even if that floor opens while it is inside. If such a floor lies between two open ones, this cannot happen, because floors are open only from the top down without a gap.

**Parties cannot block each other forever.** They only go down. The deepest party never waits, and every visit ends. So each floor becomes free in turn.

**What stays fixed from the entry on:** the members and their levels, the goal, what the party heard, the captured mana, and the rules of the game.

**What decides a full success (F2 and F3 of Review 10):** the party also remembers the rooms of the floors that were open when it came in. When it sets out for a floor, the facts of that floor replace those from the entry. So a party that clears a rebuilt floor completely still has a full success.

**The result of a visit** tells each floor as the party met it, even if it looks different now. Finished floors therefore keep their facts, but no longer their whole plan.

**Raising a monster or changing its class** is the only thing that is refused there: on a floor where a party is, and on a floor to which a party is crossing. The message "A party is on this floor or on its way to it" stays correct. Form changes follow the same rule, as today.

**Can a monster stay busy forever?** On paper a party on another floor no longer blocks it. But when parties queue up, the next one sets out at the moment the floor becomes free. Then there may be no moment left for a change. I cannot rule this out on paper. Part 3 tests it with five floors and many visitors. If it happens, the proposal "Change when free" comes before pull request B is finished, as decided.

## 6. The new save format

**Split by floor.** Every floor has its own part with its rooms, hallways, contents, monsters and traps. Stored things have a part of their own, because they stand on no floor. A thing belongs to the part where it is now, even if its name comes from another floor.

**Every fact of a visit once.** Today a result names every room and thing up to five times. The new one names each thing once and refers to it. The screens show the same as before.

**A party** saves what stays fixed from its entry, its current floor in full, and for finished floors only the facts for the result and the reports. Today each party keeps a copy of the whole dungeon.

**What leaves the save:** the old, empty list of floor knowledge.

**Room for later steps:**

| Step | What needs room |
| --- | --- |
| 3 | Columns and rocks as owned things with place, direction and price paid. The Intermediate Chamber and the Flooded Basic Room |
| 4 | For each floor: visits, deaths, retreats, loot carried out, and why parties went on or left |

**What visitors tell** (`MaximumThings`) can hold 154 things today. Five full floors have 288, so it grows to 320. It counts in the size of the save.

**Counted again for the approved sizes** (the same counting as in the test that derives the limits):

| At most | Floor 1 | 2 | 3 | 4 | 5 | Together | Limit today | New limit |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Things: monsters, traps, loot | 26 | 36 | 54 | 71 | 101 | 288 | | |
| Parts: things, rooms, hallways, floors | 45 | 59 | 85 | 110 | 156 | 455 | 165 | 640 (Z2) |
| Hallway tiles | 20 | 25 | 36 | 48 | 65 | 194 | 64 | 256 |

The Intermediate Chamber does not raise these numbers.

**Lists with more than 256 entries: yes, as the decision of 2026-12-21 asks me to say.** All things together can be 288, so a list of the whole dungeon would be too long. Split by floor, the longest list on a floor has 101 things. Only the stored things can pass 256: up to 629 in a dungeon with a single room. This list gets a limit of its own.

**The fullest save** needs at most 5,104,454 bytes. In it five parties each keep their own full floor, while the player has put everything into storage. The limit is 7,798,784 bytes, 1.52 times as much. The owner decided that one and a half times is enough for the whole save. Every single record keeps at least twice. If the whole save falls below one and a half times while building, I stop and report. A test calculates these numbers, and all limits stand in the [packet of Review 10](native-root-format/Review-10-Packet-2027-01-02.md#4-the-limits).

**The new limits count only for the dungeon that the player plays.** The older way of playing keeps its own.

**Damaged saves** are refused as today, with a fixed reason for each: a thing on two floors or on none, a part that belongs to another floor, a party that stands on a floor that does not exist, a wrong number of floors. Versions that parties keep are checked in the same way.

## 7. The pause after building

Today it is usually 0.5 seconds and at most 0.9, with two floors (2026-12-27). With five floors it would become longer without changes.

1. **Measure first** which part of the work takes how long.
2. **Build and write only the floors that changed.** Unchanged parts keep their bytes.
3. **Do not read old visits again.** They never change after they are saved.
4. **Do not check the same thing twice** within one save.

Before a save counts, it is still read back and compared. Only parts that were already proved and whose freshly written bytes are still the same are left out (F4 of Review 10). Opening the game still checks everything. The dungeon does not run on during the check.

**Measured** with five full floors on the reference PC: the ten approved limits, and half a second for the pause.

- **Memory is measured first,** as soon as a test can build five full floors. It does not wait for the end of the step.
- **If any of the ten limits or the half second is missed,** the owner hears it before pull request B is finished, with the possible number.

## 8. The places of entrance and exit

The lower left corner of each, in tiles:

| Floor | Entrance | Exit | Fewest rooms for the way | Cheapest way | Space it uses |
| --- | --- | --- | ---: | ---: | --- |
| 3 | (1, 0) | (13, 14) | 2 | 240 mana | 48 of 115 |
| 4 | (1, 0) | (15, 16) | 2 | 260 mana | 52 of 150 |
| 5 | (1, 0) | (19, 20) | 3 | 365 mana | 68 of 210 |

These are the proposed places of A5. I searched with today's rooms and straight hallways of 1 to 6 tiles, and simplified where the doors are. So the game itself has to confirm it: tests build each floor with the fewest rooms, and as full as possible.

**One consequence:** on floor 2 one room is enough for the first way, and the first building step allows only one. Floors 3 to 5 need two or three. So their first way is built with the normal building draft, which already allows several rooms. Starting an empty floor with several rooms already works on floor 2 (`H1FineTheSecondFloorStartsWithSeveralRooms`).

## 9. Previews

- **2a,** after floor 3 works: the three floors, the new rule for changes, and parties that wait for each other.
- **2b,** after floors 4 and 5 work: all five floors with up to five parties.

Both start as in Z3. The screen shows all five floors, and for each one whether it is locked, for sale, closed, open or occupied.

## 10. Tests

- **Format with two floors:** the same visits, results, mana and reports as before the change, for the same dungeon. Save and reopen at every stage of a visit. Every kind of damage is refused. Forced ends while saving.
- **Limits:** derived again for five floors, and compared with the fullest dungeon that can really be built.
- **Rule for changes:** every row of section 5, each time also with saving and reopening in between. Also a monster that is changed, moved or sold while a party waits for its floor.
- **Five floors:** buying, building, opening and closing in every order. Five parties at once. A long play in which nobody waits forever.
- **Reach:** how many parties of different levels reach each of the five floors. It looks for a floor that nobody can reach and tunes nothing.
- **Busy monsters:** the longest wait for a change on each floor.
- **Floors that open later:** a party never goes to a floor that was new or closed when it came in, also after saving and reopening.
- **The kept dungeon of today's format** is refused as an older one, kept whole, and a new dungeon starts.
- **Core 4 to 6:** visits, refunds and time away at a full store.
- **Speed and memory** with five full floors, on a free PC.

## 11. Dead ends

**None found on paper.**

- Every price fits into the Core that the player can have by then. Floor 3 (800) and floor 4 (1,400) fit into Core 3 (2,200). Floor 5 (2,300) needs Core 4 (3,200), and Core 4 needs only floor 3.
- Each Core needs a floor that can be bought without it. So nothing waits for itself.
- Each floor can be connected with much less space than it has.
- A full dungeon can still store, sell and use what it has.

## 12. Texts that differ, and which one counts

| Text | Counts now |
| --- | --- |
| Decisions 57 and 63 of Phase 7, the glossary of invariants, the Living Dungeon lock: a party keeps the dungeon as it was at its entry | A floor is fixed when the party sets out for it (2026-12-31) |
| Decision 105 of Phase 7: visits that have started are not touched by closing a floor | A party finishes the floor it is on or has set out for, and then leaves. The message before closing says so |
| Renovation design of 2026-12-23: a party still goes down to a closed floor | It leaves normally, unless it has already set out |
| The estimates of 2026-12-21 for five floors: 363 parts, and smaller lists | The numbers in section 6 |

## 13. Not in this step

Balance, new room kinds, columns, rocks and water (step 3), families and reports for each floor (step 4), and the question whether side branches use the reports (design of step 4).

## 14. What the owner decided on 2027-01-02

The design and Z1 to Z3, as recommended, with five additions:

1. The list of what visitors tell (`MaximumThings`, 154) grows to at least 288 and counts in the size of the save (section 6).
2. Building on the floor where a party is stays possible, as today. The party keeps its own version of that floor. Only raising a monster or changing its class is refused there (section 5).
3. Memory is measured as soon as a test can build five full floors. If any of the ten limits is missed, the owner hears it before pull request B is finished (section 7).
4. Z1 also counts for a floor that was built but closed when the party came in (sections 4 and 5).
5. A real dungeon of today's save format is kept as test data before the format changes (section 2).

## 15. The corrections of Review 10, 2027-01-02

The [packet](native-root-format/Review-10-Packet-2027-01-02.md#10-the-answer-of-the-review-2027-01-02) has the exact text. In short:

| | What | Part |
| --- | --- | --- |
| F1 | Versions that parties keep count on their own in the size of the save. The limit stays, and one and a half times the largest case is enough for the whole save. A test empties all floors while every party keeps its full version | 1, with five floors in 3 |
| F2 | A party also keeps the rooms of the open floors with their things in order, whether there was a heat crisis, and the fingerprints of finished floors | 1 |
| F3 | When a party sets out for a floor, the facts of that floor replace those from the entry. With a test | 2 |
| F4 | A part is unchanged only if its freshly written bytes are the same. In all tests the complete check of today also runs | 1 |
| F5 | The check for parties on floors looks at where they stand, not at the versions that they keep. Versions are checked for things that are there twice or missing | 1 |
