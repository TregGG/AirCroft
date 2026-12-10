# AirCroft — Project Architecture & UI / Asset Handoff Guide

> **Purpose:** Complete map of AirCroft's codebase, prefabs, ScriptableObjects, networking contracts, and safe integration points so UI, 3D model, VFX, terrain, and audio work can proceed **without breaking existing gameplay, physics, or FishNet replication**.

---

## 1. Project Workflow & Stack

- **Unity Version:** `6000.3.11f1` (URP `17.3.0`, New Input System `1.19.0`)
- **Networking Stack:** **FishNet `4.7.5`** (`Tugboat` UDP/IP transport, 60 Hz `TimeManager`, listen-server topology — see [NETWORKING.md](NETWORKING.md))
- **Multi-Client Playtesting:** Unity Multiplayer Play Mode `2.0.2`
- **Collaboration Rules ([AGENTS.md](AGENTS.md)):**
  - Always plan first and execute one phase at a time.
  - Keep **flight physics**, **networking (`FishNet`)**, **aircraft stats (`ScriptableObject`)**, and **abilities/weapons** cleanly decoupled.

---

## 2. Scene, Prefabs & Key ScriptableObject Assets

### Core Scene
- `Assets/Scenes/SampleScene.unity`:
  - `Main Camera` (`Camera` + `AircraftChaseCamera`)
  - `NetworkManager` (`NetworkManager`, `TimeManager`, `Tugboat`, `PlayerSpawner`, `ConnectionUI`)
  - `MatchFeed` (`NetworkObject`, `NetworkMatchFeed`, `ServerBallisticManager`)
  - `SpawnPoints` (`SpawnPoint_1` .. `SpawnPoint_4`)

### Networked Prefabs (`Assets/Prefabs/` & `Assets/DefaultPrefabObjects.asset`)
Every spawned `NetworkObject` **must remain registered** in `Assets/DefaultPrefabObjects.asset`:
- `Aircraft.prefab` — Player aircraft (`NetworkObject`, `NetworkAircraft`, `AircraftRollbackHistory`, `NetworkAircraftHealth`, `NetworkTargetLock`, `AircraftHardpoints`, `NetworkAbilityLoadout`, `BoxCollider` hitbox `11.5 × 5.2 × 11.5`, `Visuals` child tree)
- `RocketProjectile.prefab` — Standard Rocket Salvo projectile (`NetworkObject`, `NetworkRocketProjectile`)
- `HomingMissileProjectile.prefab` — Homing Missile projectile (`NetworkObject`, `NetworkRocketProjectile`)
- `ShockRocketProjectile.prefab` — Shock Rocket EMP projectile (`NetworkObject`, `NetworkRocketProjectile`)
- `ManualMissileProjectile.prefab` — Manual-Aim Guided Missile projectile (`NetworkObject`, `NetworkRocketProjectile`)
- `SwarmMissileProjectile.prefab` — Missile Swarm micro-missile (`NetworkObject`, `NetworkRocketProjectile`)
- `HackingDrone.prefab` — Orbiting radar-jamming drone (`NetworkObject`, `NetworkHackingDrone`, `BoxCollider` `5.5 × 3.5 × 5.5`)
- `HoloClone.prefab` — Holographic decoy aircraft (`NetworkObject`, `NetworkHoloClone`, `BoxCollider` `11.5 × 5.2 × 11.5`, `Visuals` child tree)
- `PhantomWingman.prefab` — Escort wingman jet (`NetworkObject`, `NetworkPhantomWingman`, `Visuals` child tree)

### Editor Automation (`Assets/Editor/`)
- `AirCroftStep1Setup.cs`
  - Menu `AirCroft > Build Step 1 Scene & Prefab` rebuilds prefabs, materials, registry, and `SampleScene`.
  - Menu `AirCroft > Sync Extra Ability Prefabs` (also auto-checked once on Main Editor load via `EnsureExtraPrefabsOnLoad`) ensures `HoloClone.prefab`, `SwarmMissileProjectile.prefab`, and `PhantomWingman.prefab` exist, are linked on their SOs, and are registered in `DefaultPrefabObjects.asset`.
- `AbilityDatabaseWindow.cs`
  - Menu `AirCroft > Ability Database` lets designers edit all 19 `AbilityDefinitionSO` assets and subclass fields live.

### Core Config Assets (`Assets/Settings/`)
- `Assets/Settings/DefaultAircraftStats.asset` (`AircraftStatsSO`) — Airspeed bounds, throttle rates, bank/roll speeds, aim projection, HP, respawn delay, spawn protection, camera offsets & FOVs.
- `Assets/Settings/Abilities/AbilityRegistry.asset` (`AbilityRegistrySO`) — Master lookup list of all `AbilityDefinitionSO` assets used for ID replication and runtime slot switching (`RMB:`, `SPC:`, `ULT:`).

---

## 3. Codebase Map (`Assets/Scripts/`)

### A. Aircraft & Camera (`Assets/Scripts/Aircraft/`)
| Script | Responsibility | Do Not Break |
|---|---|---|
| `NetworkAircraft.cs` | FishNet prediction (`[Replicate]`/`[Reconcile]`), deadzone/curved cursor aim, `SyncList<FlightModifier>`, `ServerTeleport(...)`, `ApplyStealthVisuals()`, `LocalPlayer` & `ActiveAircraft` registry. | Keep `_visualRoot` (`Visuals`), `Renderer[]`/`TrailRenderer[]` caching, and deterministic `PerformReplicate` intact. |
| `AircraftFlightMath.cs` | Pure deterministic flight physics (`Step(...)`): turn damping, throttle, turn-induced drag (`TurnSpeedPenaltyFraction`), auto-bank vs manual A/D roll, floor guard. | Pure math — keep decoupled from UI, FishNet, and ability scripts. |
| `AircraftStatsSO.cs` | `ScriptableObject` for base aircraft flight & camera stats. | Shared config asset (`DefaultAircraftStats.asset`). |
| `FlightModifier.cs` | Network-serializable multiplier struct (`SpeedMultiplier`, `TurnMultiplier`, `RollMultiplier`, `ExpireTick`). | Used by Afterburner, Cobra, Overdrive, EMP Stasis, Kamikaze. |
| `AircraftChaseCamera.cs` | Local-only chase camera following `VisualTarget`, War Thunder scroll-wheel zoom (`_zoomFov`), and `360°` Free-Aim orbit (`IsFreeAiming`, `FreeAimDirection`). | Leave `ConnectionUI.IsPointerOverConnectionPanel` & `IsTypingChat` checks intact so UI clicks don't zoom/break camera. |

### B. Modular Ability System (`Assets/Scripts/Abilities/`)
| Script | Responsibility |
|---|---|
| `AbilityTypes.cs` | Enums (`AbilitySlotType`: `BasicFire=0`, `SecondaryFire=1`, `Tactical=2`, `Ultimate=3`; `AbilityResourceMode`; `AbilityInputMode`; `AbilityHardpointType`; `AbilityAimMode`), `AbilityRuntimeParams`, `AbilitySlotNetState`, `IAbilityModifier`. |
| `AbilityDefinitionSO.cs` | Abstract `ScriptableObject` base class (`AbilityId`, `DisplayName`, `BaseParams`, `UsesTargetRange`, `RequiresRadarLock`, `CreateRuntime()`). |
| `AbilityRuntimeBase.cs` | Per-slot runtime handler (`EffectiveParams`, `IAbilityModifier` list, `CanActivateServer`, `GetCooldownOverrideOnActivateServer`, `ConsumesUltimateChargeOnActivateServer`, `ExecuteServerActivate`, `ExecuteClientEffects`). |
| `AbilityContext.cs` | Context passed to every runtime (`Aircraft`, `Hardpoints`, `Loadout`, `TargetLock`, `Slot`, `LastClientAimTick`). |
| `AbilityRegistrySO.cs` | Maps `AbilityId` strings to `AbilityDefinitionSO` assets (`TryGetAbility`, `FillAbilitiesForSlot`). |
| `AircraftHardpoints.cs` | Stores socket transforms on `Aircraft.prefab` (`MuzzlePoints`, `WingPylons`, `ExhaustPoints`, `CenterOrigin`) so swapped aircraft models automatically fire from new hardpoints. |
| `NetworkAbilityLoadout.cs` | Server-authoritative 4-slot controller (`[LMB] Basic`, `[RMB] Secondary`, `[Space] Tactical`, `[E] Ultimate`). Handles input sampling, resources (Cooldown/Charges/Heat/UltCharge), instant test swapping (`RequestSwapSlotAbilityServerRpc`), deferred next-respawn queueing (`QueueNextRespawnAbilityServerRpc` applied inside `ResetSlotsOnRespawnServer()`), Radar Jamming lockout (`IsSlotRadarJammed`), Temporal Anchor state, Stealth cloak + `3s` kill-retrigger + `0.75s` fire-pause (`_stealthRetriggerFirePauseEndTick`), and Kamikaze state/collision/detonation. |
| `LocalVisualEffectRunner.cs` | Temporary primitive/trail-based visual effects helper (`SpawnBolt`, `SpawnTracerBolt`, `SpawnPulse`). **Primary target for VFX upgrades.** |

### C. Combat & Spawned Gameplay Entities (`Assets/Scripts/Combat/`)
| Script | Responsibility |
|---|---|
| `IDamageable.cs` | `DamageInfo` struct + `IDamageable` interface (`IsAlive`, `TakeDamageServer`). |
| `NetworkAircraftHealth.cs` | Server health, spawn protection, Kamikaze invulnerability, Hacking Drone marked-damage amplification (`GetIncomingDamageMultiplier`), kill/death counters, Ult charge gain (`+8%` hit, `+28%` kill), Invisibility kill-retrigger call, farthest-spawn respawn loop. |
| `ServerBallisticManager.cs` | Server-only tick ballistic simulation (`SpawnRoundServer`) using swept ray/sphere hits + rollback check (`AircraftRollbackHistory`). |
| `AircraftRollbackHistory.cs` | Per-aircraft tick transform history for lag-compensated ballistic hit detection. |
| `NetworkTargetLock.cs` | MMB target lock (`_lockedTarget`) supporting alive `NetworkAircraft` (unless stealthed) and enemy `NetworkHoloClone`, suppressed when jammed by a Hacking Drone. |
| `NetworkRocketProjectile.cs` | Networked rocket/missile entity (`ActiveProjectiles`) supporting straight rockets, capped homing, Manual-Aim guidance circle steering, EMP stasis (`emp_shock`), splash damage, `ClearEnemyProjectilesInRadiusServer`, and `BreakHomingLocksOnServer`. |
| `NetworkHackingDrone.cs` | Networked 1-HP orbiting drone (`ActiveDrones`): jams victim radar & `RequiresRadarLock` systems while `<100u`, applies marked incoming damage multiplier (`1.3x`), drops enemy lock if its own owner gets hacked, and triggers expiry EMP shock (`1.4s` + `15` dmg) if not shot down. |
| `NetworkHoloClone.cs` | Networked decoy aircraft (`ActiveClones`, `25 HP`): flies scripted weave with wing trails, appears as a real enemy to opponents (baits bullets, locks, homing/manual missiles, hacking drones), shows `[DECOY]` to owner, notifies both sides on destruction. |
| `NetworkPhantomWingman.cs` | Networked escort wingman (`PhantomWingman.prefab`): mirrors leader formation and fires exact quadratic-intercept ballistic rounds (`ServerBallisticManager.SpawnRoundServer` + tracers) at marked/forward enemies. |

### D. Networking & Current Prototype UI (`Assets/Scripts/Networking/`)
| Script | Responsibility |
|---|---|
| `NetworkMatchFeed.cs` | Replicated `SyncList<string>` chat + server join/kill feed (used by top-right match feed). |
| `ConnectionUI.cs` | **All current prototype IMGUI HUD, Menus, `Tab` Leaderboard, `Esc` Pause Menu (with next-respawn loadout pickers), Quick-Test Switchers, Markers & Crosshairs.** Intended to be themed, refactored, or replaced cleanly with Unity UI Toolkit / UGUI Canvas while keeping its public state/RPC integration points. |

---

## 4. Complete Ability Catalog (`Assets/Settings/Abilities/`)

All **19 abilities** currently registered in `AbilityRegistry.asset`:

### Basic Fire (`LMB`, Slot 0)
- `BasicCannonAbility.asset` — `proto_basic_cannon` (**Autocannon**): `PrototypeProjectileAbilitySO` (Heat-based ballistic cannon + client tracers).

### Secondary Fire (`RMB`, Slot 1)
- `RocketSalvoAbility.asset` — `proto_rocket_salvo` (**Rocket Salvo**): `PrototypeSalvoAbilitySO` (3-charge rapid unguided rocket launches).
- `HomingMissileAbility.asset` — `sec_homing_missile` (**Homing Missile**): `HomingMissileAbilitySO` (`RequiresRadarLock = true`; tracks MMB lock with capped turn rate).
- `ShockRocketAbility.asset` — `sec_shock_rocket` (**Shock Rocket**): `ShockRocketAbilitySO` (high-speed large proximity EMP blast holding targets nearly stationary).
- `RailGunAbility.asset` — `sec_rail_gun` (**360 Rail Gun**): `RailGunAbilitySO` (`HoldAndRelease` 360° free-aim high-velocity railgun slug).
- `HackingDroneAbility.asset` — `sec_hacking_drone` (**Hacking Drone**): `HackingDroneAbilitySO` (`RequiresRadarLock = true`; jams enemy radar & lock-based abilities, `+30%` marked damage, `1.4s` EMP finale on expiry).
- `ManualRocketAbility.asset` — `sec_manual_rocket` (**Manual Missile**): `ManualRocketAbilitySO` (`RequiresRadarLock = true`; `392` speed, `5.4s` fuel, `0.073` HUD circle ratio, steers while target + missile stay in HUD circle).

### Tactical (`Space`, Slot 2)
- `AfterburnerAbility.asset` — `proto_afterburner` (**Afterburner**): `PrototypeFlightBoostAbilitySO` (`1.55x` speed, `2.8s`).
- `CobraTurnAbility.asset` — `tac_cobra_turn` (**Cobra Snap-Turn**): `PrototypeFlightBoostAbilitySO` (`0.3x` speed brake, `2.45x` turn rate, `0.7s`).
- `PhaseBlinkAbility.asset` — `tac_phase_blink` (**Phase Blink**): `PhaseBlinkAbilitySO` (`280u` forward warp along cursor aim, `0.35s` phase invuln, breaks homing locks).
- `TemporalAnchorAbility.asset` — `tac_temporal_anchor` (**Temporal Rewind**): `TemporalAnchorAbilitySO` (press once to drop `7s` anchor; press again to warp back, break locks, heal `55%` lost HP).
- `HoloCloneAbility.asset` — `tac_holo_clone` (**Holo-Clone**): `HoloCloneAbilitySO` (deploys `25 HP` enemy-baiting decoy jet for `8s`).
- `SpatialSwitchAbility.asset` — `tac_spatial_switch` (**Spatial Switch**): `SpatialSwitchAbilitySO` (swaps sky position AND orientation with locked/cone enemy within `850u`).

### Ultimate (`E`, Slot 3)
- `OverdriveUltAbility.asset` — `proto_overdrive_ult` (**Overdrive**): `PrototypeOverdriveUltAbilitySO` (`1.45x` speed, `1.4x` turn, `4.5s`).
- `MissileSwarmAbility.asset` — `ult_missile_swarm` (**Missile Swarm**): `MissileSwarmAbilitySO` (`8` fanning micro homing missiles across locked/cone enemies).
- `EmpNovaAbility.asset` — `ult_emp_nova` (**EMP Arena Nova**): `EmpNovaAbilitySO` (`550u` wave clearing enemy rockets/drones/clones, `2.5s` EMP + `22` dmg, vents heat & resets Secondary).
- `InvisibilityAbility.asset` — `ult_invisibility` (**Invisibility**): `InvisibilityAbilitySO` (`7s` visual+radar stealth; breaks on attack; kill within `3s` retriggers cloak once + `0.75s` hold-fire pause).
- `KamikazeAbility.asset` — `ult_kamikaze` (**Kamikaze**): `KamikazeAbilitySO` (`9s` invulnerable `3x` speed missile with attacks locked; `125` dmg one-shot on collision or `175u` scaled blast on exit/recast).
- `PhantomSquadronAbility.asset` — `ult_phantom_squadron` (**Phantom Squadron**): `PhantomSquadronAbilitySO` (2 flanking escort jets firing quadratic-intercept tracers for `8.5s`).

---

## 5. Guide for UI, 3D Assets, VFX & Audio Chat (**Read Before Editing**)

### A. Replacing 3D Models, Prefab Visuals & Materials
1. **Aircraft Model (`Aircraft.prefab` & `HoloClone.prefab` & `PhantomWingman.prefab`):**
   - Put the new 3D mesh hierarchy under the **`Visuals`** child GameObject (`NetworkAircraft._visualRoot`, `NetworkObject._graphicalObject`).
   - **Keep root components untouched:** `NetworkObject`, `NetworkAircraft`, `AircraftRollbackHistory`, `NetworkAircraftHealth`, `NetworkTargetLock`, `AircraftHardpoints`, `NetworkAbilityLoadout`, and the `BoxCollider` (`11.5 × 5.2 × 11.5`) on the root!
   - **Why:** `NetworkAircraft.Awake()` caches all `Renderer`s and `TrailRenderer`s under `VisualTarget` so `ApplyStealthVisuals()` automatically hides any new jet model & trails during `Invisibility`!
   - Re-assign `AircraftHardpoints` child transforms (`MuzzlePoints`, `WingPylons`, `ExhaustPoints`, `CenterOrigin`) to match your new model's gun barrels, wing hardpoints, and jet exhausts.
   - *(Optional)* Keep `HoloClone.prefab`'s `Visuals` identical to `Aircraft.prefab` so enemy decoys remain convincing.
2. **Projectiles & Drones (`*Projectile.prefab`, `HackingDrone.prefab`):**
   - You may replace child visual meshes/materials/particles/trails freely, **but keep** `NetworkObject`, the `NetworkRocketProjectile` / `NetworkHackingDrone` / `NetworkHoloClone` / `NetworkPhantomWingman` component, `Collider` sizes, and `DefaultPrefabObjects.asset` registration intact.
   - If you rebuild/duplicate prefabs via code, remember FishNet's `AssetPathHash` (`Tools > Fish-Networking > Utility > Refresh Default Prefabs`).

### B. Replacing or Styling the UI (`ConnectionUI.cs` -> UGUI / UI Toolkit)
Do **NOT** move gameplay logic out of `NetworkAircraft`, `NetworkAbilityLoadout`, or `NetworkAircraftHealth` into UI scripts. Instead, read their existing public state/events cleanly:

- **Input/Focus Static Flags (CRITICAL — keep updated!):**
  - `ConnectionUI.IsPointerOverConnectionPanel` -> Set `true` when cursor hovers over interactive UI panels/buttons so clicking UI does not fire guns or trigger scroll zoom.
  - `ConnectionUI.IsTypingChat` -> Set `true` when typing in pilot name, IP, or chat input fields so `W/A/S/D/Space/E` aren't captured by flight controls.
  - `ConnectionUI.IsPauseMenuOpen` -> Toggled by `Esc` when connected; suspends flight steering, throttle/roll, shooting, target locking, and camera zoom while letting multiplayer continue live (`NetworkAircraft`, `NetworkAbilityLoadout`, `NetworkTargetLock`, `AircraftChaseCamera` check this flag).
  - `ConnectionUI.LocalPlayerName` & `SelectedSecondaryAbilityId` / `SelectedTacticalAbilityId` / `SelectedUltimateAbilityId` -> Read automatically by `NetworkAircraft` and `NetworkAbilityLoadout` on spawn!
- **Menus, Scoreboard & Loadout Swapping:**
  - `Tab` (hold): Opens centered Leaderboard sorted by `Kills` descending then `Deaths` ascending (`FLYING` / `RESPAWN` status without leaking enemy `IsStealthed`).
  - `Esc` (toggle): Opens centered Pause Menu with `Resume`, `Disconnect`, `Cancel Pending Swaps`, and 4-slot **Next-Respawn Loadout Pickers** calling `QueueNextRespawnAbilityServerRpc(slotByte, abilityId)`. Queued swaps appear as `NEXT LIFE` badges and apply cleanly inside `ResetSlotsOnRespawnServer()` when the aircraft dies and respawns (the bottom `RMB:`/`SPC:`/`ULT:` instant strips remain enabled for rapid testing).
- **Read-Only Telemetry APIs for Your New HUD:**
  - Local Player: `NetworkAircraft.LocalPlayer` (`CurrentState.Speed`, `.Throttle`, `.Position.y`, `CurrentAimDirection`, `AimWorldPoint`, `IsInsideDeadzone`, `IsFreeAiming`, `IsStealthed`, `IsKamikazeActive`, `StealthRemainingSeconds`, `KamikazeRemainingSeconds`, `HasFlightModifier("emp_shock")`).
  - Health / Respawn / K-D: `NetworkAircraftHealth` (`CurrentHealth`, `MaxHealth`, `IsAlive`, `Kills`, `Deaths`, `LastAttackerName`, `IsSpawnProtected`, `RespawnRemainingSeconds`).
  - Target Lock: `NetworkTargetLock` (`HasLock`, `LockedTargetObject`, `LockedVisualTransform`, `LockedVelocity`, `LockedDisplayName`).
  - Abilities & Slots: `NetworkAbilityLoadout` (`GetSlotDefinition(i)`, `GetSlotNetState(i)`, `GetSlotRuntime(i)`, `GetCooldownRemainingSeconds(i)`, `GetChargeRegenRemainingSeconds(i)`, `HasActiveTemporalAnchor`, `TemporalAnchorPosition`, `TemporalAnchorRemainingSeconds`, `QueueNextRespawnAbilityServerRpc(slotByte, abilityId)`, `ClearPendingRespawnAbilitiesServerRpc()`, `GetPendingRespawnAbilityId(i)`, `HasAnyPendingRespawnSwaps()`, `RequestSwapSlotAbilityServerRpc(slotByte, abilityId)`).
  - Hacking Drone Status: `NetworkHackingDrone.IsAircraftHacked(aircraft, out NetworkHackingDrone drone)` (`drone.HackRemainingSeconds`, `drone.MarkedDamageMultiplier`).
  - Threat Warning: `NetworkRocketProjectile.IsThreateningAircraft(localAircraft, out float dist)`.
  - Match Feed / Chat: `NetworkMatchFeed` (`SendChatServerRpc` / feed messages).
  - Hitmarker / Combat Banners: `ConnectionUI.RegisterHitmarker(bool isKill)` and `ConnectionUI.ShowCombatBanner(string msg, Color color, float duration)` are already invoked by server RPCs; hook your new HUD directly into those callbacks!
  - Lead Math: `ConnectionUI.TryComputeInterceptPoint(...)` is `public static` and can be moved to a static utility or called directly.

### C. Upgrading VFX & Audio
- Upgrade `LocalVisualEffectRunner.cs` (or swap its primitive spheres/lines for URP Particle Systems / Shader Graph / VFX Graph + AudioSources triggered at spawn/pulse calls) — server simulation and hit detection do not depend on `LocalVisualEffectRunner`.
- Engine audio, wind, afterburner roar, lock-on tone, and EMP static can attach cleanly as **client-only MonoBehaviours** on `Aircraft.prefab` (checking `IsOwner` / `NetworkAircraft.CurrentState` / `HasFlightModifier` / `NetworkRocketProjectile.IsThreateningAircraft`).

### D. Strict Guardrails ("Do Not Break")
1. Do **NOT** change `Assets/DefaultPrefabObjects.asset` entries or remove `NetworkObject` components from spawned prefabs.
2. Do **NOT** delete `Assets/Settings/Abilities/*.asset` or break `AbilityRegistry.asset` GUID links.
3. Do **NOT** modify `AircraftFlightMath.cs` or `NetworkAircraft` `[Replicate]`/`[Reconcile]` tick order for visual changes.
4. Keep `AirCroftStep1Setup.cs` consistent if you add new prefabs, materials, or scene objects (note `AirCroft > Build Step 1 Scene & Prefab` recreates `SampleScene` UI/TestArena — avoid overwriting custom scene art with `BuildAll()` once you begin hand-crafting the map!).
