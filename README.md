<div align="center">

  <img src="Public/logo.png" alt="Overdrive Logo" width="120" />

  <h1>Aryan Kumar Gupta | Overdrive</h1>

  <p><strong>An open-world car-driving game built in Unity</strong></p>

  <p>
    <img src="https://img.shields.io/badge/Unity-6.5-000000?style=for-the-badge&logo=unity&logoColor=white" alt="Unity 6.5" />
    <img src="https://img.shields.io/badge/C%23-239120?style=for-the-badge&logo=dotnet&logoColor=white" alt="C#" />
    <img src="https://img.shields.io/badge/URP-17.5-4B5563?style=for-the-badge&logo=unity&logoColor=white" alt="URP 17.5" />
    <img src="https://img.shields.io/badge/DirectX-12-107C10?style=for-the-badge" alt="DirectX 12" />
    <img src="https://img.shields.io/badge/Windows-0078D6?style=for-the-badge" alt="Windows" />
    <img src="https://img.shields.io/badge/Git_LFS-F64935?style=for-the-badge&logo=gitlfs&logoColor=white" alt="Git LFS" />
    <img src="https://img.shields.io/badge/Blender-F5792A?style=for-the-badge&logo=blender&logoColor=white" alt="Blender" />
  </p>

  <p><em>Cruise a streamed city map, switch cameras on the fly, and chase the horizon from dawn to night.</em></p>

</div>

---

## <a id="table-of-contents"></a>📑 Table of Contents

- [🎬 Preview](#preview)
- [🎮 About the Game](#about-the-game)
- [✨ Key Features](#key-features)
- [⌨️ Controls](#controls)
- [⚙️ How It Works](#how-it-works)
- [🧰 Tech Stack](#tech-stack)
- [📁 Project Structure](#project-structure)
- [🚀 Getting Started](#getting-started)
- [📊 Performance](#performance)
- [📜 Credits and Licences](#credits-and-licences)
- [📬 Contact and Connect](#contact-and-connect)

---

## <a id="preview"></a>🎬 Preview

<table width="100%" align="center">
  <tr>
    <td colspan="2" align="center">
      <a href="Public/Videos/overdrive_demo.gif">
        <img src="Public/Videos/overdrive_demo.gif" alt="Overdrive gameplay demo" width="100%" />
      </a>
      <br />
      <sub>1. Gameplay demo</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <a href="Public/Screenshots/01_menu.webp">
        <img src="Public/Screenshots/01_menu.webp" alt="Overdrive main menu" width="100%" />
      </a>
      <br />
      <sub>2. Main menu garage view</sub>
    </td>
    <td width="50%" align="center">
      <a href="Public/Screenshots/02_settings.webp">
        <img src="Public/Screenshots/02_settings.webp" alt="Overdrive settings window" width="100%" />
      </a>
      <br />
      <sub>3. Settings menu</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <a href="Public/Screenshots/03_game.webp">
        <img src="Public/Screenshots/03_game.webp" alt="Overdrive open-world driving" width="100%" />
      </a>
      <br />
      <sub>4. Open-world driving with HUD</sub>
    </td>
    <td width="50%" align="center">
      <a href="Public/Screenshots/04_map.webp">
        <img src="Public/Screenshots/04_map.webp" alt="Overdrive full-screen interactive map" width="100%" />
      </a>
      <br />
      <sub>5. Interactive full map and legend</sub>
    </td>
  </tr>
</table>

---

## <a id="about-the-game"></a>🎮 About the Game

Overdrive is a single-player 3D open-world car-driving game built with Unity 6.5 (`6000.5.1f1`) and the Universal Render Pipeline (URP). You drive a detailed Audi RS6 Avant GT across a streamed 3D city map with chunk-based loading, an interactive GPS map with road-following routes, a 20-minute day-night cycle, working car lighting, surface-aware tyre effects, layered engine audio, and a glossy stylized UI paired with realistic 3D visuals.

---

## <a id="key-features"></a>✨ Key Features

- **Driving & Car Physics**
  - Modular sim-cade controller built on Unity `Rigidbody` and `WheelCollider` components, tuned through ScriptableObjects (`RS6AvantGT_Spec.asset`, `SurfaceGrips.asset`).
  - Toggleable engine start/stop state, automatic 8-speed drivetrain with reverse and neutral labels, steering/suspension wheel alignment, non-spinning brake calipers, and quick road reset.
  - Pooled skid marks and surface-aware tyre particles (smoke, dust, debris, grass, and spray) via `TyreEffectsManager`.
- **Cameras**
  - Three camera modes cycled with `C`:
    - **Chase**: damped yaw follow, `SphereCast` anti-clipping collision avoidance, speed-based FOV scaling, and delayed reverse swing.
    - **Free**: 360° mouse or gamepad right-stick orbit with idle auto-recenter while driving, anti-clipping, and speed FOV.
    - **Interior**: fixed cockpit mount, animated steering wheel synced to front wheel angle, and a low-resolution `256×128` rear-view camera screen rendered only while reversing.
  - Interactive garage car display on the main menu that rotates 360° horizontally with mouse drag.
- **Open-World Map & GPS Route**
  - Streamed world built from **25** map chunk prefabs loaded and unloaded around the car with distance hysteresis (1 chunk per frame amortized) and pooled inactive chunk objects (`ChunkStreamer`).
  - Water and out-of-bounds respawn system (`WaterRespawnTrigger`) that returns the car to the nearest road point from `RespawnPathDataSO`.
  - Heading-up circular minimap using a pre-rendered texture with live route overlay and clamped waypoint icon.
  - North-up full-screen interactive map with smooth mouse-wheel zoom toward the cursor, tiled high-resolution map support, drag/keyboard panning, landmarks, legend, and single waypoint placement.
  - A* road-following GPS route calculation (`MapRoadGraphSO` and `WaypointManager`) with off-route recalculation, arrival auto-clear (~15 m), distance readout, and a translucent 3D waypoint beacon (`WaypointBeacon3D`).
- **Day-Night Cycle & Lights**
  - Smooth 20-minute continuous 24-hour sky and lighting cycle (`EnvironmentDayNight`) starting at 07:00, with three selectable modes: **Auto Cycle**, **Always Day** (11:00), and **Always Night** (22:00). Pauses cleanly when the game is paused.
  - Manual headlight cycle (`L`: Off → Low Beam → High Beam → Off), momentary high-beam flash (`F`), tail/brake/reverse lights, emissive lenses, and Fresnel volumetric headlight beam cones (`CarLightsController`).
- **Audio**
  - Dual-voice equal-power crossfading loop playback (`CarAudioController`) for seamless RPM, wind, and skid audio without click seams.
  - Engine start/stop, idle/low/high RPM, gear shift, reverse whine, horn, bump/crash, road/wind noise, tyre skid, and UI button click SFX (`Assets/Audio/`).
  - Persistent 2D looping menu/pause music player (`MenuMusicPlayer`) that stays active while gameplay audio is paused and fades smoothly over ~0.5 s.
  - Five volume controls: Master, Music, Engine, Effects, and Ambient.
- **UI & Menus**
  - Custom chunky, glossy UI built with **Titan One** font and reusable UI prefabs (`Assets/Prefabs/UI/`).
  - Main Menu with player profile bar (editable name, persistent 5-digit ID, and real-time driving XP at 1 XP per 60 seconds of active driving), garage view, **Controls**, **New Game**, **Continue**, and **Settings**.
  - Loading screen flow (`GameFlowManager`) that blocks input and audio until chunks, colliders, camera, and UI are ready.
  - Pause Menu with blurred backdrop and two centered tabs (**MAP** and **SETTINGS**), confirmation popups for destructive actions, and a live Controls window populated directly from the Input Actions asset.
  - Analog/digital speedometer (`0–320 km/h`) with gear indicator and Low/High beam icon, plus toggleable FPS/frame-time counter (`F3`).
- **Saving**
  - Atomic JSON save/load (`overdrive_save.json` in `Application.persistentDataPath`) via `GameSaveManager`: saves car position and rotation, time of day and mode, and active waypoint. Validates saves against flipped, airborne, underwater, or corrupt states, and auto-saves every 30 s while driving and on quit.
  - Settings (`SettingsManager`) and player profile/XP (`PlayerProfileManager`) persist via `PlayerPrefs`.
- **Graphics Presets**
  - Three dedicated URP pipeline presets (**Low**, **Medium**, **High**) with matching Global Volume profiles, anti-aliasing modes, layer culling distances, chunk streaming radii, particle quality scaling, and car mesh/reflection probe LOD switching.

---

## <a id="controls"></a>⌨️ Controls

Driving bindings are read from `Assets/Settings/OverdriveControls.inputactions` (`Driving` action map). Extra UI/camera keys come directly from `FpsCounterUI.cs`, `FullMapUI.cs`, and `GarageCarDisplay.cs`.

### Driving & Car Controls

| Action | Keyboard / Mouse | Gamepad |
| --- | --- | --- |
| Accelerate | `W` / `Up Arrow` | Right Trigger |
| Brake / Reverse | `S` / `Down Arrow` | Left Trigger |
| Steer | `A` / `D` or `Left` / `Right Arrow` | Left Stick (X) |
| Handbrake | `Space` | South Button |
| Reset car to road | `R` | Select |
| Engine start / stop | `I` | — |
| Cycle headlights (Off / Low / High) | `L` | — |
| High-beam flash (hold) | `F` | — |
| Horn (hold) | `H` | — |
| Cycle camera (Chase / Free / Interior) | `C` | — |
| Orbit camera (Free view) | Mouse movement | Right Stick |
| Open / close full map | `M` | — |
| Pause menu / back | `Esc` | — |
| Toggle FPS counter | `F3` | — |

### Full Map & Main Menu Controls

| Context | Action | Input |
| --- | --- | --- |
| Full Map | Pan map | Left-click drag, `WASD`, or Arrow keys |
| Full Map | Zoom toward cursor | Mouse wheel |
| Full Map | Set / remove waypoint | Right-click or `Enter` (at crosshair) |
| Full Map | Recenter on car | `C` |
| Main Menu | Rotate garage car horizontally | Left-click drag on car (outside UI) |

---

## <a id="how-it-works"></a>⚙️ How It Works

Each core system is isolated under `Assets/Scripts/` and communicates through C# events and ScriptableObject configs. `GameFlowManager` controls transitions between Main Menu, Loading, and Playing, while `CarInputReader` gates driving inputs when menus or the full map are open.

```mermaid
flowchart LR
    Input["CarInputReader<br/>(Input System)"] --> Physics["CarController &<br/>CarDrivetrain"]
    Input --> Cam["CameraRigController<br/>(Chase / Free / Interior)"]
    Input --> UI["UI & Menus<br/>(HUD, FullMapUI, Pause)"]
    Physics --> Chunks["ChunkStreamer<br/>(25 Map Chunks)"]
    Physics --> Effects["Audio & Tyre Effects"]
    Physics --> Save["GameSaveManager<br/>(JSON + PlayerPrefs)"]
    UI --> Save
    UI --> Waypoint["WaypointManager<br/>(A* Road Graph)"]
    Waypoint --> UI
    Waypoint --> Save
```

---

## <a id="tech-stack"></a>🧰 Tech Stack

| Technology | Used For |
| --- | --- |
| **Unity `6000.5.1f1`** | Game engine, PhysX `WheelCollider` physics, UI Canvas, audio, and Windows x64 builds |
| **C#** | Runtime gameplay systems, UI controllers, and Unity Editor builder scripts |
| **Universal Render Pipeline (URP `17.5.0`)** | Rendering, custom shaders, lighting, post-processing, and Low/Medium/High quality presets |
| **Input System (`1.19.0`)** | Keyboard, mouse, and gamepad bindings via `OverdriveControls.inputactions` |
| **glTFast (`6.22.0`)** | Importing `.glb` 3D car and split model assets |
| **TextMesh Pro / uGUI (`2.5.0`)** | Crisp SDF typography, HUD, speedometer, minimap, full map, and stylized menus |
| **Blender** | Offline mesh splitting and working-copy preparation (car interior/lights/steering wheel and map chunks) |
| **Git & Git LFS** | Version control and large binary asset storage (`.glb`, `.png`, `.wav`, `.obj`, etc.) |

---

## <a id="project-structure"></a>📁 Project Structure

```text
Overdrive/
├── Assets/
│   ├── Audio/                  # 14 WAV audio files (engine, SFX, UI, menu music)
│   ├── Docs/                   # UI design system doc (DESIGN.md)
│   ├── Images/                 # Source logo, menu/settings artwork
│   ├── Materials/              # Car, UI, and local-only map materials
│   ├── Models/                 # car.glb, CarSplit/CarLOD/CarMeshes (map.glb is git-ignored)
│   ├── Prefabs/                # RS6AvantGT car prefab, reusable UI prefabs (MapChunks git-ignored)
│   ├── Scenes/                 # SampleScene.unity (OpenWorld.unity is git-ignored)
│   ├── ScriptableObjects/      # Car, camera, audio, day-night configs (Map/ git-ignored)
│   ├── Scripts/
│   │   ├── Audio/              # Crossfade car audio, menu music, UI click SFX
│   │   ├── Camera/             # Chase, Free, Interior camera rig and config
│   │   ├── Car/                # CarController, drivetrain, specs, surface grips
│   │   ├── Editor/             # Scene, UI, map, audio, and graphics builder tools
│   │   ├── Effects/            # Pooled skid marks and surface-aware tyre particles
│   │   ├── Input/              # CarInputReader and cursor lock helper
│   │   ├── Lights/             # Headlights, brake/reverse lights, day-night cycle
│   │   ├── Map/                # Chunk streaming, A* road graph, waypoints, respawn
│   │   ├── Settings/           # Save manager, profile/XP, settings, graphics presets
│   │   └── UI/                 # Main menu, loading, pause, map, HUD, FPS counter
│   ├── Settings/               # Input actions, URP assets, Low/Med/High Presets/
│   ├── Shaders/                # AtmosphericSky, FoliageCutout, VolumetricHeadlightBeam
│   ├── Textures/               # Textures (Minimap OpenWorld map images are git-ignored)
│   └── UI/                     # Titan One font, SDF assets, and UI sprites
├── Packages/
│   └── manifest.json           # Unity package dependencies
├── ProjectSettings/            # Unity editor, quality, graphics, and build settings
├── Public/
│   ├── logo.png                # README logo (copied from Assets/Images/logo.png)
│   ├── Screenshots/            # 01_menu, 02_settings, 03_game, 04_map (.webp)
│   └── Videos/                 # overdrive_demo.gif
├── .gitattributes              # Git LFS tracking rules
├── .gitignore                  # Excludes Unity cache, builds, and ND-licensed map assets
├── CREDITS.md                  # Third-party asset credits and licences
├── PROGRESS.md                 # Development progress log
└── README.md                   # This file
```

---

## <a id="getting-started"></a>🚀 Getting Started

### Requirements

- **Unity `6000.5.1f1 (0d9463e84828)`** (exact version from `ProjectSettings/ProjectVersion.txt`)
- **Git** and **Git LFS**
- **Windows 64-bit**

> **Important:** To respect the `CC-BY-NC-ND-4.0` (NoDerivatives) licence of the world map model, the map source file and all generated open-world files are excluded by `.gitignore`. A **fresh clone is not fully playable** without supplying those local-only files yourself:
> - `Assets/Models/map.glb` (and `.meta`)
> - `Assets/Models/WorkingCopies/MapSplit/` (and `.meta`)
> - `Assets/Prefabs/MapChunks/` (and `.meta`)
> - `Assets/Materials/Map/` (and `.meta`)
> - `Assets/Textures/Minimap/OpenWorld_Map.png`, `OpenWorld_Map_HD.png`, `OpenWorldTiles/` (and `.meta`)
> - `Assets/ScriptableObjects/Map/` (and `.meta`)
> - `Assets/Scenes/OpenWorld.unity` (and `.meta`)

### Setup & Run

1. Install Git LFS and clone the repository:
   ```bash
   git lfs install
   git clone <repository-url>
   cd Overdrive
   git lfs pull
   ```
2. Open **Unity Hub**, click **Add → Add project from disk**, and select the `Overdrive` folder using Unity **`6000.5.1f1`**.
3. If you have the local open-world assets in place, open `Assets/Scenes/OpenWorld.unity`. (This is the sole enabled scene in `ProjectSettings/EditorBuildSettings.asset`.)
4. Press **Play** in the Unity Editor.

### Building for Windows (64-bit)

1. Go to **File → Build Profiles** (or **Build Settings**).
2. Confirm **Windows** (`x86_64`) is selected and `Assets/Scenes/OpenWorld.unity` is checked.
3. Click **Build** and choose an output folder (for example, `Builds/Overdrive_Local/`, which is git-ignored).

---

## <a id="performance"></a>📊 Performance

Overdrive is tuned with **integrated GPUs (iGPUs)** in mind (using Forward rendering, disabling MSAA+SMAA stacking, keeping low-cost bloom filtering, hiding the unseen 28.8k-triangle engine bay, and swapping to lower-detail car meshes where appropriate). Render scale stays at `1.0` across all presets to keep UI and edges sharp.

The project targets two baseline hardware configurations noted during development (press `F3` in-game to toggle the live FPS and frame-time overlay):
- **Target A:** `1080p` Medium preset
- **Target B:** `720p` Low preset

| Setting | Low | Medium | High |
| --- | --- | --- | --- |
| URP Asset | `Overdrive_Low_RP.asset` | `Overdrive_Med_RP.asset` | `Overdrive_High_RP.asset` |
| Render Scale | `1.0` | `1.0` | `1.0` |
| HDR / MSAA | On / Off | On / Off | On / Off |
| Anti-Aliasing | FXAA (Low) | SMAA (Medium) | SMAA (High) |
| Texture Mipmap Limit | `1` (half-res world) | `0` (full-res) | `0` (full-res) |
| Anisotropic Filtering | Disabled | Enabled | Force Enabled |
| Main Light Shadowmap | `1024` | `2048` | `2048` |
| Shadow Distance / Cascades | `32 m` / `1` | `60 m` / `2` | `90 m` / `4` |
| Camera Far Clip | `820 m` | `1350 m` | `1850 m` |
| Layer Cull (Props / Foliage / Buildings) | `110 / 190 / 650 m` | `200 / 340 / 1100 m` | `300 / 480 / 1550 m` |
| Chunk Load / Unload Radius | `480 / 620 m` | `660 / 840 m` | `840 / 1080 m` |
| Tyre Particle Quality Scale | `0.45×` | `0.90×` | `1.20×` |
| Car Reflection Probe | Disabled | Realtime (`128`, sliced) | Realtime (`256`, sliced) |
| Car Exterior Detail | Low-LOD mesh (`<100k` tris) | Full exterior mesh | Full exterior mesh |

---

## <a id="credits-and-licences"></a>📜 Credits and Licences

This repository does **not** carry an open-source licence (such as MIT). All third-party assets retain their own respective licences listed below. Audi names, logos, and vehicle trade dress belong to their respective owner.

### 3D Models

| Asset | Title | Author | Source | Licence |
| --- | --- | --- | --- | --- |
| Player Vehicle (`Assets/Models/car.glb`) | 2024 Audi RS6 Avant GT | [Ddiaz Design](https://sketchfab.com/ddiaz-design) | [Sketchfab](https://sketchfab.com/3d-models/2024-audi-rs6-avant-gt-85ccb4a2903e4eeab4c8298a8fa4e39f) | [CC-BY-NC-SA-4.0](https://creativecommons.org/licenses/by-nc-sa/4.0/) |
| World Map (`Assets/Models/map.glb`, local-only) | drive for speed - map | [amogusstrikesback2](https://sketchfab.com/amogusstrikesback2) | [Sketchfab](https://sketchfab.com/3d-models/drive-for-speed-map-69235d34307f4df894492f13d8dded93) | [CC-BY-NC-ND-4.0](https://creativecommons.org/licenses/by-nc-nd/4.0/) |

> **Car modifications:** Working copies are scaled `×100`, with wheel/caliper sub-meshes merged and interior/lights/steering wheel split for runtime animation. The original `car.glb` is untouched.
> **Map licence note:** `map.glb` carries a **NoDerivatives (`ND`)** licence. It and all derived assets are kept local-only and excluded from Git so modified/split versions are not publicly distributed.

### Fonts

| Asset | Title | Author | Source | Licence |
| --- | --- | --- | --- | --- |
| `Assets/UI/Fonts/TitanOne/TitanOne-Regular.ttf` | Titan One | [Rodrigo Fuenzalida](https://github.com/google/fonts/tree/main/ofl/titanone) | [Google Fonts](https://fonts.google.com/specimen/Titan+One) | SIL Open Font License 1.1 (`Assets/UI/Fonts/TitanOne/OFL.txt`) |

### Audio (`Assets/Audio/`)

| File | Author / Source | Licence |
| --- | --- | --- |
| `music.wav` (Menu & Pause Music) | source not recorded | to be verified before public release |
| `button_click.wav` | source not recorded | to be verified before public release |
| `car_bump.wav` | source not recorded | to be verified before public release |
| `car_crash.wav` | source not recorded | to be verified before public release |
| `car_horn.wav` | source not recorded | to be verified before public release |
| `engine_high_rpm.wav` | source not recorded | to be verified before public release |
| `engine_idle.wav` | source not recorded | to be verified before public release |
| `engine_low_rpm.wav` | source not recorded | to be verified before public release |
| `engine_start.wav` | source not recorded | to be verified before public release |
| `engine_stop.wav` | source not recorded | to be verified before public release |
| `gear_shift.wav` | source not recorded | to be verified before public release |
| `reverse_whine.wav` | source not recorded | to be verified before public release |
| `road_wind_noise.wav` | source not recorded | to be verified before public release |
| `tire_skid.wav` | source not recorded | to be verified before public release |

---

## <a id="contact-and-connect"></a>📬 Contact and Connect

<div align="center">

  <h3>Aryan Kumar Gupta</h3>
  <p>Software Engineer &amp; AI Enthusiast</p>

  <p>
    <a href="mailto:contact.aryankgupta@gmail.com"><img src="https://img.shields.io/badge/Email-contact.aryankgupta%40gmail.com-D14836?style=for-the-badge&logo=gmail&logoColor=white" alt="Email" /></a>
    <a href="https://linkedin.com/in/aryankumargupta04"><img src="https://img.shields.io/badge/LinkedIn-0077B5?style=for-the-badge&logo=linkedin&logoColor=white" alt="LinkedIn" /></a>
    <a href="https://github.com/aryankumar-04"><img src="https://img.shields.io/badge/GitHub-181717?style=for-the-badge&logo=github&logoColor=white" alt="GitHub" /></a>
    <a href="https://x.com/aryankumar_04"><img src="https://img.shields.io/badge/X-000000?style=for-the-badge&logo=x&logoColor=white" alt="X" /></a>
  </p>

</div>
