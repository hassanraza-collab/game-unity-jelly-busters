# Boosters: how they work in the real game

Recorded in BlueStacks on level 16 (2026-12-02), using adb screenrecord and ffmpeg frame sheets.

| Booster | Recorded behaviour | Ours |
|---|---|---|
| +1 slot | With the holder already at 6 slots (after Play On), tapping it does nothing: no message, no stock spent | matches: silent ignore at 6 |
| Claw | **Open:** the whole level scrolls up ~205 px (2.13 units) in ~0.3 s.<br>The HUD stays put and the booster bar slides off the bottom.<br>The queue shows all rows at normal size, spacing and full brightness.<br>A blue "Claw / Choose a Jelly from deeper in the queue!" banner with a red X covers the holder (600x215 px, centred at y 845 px).<br>**Pick:** the banner closes, and a claw flies in from the top-right to the jelly (~0.3 s).<br>The jellies behind it move up, and every ice counter drops by 1.<br>The claw then carries the jelly to the belt gate (~0.5 s) while the screen scrolls back, and drops it on a skateboard.<br>Stock goes down by 1 | rebuilt to match. The claw graphic is the booster icon, not the original 3D claw |
| Merger | ~0.25 s after the tap, the same-coloured jelly lifts out of its slot and arcs onto the matching jelly (the leftmost one, which also had the most ammo).<br>The ammo is added (10 + 8 = 18), the gap closes, and stock goes down by 1 | matches (target = most ammo; flight 0.25 s) |
| Propeller | Not recorded: stock was 0, so using it would mean buying it with coins | unchanged |

Frame sheets: `real_claw_pick_sheet.png` and `real_merger_sheet.png` (10–12 fps); the Claw view still is `real_claw_view.png`.
