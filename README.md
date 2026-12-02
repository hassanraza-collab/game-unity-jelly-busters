# Jelly Busters clone (Unity 6000.3.25f1, URP 2D, non-commercial)

Reference game: *Jelly Busters* by Moon Active. Assets come from the exported project in `../ExportedProject`
(non-commercial use permitted by the owner). Mechanics are documented in `../Catalogue/REFERENCE.md`.

## How the game works (implemented)
- Pixel picture in the middle, conveyor loop around it, 5-slot holder, queue columns, 4 boosters.
- Tap the front jelly of a column: it rides the belt (max 5 at once) and fires inward along rows/columns, removing the
  first cell in its line of fire only if the colour matches (1 ammo per cell).
- Jellies with ammo left return to the holder; holder full = "Out of Space" (fail).
- Linked pairs ("Jelly Buddies") move together; a spent partner keeps its slot until the whole group is finished.
- Boosters: Propeller (jelly shoots its colour anywhere), Claw (take any jelly from the queue), Merger (merge same-colour jellies in the holder, ammo added, spent ones cleaned up, linked groups broken - target choice inferred), +1 holder slot.
- Levels are generated from pictures (`Assets/Resources/Pictures`) and verified solvable by a depth-first solver.

## Code map (`Assets/Scripts`)
| File | Role |
|---|---|
| `BoardGrid.cs` | grid + line-of-fire rule + lap simulation (shared by game, generator, solver) |
| `LevelGenerator.cs` | picture -> palette grid -> jelly queue; DFS solver (`Solve`, `PlanNext`) |
| `JellyGame.cs` | the game: rendering, belt, input, boosters, popups, auto-player; builds everything from code |
| `BeltPath.cs` | rounded-rectangle conveyor path |
| `Palette.cs`, `LevelData.cs` | colours, level model |

## Working in batch mode (no Editor needed)
Run from the project folder; the Editor must NOT have the project open.
```powershell
# one-off: import settings + bake the 14 jelly colours
unity run . --editor-version 6000.3.25f1 -- -executeMethod JellyTools.BatchSetup -logFile Logs/setup.log
# verify levels 1-40 are solvable
unity run . --editor-version 6000.3.25f1 -- -executeMethod JellyTools.BatchVerifyLevels -logFile Logs/verify.log
# scripted tap test (queue, propeller, claw, +1, win popup)
unity run . --editor-version 6000.3.25f1 -- -executeMethod JellyTools.BatchTapTest -logFile Logs/tap.log
# headless playtest with screenshots: JELLY_LEVEL, JELLY_SECONDS, JELLY_SHOTS=10,40, JELLY_OUT=<folder>
unity run . --editor-version 6000.3.25f1 -- -executeMethod JellyTools.BatchPlaytest -logFile Logs/play.log
```
`JellyGame.Tick(dt)` steps the game without Play mode, so playtests and renders run in batch mode.

## Lives, lobby, fail flow
- Lives: max 5, +1 every 30 min (real time, `Lives.cs`; values from the original DefaultGameConfig). Refill costs 100 coins.
- Fail flow (matches what was seen in the original): "Out of Space!" (Play On 800 coins, +1 holder slot - effect inferred) -> close ->
  "Are You Sure? You will lose a life!" -> close -> life lost -> level card (Restart / close to lobby).
- Pause: Resume or Quit (quitting costs a life - inferred). Win: Claim 30 coins and the next level starts.
- Lobby: lives + timer, coins, Play, booster stock. The title is drawn from letters (the original logo is not in the dump).
- Hidden "?" jellies appear from level 9 and reveal when they reach the front of their column (inferred).
- Tests: `BatchLobbyTest`, `BatchHiddenTest`, `BatchTapTest`, `BatchMergerTest`, `BatchHintTest`, `BatchBlockerTest` (see `Assets/Editor/JellyTools.cs`).

## Android (phone / BlueStacks)
`unity run . --editor-version 6000.3.25f1 -- -executeMethod JellyTools.BuildAndroid` builds a debug APK (IL2CPP, ARM64, portrait, API 24+) to `Builds/JellyBustersClone.apk`
(package `com.noncommercial.jellybustersclone`; `Builds/` is git-ignored). Unity 6.3 no longer builds x86-64 Android, so the APK is ARM64 only; BlueStacks 5 (Android 9) runs it
through its ARM translation. The sprite shader is a real asset (`Resources/SpriteUnlit.mat`) so player builds include it.
Install: `adb connect 127.0.0.1:5555`, then `adb -s 127.0.0.1:5555 install -r Builds/JellyBustersClone.apk` (adb is in the Unity Android SDK `platform-tools`).

## VFX / audio
Lightweight particles (no ParticleSystem, so they also run in batch tests): cell bursts, confetti on win, brick-chunk burst + camera shake when a wall breaks,
melt bursts for ice/cones, sparkle when a jelly vanishes; pop sound pitch varies. Music + sfx from the original (tap, pop, shoot, claw, merger,
win/fail, coin, chest, streak burst/reset). Particle cap 400. Test: `BatchVfxTest`.

## Meta: Bubble Streak and Level Chest (design choices on the original's skeleton)
- **Bubble Streak** (from level 27, which the original's level card confirms): consecutive wins build a streak worth +10 coins per step (capped at 5 steps);
  losing a life (failed or quit level) resets it. The original's code has `GenericBubbleStreakConfig.UnlockLevel`, a streak counter and a streak
  panel on the fail screen; the reward values are remote data we do not have.
- **Level Chest**: every 5 wins opens a chest: +100 coins and one of each booster. The original has `ILevelChestService.GetCurrentProgressRatio()` and per-level
  `LevelChestReward { level, gifts }`; the real ratio and gifts are unknown.
- The win popup shows the streak, chest progress and the total to claim; the lobby shows streak and chest progress. Test: `BatchMetaTest`.

## Pre-boosters (unlock at levels 17 / 20 / 23 - from the original's level card)
Level card ("Select pre-boosters") appears before levels >= 17 (lobby Play, level-card Restart, and after claiming a win):
- **Firework** (L17): an item placed in the holder; tap it to blast the 6x6 area with the most remaining cells (walls protect what is under them).
- **Joker** (L20): a wildcard jelly (30 ammo) placed in the holder; its shots destroy the first cell in line whatever the colour.
- **Extra Slot** (L23): +1 holder slot for the level.
Effects are INFERRED from the original's names (`FireworkComponent`/`areaStartX`, `JokerComponent`, `PixelFightExtraTrayPreBoosterController`);
the original's localised descriptions are blank in the dump. Stock: 3 each, +1 of a rotating type every third win from level 17.
Design choice: a queued jelly whose colour has no cells left dissolves (prevents softlocks after Firework/Joker/Propeller).
Tests: `BatchPreBoosterTest`.

## Palette
The 28 picture colours are the original game's (`PixelFightGroupsColorConfiguration.asset`, extracted to `Catalogue/data/palette.json`;
the 5 chain colours and pair white/black are in the same file for later use). Jelly sprites `Jelly_0..27` are baked from them.

## Levels: 500 + endless
- Campaign = 500 levels (`LevelParams.MaxLevel`). Finishing level 500 pays an ALL CLEAR bonus (500 coins, once), then the game continues
  endlessly (Level 501, 502, ...) at the hardest settings; there is no reset.
- Levels are generated from 207 source pictures (`Assets/Resources/Pictures`, shuffled with a fixed seed, so each picture is reused ~2.4x
  at different sizes / colour counts / queues). Verified: levels 1-505 all solvable (`BatchVerifyLevels`); generation median ~0.44 s, worst ~1.0 s.
- Difficulty ramps slowly over the 500 levels (more colours, columns 2->3->4->5, more pairs, hidden jellies, brick walls, ice).

## Hint, polish
- **Hint button** (top bar): the DFS solver picks the next move and the jelly (or linked pair) glows for 8 s. Free in this prototype
  (the original Zen Match charged 50 coins for hints; Jelly Busters' hint behaviour is not documented).
- Level generation is time-boxed: worst level ~0.6 s (was 4.1 s), average ~0.1 s, all 40 levels still verified solvable.
- Sound toggle in the lobby (saved), shoot sound, front-row jellies wiggle, hint text no longer overlaps the belt.
- Test: `BatchHintTest` (a simulated player following only the hint wins levels 5 and 12).

## Blockers (from the Level 500 video and the dump; see Catalogue/REFERENCE.md)
- **Brick walls** (level 13+): rectangles on the picture with an HP number. Any jelly colour that fires at a wall damages it
  (1 ammo = 1 HP). The picture beneath is reachable once the wall is gone. Propeller ignores covered cells.
- **Ice** (level 16+): a queue slot with a counter; it melts as jellies leave the queue (-1 per jelly) and a frozen head cannot be tapped.
- **No Moves Left**: if no jelly (or booster) can reach any remaining cell, the level fails (the original has per-blocker deadlock checks).
- **Cone / locked queue** (level 40+): a cone sits at the front of a queue column and locks it until N picture cells have been destroyed (counter on the cone).
  INFERRED from the original's code (`DestroyCells` unlock condition, `LockedQueueCone`, `QueueLockCreator`) and its fail-screen art; the exact rule is not verified.
- Weight, Locked Jelly, Cupcake tray, Crate are NOT built: their rules/visuals are unknown (see Catalogue/REFERENCE.md, 'Blocker research round 2').
- The solver simulates linked pairs exactly as played (`BeltGeometry` + `BoardGrid.SimGroupLap`), and pairs are generated jointly,
  so generated levels stay winnable. Verified: levels 1-60 solvable; generation median ~0.4 s, worst ~0.8 s.
- Tests: `BatchBlockerTest`, `BatchConeTest`.

## Not built yet
Shop/coin sinks, Weight/Cone/Locked/Cupcake blockers, level map, pre-boosters, more sound/particle polish.
