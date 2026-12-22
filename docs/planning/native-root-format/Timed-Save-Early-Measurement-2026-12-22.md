# Timed saves: early measurement with the real dungeon screen, 2026-12-22

The owner asked for this once the core worked, before the long test stage. **Every target was met on the reference PC.** It used the real timed-save code, the production settings and the production dungeon screen, at 1920 x 1080 in a Windows release player.

| | Early | Typical, two floors | Full, storage at the cap |
| --- | --- | --- | --- |
| Frame rate, target 30 FPS | 30.0 | 30.0 | 30.0 |
| **Longest frame in 120 s** (one frame is 33 ms) | **36.1 ms** | **36.8 ms** | **36.1 ms** |
| Frames over 40 ms | 0 | 0 | 0 |
| Longest pause of all threads (memory clean-up) | 3.0 ms | 5.8 ms | 4.9 ms |
| Longest frame with the frame rate not limited, 30 s | 7.0 ms | 9.7 ms | 11.4 ms |
| **Simulation and saving, share of real time** (target) | **7%** (25%) | **11%** (25%) | **25%** (50%) |

**Player actions, request to confirmation, in ms (median / longest)**

| Asked for | Early | Typical | Full |
| --- | --- | --- | --- |
| With no save running | 124 / 156 | 196 / 220 | 358 / 514 |
| Just after a save started (the save is cancelled) | 141 / 181 | 230 / 250 | 393 / 417 |
| While a save was writing its files | 132 / 172 | 200 / 420 | 377 / 425 |

Without cancelling a save that has only started, the independent check calculated up to 410 ms (typical) and 840 ms (full). An action now takes about as long as one save, whenever it is asked for.

- The dungeon kept up with real time: 120.0 s were played in 120.0 s. All three saves opened again afterwards.
- **Without the running dungeon** the same screen had one or two frames of 42 to 50 ms in 15 s just after the change of scene, so those are not from saving.

**Limits**
- One PC (i7-12700KF, RTX 3070 Ti), Mono backend. Phones and IL2CPP were not measured.
- The rest of the game around the screen was idle, and nobody was editing. The game was tested in a window, floor selection changed every 20 s, and nothing else was clicked.
- The player action was a stand-in that changes nothing, so that it could always be asked for. It goes through the same copy, save and confirmation as a real one. A real action adds its own rule check.
- An action was asked for about every 3 s after the last one finished, so there were fewer automatic saves than in normal play.
- The share of real time comes from a separate run of 60 s with two timers added.
- The connection between the screen and the running dungeon was a throwaway harness. The real connection is part of activation PR 2 and is measured again there.
