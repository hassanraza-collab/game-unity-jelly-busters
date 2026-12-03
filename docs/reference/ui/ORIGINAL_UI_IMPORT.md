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

## Status

**Pause** (`GamePausedPopupHole`) is done, checked in the Editor against `rec/pause_static.png`.
- Matches: layout, sprites, button frames, toggle art, text colours, outlines, shadows and text positions.
- Known differences:
  - Our text outline is still slightly heavier than the original.
  - The original button press-scale script is not ported yet.
