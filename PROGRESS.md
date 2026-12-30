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

- **Phase 3: Speedometer, minimap, full map & Pause Menu** (approved & committed `9a748f2`)
  - Original procedural UI dial/needle/mask/ring/arrow textures + placeholder TestTrack map.
  - `SettingsManager.cs` (`PlayerPrefs`), `SpeedometerUI.cs`, `MinimapUI.cs`, `FullMapUI.cs`, `PauseMenuUI.cs`, `OverdrivePhase3Builder.cs`.
  - Visually verified `16:9`, `16:10`, `21:9`, `4:3`, Full Map, and Pause Menu.

## In Progress / Awaiting User Testing
- **Phase 4: Open World map integration** *(built locally & verified with 0 errors — awaiting user playtest & approval to commit scripts)*
  - **All derived `map.glb` assets stay local-only (gitignored):** `Assets/Models/WorkingCopies/MapSplit/`, `Assets/Prefabs/MapChunks/`, `Assets/Materials/Map/`, `OpenWorld_Map.png`, `OpenWorld_RespawnPaths.asset`, and `OpenWorld.unity` are excluded from Git (and `OpenWorld.unity` is not yet added to Build Settings) pending final licence decision.
  - Used **Blender 5.3** (read-only on `map.glb`) to scale `×100` (`5,495 × 2,750 × 91 m`) and split/combine **26,779 nodes / 12,103 unique meshes** into **25 clean `400 m × 400 m` chunk GLBs** (~200 combined meshes total!), plus **854 road respawn points**.
  - Added modular scripts: `RespawnPathDataSO.cs`, `ChunkStreamer.cs` (load `680 m`, unload `880 m`, hysteresis, amortized 1 chunk/frame), `WaterRespawnTrigger.cs` (water + off-map Y/bounds respawn on nearest road facing along it), and `OverdrivePhase4Builder.cs`.
  - Baked razor-sharp **`OpenWorld_Map.png`** (`1024×1024` orthographic render of real 3D city chunks — zero extra runtime camera!), converted `Vegetation` to **Alpha-Clipped Cutout** with shadow-casting OFF, added `MeshCollider` + `SurfaceTag` (`Road`, `Dirt`, `Grass`), added `OceanWaterPlane` at `Y = -0.85 m` with trigger respawn.
  - Updated `CameraRigController.cs` to snap behind the car on `Awake()` so frame 1 never starts underground.
  - Verified live Play Mode city screenshot (`(0, 0.35, 52)` boulevard spawn) matching minimap, roundabout, stadium, park, and buildings cleanly with **0 errors**.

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
