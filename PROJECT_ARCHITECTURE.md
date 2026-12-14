# AirCroft — Master Architecture & Feature-to-File Reference

> **Purpose:** Exhaustive, zero-guesswork lookup guide to **every feature, script, UI screen, shader, 3D model, audio cue, prefab, scene, ScriptableObject, and Editor tool** in AirCroft. Check the Quick Feature Lookup table first to jump straight to the exact file(s) owning any system.

---

## 1. Quick Lookup: "Where Is Feature X?"

| Feature / System | Primary File(s) | Key Entry Points / Assets |
|---|---|---|
| **Flight physics & 2 km altitude ceiling** | `Assets/Scripts/Aircraft/AircraftFlightMath.cs`, `Assets/Scripts/Aircraft/AircraftStatsSO.cs` | `AircraftFlightMath.Step(...)`, `MaxAltitude = 2000`, `Assets/Settings/DefaultAircraftStats.asset` |
| **Controller / Gamepad input & hot-switching** | `Assets/Scripts/Aircraft/AirCroftInput.cs`, `Assets/Scripts/Aircraft/AirCroftGamepadHaptics.cs` | `AirCroftInput.Poll()`, radial deadzones, `InvertPitchY`, dual-motor `AirCroftGamepadHaptics` (`RumbleEnabled`), virtual menu cursor |
| **FishNet aircraft prediction, input & modifiers** | `Assets/Scripts/Aircraft/NetworkAircraft.cs`, `Assets/Scripts/Aircraft/FlightModifier.cs` | `PerformReplicate`, `CreateReconcile`, `ServerTeleport`, `BeginCobraTurnServer`, `IsEmpShocked` |
| **Chase camera, scroll zoom & Hold `C` 360° Free-Look** | `Assets/Scripts/Aircraft/AircraftChaseCamera.cs`, `Assets/Scripts/Abilities/NetworkAbilityLoadout.cs` | `IsFreeAiming`, `FreeAimDirection`, `_manualFreeLookHeld` (`[C]` key) |
| **Building / ground / water crash collisions** | `Assets/Scripts/Aircraft/NetworkAircraft.cs`, `Assets/Scripts/Combat/AirCroftLayers.cs`, `Assets/Editor/AirCroftMegacityBuilder.cs` | `EnvironmentCollisionRadius = 2.6f`, `AirCroftLayers.EnvironmentMask` (Layer 6), `SubdivideLargeTriangles` |
| **Standalone build MeshCollider Read/Write safeguard** | `Assets/Editor/BuildVfxShaderEnsurer.cs` | `EnsureEnvironmentMeshesReadable()` (runs automatically in `OnPreprocessBuild`) |
| **3 playable jets & jet catalog** | `Assets/Scripts/Aircraft/AircraftCatalogSO.cs`, `Assets/Resources/AircraftCatalog.asset`, `Assets/Editor/AirCroftJetVariantsSetup.cs` | `Aircraft.prefab`, `Aircraft_CyberJet2.prefab`, `Aircraft_StealthWing.prefab` |
| **Jet engine plumes, wingtip & thruster trails** | `Assets/Scripts/Aircraft/AircraftThrusterVfx.cs`, `Assets/Shaders/AirCroft_ThrusterPlume.shader`, `Assets/Shaders/AirCroft_EmissiveTrail.shader` | Baked 4-socket engine/wing trails per jet prefab |
| **4-slot Cyberdeck ability controller** | `Assets/Scripts/Abilities/NetworkAbilityLoadout.cs`, `Assets/Scripts/Abilities/AbilityRegistrySO.cs` | `[LMB]` Basic, `[RMB]` Secondary, `[Space]` Tactical, `[E]` Ultimate; `QueueNextRespawnAbilityServerRpc` |
| **Ability stats & live telemetry chips** | `Assets/Scripts/Abilities/AbilityDefinitionSO.cs`, `Assets/Scripts/Abilities/Types/*.cs`, `Assets/Settings/Abilities/*.asset` | `FillTelemetryChips(List<string>)`, `BaseParams`, `_description` |
| **Autocannon & Railgun ballistics + lag rollback** | `Assets/Scripts/Combat/ServerBallisticManager.cs`, `Assets/Scripts/Combat/AircraftRollbackHistory.cs` | `SpawnRoundServer`, swept ray/sphere hits + wall impact sparks |
| **Rockets, Homing, Manual, Shock & Swarm missiles** | `Assets/Scripts/Combat/NetworkRocketProjectile.cs` | `SteerHomingServer`, `ComputeBuildingAvoidanceDirectionServer`, `DetonateServer` |
| **Smart homing missile building avoidance** | `Assets/Scripts/Combat/NetworkRocketProjectile.cs` | `ComputeBuildingAvoidanceDirectionServer(...)` (`_enableObstacleAvoidance = true`, `_environmentCollisionRadius = 0.75f`) |
| **Phase Blink `0.5s` missile lock break & re-lock** | `Assets/Scripts/Abilities/Types/PhaseBlinkAbilitySO.cs`, `Assets/Scripts/Combat/NetworkRocketProjectile.cs` | `_missileRelockDelaySeconds = 0.5f`, `SuspendHomingLocksOnServer(...)` |
| **Permanent missile lock break (Stealth / Rewind)** | `Assets/Scripts/Combat/NetworkRocketProjectile.cs`, `Assets/Scripts/Abilities/NetworkAbilityLoadout.cs` | `BreakHomingLocksOnServer(...)` (also cancels any pending Blink re-lock) |
| **MMB target lock & radar jamming** | `Assets/Scripts/Combat/NetworkTargetLock.cs`, `Assets/Scripts/Combat/NetworkHackingDrone.cs` | `LockedTargetObject`, `IsAircraftHacked(...)` |
| **Health, Kamikaze 60% DR, kills, ult gain & respawns** | `Assets/Scripts/Combat/NetworkAircraftHealth.cs`, `Assets/Scripts/Combat/IDamageable.cs` | `TakeDamageServer`, `6s` recent-attacker crash credit, `+8%` hit / `+28%` kill Ult charge |
| **Hacking Drone / Holo-Clone / Phantom Wingmen** | `Assets/Scripts/Combat/NetworkHackingDrone.cs`, `NetworkHoloClone.cs`, `NetworkPhantomWingman.cs` | `ActiveDrones`, `ActiveClones`, `WingmanLaunchConfig` |
| **Pre-match Hangar Lobby, roster & Host arena switch** | `Assets/Scripts/Networking/NetworkMatchLobby.cs`, `Assets/Scripts/Networking/ConnectionUI.cs` | `Players` SyncList, `MatchStarted`, `SelectedArenaScene`, `RequestSpawnServerRpc`, `RequestReturnToHangarServerRpc` |
| **Chat & kill feed** | `Assets/Scripts/Networking/NetworkMatchFeed.cs` | `SyncList<string>` feed messages + server kill broadcasts |
| **Main Menu, Hangar Lobby, HUD, Pause Menu & Leaderboard** | `Assets/Scripts/UI/AirCroftUIController.cs`, `Assets/UI/Screens/AirCroftRoot.uxml`, `Assets/UI/Styles/AirCroftScreens.uss`, `CyberpunkTokens.uss` | UI Toolkit root document, jet cards, telemetry inspectors, kill popup, respawn modal, pause audio mixer |
| **High-visibility enemy markers, lock brackets & HUD vector art** | `Assets/Scripts/UI/CyberpunkShapes.cs`, `Assets/Scripts/UI/AirCroftUIController.cs` | `KiroshiVisorElement.DrawDiamondMarker`, `AddEnemyMarker`, `ChamferFrameElement`, `SlantedBarElement`, `AbilityGlyphElement` |
| **Procedural 3D VFX bursts, tracers, beams & shockwaves** | `Assets/Scripts/Abilities/LocalVisualEffectRunner.cs`, `Assets/Resources/VFX/*.mat` | `SpawnTracerBolt`, `SpawnRailgunBeam`, `SpawnExplosion`, `SpawnEmpNova`, `SpawnPhaseBlink`, `SpawnCobraVortex` |
| **Synthesized audio bank, 3D SFX & mixer** | `Assets/Scripts/Audio/AirCroftAudioManager.cs`, `CyberpunkAudioSynth.cs`, `AirCroftAudioBankSO.cs` | 5 mixer channels (`PlayerPrefs`-persisted), 37 synthesized cues, `Assets/Resources/Audio/DefaultAudioBank.asset` |
| **Dynamic 4-layer jet engine & Doppler flyby audio** | `Assets/Scripts/Audio/AircraftEngineAudio.cs` | Turbine, afterburner, canopy wind, Kamikaze hum, stealth mute, 3D flyby |
| **Cockpit RWR missile lock, target range & kill chimes** | `Assets/Scripts/Audio/CockpitRadarAudio.cs` | Accelerating RWR warning, in-range chirp, low-hull caution, hitmarker & kill audio |
| **Victoria Bay Megacity layout & Night/Day/Sunset scenes** | `Assets/Settings/CityLayout.json`, `Assets/Editor/AirCroftMegacityBuilder.cs`, `Assets/Editor/AirCroftTimeOfDayScenes.cs` | `SampleScene.unity`, `SampleScene_Day.unity`, `SampleScene_Sunset.unity` |
| **Windows 64-bit standalone build pipeline** | `Assets/Editor/AirCroftBuildPipeline.cs`, `Assets/Editor/BuildVfxShaderEnsurer.cs` | Menu `AirCroft/Build/Build Windows 64-bit (Release)` -> `Builds/Windows/AirCroft.exe` |

---

## 2. Tech Stack & Critical Guardrails

- **Engine:** Unity `6000.3.11f1` (URP `17.3.0`, New Input System `1.19.0`, UI Toolkit)
- **Networking:** **FishNet `4.7.5`** (`Tugboat` UDP transport on port `7770`, 60 Hz `TimeManager`, listen-server topology; `_maximumClients = 4095`). See [NETWORKING.md](NETWORKING.md).
- **UI Design System:** Cyberpunk 2077 / Kiroshi-inspired UI Toolkit architecture. See [DESIGN.md](DESIGN.md).
- **Collaboration Rules:** Always plan first and execute one phase at a time; keep flight physics, networking (`FishNet`), `ScriptableObject` stats, abilities, audio, and UI cleanly decoupled. See [AGENTS.md](AGENTS.md).

### Architectural Guardrails ("Do Not Break")
1. **Never add FishNet `PlayerSpawner` back to `NetworkManager`:** `PlayerSpawner.Awake()` subscribes to `OnClientLoadedStartScenes` even when disabled and immediately auto-spawns the Host past the Hangar Lobby. All player spawning is owned exclusively by `NetworkMatchLobby.RequestSpawnServerRpc(...)` (and `ConnectionUI.Awake()` defensively destroys any stray `PlayerSpawner`).
2. **Keep every spawned `NetworkObject` prefab registered in `Assets/DefaultPrefabObjects.asset`:** Adding or duplicating any jet, missile, drone, clone, or wingman prefab requires registering it in `DefaultPrefabObjects.asset` (automated by `AirCroftStep1Setup` and `AirCroftJetVariantsSetup`).
3. **Keep `isReadable = true` on all `Assets/Models/Buildings/*.fbx`:** Standalone Windows builds strip CPU mesh vertices when `isReadable = false`, causing PhysX to reject non-uniformly scaled building/bridge/highway `MeshCollider`s. `BuildVfxShaderEnsurer.EnsureEnvironmentMeshesReadable()` enforces this automatically before every build.
4. **Keep `Layer 6: Environment` intact (`ProjectSettings/TagManager.asset` & `AirCroftLayers.cs`):** Aircraft crash checks, Phase Blink safety casts, bullet wall impacts, and smart missile building avoidance all query `AirCroftLayers.EnvironmentMask`.
5. **Keep runtime VFX materials in `Assets/Resources/VFX/`:** `LocalVisualEffectRunner` loads them at runtime; `BuildVfxShaderEnsurer` ensures their URP shaders are never stripped during standalone builds.

---

## 3. Scenes, Prefabs & Core Config Assets

### Unity Scenes (`Assets/Scenes/`)
| Scene | Role | Included in Build |
|---|---|---|
| `Assets/Scenes/SampleScene.unity` | **Victoria Bay — Neon Night** (Default entry scene; contains `Main Camera`, `NetworkManager`, `MatchFeed` with `NetworkMatchLobby` + `NetworkMatchFeed` + `ServerBallisticManager`, `UI` root, `SpawnPoints`, and Megacity with `370` colliders) | Yes (`level0`) |
| `Assets/Scenes/SampleScene_Day.unity` | **Victoria Bay — Coastal Noon Day** (Synced bright daylight arena clone) | Yes (`level1`) |
| `Assets/Scenes/SampleScene_Sunset.unity` | **Victoria Bay — Golden Hour Sunset** (Synced warm sunset arena clone) | Yes (`level2`) |
| `Assets/Scenes/AssetShowcase.unity` | Dev turntable showcase for all 3 jets, Holo/Phantom/Stealth/Kamikaze shaders, trails, and ordnance models | Dev only |
| `Assets/Scenes/VfxShowcase.unity` | Interactive VFX & Audio button test bench (`VfxShowcaseController`) | Dev only |
| `Assets/Scenes/UISandbox_v2.unity` | Standalone UI Toolkit sandbox (`UISandboxPreviewController`) for iterating on UI screens without networking | Dev only |

### Networked Prefabs (`Assets/Prefabs/` — All Registered in `Assets/DefaultPrefabObjects.asset`)
| Prefab | Core Components | Purpose |
|---|---|---|
| `Aircraft.prefab` | `NetworkObject`, `NetworkAircraft`, `AircraftRollbackHistory`, `NetworkAircraftHealth`, `NetworkTargetLock`, `AircraftHardpoints`, `NetworkAbilityLoadout`, `AircraftThrusterVfx`, `AircraftEngineAudio`, `BoxCollider` (`11.5 × 5.2 × 11.5`) | **CyberJet Mk.I** (default red/gold fighter jet; `CyberJet.fbx`) |
| `Aircraft_CyberJet2.prefab` | Same gameplay stack + custom baked 4-socket trails | **CyberJet Mk-II** (white/cyan/magenta variant; `CyberJet2.fbx`) |
| `Aircraft_StealthWing.prefab` | Same gameplay stack + custom baked 4-socket trails | **Stealth Wing** (dark titanium/cobalt variant; `StealthWing.fbx`) |
| `RocketProjectile.prefab` | `NetworkObject`, `NetworkRocketProjectile` (`CyberRocketDart.fbx`) | Unguided Rocket Salvo warhead |
| `HomingMissileProjectile.prefab` | `NetworkObject`, `NetworkRocketProjectile` (`CyberHomingMissile.fbx`) | Radar-guided Homing Missile |
| `ShockRocketProjectile.prefab` | `NetworkObject`, `NetworkRocketProjectile` (`CyberShockCruiseMissile.fbx`) | High-velocity EMP Shock Rocket |
| `ManualMissileProjectile.prefab` | `NetworkObject`, `NetworkRocketProjectile` (`CyberHomingMissile.fbx`) | HUD circle wire-guided Manual Missile |
| `SwarmMissileProjectile.prefab` | `NetworkObject`, `NetworkRocketProjectile` (`CyberRocketDart.fbx`) | Missile Swarm micro-missile |
| `HackingDrone.prefab` | `NetworkObject`, `NetworkHackingDrone`, `BoxCollider` (`5.5 × 3.5 × 5.5`, `CyberHackingDrone.fbx`) | 1-HP orbiting radar-jamming drone |
| `HoloClone.prefab` | `NetworkObject`, `NetworkHoloClone`, `BoxCollider` (`11.5 × 5.2 × 11.5`, Cyan Hologram shader) | 25-HP weaving decoy aircraft |
| `PhantomWingman.prefab` | `NetworkObject`, `NetworkPhantomWingman` (Crimson/Violet Phantom shader) | Spectral AI escort wingman jet |

### Core Configuration & Resource Assets
- `Assets/Settings/DefaultAircraftStats.asset` (`AircraftStatsSO`) — Shared flight envelope for all 3 jets (`MaxAltitude = 2000`, `EnforceMinAltitudeFloor = false`, airspeed, throttle, roll/turn rates, HP `100`, respawn delay, spawn protection, chase camera offsets/FOV).
- `Assets/Settings/Abilities/AbilityRegistry.asset` (`AbilityRegistrySO`) — Master registry mapping `AbilityId` strings to all 19 `AbilityDefinitionSO` assets.
- `Assets/Resources/AircraftCatalog.asset` (`AircraftCatalogSO`) — Defines the 3 playable jets (`cyberjet_default`, `cyberjet_mk2`, `stealth_wing`), display names, colors, `PreviewTexture` sprites, and prefab references.
- `Assets/Resources/Audio/DefaultAudioBank.asset` (`AirCroftAudioBankSO`) — Optional custom `AudioClip` override table (falls back automatically to `CyberpunkAudioSynth`).
- `Assets/Settings/CityLayout.json` — Hand-designed Victoria Bay megacity floorplan consumed by `AirCroftMegacityBuilder`.
- `Assets/Settings/SampleSceneProfile*.asset` — Per-time-of-day URP Post-Processing Volume profiles (Bloom, Tonemapping, Vignette, Color Adjustments).

---

## 4. Complete Runtime Codebase Map (`Assets/Scripts/`)

### A. Aircraft & Camera (`Assets/Scripts/Aircraft/` — 9 Scripts)
| Script | Responsibility |
|---|---|
| `AirCroftInput.cs` | Centralized Mouse/Keyboard ↔ Xbox/PlayStation Gamepad input layer: radial stick deadzones (`0.14`), curved analog steering, `0.25` trigger edge detection, persisted `InvertPitchY`, and dynamic HUD prompt labels (`RT`/`LT`/`A`/`X`/`Y`/`B/R3`). |
| `AirCroftGamepadHaptics.cs` | Decoupled dual-motor controller rumble manager (weapon/ability bursts, hull impact, EMP buzz, kill confirm, death blast, UI clicks) with persisted `Enabled` toggle and automatic motor safety stop on focus loss/quit/pause. |
| `NetworkAircraft.cs` | Server-authoritative FishNet prediction (`[Replicate]` / `[Reconcile]`), deadzone/curved cursor steering, `SyncList<FlightModifier>`, `ServerTeleport(...)` (with `hasSpeedOverride` guard), `BeginCobraTurnServer(...)` (restores pre-Cobra speed on exit), `IsEmpShocked`, environment sphere-cast crash detection (`EnvironmentCollisionRadius = 2.6f`), stealth/Kamikaze material swaps, `LocalPlayer` & `ActiveAircraft` registries. |
| `AircraftFlightMath.cs` | Pure deterministic flight physics (`Step(...)`): airspeed/throttle, turn-induced drag, auto-bank vs manual `A`/`D` roll, soft nose-leveling near `MaxAltitude` (`2000 m`), and hard 2 km operational ceiling clamp. Zero FishNet/UI dependencies. |
| `AircraftStatsSO.cs` | `ScriptableObject` holding flight speeds, turn/roll inertia, altitude limits (`MinAltitude`, `MaxAltitude`, `EnforceMinAltitudeFloor`), combat HP/respawn tuning, and camera FOV/offset tuning. |
| `AircraftCatalogSO.cs` | `ScriptableObject` catalog of selectable jet variants (`JetEntry`: `JetId`, `DisplayName`, `Tagline`, `Description`, `AccentColor`, `SecondaryColor`, `PreviewTexture`, `Prefab`). |
| `FlightModifier.cs` | Network-serializable multiplier struct (`Id`, `SpeedMultiplier`, `TurnMultiplier`, `RollMultiplier`, `ExpireTick`) driving Afterburner, Cobra, Overdrive, EMP Stasis, and Kamikaze speed/turn curves. |
| `AircraftChaseCamera.cs` | Local chase camera following `VisualTarget`, scroll-wheel zoom, 360° Free-Aim / Hold `C` Free-Look orbit (`IsFreeAiming`, `FreeAimDirection`), automatic rebind across global scene switches, and UI pointer/chat guards. |
| `AircraftThrusterVfx.cs` | Drives the 4-socket engine/wing trails + dynamic volumetric thruster plumes (`AirCroft_ThrusterPlume.shader`) scaled by live throttle, Afterburner, Overdrive, and Kamikaze state. |

### B. Modular Ability System (`Assets/Scripts/Abilities/` — 8 Core + 18 Type Scripts)
| Script | Responsibility |
|---|---|
| `AbilityTypes.cs` | Core enums (`AbilitySlotType`: `BasicFire=0`, `SecondaryFire=1`, `Tactical=2`, `Ultimate=3`; `AbilityResourceMode`; `AbilityInputMode`; `AbilityHardpointType`; `AbilityAimMode`), `AbilityRuntimeParams`, `AbilitySlotNetState`, `IAbilityModifier`. |
| `AbilityDefinitionSO.cs` | Abstract `ScriptableObject` base class (`AbilityId`, `DisplayName`, `Description`, `BaseParams`, `UsesTargetRange`, `RequiresRadarLock`, polymorphic `FillTelemetryChips(List<string>)`, `CreateRuntime()`). |
| `AbilityRuntimeBase.cs` | Per-slot runtime instance (`EffectiveParams`, `CanActivateServer`, `GetCooldownOverrideOnActivateServer`, `ConsumesUltimateChargeOnActivateServer`, `ExecuteServerActivate`, `ExecuteClientEffects`). |
| `AbilityContext.cs` | Dependency struct passed into every ability runtime (`Aircraft`, `Hardpoints`, `Loadout`, `TargetLock`, `Slot`, `LastClientAimTick`). |
| `AbilityRegistrySO.cs` | Lookup catalog (`TryGetAbility`, `FillAbilitiesForSlot`) powering ID-based network replication and Cyberdeck loadout menus. |
| `AircraftHardpoints.cs` | Socket transform container on jet prefabs (`MuzzlePoints`, `WingPylons`, `ExhaustPoints`, `CenterOrigin`). |
| `NetworkAbilityLoadout.cs` | Server-authoritative 4-slot controller: samples input (`LMB`, `RMB`, `Space`, `E`, Hold `C` free-look `_manualFreeLookHeld`), tracks Cooldown / Charges / Heat / Ult Charge, handles initial spawn sync (`RequestSwapSlotAbilityServerRpc` locked after `2.5s`) and respawn-queued swaps (`QueueNextRespawnAbilityServerRpc`), Radar Jamming lockout, Temporal Anchor state, Invisibility cloak + 3s kill-retrigger + 0.75s fire-pause, Kamikaze 60% damage-reduction state & wall/plane detonation, EMP Blink block, and Manual Missile target sync. |
| `LocalVisualEffectRunner.cs` | Client-side pooled/procedural VFX manager + decoupled 3D audio hooks (`SpawnTracerBolt`, `SpawnRailgunBeam`, `SpawnExplosion`, `SpawnEmpNova`, `SpawnShockImpact`, `SpawnPhaseBlink`, `SpawnCobraVortex`, `SpawnOverdriveSurge`, `SpawnSpatialSwitch`, `SpawnTemporalPulse`, `SpawnStealthShimmer`, `SpawnHoloBurst`, `SpawnWallSpark`). |

**Ability Type Subclasses (`Assets/Scripts/Abilities/Types/`):**
Each file implements one modular `AbilityDefinitionSO` + nested `Runtime` + dynamic `FillTelemetryChips`:
`PrototypeTracerAbilitySO.cs`, `PrototypeSalvoAbilitySO.cs`, `HomingMissileAbilitySO.cs`, `ShockRocketAbilitySO.cs`, `RailGunAbilitySO.cs`, `ManualRocketAbilitySO.cs`, `HackingDroneAbilitySO.cs`, `PrototypeFlightBoostAbilitySO.cs`, `PhaseBlinkAbilitySO.cs`, `TemporalAnchorAbilitySO.cs`, `SpatialSwitchAbilitySO.cs`, `HoloCloneAbilitySO.cs`, `PrototypeOverdriveUltAbilitySO.cs`, `MissileSwarmAbilitySO.cs`, `EmpNovaAbilitySO.cs`, `InvisibilityAbilitySO.cs`, `PhantomSquadronAbilitySO.cs`, `KamikazeAbilitySO.cs`.

### C. Combat & Spawned Entities (`Assets/Scripts/Combat/` — 10 Scripts)
| Script | Responsibility |
|---|---|
| `AirCroftLayers.cs` | Central layer constants (`EnvironmentLayer = 6`, `EnvironmentMask = 1 << 6`). |
| `IDamageable.cs` | `DamageInfo` struct and `IDamageable` interface (`IsAlive`, `TakeDamageServer`) implemented by aircraft, drones, and clones. |
| `NetworkAircraftHealth.cs` | Server health (`100 HP`), spawn protection, Kamikaze `60%` damage reduction (`0.4x` incoming multiplier), Hacking Drone marked-damage amplification, `6s` recent-attacker credit for building/water crashes, kill/death counters, Ult charge gain (`+8%` hit, `+28%` kill), Invisibility kill-retrigger trigger, kill-confirm RPCs, and farthest-spawn respawn loop. |
| `ServerBallisticManager.cs` | Server tick ballistic simulation (`SpawnRoundServer`) with swept ray/sphere detection, lag-compensated `AircraftRollbackHistory`, and `EnvironmentMask` wall-impact sparks. |
| `AircraftRollbackHistory.cs` | Per-aircraft ring buffer of tick poses for lag-compensated Autocannon/Railgun/Wingman hit detection. |
| `NetworkTargetLock.cs` | `[MMB]` target lock (`LockedTargetObject`) supporting alive non-stealthed `NetworkAircraft` and enemy `NetworkHoloClone`; suppressed while radar-jammed by a Hacking Drone. |
| `NetworkRocketProjectile.cs` | Networked rocket/missile simulation (`ActiveProjectiles`): swept aircraft + tight `0.75m` `EnvironmentMask` collision, capped homing guidance, `ComputeBuildingAvoidanceDirectionServer` (12-ray skyscraper/terrain avoidance), Manual Missile HUD-circle lead guidance, EMP stasis payload, `ClearEnemyProjectilesInRadiusServer`, permanent `BreakHomingLocksOnServer`, and Phase Blink's `0.5s` `SuspendHomingLocksOnServer` auto-relock. |
| `NetworkHackingDrone.cs` | 1-HP orbiting seeker drone (`ActiveDrones`): jams victim radar & `RequiresRadarLock` abilities within `100u`, applies marked damage multiplier, drops own lock if owner is hacked, and triggers expiry EMP shock (`1.4s`) if not destroyed. |
| `NetworkHoloClone.cs` | 25-HP weaving holographic decoy (`ActiveClones`): shatters on wall impact or enemy fire, baits locks/missiles/drones, appears as an enemy to opponents and `[DECOY]` to owner. |
| `NetworkPhantomWingman.cs` | Escort wingman (`PhantomWingman.prefab`): holds left/right formation offsets around leader and fires lead-intercepted ballistic rounds (`4` dmg, `3` rds/s, `800m` range) at enemies inside its forward cone. |

### D. Audio System (`Assets/Scripts/Audio/` — 5 Scripts)
| Script | Responsibility |
|---|---|
| `AirCroftAudioBankSO.cs` | Defines `AudioMixChannel` (`Master`, `Sfx`, `Engines`, `Ui`, `Ambience`) and all **37 `AirCroftSfxId` cues** (weapons, impacts, abilities, UI/HUD chimes, 5 continuous loops) with optional custom `AudioClip` overrides. |
| `CyberpunkAudioSynth.cs` | Pure procedural DSP synthesizer generating all 37 cyberpunk audio clips at startup (metallic cannon punch, railgun capacitor crack, missile whoosh, EMP bass drop, phase warp sweep, turbine/afterburner/wind/Kamikaze loops, UI clicks, RWR tones) — zero external WAV files required. |
| `AirCroftAudioManager.cs` | Persistent singleton audio router with pooled 2D/3D `AudioSource`s, 5-channel `PlayerPrefs`-saved volume/mute state, ambient city bed, and `EnsureSceneAudioListener()` safeguard. |
| `AircraftEngineAudio.cs` | Attached to every jet prefab: mixes 4 dynamic loops (turbine pitch/volume, afterburner roar, canopy wind, Kamikaze overdrive hum), mutes while stealthed, and provides 3D Doppler flyby audio for remote jets. |
| `CockpitRadarAudio.cs` | Local cockpit audio feedback: target-lock acquire chime, weapon-in-range chirp, distance-accelerating RWR incoming-missile warning beep, low-hull caution beep, hitmarker tick, and kill confirmation sting. |

### E. Networking & Session Flow (`Assets/Scripts/Networking/` — 3 Scripts)
| Script | Responsibility |
|---|---|
| `NetworkMatchLobby.cs` | Server-authoritative Hangar Lobby coordinator attached to `MatchFeed` in all 3 Victoria Bay scenes. Syncs connected `Players` (`SyncList<LobbyPlayerEntry>`), `MatchStarted`, Host-only `SelectedArenaScene` (with server session cache surviving FishNet global scene reloads), jet/callsign updates, deferred `RequestSpawnServerRpc` (works for both initial launch & late-joiners), and mid-match `RequestReturnToHangarServerRpc`. |
| `NetworkMatchFeed.cs` | Replicated `SyncList<string>` chat + join/kill/crash feed displayed in top-right HUD. |
| `ConnectionUI.cs` | Session bootstrapper & FishNet connection bridge (Host / Join / Disconnect / Quit, `SwitchArenaSceneServer`, chat input, `TryComputeInterceptPoint` lead math, UI pointer/pause/chat state flags). Legacy IMGUI rendering is disabled in favor of UI Toolkit (`AirCroftUIController`). |

### F. UI Toolkit & Showcase Controllers (`Assets/Scripts/UI/` — 5 Scripts)
| Script | Responsibility |
|---|---|
| `AirCroftUIController.cs` | Main UI Toolkit controller driving all runtime screens (`AirCroftRoot.uxml`): Main Menu (`HOST`/`JOIN`/`QUIT`), Hangar Lobby (pilot roster, Host Night/Day/Sunset arena selector, 3-jet preview cards, Cyberdeck matrix, live telemetry inspector), In-Flight Kiroshi HUD (hull wing, 4-slot dock, kill-confirm popup, flatline respawn modal, world-space enemy/drone/decoy/anchor markers, manual missile circle, lead pip, Hold `C` free-look readout), Hold `TAB` Leaderboard, and `ESC` Pause Menu (respawn-queued swaps + live telemetry inspector + 5-channel Audio Mixer + Return to Hangar). |
| `CyberpunkShapes.cs` | Custom UI Toolkit `VisualElement`s rendered via `Painter2D`: `KiroshiVisorElement` (high-visibility enemy diamonds with dark contrast halos, vertex ticks, center pips, lock brackets, spinning range rings, weapon-range gauge, off-screen directional chevrons, lead indicator, manual missile guidance circle, retinal damage vignette), `ChamferFrameElement`, `SlantedBarElement`, `AbilityGlyphElement`, `CyberBackdropElement`. |
| `UISandboxPreviewController.cs` | Offline UI preview controller for `UISandbox_v2.unity` to test all screens/states with mock telemetry. |
| `VfxShowcaseController.cs` | Interactive IMGUI trigger panel in `VfxShowcase.unity` to preview every VFX burst and SFX cue. |
| `ShowcaseTurntable.cs` | Smooth showcase camera/platform turntable for `AssetShowcase.unity`. |

---

## 5. UI Toolkit Assets (`Assets/UI/`)

- **Active Runtime Screen Tree:** `Assets/UI/Screens/AirCroftRoot.uxml` (v2 layout — `AirCroftRoot_v2.uxml` kept as sandbox mirror).
- **Stylesheets & Theme:** `Assets/UI/Styles/CyberpunkTokens.uss`, `Assets/UI/Styles/AirCroftScreens.uss`, `Assets/UI/AirCroftTheme.tss`, `Assets/UI/PanelSettings.asset`, `Assets/UI/AirCroftPanelTextSettings.asset`.
- **Jet Preview Sprites (`Assets/UI/Sprites/Jets/`):** `jet_cyberjet.png`, `jet_cyberjet_mk2.png`, `jet_stealth_wing.png` (linked in `AircraftCatalog.asset`).
- **Typography (`Assets/UI/Fonts/`):** `Orbitron` (headers), `ChakraPetch` (body/descriptions), `JetBrainsMono` (numeric telemetry, HUD markers with `1.4px` dark SDF text outline `.visor-label`).

---

## 6. Complete Live Ability Balance Catalog (`Assets/Settings/Abilities/`)

All **19 abilities** registered in `Assets/Settings/Abilities/AbilityRegistry.asset` (current Phase 9A + Phase 10 tuning):

### Basic Fire — `[LMB]` (Slot 0)
| Display Name | AbilityId | Script / Asset | Key Live Stats & Behavior |
|---|---|---|---|
| **Autocannon** | `proto_basic_cannon` | `PrototypeTracerAbilitySO` / `BasicCannonAbility.asset` | `10` dmg/shot, `10` rds/s, `1100m` range, `780m/s` + jet speed, Heat-managed ballistic cannon |

### Secondary Fire — `[RMB]` (Slot 1)
| Display Name | AbilityId | Script / Asset | Key Live Stats & Behavior |
|---|---|---|---|
| **Rocket Salvo** | `proto_rocket_salvo` | `PrototypeSalvoAbilitySO` / `RocketSalvoAbility.asset` | `45 × 2` twin converging rockets, `18m` blast, `950m` range, `400m/s`, `0.35°` spread, `4` charges (`3.5s` regen) |
| **Homing Missile** | `sec_homing_missile` | `HomingMissileAbilitySO` / `HomingMissileAbility.asset` | `32` dmg, `15m` blast, `950m` range, `290m/s`, `48°` lock cone, `62°/s` turn, `2.6s` burn, `4` charges (`6.5s` regen); avoids buildings; requires `[MMB]` lock |
| **Shock Rocket** | `sec_shock_rocket` | `ShockRocketAbilitySO` / `ShockRocketAbility.asset` | `2.5s` EMP stasis (`0.03x` speed, disables Phase Blink), `26m` blast, `9.5m` prox, `1100m` range, `780m/s`, `8s` CD |
| **360 Rail Gun** | `sec_rail_gun` | `RailGunAbilitySO` / `RailGunAbility.asset` | `85` dmg, `1800m` range, `1560m/s`, `8s` CD; hold `[RMB]` for 360° free-aim orbit, release to fire |
| **Manual Missile** | `sec_manual_rocket` | `ManualRocketAbilitySO` / `ManualRocketAbility.asset` | `55` dmg, `16m` blast, `392m/s`, `4.0s` active fuel, `0.055` HUD guidance circle ratio (3/4 size), `135°/s` turn, `2` charges (`8s` regen) |
| **Hacking Drone** | `sec_hacking_drone` | `HackingDroneAbilitySO` / `HackingDroneAbility.asset` | `1 HP` seeker (`1100m` range, `11s` CD); jams radar for `14s` within `100m`, applies marked bonus dmg (`1.045x`), `1.4s` EMP stun + `15` dmg on expiry |

### Tactical — `[Space]` (Slot 2)
| Display Name | AbilityId | Script / Asset | Key Live Stats & Behavior |
|---|---|---|---|
| **Afterburner** | `proto_afterburner` | `PrototypeFlightBoostAbilitySO` / `AfterburnerAbility.asset` | `1.55x` speed, `1.1x` roll for `2.8s`, `7s` CD |
| **Cobra Snap-Turn** | `tac_cobra_turn` | `PrototypeFlightBoostAbilitySO` / `CobraTurnAbility.asset` | `0.3x` airbrake + `2.45x` turn rate for `0.7s`, `8s` CD; **restores original airspeed** on exit |
| **Phase Blink** | `tac_phase_blink` | `PhaseBlinkAbilitySO` / `PhaseBlinkAbility.asset` | `280m` cursor warp (stops clear of `Environment`), `0.35s` phase protection, `4s` CD; **disrupts missiles for `0.5s` before auto re-lock**; disabled while EMP-stunned |
| **Temporal Rewind** | `tac_temporal_anchor` | `TemporalAnchorAbilitySO` / `TemporalAnchorAbility.asset` | Drop anchor (`7s` window); press again to warp back, permanently break missile locks, heal `55%` lost HP (`13s` CD; half CD if unused) |
| **Spatial Switch** | `tac_spatial_switch` | `SpatialSwitchAbilitySO` / `SpatialSwitchAbility.asset` | Swaps position & orientation with locked/cone (`32°`) enemy within `850m`, `0.25s` swap grace, `14s` CD |
| **Holo-Clone** | `tac_holo_clone` | `HoloCloneAbilitySO` / `HoloCloneAbility.asset` | Deploys `25 HP` weaving decoy jet for `8s`, `11s` CD; mimics visuals/nameplate & baits locks/missiles/drones |

### Ultimate — `[E]` (Slot 3 — `100%` Ult Charge)
| Display Name | AbilityId | Script / Asset | Key Live Stats & Behavior |
|---|---|---|---|
| **Overdrive** | `proto_overdrive_ult` | `PrototypeOverdriveUltAbilitySO` / `OverdriveUltAbility.asset` | `1.45x` speed, `1.4x` turn, `1.3x` roll for `4.5s` |
| **Missile Swarm** | `ult_missile_swarm` | `MissileSwarmAbilitySO` / `MissileSwarmAbility.asset` | `8` fanning micro homing missiles (`15` dmg each, `12m` blast, `2400m` range, `60°` cone, `88°/s` turn, `3.2s` burn) |
| **EMP Arena Nova** | `ult_emp_nova` | `EmpNovaAbilitySO` / `EmpNovaAbility.asset` | `550m` shockwave: `22` dmg, `2.5s` EMP stun, destroys nearby enemy missiles/drones/clones, vents Basic heat & refreshes Secondary |
| **Invisibility** | `ult_invisibility` | `InvisibilityAbilitySO` / `InvisibilityAbility.asset` | `15s` visual + radar cloak, permanently breaks locks until attacking; kill within `3s` of uncloaking retriggers cloak once (`0.75s` fire pause) |
| **Phantom Squadron** | `ult_phantom_squadron` | `PhantomSquadronAbilitySO` / `PhantomSquadronAbility.asset` | Summons `2` flanking AI wingmen for `6.5s` firing lead-aimed bursts (`4` dmg/shot, `3` rds/s, `800m` range, `50°` cone) |
| **Kamikaze** | `ult_kamikaze` | `KamikazeAbilitySO` / `KamikazeAbility.asset` | `9s` living missile (`3x` speed, `1.75x` turn, **60% damage reduction**, weapons locked); `125` direct ram dmg or `175m` AoE blast (`100` center -> `30` edge) on recast/expiry/wall impact |

---

## 7. 3D Models, 16 Custom URP Shaders & VFX Materials

### 3D Models (`Assets/Models/`)
- **Aircraft (3):** `CyberJet.fbx`, `CyberJet2.fbx`, `StealthWing.fbx`
- **Ordnance (4):** `CyberHomingMissile.fbx`, `CyberRocketDart.fbx`, `CyberShockCruiseMissile.fbx`, `CyberHackingDrone.fbx`
- **Victoria Bay Buildings & Bridges (17 — all `isReadable = true` for runtime `MeshCollider`s):**
  `CyberArcology_Pyramid`, `CyberBlock_HarborTerminal`, `CyberBlock_LowRisePlaza`, `CyberBridge_SuspensionSpan`, `CyberHighway_Segment`, `CyberMegablock_Brutalist`, `CyberSkybridge_Truss`, `CyberSpire_ApexSupertall`, `CyberSpire_Blade`, `CyberTower_CantileverArch`, `CyberTower_CurvedDrum`, `CyberTower_DiagridSail`, `CyberTower_HexCore`, `CyberTower_MidRiseOffice`, `CyberTower_SteppedZiggurat`, `CyberTower_StepResidential`, `CyberTower_TwinCrown` (`.fbx`).

### Custom URP HLSL Shaders (`Assets/Shaders/` — 16 Shaders)
| Shader File | Shader Name | Used For |
|---|---|---|
| `AirCroft_Hologram.shader` | `AirCroft/Hologram` | Cyan holographic Holo-Clone decoy jets |
| `AirCroft_Phantom.shader` | `AirCroft/Phantom` | Crimson/violet spectral Phantom Wingmen |
| `AirCroft_StealthCloak.shader` | `AirCroft/StealthCloak` | Translucent Fresnel stealth cloak visible to local stealthed pilot |
| `AirCroft_Kamikaze.shader` | `AirCroft/Kamikaze` | Forward-scrolling orange plasma overdrive stripes on Kamikaze jet |
| `AirCroft_ThrusterPlume.shader` | `AirCroft/ThrusterPlume` | Volumetric glowing jet exhaust cones |
| `AirCroft_EmissiveTrail.shader` | `AirCroft/EmissiveTrail` | HDR blooming engine & wingtip ribbon trails |
| `AirCroft_ShockwaveRing.shader` | `AirCroft/ShockwaveRing` | Expanding EMP Nova, explosion, Blink, and Cobra shockwave rings/domes |
| `AirCroft_VfxParticle.shader` | `AirCroft/VfxParticle` | Additive sparks, tracers, and soft smoke bursts |
| `AirCroft_CyberSkybox.shader` | `AirCroft/CyberSkybox` | Procedural Night / Day / Sunset sky, clouds, stars, and horizon glow |
| `AirCroft_CyberBuilding.shader` | `AirCroft/CyberBuilding` | Procedural lit cyberpunk skyscraper facades & window grids |
| `AirCroft_CyberWater.shader` | `AirCroft/CyberWater` | Victoria Bay animated ocean surface |
| `AirCroft_CyberLandDeck.shader` | `AirCroft/CyberLandDeck` | Island landmass ground deck |
| `AirCroft_CyberRoadRibbon.shader` | `AirCroft/CyberRoadRibbon` | Glowing city highway & street ribbons |
| `AirCroft_CyberGround.shader` | `AirCroft/CyberGround` | Cyberpunk showcase/arena grid floor |
| `AirCroft_HoloBillboard.shader` | `AirCroft/HoloBillboard` | Animated holographic skyscraper billboards |
| `AirCroft_CityMist.shader` | `AirCroft/CityMist` | Atmospheric low-altitude city smog/mist layer |

### Runtime VFX Materials (`Assets/Resources/VFX/`)
`AirCroft_Kamikaze.mat`, `AirCroft_ShockwaveDome.mat`, `AirCroft_ShockwaveRing.mat`, `AirCroft_StealthCloak.mat`, `AirCroft_ThrusterPlume.mat`, `AirCroft_TracerHead.mat`, `AirCroft_TracerTrail.mat`, `AirCroft_VfxSmoke.mat`, `AirCroft_VfxSpark.mat`.

---

## 8. Editor Automation & Build Pipeline (`Assets/Editor/` — 11 Scripts)

| Editor Script | Unity Menu Path(s) | What It Does |
|---|---|---|
| `AirCroftBuildPipeline.cs` | `AirCroft/Build/Build Windows 64-bit (Release)`<br>`AirCroft/Build/Build Windows 64-bit (Development)` | Builds all 3 Victoria Bay scenes (`SampleScene`, `SampleScene_Day`, `SampleScene_Sunset`) to `Builds/Windows/AirCroft.exe` (resizable `1280×720` windowed, `Alt+Enter` fullscreen, `runInBackground = true`). |
| `BuildVfxShaderEnsurer.cs` | `AirCroft/Setup/Ensure Build VFX Shaders & Materials` | `IPreprocessBuildWithReport` hook: ensures all runtime VFX shaders/materials stay included in builds AND enforces `isReadable = true` on all `Assets/Models/Buildings/*.fbx`. |
| `AbilityDatabaseWindow.cs` | `AirCroft/Ability Database` | Editor window to inspect and tune all 19 `AbilityDefinitionSO` assets in one place. |
| `AirCroftMegacityBuilder.cs` | `AirCroft/Arena/Build City From CityLayout.json (Victoria Bay)` | Generates the Victoria Bay city from `Assets/Settings/CityLayout.json`, subdivides landmass triangles (`<= 220m` for 0 PhysX warnings), and attaches `Layer 6: Environment` `MeshCollider`s. |
| `AirCroftTimeOfDayScenes.cs` | `AirCroft/Arena/Build Day & Sunset Victoria Bay Scenes` | Clones `SampleScene.unity` into `SampleScene_Day.unity` and `SampleScene_Sunset.unity` with tuned lighting, skybox, fog, and URP Volume profiles. |
| `AirCroftMatchLobbySceneSetup.cs` | `AirCroft/Networking/Attach NetworkMatchLobby To All Victoria Bay Scenes` | Ensures `NetworkMatchLobby` is attached to `MatchFeed` and FishNet `PlayerSpawner` is removed across all 3 arena scenes. |
| `AirCroftJetVariantsSetup.cs` | `AirCroft/Assets/Build 3 Playable Jet Prefabs & Catalog` | Builds `Aircraft_CyberJet2.prefab` and `Aircraft_StealthWing.prefab` with baked thruster sockets, updates `AircraftCatalog.asset`, and registers them in `DefaultPrefabObjects.asset`. |
| `AirCroftAssetIntegration.cs` | `AirCroft/Assets/Run Full Phase 6A Setup (Prefabs + Showcase)`<br>`AirCroft/Assets/Apply 3D Models & Shaders to Prefabs`<br>`AirCroft/Assets/Build Asset Showcase Test Scene` | Applies 3D FBX models, trails, and custom URP shaders to aircraft/ordnance prefabs and builds `AssetShowcase.unity`. |
| `AirCroftVfxShowcaseBuilder.cs` | `AirCroft/Assets/Build VFX Test Showcase Scene (Phase 6C)` | Generates `VfxShowcase.unity` with live VFX & SFX trigger buttons. |
| `AirCroftAudioBankSetup.cs` | `AirCroft/Audio/Ensure Default Audio Bank Asset` | Ensures `Assets/Resources/Audio/DefaultAudioBank.asset` exists. |
| `AirCroftStep1Setup.cs` | `AirCroft/Build Step 1 Scene & Prefab`<br>`AirCroft/Sync Extra Ability Prefabs` | Core prefab/registry/scene scaffolding and extra prefab registration safeguard. |

---

## 9. Player Controls Reference

| Action | Keyboard + Mouse | Gamepad (Combat Triggers) |
|---|---|---|
| **Pitch & Yaw Steer** | Mouse cursor | Left Stick (Normal default; Invert Y toggle in Pause Menu) |
| **Throttle Up / Down** | `W` / `S` | `RB` / `LB` |
| **Manual Barrel Roll** | `A` / `D` | Right Stick `X` |
| **Basic Fire (Autocannon)** | `LMB` | `RT` |
| **Secondary Fire** | `RMB` (Hold & release for `360 Rail Gun`) | `LT` (Hold & release for `360 Rail Gun`) |
| **Tactical Ability** | `Space` | `A` (Cross / South) |
| **Ultimate Ability (`100%`)** | `E` | `X` (Square / West) |
| **Target Lock / Switch** | `MMB` (Middle Click) | `Y` (Triangle / North) |
| **360° Free-Look Camera** | Hold `C` + Mouse | Hold `B` or `R3` + Right Stick |
| **Camera Zoom** | Mouse Wheel | Right Stick `Y` (during normal flight) |
| **Scoreboard / Leaderboard** | Hold `Tab` | Hold `Select` / `View` |
| **Pause Menu / Resume** | `Esc` | `Start` / `Menu` (`B` closes Pause) |
| **Menu Navigation (Gamepad)** | Mouse click & scroll | Left Stick virtual cursor (`A` click/drag slider, `Right Stick Y` scroll, `D-Pad` slider nudge, `LB`/`RB` Pause tabs, `B` back) |
| **Match Chat** | `T` / `Enter` | Keyboard |
| **Toggle Fullscreen** | `Alt + Enter` | `Alt + Enter` |
