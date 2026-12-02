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

The web had almost nothing: no guides, no wiki and no level numbers. Nothing in any source says at which level a blocker first appears.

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
| Weight | own queue slot | −1 per jelly of the **weight's colour** sent to the belt. Blocks the jellies behind it. [T][C] | todo |
| Crate | on a queue jelly | +1 progress when a jelly of the crate's colour is **fully used up**, wherever it is. The jelly inside is locked until the crate breaks. [T][C] | todo |
| Cupcake Box | board, multi-cell | Each used-up jelly of colour X removes one X cupcake. The box goes once every cupcake is gone, and covers its cells until then. [T][C][I] | todo |
| Mystery Cubes | board cells | Hidden colour until the cube is the first cell from an edge in its row or column, or next to a destroyed cell. [T][C] | todo |
| Cube Block | W×H board group | Matching hits cost 1 HP each. At 0 the whole group is destroyed. [T][C][I] | todo |
| Pencil | board line with a direction | Each matching hit removes the tip cell. [T][C][I] | todo |
| Accordion | board strip | Each matching hit shortens it (probably from both ends). [T][C][I] | todo |
| Color Hydrant | board path | Has colour phases, each with a hit count. Each matching hit winds up one cell. After a phase's hits the colour changes. [T][C] | todo |
| Wires + Cutter | fence on the board, cutter in the queue | The cutter can't be tapped. At the head of its column it launches and removes its fence. [T][C] | todo |
| Hedge + Lawnmower | same as Wires | Same mechanism. [T][C] | todo |
| Locked Jellies | queue | Flipping jellies toggle locked/unlocked whenever a jelly is sent. Which jellies toggle is unclear. [T][C][I] | todo, evidence weak |
| Nesting Doll | shooter | Several colour layers. When one layer's ammo is used up, the next colour takes over. [T][C][I] | todo |
| Yin & Yang | shooter halves | Matching halves merge and are removed, probably in the holder. [T][I] | todo, evidence weak |
| Super Holder | holder | Win-streak reward: +1 gold holder slot. [T] | todo |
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
