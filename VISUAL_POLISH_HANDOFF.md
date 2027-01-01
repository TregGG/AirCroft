# AirCroft — Visual Polish, PBR & Release Handoff

> **Purpose:** Complete context handoff for the next chat session to continue AirCroft's **Visual Polish Director Roadmap (Phase 16A → 16E)** and subsequent Windows/Cross-Platform Release Packaging without re-auditing the codebase.

---

## 1. Current Git & Workspace State

- **Active Branch:** `feature/stylized-pbr` (branched from `main` at `dea1e1e`)
- **Unity Version:** `6000.3.11f1` (URP Forward+, Linear Color Space, HDR enabled, FishNet `4.7.5`, Input System `1.19.0`, Steamworks.NET P2P)
- **Workflow Rules (MUST FOLLOW — see `AGENTS.md`):**
  - **Plan first, always:** Confirm each phase design with the user before making edits.
  - **One phase at a time:** Execute only the approved phase, verify cleanly (compile/shader/visual/FPS), commit, and stop to confirm the next phase.
  - **Modularity & Multiplayer Safety:** Keep ALL visual polish, camera juice, VFX, and post-processing **100% client-side and decoupled** from FishNet networking, server authority, and flight physics.
  - **Cross-Platform Release Packaging:** Whenever packaging `Builds/Windows/`, always produce **both** a POSIX-compliant `.zip` (forward slashes `/` ONLY via `.NET ZipArchive`, NEVER PowerShell `Compress-Archive`; wrapped in `AirCroft/`, excluding `*_DoNotShip*`, verified `0` backslash entries) **and** a `.tar.gz` (`tar.exe -czf`).
- **Pending Release Note:** User built `Builds/Windows/` before branching `feature/stylized-pbr` (containing Minimalist UI v3 / Phase 14B + Tactical `COOLDOWN`/`DURATION` bars), and deferred GitHub Release packaging until after this visual polish branch is merged/ready.

---

## 2. What Was Already Completed (Phases 14 & 15A–15C)

### Minimalist UI v3 (Committed on `main` prior to branch)
- `Tools/AirCroft_UI_Studio.html` (+ Arch Linux packages `Builds/AirCroft_UI_Studio.zip` & `.tar.gz`).
- Unified 2-bar + 2-unique-chip telemetry across all 19 abilities:
  - **Basic / Secondary / Ultimate:** `DAMAGE` & `RANGE` bars + 2 unique stat chips.
  - **Tactical (`[SPC]`):** `COOLDOWN` & `DURATION` bars + 2 unique stat chips (`CD ...` top-right headline).
- Decluttered `Assets/UI/Screens/AirCroftRoot.uxml`, `Assets/UI/Styles/AirCroftScreens.uss`, and `Assets/Scripts/UI/AirCroftUIController.cs` (while preserving the live in-flight HUD per-slot range/lock footer `IN RANGE • 420M` / `ALIGN NOSE` / `OUT > 950M`).

### Stylized PBR Pass (Committed on `feature/stylized-pbr`)
- **`Assets/Shaders/AirCroft_StylizedPBR.shader` (`AirCroft/StylizedPBR`):**
  - Unity 6 URP `UniversalFragmentPBR` shader supporting both **Object-Space (`_CoordSpace = 0`)** for moving jets and **World-Space (`_CoordSpace = 1`)** for megacity concrete/steel (zero UV stretching across low-poly FBXs).
  - Includes Whiteout triplanar normal blending, packed Mask (`R=Metallic, G=AO, B=PanelEdge, A=Smoothness`), Fresnel rim sheen, ShadowCaster, DepthOnly, and optional **`_AeroSeamStrength`** (mirrored `|X|` aircraft-symmetric spine/wing-root/swept-chord seams).
  - Registered in `Assets/Editor/BuildVfxShaderEnsurer.cs` (`AlwaysIncludedShaders`).
- **`Assets/Shaders/AirCroft_CyberBuilding.shader` (`AirCroft/CyberBuilding`):**
  - Upgraded in Phase 15C so mullions, spandrels, piers, and roofs between glass windows sample real PBR maps (`_WallBaseMap`, `_WallBumpMap`, `_WallMaskMap`), with recessed window-frame bevels, inner sill/lintel AO, and subtle per-pane reflection tilt.
  - Wired across all **12 `Mat_Building_*` materials** (`Tex_CityConcrete` on Crimson/Gold towers; `Tex_CitySteel` on Cyan/Violet tech towers) in Night (`CyberArena`), Day (`CyberArena_Day`), and Sunset (`CyberArena_Sunset`).
- **`Assets/Editor/AirCroftPbrTextureGenerator.cs`:**
  - Procedural lossless seamless `1024×1024` PBR texture generator (Albedo + Sobel Normal + packed Mask PNGs) in:
    - `Assets/Textures/PBR/Jets/`: `Tex_JetAero_*` (sleek brushed aerospace composite — replaced earlier brick-tile `Tex_JetArmor`), `Tex_JetCarbon_*`, `Tex_JetCanopy_*`, `Tex_JetNozzle_*`.
    - `Assets/Textures/PBR/City/`: `Tex_CityConcrete_*` (precast brutalist slabs + tie-rod holes + seam AO), `Tex_CitySteel_*` (ribbed structural steel girders + bolted cross-beams).
  - Upgrades all **9 jet materials** in `Assets/Materials/CyberAssets/` and all **18 city concrete/steel materials** across `CyberArena`, `CyberArena_Day`, and `CyberArena_Sunset`.
  - Menu items under `AirCroft/Assets/Phase 15A..15C`.
- **Important Fixes & Guards Already Applied:**
  - Fixed `AirCroftJetVariantsSetup.cs` `MaterialsDir` (`Cyberpunk` → `CyberAssets`) so `Aircraft_CyberJet2.prefab` & `Aircraft_StealthWing.prefab` actually render their PBR materials instead of flat embedded FBX materials.
  - Guarded `GetOrCreateUrpLit` in both `AirCroftAssetIntegration.cs` and `AirCroftMegacityBuilder.cs` so rebuilding showcase/city scenes never resets `AirCroft/StylizedPBR` materials back to flat URP Lit.
- **Dedicated Inspection Scene (`Assets/Scenes/PbrShowcase.unity`):**
  - Built by `Assets/Editor/AirCroftPbrShowcaseBuilder.cs` + `Assets/Scripts/UI/PbrShowcaseController.cs`.
  - Shows all 3 playable jets, 15 PBR material swatch pairs (spheres + blocks), 8 hero skyscrapers, and 3 bridges/terminals.
  - Play-Mode controls: `RMB + WASD/Q/E` free-fly (`Shift` boost, `Scroll` speed), **`1 = DAY` / `2 = SUNSET` / `3 = NIGHT`** live lighting & city material swapper, **`F1–F4`** camera bookmarks.

---

## 3. Audited Rendering & Visual Architecture (Current Baseline)

| System | Exact File(s) | Current Audited State |
| :--- | :--- | :--- |
| **Color Space** | `ProjectSettings/ProjectSettings.asset` | Linear (`m_ActiveColorSpace: 1`) |
| **URP Pipeline Asset** | `Assets/Settings/PC_RPAsset.asset` | HDR On (`m_SupportsHDR: 1`), Depth + Opaque Textures On, 4-cascade `2048` soft shadows, **`m_ShadowDistance: 240`** *(too short for 2 km flight!)*, splits `0.123 / 0.293 / 0.536`. |
| **URP Renderer** | `Assets/Settings/PC_Renderer.asset` | Forward+ (`m_RenderingMode: 2`). `ScreenSpaceAmbientOcclusion` active, **`Downsample: 0` (full-res — expensive!)**, **`Radius: 0.3` (30 cm — invisible at flight scale!)**, `Intensity: 0.4`, `Falloff: 100`. |
| **Volume Profiles** | `Assets/Settings/SampleSceneProfile.asset`, `_Day.asset`, `_Sunset.asset` | Have `Tonemapping`, `Bloom`, `ColorAdjustments`, `Vignette`. Missing `SplitToning`, `FilmGrain`/dithering, and gameplay chromatic impulse. |
| **Scenes (3 Time-of-Day)** | `Assets/Scenes/SampleScene.unity` (Night), `SampleScene_Day.unity`, `SampleScene_Sunset.unity` | Exponential fog (`m_FogMode: 3`, flat distance, no height falloff). **0 Reflection Probes / no baked sky cubemaps** — custom `AirCroft_CyberSkybox.shader` does not populate glossy metallic reflections automatically! |
| **Custom Environment Shaders** | `Assets/Shaders/AirCroft_CyberSkybox.shader`, `AirCroft_CityMist.shader`, `AirCroft_CyberWater.shader`, `AirCroft_CyberRoadRibbon.shader`, `AirCroft_CyberLandDeck.shader` | Procedural shaders ready for height-fog in-scattering, wave normal swells/foam, and wet-asphalt specular streaks. |
| **Jet VFX** | `Assets/Scripts/Aircraft/AircraftThrusterVfx.cs`, `Assets/Shaders/AirCroft_ThrusterPlume.shader` | Has twin thruster cones + afterburner ignition pulse ring. **Missing:** G-load/AoA wingtip condensation vortices, layered Mach shock diamonds, and subtle nozzle heat-haze distortion. |
| **Chase Camera** | `Assets/Scripts/Aircraft/AircraftChaseCamera.cs` | Speed-based FOV lerp + scroll zoom + 360° free-look. **Missing:** trauma-based Perlin camera shake, banking lag/roll inertia, boost FOV punch, directional recoil/impact kick. |
| **Build Pipeline & Shader Safety** | `Assets/Editor/AirCroftBuildPipeline.cs`, `Assets/Editor/BuildVfxShaderEnsurer.cs` | One-click Windows 64-bit build (`AirCroft/Build/Build Windows 64-bit (Release)`) + copies `steam_appid.txt` + enforces `AlwaysIncludedShaders`. **Remember:** register any new custom shaders in `BuildVfxShaderEnsurer.cs`! |

---

## 4. Visual Polish Director Roadmap (Phase 16A → 16E)

*(Ordered strictly by physical/rendering dependency stack from `visual-polish-director`. Execute ONE phase at a time after confirming with the user!)*

### Phase 16A (`P0` — Tier 0/1): IBL Sky Reflections, Flight-Scale Shadows & Half-Res SSAO
- **Goal:** Give metallic PBR jets, canopies, and steel skyscrapers real Night/Day/Sunset sky reflections, eliminate `240m` mid-flight shadow pop-in, and fix SSAO scale while **improving GPU performance**.
- **Scope:**
  - `Assets/Settings/PC_RPAsset.asset`: Raise `m_ShadowDistance` `240 → 700` with cascade splits `0.06 / 0.18 / 0.45` (razor-sharp hero jet in Cascade 0, full canyon building shadows).
  - `Assets/Settings/PC_Renderer.asset`: Set SSAO `Downsample = 1` (half-res, ~4× cheaper), `Radius = 1.8`, `Falloff = 320`, `Intensity = 0.48`.
  - New `Assets/Editor/AirCroftReflectionProbeSetup.cs`: Bake 3 lightweight `256×256` HDR cubemaps from `AirCroft_CyberSkybox` (`Night`, `Day`, `Sunset`) into `Assets/Textures/PBR/Env/` and assign them via `RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom` (`customReflectionTexture`) across `SampleScene`, `SampleScene_Day`, `SampleScene_Sunset`, and `PbrShowcase` (plus wire into `PbrShowcaseController.ApplyTheme`!).
- **Optimization Guardrail:** Half-res SSAO saves ~1.5–2 ms GPU; static `256×256` HDR cubemaps cost **0 ms/frame** at runtime.
- **Verification:** Zero compile/shader errors; glossy jet canopies & steel towers reflect real Sunset/Day/Night horizons; smooth building shadows past 500m.

### Phase 16B (`P1` — Tier 1/2): Aerial Perspective Height Fog + Water & Wet-Road Specular Pass
- **Goal:** Add altitude-falloff canyon haze + sun-direction in-scattering and upgrade Victoria Bay water + wet canyon roads.
- **Scope:**
  - Upgrade `Assets/Shaders/AirCroft_CityMist.shader`, `AirCroft_CyberWater.shader`, `AirCroft_CyberRoadRibbon.shader`, and `AirCroft_CyberLandDeck.shader`:
    - Height-based canyon haze & sun-angle glow (thick atmospheric mood in low canyons, crisp high-altitude dogfight sky).
    - Multi-octave scrolling wave swells, Fresnel sky reflection, sunlit/neon specular sparkles, and shoreline/crest foam on `AirCroft_CyberWater.shader`.
    - Wet-asphalt micro-normal & puddle roughness streaks reflecting neon trims on `AirCroft_CyberRoadRibbon.shader` and `AirCroft_CyberLandDeck.shader`.
- **Optimization Guardrail:** Analytic/shared-tile fragment math only — zero extra planar reflection render passes.
- **Verification:** Zero shader errors across Night, Day, and Sunset; readable water & roads at 300 m/s with strong horizon depth separation.

### Phase 16C (`P1` — Tier 3): Hero Flight VFX — Wingtip Vortices, Mach Shock Diamonds & Heat Haze
- **Goal:** Signature high-G aerial visuals on all 3 playable jets.
- **Scope:**
  - `Assets/Scripts/Aircraft/AircraftThrusterVfx.cs`: Add G-load / angular-velocity driven **Wingtip Condensation Vortices** (soft swirling vapor ribbons triggered in hard banks & Cobra Snap-Turns), layered **Mach Shock Diamonds** inside Afterburner/Overdrive plumes, and subtle **Exhaust Heat Haze** distortion billboard behind active nozzles using URP's already-enabled `_CameraOpaqueTexture`.
  - Upgrade `Assets/Shaders/AirCroft_ThrusterPlume.shader` + create `Assets/Shaders/AirCroft_HeatHaze.shader` (register in `BuildVfxShaderEnsurer.cs`!).
- **Optimization Guardrail:** Zero per-frame GC allocations; cleanly fade vortices, shock diamonds, and heat haze to `0` beyond `180m` camera distance.
- **Verification:** Hard turns/Cobra emit crisp wingtip vapor; Afterburner/Overdrive shows glowing Mach diamonds + subtle exhaust shimmer; zero distant overdraw cost.

### Phase 16D (`P1` — Tier 4): Dynamic Camera Feel ("Juice") & Combat Impact Sync
- **Goal:** Visceral, responsive flight & combat feel — **100% client-side, zero physics/network coupling**.
- **Scope:**
  - `Assets/Scripts/Aircraft/AircraftChaseCamera.cs`: Trauma-based Perlin rotational/positional camera shake, subtle banking lag/roll inertia, afterburner/boost FOV punch spring, and directional recoil/impact kick.
  - Subscribe cleanly to local events (autocannon fire, rocket/missile launch, afterburner/overdrive, Cobra/Blink, hit-taken, kill confirm, nearby blast).
  - Add a **Camera Shake (`0%–100%`)** toggle/slider in Settings & Pause UI (`AirCroftRoot.uxml` + `AirCroftUIController.cs`) persisted via `PlayerPrefs`.
- **Optimization Guardrail:** Pure O(1) client-side math (`< 0.02 ms` CPU, zero allocations).
- **Verification:** Smooth non-jittery Perlin shake; `0%` slider disables all shake; zero FishNet desync.

### Phase 16E (`P2` — Tier 3 + Optimization): Final Color Grading, Dithering & Graphics Quality Presets
- **Goal:** Remove 8-bit sky/fog banding, harmonize final Night/Day/Sunset filmic grading, and add a `LOW / MED / HIGH` Graphics Quality selector in Settings.
- **Scope:**
  - `Assets/Settings/SampleSceneProfile.asset`, `_Day.asset`, `_Sunset.asset`: Enable `SplitToning`, subtle `FilmGrain`/dithering, final calibrated Bloom scatter/threshold, and tasteful brief Chromatic Aberration pulse on EMP/Phase Blink.
  - Add `GRAPHICS QUALITY: LOW / MED / HIGH` toggle in Settings/Pause UI scaling SSAO, Shadow Distance, and VFX fade distance cleanly.
  - Profile heaviest view (canyon + water + clouds + active VFX) against 60–120 FPS budget, then merge `feature/stylized-pbr` → `main`, build `Builds/Windows/AirCroft.exe`, and package POSIX `.zip` (`0` backslashes) + `.tar.gz`.

---

## 5. Quick Start Prompt for the Next Chat

Paste this to resume immediately:
> *"Read `VISUAL_POLISH_HANDOFF.md` and `AGENTS.md`. We're on branch `feature/stylized-pbr`. Let's confirm and execute **Phase 16A (IBL Sky Reflections, 700m Flight Shadows & Half-Res SSAO)**."*
