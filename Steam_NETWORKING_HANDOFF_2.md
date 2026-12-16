# AirCroft — Steam Networking Handoff & Architecture Reference (`Steam_NETWORKING_HANDOFF_2`)

> **Scope:** Complete, codebase-verified reference of AirCroft's current **FishNet** networking architecture, every networked script/scene/prefab/RPC/SyncVar, and the exact seams for integrating **Steamworks.NET + FishySteamworks** (Steam Lobbies, friend invites, and Steam P2P relay).

---

## 1. Current Networking Stack & Status

- **Unity Version:** `6000.3.11f1` (URP `17.3.0`, Input System `1.19.0`)
- **Netcode:** **FishNet** (`com.firstgeargames.fishnet` in `Packages/manifest.json`)
- **Current Transport:** **Tugboat** (`FishNet.Transporting.Tugboat.Tugboat`), default port **`7770`**, default client address **`127.0.0.1`**
- **Tick Rate:** **`60 Hz`** (`TimeManager._tickRate: 60`)
- **Topology:** Client-hosted **Listen Server** (Host = Server + Local Client; remote players connect via UDP/IP)
- **Local Multi-Client Testing:** **Unity Multiplayer Play Mode** (`com.unity.multiplayer.playmode` `2.0.2`)
- **Steam Status:** No Steamworks (`Steamworks.NET`) or `FishySteamworks` transport package is installed yet in `Packages/manifest.json` or `Assets/`. Everything currently uses `Tugboat` via `ConnectionUI`.

---

## 2. Where Network Objects Live (Scenes & Prefabs)

### A. Build-Enabled Arena Scenes (`ProjectSettings/EditorBuildSettings.asset`)
All three scenes share the **same networked scene layout**:
1. `Assets/Scenes/SampleScene.unity` (**NEON NIGHT** — default entry scene)
2. `Assets/Scenes/SampleScene_Day.unity` (**COASTAL NOON**)
3. `Assets/Scenes/SampleScene_Sunset.unity` (**GOLDEN HOUR**)

Each arena scene contains:
- **`NetworkManager` GameObject:**
  - `NetworkManager`
  - `TimeManager` (`60 Hz`)
  - `Tugboat` (port `7770`, client address `127.0.0.1`)
  - `ConnectionUI` (`_renderLegacyImGui = false`, references `AbilityRegistrySO`)
  - Note: FishNet's `PlayerSpawner` is **intentionally omitted/destroyed** (`AirCroftMatchLobbySceneSetup.cs` strips it from all 3 scenes, and `ConnectionUI.Awake()` calls `Destroy(_playerSpawner)` defensively) so `NetworkMatchLobby` has exclusive authority over Hangar Lobby deferred spawning.
- **`MatchFeed` GameObject (`NetworkObject`, in-scene):**
  - `NetworkObject`
  - `ServerBallisticManager` (`TickNetworkBehaviour`)
  - `NetworkMatchFeed` (`NetworkBehaviour`)
  - `NetworkMatchLobby` (`NetworkBehaviour` — attached across all 3 scenes by `AirCroft/Networking/Attach NetworkMatchLobby To All Victoria Bay Scenes`)
- **`SpawnPoints` Hierarchy:** Child `Transform`s discovered dynamically by `NetworkMatchLobby.SelectSafestSpawnPoint(...)` and `ConnectionUI.RebindSceneSpawnsAndFeed()`.

### B. Registered Spawnable Network Prefabs (`Assets/DefaultPrefabObjects.asset`)
Every `NetworkObject` spawned at runtime must remain in `Assets/DefaultPrefabObjects.asset` (11 entries currently):
- Playable Jets (`Assets/Resources/AircraftCatalog.asset` maps `JetId` -> `NetworkObject` prefab):
  - `cyberjet` -> `Assets/Prefabs/Aircraft.prefab`
  - `cyberjet_mk2` -> `Assets/Prefabs/Aircraft_CyberJet2.prefab`
  - `stealth_wing` -> `Assets/Prefabs/Aircraft_StealthWing.prefab`
- Rockets / Missiles (`NetworkRocketProjectile`):
  - `Assets/Prefabs/RocketProjectile.prefab`
  - `Assets/Prefabs/HomingMissileProjectile.prefab`
  - `Assets/Prefabs/ShockRocketProjectile.prefab`
  - `Assets/Prefabs/ManualMissileProjectile.prefab`
  - `Assets/Prefabs/SwarmMissileProjectile.prefab`
- Autonomous / Summoned Units:
  - `Assets/Prefabs/HackingDrone.prefab` (`NetworkHackingDrone`)
  - `Assets/Prefabs/HoloClone.prefab` (`NetworkHoloClone`)
  - `Assets/Prefabs/PhantomWingman.prefab` (`NetworkPhantomWingman`)

> **Prefab Hash Note:** `AirCroftStep1Setup.cs` uses `PreserveExistingAssetPathHash(...)` and `Tools/Fish-Networking/Utility/Refresh Default Prefabs`. Any transport change does **not** alter `DefaultPrefabObjects`, provided you do not break prefab `AssetPathHash` values.

---

## 3. Connection, Scene Loading & Hangar Lobby Flow

### A. Connection Entry & Transport Control (`Assets/Scripts/Networking/ConnectionUI.cs`)
`ConnectionUI` owns the low-level FishNet `NetworkManager` & `Tugboat` lifecycle (even when `_renderLegacyImGui` is `false`, `AirCroftUIController` calls into `ConnectionUI` methods):

- **UI Bindings (`AirCroftUIController.cs` -> `ConnectionUI`):**
  - Host button calls `_connectionUi.StartHost()`
  - Client join button calls `_connectionUi.StartClient(ip)`
  - Endpoint setter: `_connectionUi.SetServerEndpoint(address, port)` / `_connectionUi.SetLocalPlayerName(callsign)`
  - Arena switching: `_connectionUi.SelectArenaScene(sceneName)` (calls `NetworkMatchLobby.Active.SetArenaSceneServerRpc(sceneName)` when connected as Host, or loads locally offline)
  - Jet selection: `_connectionUi.SetSelectedJetId(jetId)` (persists to `PlayerPrefs` and calls `NetworkMatchLobby.Active.UpdateLobbyProfileServerRpc(...)` when connected)
  - Disconnect button calls `_connectionUi.StopConnections()`

- **Host Startup Sequence (`StartHost` lines 374-384):**
  1. `EnsureNetworkRefs()` finds `NetworkManager` and `Tugboat`.
  2. `BindFishNetSceneEvents()` subscribes to `ServerManager.OnServerConnectionState` and `SceneManager.OnLoadEnd`.
  3. `ConfigureTugboat(_address, _port)` sets `Tugboat` address & port.
  4. `NetworkMatchLobby.ResetServerSessionCache(SelectedArenaSceneName)`.
  5. Sets `_pendingHostGlobalScene = true` and starts `_networkManager.ServerManager.StartConnection()`.
  6. In `HandleServerConnectionState(Started)`: loads `SelectedArenaSceneName` globally (`NetworkManager.SceneManager.LoadGlobalScenes(sld)` with `ReplaceOption.All`), setting `_pendingHostClientConnect = true`.
  7. In `HandleFishNetSceneLoadEnd(QueueData.AsServer)`: starts the local host client (`_networkManager.ClientManager.StartConnection()`).

- **Client Startup Sequence (`StartClient` lines 386-397):**
  1. `EnsureNetworkRefs()`, `BindFishNetSceneEvents()`.
  2. Sets `LocalPlayerName`, calls `ConfigureTugboat(_address, _port)`.
  3. Calls `_networkManager.ClientManager.StartConnection()`.

### B. Hangar Lobby & Deferred Spawning (`Assets/Scripts/Networking/NetworkMatchLobby.cs`)
Placed on the in-scene `MatchFeed` `NetworkObject`. Survives Host global scene switches (`Night` / `Day` / `Sunset`) via static server cache (`s_cachedMatchStarted`, `s_cachedArenaScene`, `s_cachedHostClientId`, `s_cachedProfiles`):

- **Synced State:**
  - `SyncVar<bool> _matchStarted` (`MatchStarted`)
  - `SyncVar<string> _selectedArenaScene` (`SelectedArenaScene`)
  - `SyncList<LobbyPlayerEntry> _players` (`ClientId`, `PlayerName`, `SelectedJetId`, `IsHost`, `IsDeployed`)
  - Event: `NetworkMatchLobby.LobbyStateChanged` (consumed by `AirCroftUIController`)
- **Host Detection (`IsHostConnectionServer`):**
  - Checks `ClientManager.Connection.ClientId == conn.ClientId`, fallback `cid == 0` when `s_cachedHostClientId < 0`, then `s_cachedHostClientId`.
- **Client -> Server RPCs (`RequireOwnership = false`):**
  - `UpdateLobbyProfileServerRpc(callsign, jetId, sender)` — updates callsign & chosen jet in lobby roster (`OnStartClient` sends this immediately on connect).
  - `SetArenaSceneServerRpc(sceneName, sender)` — Host-only before match start; runs `NetworkManager.SceneManager.LoadGlobalScenes(...)` with `ReplaceOption.All`.
  - `StartMatchServerRpc(sender)` — Host-only; sets `_matchStarted = true` and broadcasts match start to `NetworkMatchFeed`.
  - `RequestSpawnServerRpc(jetId, callsign, sender)` — verifies `_matchStarted`, prevents duplicate ship for `sender`, resolves prefab from `AircraftCatalogSO.LoadDefault()`, picks safest spawn point via `SelectSafestSpawnPoint`, calls `NetworkManager.GetPooledInstantiated(...)` + `ServerManager.Spawn(nob, sender)`.
  - `RequestReturnToHangarServerRpc(sender)` — despawns `sender`'s aircraft (`ServerManager.Despawn`) and clears `IsDeployed` in `_players`.

---

## 4. Complete Gameplay Network Inventory (`Assets/Scripts/`)

| File | Base Class | Networked State & RPCs | Ownership / Authority Notes |
|---|---|---|---|
| `Aircraft/NetworkAircraft.cs` | `TickNetworkBehaviour` | `[Replicate] PerformReplicate`, `[Reconcile] PerformReconcile`, `SyncVar<string> _playerName`, `SyncList<FlightModifier> _flightModifiers`, `[ServerRpc] RequestSetPlayerNameServerRpc`, `[ObserversRpc] ResetFlightStateObserversRpc`, `[ObserversRpc] TeleportObserversRpc` | Server-authoritative deterministic flight (`AircraftFlightMath.Step`) with client prediction. Maintains `LocalPlayer` and `ActiveAircraft`. |
| `Combat/NetworkAircraftHealth.cs` | `TickNetworkBehaviour, IDamageable` | `SyncVar<float> _currentHealth`, `SyncVar<bool> _isAlive`, `SyncVar<uint> _spawnProtectionEndTick`, `SyncVar<uint> _respawnEndTick`, `SyncVar<int> _kills`, `SyncVar<int> _deaths`, `SyncVar<string> _lastAttackerName`, `SyncVar<bool> _suppressDefaultDeathVfx`, `[ObserversRpc] PlayCrashExplosionObserversRpc` | Server-only `TakeDamageServer`, respawn loop (`SelectBestSpawnPoint` -> `NetworkMatchLobby.SelectSafestSpawnPoint`), and `NetworkMatchFeed` kill broadcasts. |
| `Combat/ServerBallisticManager.cs` | `TickNetworkBehaviour` | Server tick simulation of ballistic rounds (`SpawnRoundServer`); temporarily rewinds target transforms via `AircraftRollbackHistory` for lag compensation. | Lives on in-scene `MatchFeed` `NetworkObject`. |
| `Combat/NetworkTargetLock.cs` | `TickNetworkBehaviour` | `SyncVar<NetworkObject> _lockedTarget`, `[ServerRpc] RequestSetLockedTargetServerRpc` | Owner sends desired `NetworkObject` lock; server validates alive + non-stealthed + non-jammed state. |
| `Abilities/NetworkAbilityLoadout.cs` | `TickNetworkBehaviour` | `SyncList<AbilitySlotNetState> _slotStates`, `SyncList<string> _pendingRespawnAbilityIds`, `SyncVar<TemporalAnchorNetState> _temporalAnchor`, `SyncVar<uint>` stealth/retrigger/fire-pause/kamikaze ticks, `SyncVar<bool> _stealthCanRetrigger`; ServerRpcs: `SetSlotHeldServerRpc`, `TriggerSlotPressServerRpc`, `SetManualGuidedTargetServerRpc`, `QueueNextRespawnAbilityServerRpc`, `ClearPendingRespawnAbilitiesServerRpc`, `RequestSwapSlotAbilityServerRpc`; ObserversRpcs: `PlaySlotEffectsObserversRpc`, `PlayWorldPulseObserversRpc`, `PlayWorldExplosionObserversRpc`; TargetRpcs: `NotifyHitConfirmTargetRpc`, `NotifyKillConfirmTargetRpc`, `NotifyCombatBannerTargetRpc` | Applies UI Toolkit / Pause Menu pre-selected & next-respawn abilities; enforces server cooldown/heat/charge/ult resources and stealth/kamikaze rules. |
| `Combat/NetworkRocketProjectile.cs` | `TickNetworkBehaviour` | `SyncVar<Vector3> _velocity`, `SyncVar<NetworkObject> _homingTarget`, `SyncVar<int> _syncedAttackerClientId`, `SyncVar<bool> _isManualGuided`, `SyncVar<uint> _fuelEndTickSync`, `SyncVar<float> _hudCircleRatioSync`, `[ObserversRpc] PlayExplosionObserversRpc` | Server swept collision, homing/manual guidance, EMP stasis, client extrapolation. |
| `Combat/NetworkHackingDrone.cs` | `TickNetworkBehaviour, IDamageable` | `SyncVar<Vector3> _velocity`, `SyncVar<NetworkObject> _targetAircraft`, `SyncVar<bool> _isHacking`, `SyncVar<bool> _isAlive`, `SyncVar<float> _markedDamageMultiplierSync`, `SyncVar<uint> _hackEndTickSync`, `[ObserversRpc] PlayPulseObserversRpc` | Server homing + orbit, radar jam check (`IsAircraftHacked`), incoming damage multiplier, expiry EMP shock. |
| `Combat/NetworkHoloClone.cs` | `TickNetworkBehaviour, IDamageable` | `SyncVar<Vector3> _velocity`, `SyncVar<Quaternion> _rotation`, `SyncVar<int> _ownerClientId`, `SyncVar<string> _decoyName`, `SyncVar<float> _currentHealth`, `SyncVar<float> _maxHealth`, `SyncVar<bool> _isAlive`, `[ObserversRpc] PlayPulseObserversRpc` | Server weave flight & baiting; despawns when destroyed/expired. |
| `Combat/NetworkPhantomWingman.cs` | `TickNetworkBehaviour` | `SyncVar<NetworkObject> _leaderAircraft`, `SyncVar<Vector3> _formationOffset`, `[ObserversRpc] PlayWingmanShotObserversRpc`, `[ObserversRpc] PlayDisappearObserversRpc` | Server formation tracking + `ServerBallisticManager.SpawnRoundServer`. |
| `Networking/NetworkMatchFeed.cs` | `NetworkBehaviour` | `SyncList<FeedEntry> _entries`, `[ServerRpc(RequireOwnership = false)] SendChatMessageServerRpc` | Hooks `ServerManager.OnRemoteConnectionState` for disconnect messages; synced across clients on `MatchFeed`. |

---

## 5. Steamworks + `FishySteamworks` Integration Guide

Because all gameplay scripts (`NetworkAircraft`, `NetworkAbilityLoadout`, `NetworkMatchLobby`, `NetworkAircraftHealth`, etc.) talk **only** to FishNet (`NetworkManager`, `ServerManager`, `ClientManager`, `SceneManager`, RPCs, SyncVars) and **never** directly to `Tugboat`, **zero flight/combat/ability logic needs to change**.

Only the **transport layer + session/lobby discovery + UI connection hooks** change:

### Step 1 — Packages & Scene Transport Setup
1. Install **Steamworks.NET** (e.g. `com.rlabrecque.steamworks.net`) and **FishySteamworks** (FishNet Steam transport).
2. Add a **`SteamManager`** bootstrapper (persistent `DontDestroyOnLoad`, calls `SteamAPI.Init()`, ticks `SteamAPI.RunCallbacks()`, calls `SteamAPI.Shutdown()` cleanly).
3. On `NetworkManager` across **all 3 arena scenes** (`SampleScene.unity`, `SampleScene_Day.unity`, `SampleScene_Sunset.unity`):
   - Replace `Tugboat` with `FishySteamworks`, **OR** use FishNet **`Multipass`** containing both `FishySteamworks` (index 0, Steam P2P) and `Tugboat` (index 1, local LAN / Unity MPPM testing where two local editors cannot log into separate Steam accounts easily).
   - Ensure `TransportManager` on `NetworkManager` points to `FishySteamworks` (or `Multipass`).

### Step 2 — Exact Places `Tugboat` Is Coupled Today
1. **`Assets/Scripts/Networking/ConnectionUI.cs`:**
   - Line 10 (`using FishNet.Transporting.Tugboat;`), line 127 (`private Tugboat _tugboat;`), lines 171 / 420-432 (`EnsureNetworkRefs` & `ConfigureTugboat(address, port)`), lines 379 / 395 (`StartHost()` & `StartClient()`), and IMGUI host/join fields (`_address`, `_port`).
   - Refactor `ConnectionUI` transport configuration behind clean Steam/IP methods (e.g. `StartSteamHost()`, `StartSteamClient(CSteamID hostSteamId)` setting `FishySteamworks.SetClientAddress(hostSteamId.ToString())` / `Multipass`, while keeping optional `Tugboat` IP fallback if desired).
2. **`Assets/Scripts/UI/AirCroftUIController.cs`:**
   - Currently binds `_mmConfirmConnectBtn` (lines 596-610), `_ipInput` / `_portInput`, and `_callsignInput` to call `_connectionUi.StartHost()` / `_connectionUi.StartClient(...)`.
   - Extend/swap the Main Menu Connect screen to support:
     - **Host Lobby** (`SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly / Public, maxPlayers)` -> store host `SteamUser.GetSteamID()` in lobby metadata `"HostAddress"` -> start FishNet Host)
     - **Server / Lobby Browser** (`SteamMatchmaking.RequestLobbyList` -> join lobby -> read `"HostAddress"` -> start FishNet Client)
     - **Steam Friend Invite (`GameLobbyJoinRequested_t` callback / `+connect_lobby <id>` launch arg)** -> join lobby automatically -> connect FishNet Client
     - **Steam Callsign Default:** Pre-fill `LocalPlayerName` from `SteamFriends.GetPersonaName()` when Steam is initialized.

### Step 3 — Codebase-Specific Gotchas to Check During Steam Integration
1. **Keep All 3 Scenes Identical:**
   `StartHost()` and `NetworkMatchLobby.SetArenaSceneServerRpc(...)` trigger `NetworkManager.SceneManager.LoadGlobalScenes` with `ReplaceOption.All`. Every scene (`SampleScene`, `SampleScene_Day`, `SampleScene_Sunset`) **must** have the identical `NetworkManager` + `Transport` (`FishySteamworks` / `Multipass`) configuration, or switching arenas (`Night`/`Day`/`Sunset`) will break transport components.
2. **Host Identification in `NetworkMatchLobby.IsHostConnectionServer`:**
   Currently (`NetworkMatchLobby.cs` lines 210-265), `RegisterOrUpdateClientServer` falls back to `cid == 0` when `s_cachedHostClientId < 0` on a listen server (`ClientManager.Connection.ClientId` is checked first). Verify with `FishySteamworks` that local host client connection sets `s_cachedHostClientId` accurately and stays valid across `LoadGlobalScenes(ReplaceOption.All)`.
3. **Multiplayer Play Mode (MPPM) + Steam:**
   Steam client prevents two separate processes on the same Windows PC from running two different Steam accounts simultaneously. Keeping **`Multipass` (`FishySteamworks` + `Tugboat`)** lets developers test Host+Client in MPPM via `Tugboat` locally while shipping/testing P2P over `FishySteamworks` between real PCs.
4. **Windows Standalone Build Pipeline (`Assets/Editor/AirCroftBuildPipeline.cs`):**
   - Remember `steam_appid.txt` placement in `Builds/Windows/` for local dev builds (and exclusion/replacement with your real AppID for release builds), plus verifying `SteamAPI.RestartAppIfNecessary` only runs when shipped outside Editor dev if used.
5. **Input System / Overlay Focus:**
   If Steam Overlay (`Shift+Tab`) opens mid-flight, check `Application.isFocused` / `GameOverlayActivated_t` to pause steering & release held fire (`ConnectionUI.SetExternalUiState(...)`) just like Pause Menu does.
