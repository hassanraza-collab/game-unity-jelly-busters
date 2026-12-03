# Real game UI flows

Recorded 2026-12-02 in BlueStacks on level 16, and from the iOS gameplay video. Screens are 900×1600 px; 1 px = 0.010375 world units.

## Pause (`real_pause.png`, `pause_open_sheet.png`)

- **Opening:** instant, with no scale-in. The backdrop is 80 % black.
- **Panel:** beige panel at x 125–775, y 450–1110, with a wide blue ribbon reading "Game Paused" at y 415 and a red ✕ at (745, 470).
- **Toggles:** four round blue buttons, 116 px, at y 620 and x 245/380/517/653: Music, Sound, Vibration and Support. They use the original atlas `_Pause_Popup_SpriteAtlas`, with Enabled/Disabled variants.
- **Buttons:** a divider at y 718, then green **Continue** (490×120 at y 805) and red **Quit** (y 950).
- **Quit:** opens "Are You Sure?" with a red Quit button.

## Fail flow (`real_out_of_space.png`, `real_areyousure_fail.png`, `real_after_quit.png`)

1. **Out of Space!** A blue card (y 210–1060) with a beige inset holding the conveyor illustration and "Clear the conveyor and free up a slot to keep playing!". Below it is a green **Play On (coin) 800** button (455×160 at y 890) and "Hold to see the board" at y 1522. A paid Welcome Pack offer sits under the card (not cloned).
2. **✕ opens Are You Sure?** It shows a broken heart and "You will lose a life!", and the button is still **Play On (coin) 800**.
3. **✕ again** loses a life and shows the **Level card**.
4. **Level card:** a blue card at y 302–1242 with the "Level n" ribbon and a beige inset holding:
   - the Bubble Streak bubble ("Unlocks at level 27")
   - "Select pre-boosters", with three slots locked at Lvl 17/20/23

   A green **Restart** button sits at y 1071. Its ✕ goes to the lobby.

From the lobby, **Play** shows the same card, with **Play** on the button. It appears about 1 s after the tap, with no scale-in.

## Win flow (iOS video, about 2:19–2:26)

1. The last cubes clear while the belt runs its fast lap.
2. The screen darkens. A gold "SUPERB!" title and the 3D jelly on a purple skateboard pop in.
3. If something unlocks, its icon flies in, then a separate full screen shows "PROPELLER Unlocked!" with a glow and "Tap to Continue".
4. Back on the celebration, an unlock progress bar slides in (booster icons at both ends, "4/4" → "0/2").
5. A green **Claim (coin) 30** button appears, and tapping it goes to the next level.
6. The first time a new booster is available, its tutorial runs: a jelly speech bubble ("Let's try the Propeller!"), a hand pointing at the booster marked **Free**, then the booster banner ("Propeller — Pick a Jelly that will fly over the edges!").

## Lobby (`real_lobby.png`)

The layout was already matched earlier.

## Shop / offers (`real_shop.png`)

Real-money offers (Welcome Pack, Ad-Free Pack, Shop). These are out of scope for the non-commercial clone and must never be tapped.

## Recapture 2026-12-03 (BlueStacks, level 17, `rec/`)

Clean stills: `pause_static.png`, `out_of_space_static.png`, `ays_fail_static.png`, `quit_areyousure_static.png`, `restart_card_static.png`, `level_card_17_selected.png`, `firework_tutorial.png`, `win_static.png`. Recordings: `pause_open`, `quit_flow`, `fail_flow`, `fail_close`, `card_play_to_level`, `lobby_play_to_card`, `prebooster_select`, `win_claim_to_next` (`.mp4` plus `_sheet.png`).

**Colours.** Popups use the plain texture colours, both in-level and over the lobby. The earlier "in-level popups are darker (pow 2.2)" note was wrong: those frames were caught mid-fade. Sample colours:

| Element | Colour (sRGB) |
|---|---|
| Blue body | 35,133,255 |
| Ribbon | 95,77,254 |
| Beige inset | 255,237,208 |
| Pause beige | 255,241,218 |
| Button holder | 255,242,229 with a 190,137,89 base |
| Button frame ring | 190,136,87 |
| Body text | 112,22,0 |
| Red highlight text | 229,38,61 |

Backdrops:

| Popup | Backdrop (sRGB) |
|---|---|
| Pause | 16,13,14 |
| Out of Space / Are You Sure | 1,2,15 |
| Level card after a fail | Pure black |
| Card over the lobby | 0,11,32 (lobby shows through) |
| Win | 4,3,6, with the HUD hidden |

**Geometry (900×1600):**

- **Pause:** panel x 120–780, y 445–1112; lower button holder 718–1093; framed Continue (y 807) and Quit (y 951), 494×126.
- **Blue card:** the ribbon top is the reference.
  - Body from ribbon top + 95 px, 672 px wide.
  - Ribbon 500 px wide, centred at +86.
  - Title at +66; ✕ (96 px) at (753, +119).
- **Out of Space / Are You Sure:** ribbon top 205, body bottom 1062, inset 527×380 (y 400–780).
- **Level card:**
  - Ribbon top 305, body bottom 1270, inset 574×454 (y 518–972).
  - Button 390×180 at (448, 1096).
  - Slots 152 px. A selected slot shows the green background and a check. An unlocked, free slot shows a green FREE pill. A locked slot shows a "Lvl n" pill and a lock.
- **Win:**
  - "Up Next" panel x 118–782, y 1030–1238.
  - Claim / Claim x2 use the rewarded-ads revamp buttons (320×160, thin black outline) and the blue film icon at (490, 1305).

**Animations:**

- Pause, Out of Space, Are You Sure and the level card all appear instantly.
- Out of Space → ✕ → Are You Sure → ✕ → restart card: each step is an instant swap.
- In the Out of Space illustration, a jelly moves on the belt (looping).
- The tutorial card ("Firework") scales in from small over about 0.3 s.
- ✕ on the quit "Are You Sure?" returns straight to gameplay, not to pause.

**Now built in the clone:**

- **Firework tutorial card** (`ShowFireworkTutorial`):
  - Shows the first time a Firework pre-booster is used, 0.3 s after the level starts.
  - Pop-in and loop timings are as recorded.
  - The picture is the original `Firework_BG` with a cube block, jellies, the Firework and the glove hand (`hand_normal`/`hand_press`) animated on a 2.75 s loop.
  - Continue sets `tut_fw`.
- **Out of Space picture:** the original `Icon_Play On_BG` and the `Play On_Shooter_*` sprites, animated on a 2.2 s loop (`UpdateOosScene`).
