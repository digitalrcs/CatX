# Animated cats in CatX

Select original cats or any of seven Realistic coats, then enable the keyboard guard. The developer `--review` launcher shows cats with the guard disabled and saved preferences untouched. Disable the guard or exit CatX to remove the scene.

Cats walk and look around, sit, wash their faces, and nap anywhere in the working area. A cat prefers its current location and reserves a nearby alternative if another cat has claimed it. Reserved nap spots are at least 170 logical pixels apart, allowing neighbors without stacked sleepers. A tiny display waits for a free spot. First bedtime is around 40 seconds plus seven seconds per cat slot; naps last 30–45 seconds, with another bedtime 60–90 seconds after waking. Mouse trips do not interrupt naps. Rapid cursor reversals can wake cats for play.

One shared mouse emerges from a stationary hole, seeks visible cheese, pauses briefly to collect it, and carries it back through the same doorway. Each trip varies its evasiveness. Cats run at up to 260 logical pixels per second; a nimble mouse can dodge at 330, while a slower mouse can be caught. A catch begins a delivery to an awake companion, who eats the mouse with a brief non-graphic animation. A successful return shows **+1 cheese**. Captures and deliveries reset for another trip. Disabling toys, closing the scene, or changing display geometry cancels the active trip and its cheese.

`tools/Export-CheeseChaseReview.ps1` exports actual WPF renderings of seeking, carrying, capture, delivery, and separate naps. Regression tests check both chase outcomes, one winner per capture, continuous bounded motion, cheese delivery, reserved nap spacing, and tiny displays.

The cat dropdown stays open while names are selected or deselected with Ctrl-click. Choose up to eight names, or use **No cats / clear selection**. Saved settings from previous versions still load. The mouse simulation is advanced once per frame by the first cat overlay; all overlays read the same state, and only the first overlay owns a toy window. Run `pwsh -NoProfile -STA -File tools/Test-MultiCatScene.ps1` after a Release build to verify dropdown behavior and the shared-window lifecycle without enabling the guard or changing saved preferences.

The two checkboxes independently enable cursor play and toy mouse visits. Cursor positions are used briefly in memory and are never recorded or sent anywhere. The mouse overlay and clear pixels around cats pass clicks through. Cat artwork accepts clicks for petting without activating its window or moving the actual pointer.

## Single hunter, meals, and petting (1.4.0)

The shared mouse selects one eligible hunter at random. Other cats continue their activities. A resting or petted hunter yields its turn. Successful gifts end with the recipient eating the mouse and a **Yum!** indicator; that mouse never escapes the completed handoff. Gift travel has no fixed time limit; only invalid or stalled deliveries trigger escape recovery.

Click a cat to lie down, then hold the left button and move across its belly. Rubbing keeps it relaxed and plays a quiet locally synthesized purr. Releasing the button stops the sound; eight seconds without rubbing leads to getting up. Gift handoffs and meals finish before petting is accepted.

The realistic **eat** clip reuses `eat_1`, adding 40 frames for each of seven coats (280 total). Petting reuses the existing `Lie` animation and holds its resting midpoint; getting up reverses that transition. Vector cats use their relaxed lying pose. There is no rollover. The supplied Blender file is never saved over.

`tools/Test-PettingScene.ps1` checks actual WPF rendering, mirrored belly hit regions, transparent-pixel native hit testing, and purr state. `CatPettingTests` covers transitions, rubbing timeout, nap recovery, and the generated PCM audio.

The cat stays on the monitor where the cursor was when the overlay started, inside its working area above the taskbar. Start a new preview on another monitor to move the companion there. This also avoids crossing empty gaps between monitors. Movement and animation use elapsed time with smooth acceleration; a delayed frame does not cause a large jump.

## Blender rendering

Source supplied by the application owner: `E:\Data\BlenderCats\Cat_full\full\Cat_male_IP_animations.blend`, with the adjacent `textures` folder. The source file is not modified or copied into CatX. It contains a rig and existing in-place actions. The renderer uses the highest-detail mesh, repaired texture connections, normal mapping, studio lighting, a fixed orthographic camera, and transparent 256 by 224 PNGs.

Actions: Walk_forward_IP, Run_forward_IP, Idle_1, Sit_idle_1, and Lie, plus CatX_Groom_PawWash and CatX_Sleep_TailTip. `tools/catx_animation_actions.py` freezes all head/body transforms for sleep and moves only tail_06 (20 fps). Realistic grooming uses the supplied Sit_wash action baked without custom limb offsets or ear-reaching IK targets (15 fps); the rejected ear-wiping motion has been removed. Original vector cats retain their approved paw/ear grooming. Lie contains a complete down-and-up sequence; runtime holds its resting midpoint for lying down and plays the first half backward over two seconds for waking. All seven coat textures share the same actions and framing. Exactly one complete pose is drawn at a time, without transparent frame blending or crossfades that duplicate legs. Screen movement is still smoothly interpolated; this is not live 3D rendering.

Use the cat dropdown for 1–8 companions and enable the guard to show their natural behavior. The developer `--review` launch option shows cats without installing the keyboard hook. See [Animation review](ANIMATION_REVIEW.md) for safe preview instructions.

From the repository root, render with Blender installed:

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe' -b 'E:\Data\BlenderCats\Cat_full\full\Cat_male_IP_animations.blend' --python tools\render_realistic_cats.py -- --output src\CatX\Assets\Realistic
```

Use a fresh output directory when changing camera, lighting, frame counts, or renderer settings. Existing PNGs are skipped to resume an interrupted render. `--preview --coats Tabby` produces selected poses in a separate output directory for initial camera checks; do not use preview output for a release. Build only after the full render finishes and asset validation succeeds.

Runtime loads just the selected coat from embedded resources and releases it when the overlay closes. No Blender runtime, source model, external texture paths, or network connection is needed on the user's computer. The model and textures remain in the original source folder.

## Asset rights

These realistic cats are derived from the owner-supplied third-party model. No asset license or author information was present alongside the supplied files. The CatX MIT license does not grant rights to these assets; consult the original model/texture license before reusing or redistributing the rendered output. Original vector cats and CatX source remain available as before.

The shared toy window keeps fixed working-area bounds during each visit, so mouse movement does not shift the hole across fractional native-window coordinates. `tools/Test-MouseHoleStability.ps1` verifies fixed bounds and identical hole pixels at four render scaling levels.
