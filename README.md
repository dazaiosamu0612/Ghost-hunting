# Ghost Hunting — prototype

This branch adds a first playable desktop prototype of the core hunt loop described in the project materials. It uses the project's existing Input System package. Run the scene builder once in the Unity Editor; it writes the player, environment, manager, and ghost pool into the scene hierarchy and saves ghost meshes/materials as assets.

## Run it

1. Open the project with Unity **6000.0.48f1**.
2. Open `Assets/Scenes/SampleScene.unity`.
3. Select **Ghost Hunting → Подготовить сцену** from the top menu.
4. Save the scene with **Ctrl+S**.
5. Press **Play** and click the Game view to capture the mouse.

The builder creates `Ghost Hunting Scene` in the Hierarchy, with `Game Manager`, `Player`, `Floating Tools`, `Environment`, and `Ghost Pool` children. The four temporary instrument models hover in a vertical stack in front of the player and are selected by aiming at them and clicking. Replace their placeholder geometry with art assets when those are provided. All 25 ghost objects are present but inactive until their wave begins. Play Mode only activates/deactivates those saved objects; it does not instantiate or destroy gameplay objects.

## Controls

- **WASD** — move; **Shift** — move faster
- **Mouse** — look around
- **Look at a floating instrument and click** — select it
- **Hold left mouse button while aiming** — use EMF/UV on a ghost for 2 seconds
- **Click while looking at a Shadow** — use the flash (3-second cooldown)
- **Select the floating trap, then click** — capture a weakened ghost within 3 metres
- **Esc** — pause/unpause; **R** — restart after the run

A run contains five waves. Each later wave adds ghosts. Ghosts use generated 3D meshes with separate silhouettes, glowing faces, and poltergeist debris. Their slow hover is anchored to a stable spawn position, and they approach without sudden push-back movement.

## Current scope

This is a desktop gameplay prototype, not a Quest MR build. The repository currently has no Meta XR SDK, OpenXR configuration, MRUK room scanning, passthrough setup, headset/controller input, spatial UI, or bHaptics integration. The generated floor and ghost positions are test geometry, not scanned room surfaces. Do not deploy this branch to a headset as an MR build yet.

The next MR integration step is to add/configure Meta XR and MRUK for the project's supported Unity editor version, then replace the desktop rig and test floor with the Quest tracking origin, passthrough, room permission/scan flow, and MRUK-based safe spawn placement.

## Repository checks

Before this branch opened, the repository had no pull requests, no open issues, no GitHub Actions workflow runs, and no configured CI workflows. The changes are available in a draft pull request. There were no failed checks to debug. The Unity Editor/device build was not available in this environment, so this code still needs an editor compile and hands-on playtest before merging.
