# Jelly Busters clone — full repolish plan

Status: draft for review, 2026-12-02. Goal: close the quality gap to the real game across visuals, mechanics, sound, haptics and UI/UX.

## How this plan was made

- **Played the real game** in BlueStacks: level 9 with the Claw and a linked pair, an Out of Space fail, the lobby, the level popup and the Claw view.
- **Recorded the real game** with `adb screenrecord` and measured frames with ffmpeg:
  - belt speed
  - jump timing
  - idle breathing
  - queue refill
- **Watched the iOS gameplay video** (q8JuHHi6wzg): the level-1 tutorial, the win celebration ("SUPERB!" / "AMAZING!") and level pacing.
- **Mined the decompiled original** (`ExportedProject`). Almost all of its "feel" is data: about 108 prefabs hold **Scenario** objects. Each scenario is a list of commands:
  - `PlayAnimator`
  - `PlaySound`
  - `EmitParticles`
  - `HapticFeedback`
  - `Delay`
  - `PlayAnotherScenario`
- **Global tuning** comes from `PixelFightConfiguration.asset`. The full scenario dump is `docs/reference/original_scenarios.txt`, made by `docs/reference/scen.py`.
- **Screens:** real ones are `docs/reference/screens/real_*.png`; ours are `ours_*.png`.

## Why we are behind

1. **Feel is wired as one-off code.** The original wires every moment as a scenario: animation, sound, particles and haptic, timed together. Ours hard-codes a few tweens. Most moments have no sound, no haptic and the wrong motion.
2. **Fake 3D.** The original renders lit 3D meshes. Jellies have blendshapes (squash/stretch, shoot, smile), and cubes are voxels with an outline pass. Ours are baked sprites, so they can't squash, smile or turn with the right shading.
3. **Missing screens and flows.** The following are simplified or missing:
   - win celebration and win screen
   - level popup
   - pause/settings
   - feature-unlock popups
   - tutorials
   - most fail-flow details
4. **Missing mechanics.** These are not implemented:
   - weight
   - crate
   - cupcake
   - key/lock/cutter
   - removable wall
   - nesting (matryoshka)
   - half/flipped jelly
   - gate
   - accordion
   - chain
   - colour-changing hydrant
   - merged pixel
   - grass cutter
   - hidden pixels on the board
   - super booster
5. **Audio and haptics.** We have 13 of roughly 35 relevant clips, use the wrong volumes, and have no haptics.
6. **Numbers.** Several timings are guesses. The original's are known now:
   - belt loop 5.1 s
   - bullet travel 0.5 s
   - cell destroy 0.25 s
   - wiggle 0.5 s
   - jump 0.4 s
   - destroy 0.4 s

## Gap list (severity: H = obvious at first glance, M = noticeable, L = polish)

| Area | Gap | Sev | Original reference |
|---|---|---|---|
| Visual | Jellies are sprites; no blendshape squash/shoot/smile, no turn on the belt | H | `ShooterDemon` mesh, Shooter_Idle 1.733 s, Shooter_Shoot 0.183 s |
| Visual | Cubes are a painted sprite. The original voxel has a lit gradient ramp and an outline pass | M | `VoxelOutline` + `Voxel_Color_*` materials (4-stop colour ramp) |
| Visual | Cell destroy: ours shrinks with particles. The original pops: scale (1.5,1,1.2) at 0.033 s, then 0 at 0.217 s, rising 0.2, with **no particles** | H | Voxel `Cell_Destroy_Animation` |
| Visual | Bullet: ours is a tracer rod. The original is a small ball (scale 0.2) with a 0.25 s trail, travelling for 0.5 s | M | Bullet prefab, `_bulletTravelTime` 0.5 |
| Visual | Win celebration: full-screen dark, golden "SUPERB!/AMAZING!", 3D jelly riding a skateboard with a sparkle aura | H | video; WinScreenRevamp |
| Visual | Holder full: the slots pulse red (Holder_Warning_On 0.667 s). Belt counter warning: 1.15 pulse, turns red, shakes | M | Holder slot / Level_View scenarios |
| Visual | Level transitions: the level slides out and in (0.333 s), with a "Tiles Loading" sound | M | Level_Move_Out/In |
| Motion | Jump to belt: skew to −28.9° at 0.18 s, scale (1.15,0.2) at 0.27 s, 0.4 s total; the skateboard nudges (Skateboard_Queue_Taken 0.267 s) | H | Shooter_to_Conveyor |
| Motion | Queue advance: a 0.367 s lean (−8.15°) as jellies step forward | M | Shooter_Queue_Progress |
| Motion | Refused tap: 0.5 s wiggle (−3.4° → +1.3° → −1.0°) plus a sound | M | Shooter_Wiggle |
| Motion | Spent jelly: 0.4 s destroy (scale 1→0.64→0, rise 0.71, spin) | M | Shooter_Destroy |
| Motion | Holder compacts left when a slot frees | M | observed in BlueStacks |
| UI/UX | Level popup (banner, Bubble Streak, 3 pre-booster slots, Play, X) | H | PreBoosterPopUp, real_r2.png |
| UI/UX | Win screen (header, coin count-up, "Next unlock" bar, chest, Continue) | H | WinScreenRevamp |
| UI/UX | Out of Space (illustration, Play On price, "Hold to see the board"), Are You Sure, Fail screen | M | PlayOnScreenLifeSystem, real_p5.png |
| UI/UX | Pause "Game Paused" with Music/Sound/Vibration toggles | M | GamePausedPopupHole |
| UI/UX | Claw view: the screen scrolls, a banner appears, all rows show | M | real_claw.png |
| UI/UX | Feature unlock ("Unlocked!") and FTUE tutorials (hand pointer, character bubble) | H | FeatureUnlockPopup, video level 1 |
| UI/UX | Lobby tabs (Cards, Shop, Teams, Trophy) and piggy bank open nothing | L | out of scope for a non-commercial clone; show "coming soon" |
| Sound | Missing clips: shooter voice on board, wiggle, ice/hidden destroy, claw out, firework hit, win "congratz letters", coin arrive, bar appear/transition, coin count-up, popup slide open/close, tiles loading, streak bubble appear/explode, lobby music, reward disappear, journey item | H | audio table in this plan's appendix |
| Sound | Volumes: shoot 0.15, voice 0.3, wiggle 0.1, claw 0.4, booster 0.15 | M | PixelFightConfiguration / scenarios |
| Haptics | None at all. The original has 5 types (Light, Soft, Intermediate, Hard, Rigid), plus patterns on tap and on hit | H | VibrationManager, HapticFeedbackCommand |
| Mechanics | 14 blocker types missing (list above); super booster | H | BlockerType/DeadlockType, *Creator classes |
| Mechanics | Level pacing: real early levels are 30–60 s with 3 columns and few jellies | M | video |

## Plan

Effort is rough working-days for one developer with batch-mode testing.

### Phase 0 — Foundations (3 days). Everything else builds on these.

1. **Scenario system.** A small sequencer: a list of commands with `t` offsets for animate (curves for position, rotation, scale, skew), sound, particles, haptic and delay. Port the timings of the original's scenarios from `original_scenarios.txt`. Make it data-driven (ScriptableObject or JSON) and runnable in batch tests.
2. **Audio manager.**
   - Import the ~20 missing clips from the dump.
   - Add per-event volumes from the original.
   - Separate music, SFX and voice buses, with lobby and in-level music.
   - Rate-limit rapid events (shots, pops).
3. **Haptics service.**
   - Android: `Vibrator`/`VibrationEffect` amplitude patterns for the 5 types. iOS later (UIImpactFeedbackGenerator).
   - Settings toggle, saved to prefs.
   - A test hook that logs haptic events so batch tests can check them.
4. **Config import.** Load the original's numbers (belt loop 5.1 s, bullet 0.5 s, spacing, tray count) from one place instead of scattered constants.

**Accept when:** every gameplay event fires through a scenario, and a batch test logs the sound and haptic events for one level.

### Phase 1 — Core in-level feel (5 days). Highest impact.

1. Jump to the belt, queue progress, wiggle, destroy, shoot and stop-shoot, and return to the holder, all with the original timings.
2. Cell destroy pop with no particles. Bullet as a ball with a trail and 0.5 s travel.
3. Holder compaction. Holder-full red pulse. Belt counter warning.
4. Skateboard taken and returned, and level move-in/out.
5. Wire sound and haptic on each event:
   - tap: Light
   - landing on the belt: Soft
   - refused tap: Rigid
   - each cell hit: a short pattern, rate-limited
   - win: Hard
   - fail: Intermediate
6. Retune level pacing for levels 1–30: 3 columns, fewer jellies, 30–60 s levels.

**Accept when:** a side-by-side recording of level 9 (real vs ours) at 10 fps matches each moment's timing within ±0.05 s.

### Phase 2 — Real 3D (5–7 days)

1. Switch to a renderer that lights 3D meshes: the URP Universal renderer with an orthographic top-down camera, as the original's prefab uses (size 8.3, top-down).
2. Render jellies from the original `ShooterDemon` mesh with a toon/gloss shader and the outline hull. Drive the blendshapes (idle squash/stretch, shoot, smile) from Phase 1's scenarios.
3. Render cubes from `VoxelOutline` with the 4-stop colour-ramp shader. GPU-instance them, since there are up to ~1,200 per level.
4. Render skateboards (Board + Wheels) and the skate producer as meshes.

**Risks:**
- Mobile performance with ~1,200 cubes needs instancing. Check this on the APK in BlueStacks and on a phone.
- Batch screenshots must still work with the new renderer.

**Accept when:** a still frame of level 9 is visually indistinguishable at phone size, and the game holds 60 fps in BlueStacks.

### Phase 3 — Screens and flows (5 days)

1. Level popup (PreBoosterPopUp layout).
2. Win: celebration (3D jelly on a skateboard, "SUPERB!/AMAZING!/WONDERFUL!"), then the win screen with coin count-up, "Next unlock" progress bar, chest every 5 wins, and Continue.
3. Fail flow: Out of Space with illustration, Play On price and "hold to see the board", then Are You Sure, then the Fail screen with Restart.
4. Pause/settings with Music, Sound and Vibration toggles. No-lives popup.
5. Feature-unlock popups and FTUE tutorials (level 1 hand pointer and character bubble; first use of each booster and blocker).
6. Claw view with the screen scroll and banner. Popup slide in/out with its sounds.

**Accept when:** every screen in `docs/reference/screens/real_*` has a matching screenshot of ours, reviewed side by side.

### Phase 4 — Mechanics parity (8–10 days)

Ordered by how early they appear and how often:

1. hidden pixels on the board
2. crate
3. weight
4. key/lock/cutter + removable wall
5. cupcake tray
6. nesting (matryoshka)
7. half/flipped jelly
8. gate
9. chain
10. accordion
11. colour-changing hydrant
12. merged pixel
13. grass cutter
14. super booster

Each one ships with:
- its scenarios and sounds
- a deadlock check
- generator support
- a batch test

The rules are partly unknown, so each needs a recording from the real game or a video before it is built.

### Phase 5 — Device QA and polish pass (3 days)

1. APK on BlueStacks and a phone: frame rate, memory, touch latency, haptics feel, audio mix.
2. A side-by-side review session per screen, then a fix list.

**Total: about 30–35 working days.** Phases 0 and 1 give the biggest visible jump in about 8 days.

## Open questions for you

- Real-time 3D (Phase 2) changes the renderer. Prefer it over improved baked sprites? It is the only way to get blendshape squash, smile and turn on the belt.
- Should shop, teams, cards and the piggy bank stay as "coming soon" (non-commercial)?
- Should iOS haptics come in Phase 0 or later?

## Appendix — audio events (from the original)

| Clip | Event | Vol | Have |
|---|---|---|---|
| JB_Shooter_Shoot | each bullet | 0.15 | yes |
| JB_VOICE_Generic | jelly moves to belt | 0.3 | no |
| JB_VOICE_Random_01/02/05 | special jelly to belt (every 3–5) | 0.09 | no |
| JB_Wiggle_Generic | refused tap | 0.1 | no |
| JB_Frozen_Destroy / JB_Hidden_Destroy | ice breaks / hidden revealed | 0.12 | no |
| JB_Claw_In / JB_Claw_Out | claw booster | 0.4 | in only |
| JB_Booster_Merger / JB_Booster_Extra_Holder | boosters | 0.15 | yes |
| SuperBoosterFireballHit | firework / super booster hit | 0.075 | no |
| congratz letters / win_screen_open_sound | win header / win screen | — | open only |
| bar_appear, bar_transition_sound, accumulation_coins_sound | win screen | — | no |
| Coin Appear Final / coin arrival final2 | coins | — | appear only |
| slide open / slide close | popups | — | no |
| Tiles Loading | level opening | — | no |
| Lvl_Streak_* (4 clips) | streak bubbles | — | 2 of 4 |
| Level_chest_sound, reward_disappear_sound, journey_item_sound | chest, unlocks | — | chest only |
| ZenMatchInLevelMusic / ZenMatchLobbyMusic | music | — | in-level only |
