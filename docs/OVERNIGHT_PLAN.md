# Overnight plan (2026-12-02 → 03)

The user is away until tomorrow and asked me to do every remaining task in order, use BlueStacks freely, and shut the PC down when done. Goal: the same game as the reference.

## Rules for the run

- **Asana:** keep one ticket In Progress; move each to In Review when done.
- **Commits:** commit after every step and push at the end.
- **Batch mode only:** never open the Unity Editor.
- **Real-game reference:** BlueStacks, using adb screencap and screenrecord, and ffmpeg frame sheets. Don't spend real money; in-game coins only if a booster recording needs it.

## Order

1. **Finish current work.** Run the full test run on:
   - the flipped arms
   - ice and cone sizes
   - the Claw, Merger and +1 rebuild
   - the measured belt board and belt jelly size

   Then render the belt next to the real game and commit. Tickets: "Pixel-match the in-level UI" and "Verify boosters" → In Review.
2. **Fix the bot losing level 45.** Find where live play and the solver differ, then re-verify all 505 levels.
3. **Shooting rework, remaining work.** Compare a 60 fps recording of the real belt against ours (fire timing, bullets, cube pops). Ticket → In Review.
4. **Jelly animations, remaining work.** Port the original's clips and scenarios for:
   - ice wiggle, damage and destroy
   - hidden-jelly wiggle and destroy
   - merger start and end
   - stop-shoot

   Ticket → In Review.
5. **Rebuild every UI panel from BlueStacks.** Capture stills and recordings of each panel, then rebuild and overlay-check it at 900×1600:
   - lobby
   - level popup
   - win sequence
   - Out of Space, Are You Sure and Fail
   - pause
   - unlock cards and tutorials

   Covers the "Clone the real lobby" ticket too.
6. **"Play levels 10-15 and document new features".** Superseded, since the real save is already at level 16. Document whatever new mechanics appear while playing for step 5 instead.
7. **Phase 4 blockers**, in the order in `docs/reference/BLOCKERS.md`: Mystery Cubes, Wires/Cutter + Hedge/Lawnmower, Weight, Crate, Cube Block, Pencil, Accordion, Color Hydrant, Cupcake Box, Locked Jellies, Nesting Doll, Yin & Yang, Super Holder.

   Each one needs its rules, generator and solver support, visuals and a test, built as far as time allows. Covers the "Remaining blockers" Backlog ticket.
8. **Phase 5 device QA.**
   - Build the APK, install it on BlueStacks, and check frame rate, input and audio.
   - Compare screenshots side by side with the real game.
9. **Wrap up.** Push to GitHub, update Asana, write a morning summary in `docs/MORNING_REPORT.md`, then shut down Windows.
