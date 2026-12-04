# Jelly Busters blockers — rules from the original

Researched 2026-12-02 for Repolish Phase 4.

## How sure each rule is

Each rule carries one of four tags:

| Tag | Meaning |
|---|---|
| [T] | In-game tutorial text, read from the original's `BlockerTutorial_*.prefab` files (`TechArt-Static/_PF_Project/UI/Game_Blockers_Popups_FTUE`) |
| [C] | Code or data field names in the decompiled project (`Modules/PixelFight`, `PixelFightConfiguration.asset`, `FeatureUnlockData.asset`) |
| [W] | A web source |
| [I] | Inference |

The web had almost nothing: no guides and no wiki. The intro levels come from the real game's own config on the device (`Logs/device/OfflineData/AdminConfig.json`, `levelCompleteFeatureUnlock`): jelly buddies 6, ice 14, hidden jelly 24, colored cone 64, pencil 84, brick wall 109, mystery cubes (hidden pixels) 134, cube block 159, hedge 189, color hydrant 221, locked jellies 252, cupcake box 289, yin & yang 347, accordion 462, weight 517, crate 626. The clone uses these (2026-12-04).

## Code name to in-game name

| Code | In-game |
|---|---|
| BlockedArea | Brick Wall |
| MergedPixel | Cube Block |
| Gate | Pencil |
| Chain + Key | Wires + Cutter |
| RemovableWall + RemovableWallKey | Hedge + Lawnmower |
| ColorChanging | Color Hydrant |
| FlippingJelly / Toggled | Locked Jellies |
| PairShooter / Half jelly | Yin & Yang |
| Connected | Jelly Buddies |
| HiddenShooter / HiddenPixel | Hidden Jelly / Mystery Cubes |
| Lock / QueueLock | Colored Cone |
| NestingJelly | Nesting Doll |
| Super Booster | Super Holder |

## Rules

| Blocker | Where | Rule | Clone status |
|---|---|---|---|
| Brick Wall | board overlay | Counter −1 for **any cube destroyed anywhere** ("hitting any cubes on the board"). Shots stop at the wall. [T][C] | **fixed in Phase 4** (it was "shots damage the wall") |
| Colored Cone | queue head | Only cubes of the **cone's colour** count it down ("Shoot cubes that match the cone's color"). [T][C] | **fixed in Phase 4** (it counted every cube) |
| Ice Cube | on a queue jelly | −1 per jelly of any colour sent to the belt. The frozen jelly can't be tapped. [T][C] | built |
| Hidden Jelly | queue | Revealed at the head of its column. [T] | built |
| Jelly Buddies | queue | Linked jellies move together. [T] | built |
| Weight | own queue slot | −1 per jelly of the **weight's colour** sent to the belt (from the queue or the holder). Blocks the jellies behind it. [T][C] | built (intro 517, endless levels only) |
| Crate | on a queue jelly | +1 progress when a jelly of the crate's colour is **fully used up**, wherever it is. The jelly inside is locked until the crate breaks. [T][C] | built (intro 626, endless levels only) |
| Cupcake Box | board, multi-cell | Each used-up jelly of colour X removes one X cupcake. The box goes once every cupcake is gone, and covers its cells until then. The generator fills a box with the colours of the jellies played just before it should open. [T][C][I] | built (intro 289) |
| Mystery Cubes | board cells | Hidden colour until the cube is the first cell from an edge in its row or column, or next to a destroyed cell. [T][C] | built (intro 134) |
| Cube Block | W×H board group | Matching hits cost 1 HP each (HP = W×H, tutorial 3×2 = 6). At 0 the whole group is destroyed. [T][C][I] | built (intro 159) |
| Pencil | board line with a direction | Each matching hit removes the tip cell; other colours are stopped. The clone lays it over picture cubes, which open as the tip retreats. [T][C][I] | built (intro 84) |
| Accordion | board strip | Each matching hit shortens it by a cell, from alternate ends; other colours are stopped. [T][C][I] | built (intro 462) |
| Color Hydrant | board path | Has colour phases, each with a hit count. Each matching hit winds up one cell. After a phase's hits the colour changes ("Hit it with a matching Jelly to wind up the hose and clear the path!"). The clone uses a straight hose; the original can bend once (L shape). [T][C] | built (intro 221) |
| Wires + Cutter | fence on the board, cutter in the queue | The cutter can't be tapped. At the head of its column it launches and removes its fence ("Bring the Cutter to the top of the queue to remove the Wires!"). Not in the real unlock list: the clone starts it at 240 (design choice). [T][C] | built (intro 240) |
| Hedge + Lawnmower | same as Wires | Same mechanism ("Get the lawnmower to the front of the queue to trim the Hedge!"). The hedge stops every shot and never counts down; the mower flies up (0.4 s curve) and drives through it. [T][C] | built (intro 189) |
| Locked Jellies | queue | Flipping jellies toggle locked/unlocked whenever a jelly is sent ("Tap available jellies to release them and unlock new ones!"; the tutorial shows lock and unlock icons swapping). The clone flips every lock still in the queue on each send; a jelly that leaves the queue stops flipping. [T][C][I] | built (intro 252) |
| Nesting Doll | shooter | Several colour layers. When one layer's ammo is used up, the next colour takes over. The clone stops it firing for the rest of that lap and sends it back to the holder (as the solver plans it). Not in the real unlock list: starts at 380 (design choice). [T][C][I] | built (intro 380) |
| Yin & Yang | shooter halves | A white and a black half ("Match Yin and Yang to remove them!"). The clone: a half doesn't shoot; tapped at the front it goes to the holder, and meeting the other half there both vanish (no slot needed if the other half is waiting). [T][I] | built (intro 347) |
| Super Holder | holder | Win-streak reward: +1 gold holder slot (original PixelFightHolderView super booster slot). The clone: from level 20 with a streak of 3 or more (design choice). [T][C] | built |
| Bomb | — | A card exists but there is no PixelFight code. | skip |

## Rules that apply to every blocker

- **Untargetable blockers.** A blocker that can't be shot still stops the shot. [C][I]
- **Group destruction keeps ammo balanced.** When a whole group is destroyed, the matching ammo is taken off jellies elsewhere. [C]
- **Play On clears deadlocks.** Deadlocks are checked per blocker type, and Play On removes the blocker causing the deadlock. [C]

## Implementation order

Cards appear in this order in the original:

1. hidden jelly
2. jelly buddies
3. ice
4. colored cone
5. brick wall
6. wires
7. mystery cubes
8. pencil
9. cube block
10. hedge
11. locked jellies
12. color hydrant
13. cupcake box
14. weight
15. yin & yang
16. crate
17. accordion
18. super holder
19. nesting doll

Build order for the clone:

1. Wall and cone fixes (done)
2. Mystery Cubes
3. Wires and Hedge (shared code)
4. Weight
5. Crate
6. Cube Block
7. Pencil, then Accordion
8. Color Hydrant
9. Cupcake Box
10. Locked Jellies
11. Nesting Doll
12. Yin & Yang
13. Super Holder
