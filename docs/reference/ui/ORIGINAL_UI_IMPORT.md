# Importing the original UI prefabs

Popups are now taken from the original game's prefabs (decompiled with AssetRipper into `D:/Projects/Ripped/Jelly/ExportedProject`). They are no longer rebuilt by hand from screenshots, so layout, sprites and text styles are the shipped ones.

## Steps for one prefab

1. **Setup (once):** run `OriginalUiImport.BatchUiSetup` then `OriginalUiImport.RepadFont`.
   - They import TMP Essential Resources.
   - They build `Assets/UI/Fonts/LatoBlack SDF.asset` from our Lato-Black file, which is the original's font (face "Merge Bold").
   - They give the font asset 18 px padding and the original font asset's metrics (ascent, baseline, descent), so text sits where it does in the real game.
2. **Import:** run `python tools/ui_import.py <prefab in the rip> Assets/Resources/UI/<Name>.prefab`. The script:
   - copies the prefab and every sprite and texture it uses, keeping their original GUIDs (into `Assets/UI/Original/`)
   - remaps the rip's script references to our UI scripts: Image, Button, GraphicRaycaster, HorizontalLayoutGroup and TextMeshProUGUI
   - strips the original game's own MonoBehaviours and legacy Animation components
   - clears onClick calls
   - writes each text's original material style (outline, custom "shadow") to `Logs/ui_textmats.json`
3. **Finish:** run `OriginalUiImport.BatchUiFinish`. It:
   - recreates those text materials on our font, in `Assets/UI/Materials/`
   - restores sprites the rip trimmed to their visible pixels, using the full texture plus adjusted borders. This is what makes the tan frame show around the Continue and Quit buttons.
   - scales trimmed atlas sprites to their original size; the pause toggles are 155 px of an original 180 px
4. **Wire it:** in `JellyGame`, call `ShowOriginalPopup("UI/<Name>")` and register buttons with `UiButton(root, path, action)`.
   - The popup goes on a world-space canvas that is 2436 units tall, matching the original's 1125×2436 reference screen scaled to screen height.
   - Our world-position taps hit-test the RectTransforms directly.

## Verifying

Compare in the running Editor, not only in batch renders:
- Capture the Game view with `unity command editor_window --window Game`.
- Run `Logs/editor_cmp.ps1` to put the capture beside the BlueStacks still at 900×1600.

## More importer behaviour (added for Out of Space / Are You Sure)

- **Script mapping:**
  - The original's own subclasses are mapped by their serialized fields: TMP text subclasses become TextMeshProUGUI, and MoonActive button subclasses become Button.
  - Everything else from the original game's code is stripped.
- **Text styles:**
  - Each original material's keywords are honoured: no `OUTLINE_ON` means no outline, and no `UNDERLAY_ON` / `SHADOW_ON` means no shadow.
  - Plain body text such as "Clear the conveyor…" stays plain.
- **Animator controllers and clips:**
  - They are copied with their GUIDs. Script references inside the clips are remapped so curves on TMP text still bind (for example, `TextPopIn` fades "Hold to see the board").
  - Copies go to `Assets/UI/Original/Res/...`, not a `Resources` folder.
- **Coin icon:** `<sprite=0>` in "Play On" uses `ButtonCoin_TMP`, rebuilt from the original sprite asset's metrics (coin big.png, 256 px, bearing 206.78, advance 261.1, scale 1.3).
- **One file per prefab:** `Logs/ui_textmats_<Name>.json`. `BatchUiFinish` processes all of them.

## Status

**Pause** (`GamePausedPopupHole`) is done, checked in the Editor against `rec/pause_static.png`.
- Matches: layout, sprites, button frames, toggle art, text colours, outlines, shadows and text positions.
- Known differences:
  - Our text outline is still slightly heavier than the original.
  - The original button press-scale script is not ported yet.

**Out of Space and Are You Sure** (`AreYouSurePopup`, with `JBPlayOnImage_Revamp` or `LoseALifeImage` in `AreYouSureContentHolder`) are done. They were checked in the Editor against `rec/out_of_space_static.png`, `rec/ays_fail_static.png` and `rec/quit_areyousure_static.png`.
- **Matches:** card, ribbon, inset, ✕, Play On with the coin, the red Quit, "Hold to see the board", and the original conveyor animation (the `JBPlayOnAnim` 3 s loop with red slot frames).
- **Intentionally missing:** the paid Welcome Pack banner and the coin counter.
- **Known difference:** the whole card sits about 8 px higher than in the capture.

**Level card** (`PreBoosterPopUp`) is done. It was checked in the Editor against `rec/level_card_17.png`, `rec/level_card_17_selected.png` and `rec/restart_card_static.png`.
- **Prefab extras switched off:** this prefab is newer than the BlueStacks build, so its extras are off. They are the Expert banner, the Super Booster badge, the streak info popups, the race container, the difficulty or reward tag, and the bubble's info badge.
- **Slot states:** each slot is driven through the original `PreBoosters_State_Animator` (Locked / Available / Selected / Free / Empty), in the real order Firework, Joker, Extra Skateboard.
- **Backdrop:** black after a fail (Restart); 90 % navy over the lobby (Play).
- **Importer:** handles the original shader's `V_COL_OUTLINE`, where the text colour tints the outline and shadow while the face stays white. It bakes the colour into a per-colour TMP material, for example the white "Level 17" with a blue outline and the white "Play" with a green outline.

**Win screen** (`WinScreenHole`) is done, checked in the Editor against `rec/win_static.png`.
- **Original parts used:** the title word with its gradient face texture (`WinScreenHeader_Grad`), arched like the original by `TmpWarp` (curve 0 → 1 → 0, scale 26); the letter-by-letter Jelly Busters logo; the "Up Next" unlock bar; and Claim / Claim x2.
- **Entrance animations:** `Popup_In`, `AppearJelly` and `Win_Screen_Rewarded_ads_Appear` are played to their end.
- **Layout:** the bottom section uses the original's "Without Bottom Banner" layout (270 units lower), because this build shows no ad banner.
- **Switched off:** stars, timer, social-proof text and the single Home button.
- **Importer:** now copies a material's face texture (`FACE_TEX_ON`) and applies it with line mapping.
- **Known difference:** the sunburst glow behind the logo is fainter than in the real game.

**In-level HUD** (`JellyBusters_Play_Screen_Goals`) is done, checked in the Editor against `rec/quit_x_result.png`.
- **Two instances:**
  - Top part (pause, coin counter, "Level n" pill) under `uiRoot`.
  - Booster bar under `boosterRoot`, so the Claw view still slides it.
- **Tap handling:** our tap areas and logic stay, and their old sprites are hidden.
- **Booster bar:** the order follows the layout group (Propeller, Claw, Merger, +1). An empty booster shows the green "+" badge instead of the red counter.
- **Importer:** now detects `V_COL_OUTLINE` on every material, not only shadowed ones.
- **Known difference:** our hint button (not in the real game) is now invisible but still tappable.

**Lobby (partly done)**
- **Background and map nodes:** use the original `Lobby_Background_Jelly_Level_Map_BG_Revamp` and the `LobbyScreenLifeSystem_Lobby_Jelly_Revamp` map nodes.
- **Play button:** from the original lobby prefab.
- **Our pieces still in use:** the top bar (avatar, coins, lives, piggy, menu) and the tab bar.
- **Checked against** the 2026-12-03 recapture (`rec/lobby_static2.png`) and the HUD (`rec/hud_static2.png`). The older `real_lobby.png` was darker than the game really looks and is no longer used as a colour reference.
- **Importer:** records each text's original colour (`fontColor`), so re-running `BatchUiFinish` no longer turns tinted outlines white.
- **Still different:**
  - The top bar is still ours.
  - "Level 20" and "No Ads" are missing on the right.
  - The current level node has no glow, and node spacing is a little different.
  - Map pictures come from our own level data.

**Lobby (finished)**, checked against `rec/lobby_static2.png`:
- **Top bar:** the original `JellyBustersCurrencyWithTeamsRevamp` (coins, lives with timer, settings). The avatar is our framed avatar art.
- **Tab bar:** the five original `NavigationItemPrefab_*_Revamp` items, laid out to the measured widths. Home is active (highlight, raised icon, label).
- **Pink piggy and "Level 20" badge:** cut out of the real capture with `tools/cutout.ps1` (flood-fill background removal), because the originals are Spine animations. The badge shows below level 20.
- **Map:** a glow sits behind the current level node, placed outside the map's RectMask2D. The far node is dimmed with the prefab's inactive mask.
- **Not cloned:** the red "No Ads" button, a real-money offer.
