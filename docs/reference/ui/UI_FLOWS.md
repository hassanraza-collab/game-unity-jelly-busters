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
