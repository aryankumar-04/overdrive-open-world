# Overdrive — Progress Tracker

Read this file at the start of every session.

## Completed
- **Phase 0: Inspect & Plan** (approved 2026-12-30)
  - Verified Unity `6000.5.1f1`, URP `17.5.0`, Input System `1.19.0`, glTFast `6.22.0`, live Unity CLI on port `7800`.
  - Audited `Assets/Models/car.glb` (15.59 MiB, 287,067 tris, 100× too small, 964 wheel/caliper sub-nodes, merged steering wheel & lights, `CC-BY-NC-SA-4.0`).
  - Audited `Assets/Models/map.glb` (187.26 MiB, 2,956,492 tris, 100× too small -> 5.5 × 2.75 km, 1 collider, no railway, `CC-BY-NC-ND-4.0`).
  - Verified official 2024 Audi RS6 Avant GT specs (630 PS, 850 Nm @ 2300–4500 rpm, 2075 kg, 2.929 m wheelbase, 3.3 s 0–100, 11.5 s 0–200, 305 km/h top speed).
  - Checked Freesound MCP (`freesound_search` requires client-side license URL filtering; `freesound_download` fetches HQ/LQ MP3 previews without OAuth2).
  - Selected SRP Batcher + per-chunk mesh combining + selective GPU instancing, and real-time Sun/Moon Day/Night Option A.
- **Phase 1: Car physics on test track** (approved & committed `5c3172f`)
  - Git + Git LFS initialized; `Assets/Models/map.glb` & `.meta` excluded from Git and builds.
  - `RS6AvantGT_Spec.asset`, `SurfaceGrips.asset`, `CarBrandConfig.asset`, `OverdriveControls.inputactions`, modular car/input/camera/HUD scripts, `RS6AvantGT.prefab`, `TestTrack.unity`.
  - Fixed launch `D1 → D2 → D1` double-shift bug and stale Reset gear label. Verified live Unity PhysX: **0–100 = `3.30 s`**, **0–200 = `11.94 s`**, **Top Speed = `305 km/h`**.
  - Note: Gear ratios (`4.714 / 3.143 / 2.106 / 1.667 / 1.285 / 1.000 / 0.839 / 0.667`), reverse (`3.317`), and final drive (`3.204`) came from Audi MediaCenter search snippets; marked as estimates pending direct PDF URL confirmation.

- **Phase 2: Final controls, cameras & lights** (approved & committed `485b05c`)
  - Blender 5.3 split working copies (`SteeringWheel.glb`, `InteriorNoWheel.glb`, `Lights_Front.glb`, `Lights_Rear.glb`) under `Assets/Models/WorkingCopies/CarSplit/`.
  - `CarLightsController.cs`, `EnvironmentDayNight.cs` (Option A instant Day/Night), `WetRoadController.cs`, `CameraRigController.cs` (anti-clip Chase, speed FOV, hysteresis reverse view, Interior wheel rotation + low-res `256×128` RearViewScreen only when reversing).

## In Progress / Awaiting User Testing
- **Phase 3: Speedometer, minimap, full map & Pause Menu** *(built & compiled with 0 errors — awaiting user playtest & approval to commit)*
  - Generated original procedural textures in `Assets/Textures/UI/` (`SpeedoDial.png` 0–320 km/h, `SpeedoNeedle.png`, `CircleMask.png`, `CircleRing.png`, `PlayerArrow.png`) and `Assets/Textures/Minimap/TestTrack_PlaceholderMap.png` (exact 1:1 world-mapped pre-rendered placeholder, zero extra camera).
  - Added modular scripts: `SettingsManager.cs` (`PlayerPrefs` save/load for Graphics, Volume, Day/Night, Dry/Wet, Test Mode), `SpeedometerUI.cs`, `MinimapUI.cs`, `FullMapUI.cs`, `PauseMenuUI.cs`, and `OverdrivePhase3Builder.cs`.
  - Replaced temporary `Phase2DebugBar` with full `OverdriveUI` Canvas (`CanvasScaler` tuned for `16:9`, `16:10`, `21:9`, `4:3`).
  - Bottom-right dark circular speedometer (`0–320 km/h`, red speed needle, digital km/h, `D1–D8`/`N`/`R`, `ABS`/`ESP`/`TCS` lit only when active); bottom-left rotating circular minimap; `M` full map (pauses game); `Esc` Pause Menu (all 10 entries + working sub-panels).
  - Verified visually across `16:9`, `16:10`, `21:9`, `4:3`, Full Map, and Pause Menu; hid `TestModeHUD` while paused (`Time.timeScale == 0`) so it never overlaps menus or full map.

## Pending
- **Phase 4:** Map integration (chunks, colliders, surfaces, water/ocean plane, respawn paths, pre-rendered minimap texture).
- **Phase 5:** Freesound audio (3 options per key sound for user choice), pooled skid marks & smoke, graphics presets (Low/Med/High), **lower-detail car variant/LOD for Low settings** (e.g., hide hidden 28.8k-tri engine bay + simplified exterior mesh copy for Target B / Intel UHD 620), settings persistence, FPS counter, Credits screen, profiling & Windows build benchmark.

## Known Issues & Open Decisions
- **Blender confirmed installed:** Ready to split steering wheel and light meshes on a **working copy** of `car.glb` in Phase 2.
- **Lower-detail car for Low settings (Target B):** Current working copy is `287,067` tris (engine bay alone is `28,851` tris). Create a lower-detail car LOD / stripped-engine variant for Low graphics preset in Phase 5.
- **`map.glb` excluded from Git & builds:** Added `Assets/Models/map.glb` and `.meta` to `.gitignore` and kept out of `EditorBuildSettings` / scenes until Phase 4 licence decision.
- **CRITICAL (`map.glb` license — blocks Phase 4):** `map.glb` embedded metadata lists **`CC-BY-NC-ND-4.0`** (NoDerivatives). User needs to confirm: (A) local/personal only, (B) replace later with CC0/CC BY map, or (C) explicit permission.
- **Map features:** No railway/train/crossing found in `map.glb`; no global ocean plane; actual size at ×100 is `5.5 × 2.75 km`.
- **Car copy (`car.glb`) for Phase 2:** Steering wheel is merged into `Kit1_Interior_Geo_lodA` and lights are merged into `Kit1_Light_Geo_lodA`; needs Blender split on a working copy before Phase 2.
- **Trademark reminder:** Before any public release, review Audi name, logo, and RS6 Avant GT design trademark rules (brand name/logo are stored in `CarBrandConfigSO` for easy replacement).
- **Git vs. Plastic SCM:** `.plastic/` exists from Unity project creation and is left untouched (excluded via `.gitignore`).
- **Original files safety:** Never overwrite, delete, or move `Assets/Models/car.glb`, `Assets/Models/map.glb`, or their `.meta` files.
