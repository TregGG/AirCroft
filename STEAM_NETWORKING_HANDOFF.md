# AirCroft — Steamworks & Multiplayer Networking Handoff Guide

> **For the Next Agent:** Read this document first before proposing your Steam integration plan. It explains **exact file paths, line numbers, runtime lifecycles, scene wiring, UI element IDs, and hard-won gotchas** for AirCroft's existing FishNet multiplayer stack so you can cleanly integrate **Steamworks.NET + FishySteamworks + Steam Friends Invites** without breaking LAN/Editor testing, the Hangar Lobby, or synced Night/Day/Sunset scene switching.

---

## 1. Project Snapshot & Mandatory Workflow Rules

- **Workspace:** `d:\unity\AirCroft` (Windows 64-bit, Unity `6000.3.11f1`, URP `17.3.0`, Input System `1.19.0`, UI Toolkit)
- **Git Branch:** `main` (latest commit `685cd2c`, tagged release `v0.1.1-playtest` at `935d682`)
- **Installed Netcode (`Packages/manifest.json`):**
  - `com.firstgeargames.fishnet` (`4.7.5`, git URL — **already includes `Multipass.cs`**)
  - `com.unity.multiplayer.playmode` (`2.0.2`) for local multi-client Editor testing
  - **Not yet installed:** `Steamworks.NET` (`com.rlabrecque.steamworks.net`) and `FishySteamworks`
- **Mandatory Workflow Rules (`AGENTS.md`):**
  1. **Plan first, always:** Propose a clear phase-by-phase plan and get user confirmation before editing any code, packages, prefabs, or scenes.
  2. **One phase at a time:** Implement and compile-verify one phase cleanly in Unity (`0` Console errors) before starting the next.
  3. **Modularity:** Keep flight physics, FishNet networking, Steam lobby wrapper, `ScriptableObject` stats, abilities, audio, and UI cleanly decoupled.
- **Full Project Reference:** See [PROJECT_ARCHITECTURE.md](PROJECT_ARCHITECTURE.md) for all 58 runtime scripts, 19 abilities, 16 shaders, and 11 Editor scripts; see [DESIGN.md](DESIGN.md) for the Cyberpunk 2077 / Kiroshi UI Toolkit design system.

---

## 2. How Networking Currently Works (End-to-End)

### A. Topology & Transport Coupling
- **Topology:** Client-hosted **Listen Server** (Host = Server + Local Client; 60 Hz `TimeManager`; uncapped `_maximumClients = 4095`).
- **ONLY ONE runtime script references `Tugboat`:** `Assets/Scripts/Networking/ConnectionUI.cs` (lines `10`, `127`, `171`, `379`, `395`, `420–432`).
- **Zero gameplay scripts touch the transport layer:** `NetworkAircraft`, `NetworkAbilityLoadout`, `NetworkAircraftHealth`, `NetworkTargetLock`, `NetworkRocketProjectile`, `NetworkHackingDrone`, `NetworkHoloClone`, `NetworkPhantomWingman`, `ServerBallisticManager`, `NetworkMatchFeed`, and `NetworkMatchLobby` all sit cleanly above FishNet's `ServerManager` / `ClientManager` / `SceneManager`.

### B. Exact Scene Objects (Identical Across ALL 3 Victoria Bay Scenes)
All three build scenes (`Assets/Scenes/SampleScene.unity`, `SampleScene_Day.unity`, `SampleScene_Sunset.unity`) contain:
1. **`NetworkManager` GameObject** (`DontDestroyOnLoad` once active):
   - `NetworkManager` (FishNet core, references `Assets/DefaultPrefabObjects.asset`)
   - `TimeManager` (60 Hz)
   - `Tugboat` (current UDP/IP transport, default port `7770`, `_maximumClients: 4095`)
   - `ConnectionUI` (`_renderLegacyImGui = false`, bridges UI Toolkit to FishNet)
   - **NO `PlayerSpawner`!** (See Critical Gotcha #1 below.)
2. **`MatchFeed` GameObject** (scene `NetworkObject`):
   - `NetworkMatchLobby` — server-authoritative Hangar Lobby coordinator
   - `NetworkMatchFeed` — replicated `SyncList<string>` chat & kill/crash feed
   - `ServerBallisticManager` — server-side tick ballistic round simulation
3. **`UI` GameObject:** `UIDocument` (`Assets/UI/Screens/AirCroftRoot.uxml`) + `AirCroftUIController`.
4. **`Main Camera`:** `Camera` + `AircraftChaseCamera` (auto-rebinds to `NetworkAircraft.LocalPlayer` after every scene switch).
5. **`SpawnPoints`:** 4 spawn transforms (`SpawnPoint_1` .. `SpawnPoint_4`).

> **Important:** Any component added to `NetworkManager` (e.g., `Multipass`, `FishySteamworks`, `SteamLobbyManager`) **must be applied consistently to all 3 Victoria Bay scenes** (via an Editor setup script like `Assets/Editor/AirCroftMatchLobbySceneSetup.cs`), because players can preview or start from Night, Day, or Sunset!

### C. Exact Host / Join / Disconnect / Scene-Switch Lifecycle (`ConnectionUI.cs`)
Understanding this exact state machine in `Assets/Scripts/Networking/ConnectionUI.cs` is critical:

1. **Host Flow (`ConnectionUI.StartHost()`, lines `374–384`):**
   - Sets `LocalPlayerName`, calls `ConfigureTugboat(_address, _port)`.
   - Calls `NetworkMatchLobby.ResetServerSessionCache(SelectedArenaSceneName)` to clear stale session state.
   - Sets `_pendingHostGlobalScene = true; _pendingHostClientConnect = false;`
   - Calls `_networkManager.ServerManager.StartConnection()`.
   - When `HandleServerConnectionState` (`line 329`) receives `LocalConnectionState.Started`:
     - Sets `_pendingHostClientConnect = true;`
     - Loads `SelectedArenaSceneName` via `_networkManager.SceneManager.LoadGlobalScenes(sld)` (`ReplaceOption.All`).
   - When `HandleFishNetSceneLoadEnd` (`line 356`) finishes for the server (`args.QueueData.AsServer`):
     - Calls `_networkManager.ClientManager.StartConnection()` so the Host connects as a local client!
2. **Client Join Flow (`ConnectionUI.StartClient(string address)`, lines `386–397`):**
   - Sets `LocalPlayerName`, configures transport client address (`_address` + `_port`), and calls `_networkManager.ClientManager.StartConnection()`.
   - FishNet automatically loads the Host's current global arena scene (`SampleScene` / `_Day` / `_Sunset`) and spawns `NetworkMatchLobby` for the joining client.
3. **Disconnect Flow (`ConnectionUI.StopConnections()`, lines `399–414`):**
   - Stops `ClientManager`, stops `ServerManager` (if hosting), and calls `NetworkMatchLobby.ResetServerSessionCache(...)`.
   - **Steam hook needed here:** Also leave the active Steam Lobby (`SteamMatchmaking.LeaveLobby(...)`) whenever `StopConnections()` is called or the client disconnects unexpectedly!
4. **Synced Night / Day / Sunset Switching (`ConnectionUI.SelectArenaScene(...)` & `NetworkMatchLobby.SetArenaSceneServerRpc(...)`):**
   - Pre-connection (Main Menu / offline): loads the scene locally via Unity `SceneManager.LoadScene` for live background preview.
   - Connected as Host in Hangar Lobby: sends `NetworkMatchLobby.Active.SetArenaSceneServerRpc(sceneName)` -> updates static server cache -> calls `SceneManager.LoadGlobalScenes(sld)` (`ReplaceOption.All`).
   - `NetworkMatchLobby` survives the global scene reload via its static server-side caches (`s_cachedMatchStarted`, `s_cachedArenaScene`, `s_cachedHostClientId`, `s_cachedProfiles`) and repopulates `_players` on `OnStartServer()` (`lines 133–156`).

### D. Hangar Lobby & Deferred Spawning (`NetworkMatchLobby.cs`)
File: `Assets/Scripts/Networking/NetworkMatchLobby.cs` (534 lines)
- **Replicated State:**
  - `SyncVar<bool> _matchStarted` — gates spawning until Host clicks **START MATCH**.
  - `SyncVar<string> _selectedArenaScene` — Host-only arena time-of-day (`SampleScene`, `SampleScene_Day`, `SampleScene_Sunset`).
  - `SyncList<LobbyPlayerEntry> _players` — `{ ClientId, PlayerName, SelectedJetId, IsHost, IsDeployed }`.
- **Key RPCs:**
  - `UpdateLobbyProfileServerRpc(string callsign, string jetId)` — called on `OnStartClient()` and whenever callsign or jet selection changes.
  - `SetArenaSceneServerRpc(string sceneName)` — Host-only arena switcher.
  - `StartMatchServerRpc()` — Host-only match start gate.
  - `RequestSpawnServerRpc(string callsign, string jetId, string secId, string tacId, string ultId)` — spawns the player's selected jet prefab from `Assets/Resources/AircraftCatalog.asset` (`Aircraft.prefab`, `Aircraft_CyberJet2.prefab`, or `Aircraft_StealthWing.prefab`). Works identically for initial launch and late-joiners!
  - `RequestReturnToHangarServerRpc()` — despawns the player's jet and returns them cleanly to the Hangar Lobby (`ESC -> RETURN TO HANGAR`).
- **Host Identification Note (`NetworkMatchLobby.cs:210–265`):**
  - Host is detected via `ClientManager.Connection.ClientId == conn.ClientId` (or `cid == 0`). This works identically on both `Tugboat` and `FishySteamworks` listen-servers!

---

## 3. Exact UI Integration Touchpoints (`AirCroftUIController.cs` & `AirCroftRoot.uxml`)

All screens live in **`Assets/UI/Screens/AirCroftRoot.uxml`** (styled by `Assets/UI/Styles/AirCroftScreens.uss` & `CyberpunkTokens.uss`) and are controlled by **`Assets/Scripts/UI/AirCroftUIController.cs`**:

| Screen | Root Element Name | Key Interactive Elements | Where Steam Hooks Fit Cleanly |
|---|---|---|---|
| **Main Menu** | `main-menu-screen` | `mm-host-btn`, `mm-join-btn`, `mm-quit-btn`, `main-menu-connect-panel` (`lobby-callsign-input`, `lobby-ip-input`, `lobby-port-input`, `mm-confirm-connect-btn`, `mm-back-btn`) | Add **HOST STEAM LOBBY** / **JOIN BY IP (LAN)** mode toggle (or make **HOST** create a Steam Lobby automatically when Steam is running, with a **DIRECT IP / LAN** fallback option), auto-fill `lobby-callsign-input` from `SteamFriends.GetPersonaName()`, and display Steam online status pill. |
| **Hangar Lobby** | `lobby-screen` | `lobby-status-pill`, `hangar-players-list`, `lobby-arena-night/day/sunset`, `hangar-jet-row`, `lobby-loadout-scroll`, `hangar-start-match-btn`, `hangar-spawn-btn`, `hangar-disconnect-btn` | Add **`INVITE STEAM FRIENDS`** button (calls `SteamFriends.ActivateGameOverlayInviteDialog(currentLobbyId)`), optional Lobby Privacy toggle (`FRIENDS ONLY` / `PUBLIC` / `INVITE ONLY`), and Steam Lobby status inside `lobby-status-pill`. |
| **Pause Menu** | `pause-backdrop` | `pause-resume-btn`, `pause-hangar-btn`, `pause-disconnect-btn`, `pause-quit-btn` | Optionally add **`INVITE FRIENDS`** button in Pause Menu too so Host/players can invite Steam friends mid-match (late-joiners land straight in the Hangar Lobby with an instant **SPAWN** button!). |

> **Gamepad UI Note:** Every custom clickable element added to `AirCroftRoot.uxml` that is a `<ui:Button>` works **automatically** with the Phase 12B virtual gamepad cursor (`AirCroftUIController.UpdateGamepadMenuNavigation`). Custom non-Button clickable cards just need `.AddToClassList("gp-interactive")`.

---

## 4. Recommended Steam Integration Architecture

### Recommended Stack
1. **Steamworks.NET** (`com.rlabrecque.steamworks.net` via UPM git URL) — C# wrapper around Valve's `steam_api64.dll`.
2. **FishySteamworks** (official FishNet Steam transport compatible with FishNet `4.7.5`, using `SteamNetworkingSockets` SDR P2P relay — **zero port forwarding required!**).
3. **FishNet `Multipass` Transport (Already Installed!)** wrapping **both**:
   - Transport 0: **`FishySteamworks`** (default for online Steam Lobbies & Steam Friend invites)
   - Transport 1: **`Tugboat`** (kept alive for offline LAN IP play and **Unity Multiplayer Play Mode (MPPM)** local Editor testing without needing 2 Steam accounts!)

### Recommended New Modular Scripts (`Assets/Scripts/Networking/`)
Keep Steam cleanly decoupled from FishNet gameplay and UI:
- **`SteamBootstrap.cs`** (or Steamworks.NET `SteamManager`):
  - Initializes `SteamAPI.Init()` safely on startup (`DontDestroyOnLoad`), runs `SteamAPI.RunCallbacks()` in `Update()`, and calls `SteamAPI.Shutdown()` on quit.
  - Exposes `bool IsSteamInitialized`, `string SteamPersonaName`, `ulong LocalSteamId`.
  - Gracefully degrades when Steam client is not running (e.g., MPPM clone / offline LAN) by falling back automatically to `Tugboat`!
- **`SteamLobbyManager.cs`** (`DontDestroyOnLoad` alongside `NetworkManager`):
  - Owns Steam Matchmaking callbacks (`LobbyCreated_t`, `GameLobbyJoinRequested_t`, `LobbyEnter_t`, `LobbyDataUpdate_t`, `PersonaStateChange_t`).
  - **`HostSteamLobby(ELobbyType lobbyType, int maxMembers = 16)`:**
    1. Calls `SteamMatchmaking.CreateLobby(lobbyType, maxMembers)`.
    2. On `LobbyCreated_t` success: stores `CurrentLobbyId`, writes lobby metadata keys:
       - `"HostAddress"` = `SteamUser.GetSteamID().ToString()`
       - `"Arena"` = `ConnectionUI.SelectedArenaSceneName`
       - `"Game"` = `"AirCroft"`
    3. Calls `ConnectionUI.StartHostSteam(hostSteamId)` -> routes `Multipass` to `FishySteamworks` and starts Host!
  - **`InviteFriends()`:** Calls `SteamFriends.ActivateGameOverlayInviteDialog(CurrentLobbyId)` (works whenever in a Steam Lobby!).
  - **Friend Invite Acceptance (2 paths — handle BOTH!):**
    1. **Game already running:** `GameLobbyJoinRequested_t` fires -> if currently connected, disconnect cleanly first -> call `SteamMatchmaking.JoinLobby(evt.m_steamIDLobby)`.
    2. **Game launched cold via Steam invite:** Parse `Environment.GetCommandLineArgs()` on startup for `+connect_lobby <ulong_lobby_id>` -> call `SteamMatchmaking.JoinLobby(...)` automatically once `SteamAPI` is initialized!
  - **On `LobbyEnter_t`:**
    - If local user is NOT the lobby owner (`hostSteamId != LocalSteamId`), read `"HostAddress"` from `SteamMatchmaking.GetLobbyData(lobbyId, "HostAddress")` and call `ConnectionUI.StartClientSteam(hostSteamId)`!
  - **Arena Metadata Sync:** Whenever Host switches Night/Day/Sunset in `NetworkMatchLobby`, update `SteamMatchmaking.SetLobbyData(CurrentLobbyId, "Arena", sceneName)` + Rich Presence (`SteamFriends.SetRichPresence("status", ...)`).
  - **Leave Lobby Cleanup:** Hook `ConnectionUI.StopConnections()` and FishNet `OnClientConnectionState(Stopped)` to call `SteamMatchmaking.LeaveLobby(CurrentLobbyId)` and reset `CurrentLobbyId = CSteamID.Nil`.

### Suggested Phased Implementation Plan for Next Chat
- **Phase 13A — Packages, Multipass & FishySteamworks Transport Setup:**
  - Install `Steamworks.NET` + `FishySteamworks`, add `steam_appid.txt` (`480` Spacewar for dev testing until AirCroft has its own AppID), configure `Multipass` (`FishySteamworks` + `Tugboat`) on `NetworkManager` across all 3 Victoria Bay scenes via an Editor setup script, and update `ConnectionUI.cs` to route Host/Join cleanly across either `FishySteamworks` or `Tugboat`.
- **Phase 13B — `SteamBootstrap.cs` & `SteamLobbyManager.cs` (Lobbies + Friend Invites):**
  - Implement Steam init/shutdown, lobby creation, `InviteFriends()` overlay, `GameLobbyJoinRequested_t`, cold-launch `+connect_lobby`, lobby metadata sync, and clean disconnect leave-lobby teardown.
- **Phase 13C — Main Menu, Hangar Lobby & Pause Menu Steam UI + Build Pipeline:**
  - Update `AirCroftRoot.uxml` & `AirCroftUIController.cs` (auto Steam persona name, `HOST STEAM` / `INVITE FRIENDS` / `DIRECT IP (LAN)` options, Steam status indicator, lobby privacy selector) and update `Assets/Editor/AirCroftBuildPipeline.cs` to auto-copy `steam_appid.txt` into `Builds/Windows/` alongside `AirCroft.exe`.
- **Phase 13D — End-to-End Verification & Build:**
  - Verify `0` Unity Console errors, verify local `Tugboat` LAN/MPPM still works, verify Steam overlay + friend invite join across 2 Steam accounts in standalone `AirCroft.exe`.

---

## 5. Critical Gotchas & Landmines (Do Not Hit These!)

1. **NEVER re-add FishNet `PlayerSpawner` to `NetworkManager`:** It subscribes in `Awake()` even when disabled and breaks the Hangar Lobby by auto-spawning the Host immediately. `ConnectionUI.Awake()` already destroys any stray `PlayerSpawner`.
2. **Host local-client connection on `FishySteamworks`:** In `ConnectionUI.HandleFishNetSceneLoadEnd()` (`line 364`), after the server finishes `LoadGlobalScenes`, the Host starts its own local client via `_networkManager.ClientManager.StartConnection()`. With `FishySteamworks`, ensure `FishySteamworks.SetClientAddress(SteamUser.GetSteamID().ToString())` is set before starting the Host's client (or set `Multipass.SetClientTransport<FishySteamworks>()` + client address = local SteamID)!
3. **Update ALL 3 Victoria Bay scenes (`SampleScene`, `SampleScene_Day`, `SampleScene_Sunset`):** All 3 scenes are in `EditorBuildSettings` and each contains a `NetworkManager`. Always keep their `NetworkManager` transport/components identical via an Editor utility script.
4. **Steamworks `steam_appid.txt` placement:**
   - For **Unity Editor Play Mode:** must exist at the project root `D:\unity\AirCroft\steam_appid.txt` (git-ignore or commit `480` intentionally depending on user preference).
   - For **Standalone Builds (`Builds/Windows/AirCroft.exe`):** must exist right next to `AirCroft.exe` (`Builds/Windows/steam_appid.txt`), automated inside `AirCroftBuildPipeline.RunBuild(...)`.
   - **Steam client must be running** on the PC for `SteamAPI.Init()` and the Steam Overlay (`Shift+Tab` / Invite Friends dialog) to work; in standalone builds, launch with Steam open (and note Steam Overlay only renders in standalone builds, not inside Unity Editor!).
5. **Preserve Standalone Building Collisions & VFX Shaders:** Always build via `AirCroft > Build > Build Windows 64-bit (Release)` (`AirCroftBuildPipeline.cs`) so `BuildVfxShaderEnsurer` keeps `isReadable = true` on all `Assets/Models/Buildings/*.fbx` and keeps all `Assets/Resources/VFX/*.mat` shaders compiled.
6. **Keep `Assets/DefaultPrefabObjects.asset` intact:** All 11 networked prefabs (`3` jets, `5` missiles, `HackingDrone`, `HoloClone`, `PhantomWingman`) must remain registered there.
7. **Keep `AirCroftInput` / Gamepad Support intact:** `ConnectionUI.cs` and `AirCroftUIController.cs` drive `AirCroftInput.Poll()` and `AirCroftGamepadHaptics` — do not strip those calls when refactoring Main Menu / Hangar buttons.
