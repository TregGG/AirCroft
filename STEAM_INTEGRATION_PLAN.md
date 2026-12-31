# AirCroft — Steam Networking Integration Plan & Reference Guardrails

> **Purpose:** Persistent reference of non-negotiable gotchas and the phased implementation plan for adding **Steamworks.NET + FishySteamworks + Steam Lobbies / Friend Invites** to AirCroft without breaking LAN/MPPM testing, the Hangar Lobby, or synced Night/Day/Sunset arena switching.

---

## 1. Non-Negotiable Gotchas & Guardrails

Keep these checked during every phase:

1. **NEVER re-add FishNet's `PlayerSpawner`:**
   - FishNet's `PlayerSpawner` subscribes to start-scene events in `Awake()` even when disabled, which breaks deferred Hangar Lobby spawning by auto-spawning the Host immediately.
   - `ConnectionUI.Awake()` defensively destroys any stray `PlayerSpawner`, and our scene setup scripts must ensure it is never present on `NetworkManager`.
2. **Keep ALL 3 Victoria Bay scenes identically wired (via Editor script):**
   - `Assets/Scenes/SampleScene.unity` (*Neon Night*)
   - `Assets/Scenes/SampleScene_Day.unity` (*Coastal Noon*)
   - `Assets/Scenes/SampleScene_Sunset.unity` (*Golden Hour*)
   - Every scene must have the exact same `NetworkManager` + `Multipass` (`FishySteamworks` + `Tugboat`) + `SteamLobbyManager` setup so `NetworkManager.SceneManager.LoadGlobalScenes(ReplaceOption.All)` never breaks transport references on arena switches.
3. **Configure `Multipass` with `GlobalServerActions = false`:**
   - Verified in FishNet 4.7.5 `Multipass.cs`: when `GlobalServerActions` is `true`, starting the server starts *every* child transport simultaneously (causing `FishySteamworks` to error when Steam isn't running, e.g. in MPPM/offline LAN).
   - Keep `GlobalServerActions = false` and start/stop the chosen transport explicitly (`Multipass.StartConnection(true, transportIndex)` / `Multipass.StopServerConnection(true, transportIndex)`), while always calling `Multipass.SetClientTransport<T>()` before connecting the client.
4. **Host local-client address on `FishySteamworks` + Host ID verification:**
   - In `ConnectionUI.HandleFishNetSceneLoadEnd()`, after the server finishes `LoadGlobalScenes`, the Host connects its own local client (`ClientManager.StartConnection()`).
   - Set `Multipass.SetClientTransport<FishySteamworks>()` and `FishySteamworks.SetClientAddress(localSteamId)` **before** starting the Host's server/local-client flow, and verify `NetworkMatchLobby.IsHostConnectionServer` resolves the Host accurately across `LoadGlobalScenes(ReplaceOption.All)`.
5. **`steam_appid.txt` placement (`480` Spacewar for dev):**
   - **Unity Editor Play Mode:** must exist at the project root (`D:\unity\AirCroft\steam_appid.txt`).
   - **Standalone Windows Builds:** must exist next to `AirCroft.exe` (`Builds/Windows/steam_appid.txt`), automated in `Assets/Editor/AirCroftBuildPipeline.cs` right after `BuildPipeline.BuildPlayer(...)` succeeds.
   - Note: Steam client must be running for `SteamAPI.Init()`, and the Steam Overlay (`Shift+Tab` / Invite Friends dialog) only renders in standalone builds (not inside the Unity Editor).
6. **Steam Overlay mid-flight focus / input safety:**
   - Hook Steamworks `GameOverlayActivated_t` so opening the Steam Overlay mid-flight suspends steering and releases held fire via `ConnectionUI.SetExternalUiState(...)`, matching the Pause Menu behavior cleanly.
7. **Spacewar AppID `480` Lobby Filtering & Searchable Private Lobbies:**
   - Because AppID `480` is shared globally during development, every AirCroft lobby must tag `"Game" = "AIRCROFT_VB_V1"`, and `RequestLobbyList()` must always call `AddRequestLobbyListStringFilter("Game", "AIRCROFT_VB_V1", k_ELobbyComparisonEqual)` + `k_ELobbyDistanceFilterWorldwide` so Spacewar lobbies from other developers never pollute AirCroft's browser.
   - Steam's `RequestLobbyList()` only returns `k_ELobbyTypePublic` lobbies and only supports exact string filters. Therefore:
     - **Private (Password) lobbies** that need to be **searchable by name** must be created as `k_ELobbyTypePublic` with metadata `"IsPrivate" = "1"` and `"PasswordHash"` (SHA-256 hash of the forced-UPPERCASE password), while the Join UI validates the password before joining (direct Steam Friend Invites bypass the password prompt since the Host explicitly invited them).
     - **Name search** filters AirCroft lobbies client-side by uppercase substring match so partial queries (e.g., `"ACE"` -> `"ACE SQUADRON"`) work smoothly.
     - **Forced ALL CAPS** (`.ToUpperInvariant()`) is enforced on Lobby Name, Host Password, Search Query, and Join Password inputs to eliminate case-sensitivity mismatches.
8. **Preserve existing project invariants:**
   - Keep `Assets/DefaultPrefabObjects.asset` (11 registered network prefabs) intact.
   - Keep `AirCroftInput` / virtual gamepad cursor compatibility (`<ui:Button>` or `.gp-interactive`).
   - Always build via `AirCroft > Build > Build Windows 64-bit (Release/Development)` so `BuildVfxShaderEnsurer` and `AirCroftAudioBankSetup` run.
   - **Cross-Platform Release Archives:** Always ship **both** a POSIX-compliant `.zip` (forward slashes `/` via `.NET ZipArchive`, never PowerShell 5.1 `Compress-Archive`, wrapped in `AirCroft/`) **and** a `.tar.gz` (`tar.exe -czf`), excluding `*_DoNotShip*` directories so extraction works seamlessly on Windows and Arch Linux.

---

## 2. Target Modular Architecture

All gameplay scripts (`NetworkAircraft`, `NetworkAbilityLoadout`, `NetworkAircraftHealth`, `NetworkTargetLock`, `ServerBallisticManager`, `NetworkMatchLobby`, `NetworkMatchFeed`, projectiles/drones/clones/wingmen) remain **100% transport-agnostic** above FishNet.

```
AirCroftUIController (UI Toolkit: Main Menu / Hangar Lobby / Pause Menu)
        │
        ├──► SteamBootstrap (DontDestroyOnLoad: SteamAPI init/callbacks/shutdown + Overlay pause state)
        ├──► SteamLobbyManager (Steam Lobbies, HostAddress metadata, Invites, +connect_lobby, Rich Presence)
        └──► ConnectionUI (Clean transport router: Steam vs LAN/IP + FishNet scene-load lifecycle)
                    │
                    ▼
          FishNet NetworkManager + Multipass (GlobalServerActions = false)
                 ├── Transport 0: FishySteamworks (Steam SDR P2P relay — online play)
                 └── Transport 1: Tugboat (UDP/IP — offline LAN & local MPPM testing)
```

---

## 3. Phased Implementation Plan

Each phase is self-contained and will be implemented and compile-verified (`0` Unity Console errors) one at a time before moving to the next.

### Phase 1 — Packages, `steam_appid.txt` & `Multipass` Transport Foundation
**Goal:** Install Steam packages, wire `Multipass` (`FishySteamworks` + `Tugboat`) identically across all 3 Victoria Bay scenes, and decouple `ConnectionUI.cs` from direct `Tugboat` coupling without breaking existing LAN/MPPM play.

- **Changes:**
  - Install `Steamworks.NET` (`com.rlabrecque.steamworks.net`) and FishNet v4-compatible `FishySteamworks`.
  - Add `D:\unity\AirCroft\steam_appid.txt` containing `480` (Spacewar dev AppID).
  - Create `Assets/Editor/AirCroftSteamTransportSetup.cs` (`AirCroft/Networking/Configure Multipass Steam + Tugboat On All Victoria Bay Scenes`):
    - Adds `Multipass` and `FishySteamworks` alongside existing `Tugboat` on `NetworkManager` across `SampleScene`, `SampleScene_Day`, and `SampleScene_Sunset`.
    - Sets `Multipass.GlobalServerActions = false`, registers `[FishySteamworks, Tugboat]`, binds `TransportManager.Transport = Multipass`, and ensures no `PlayerSpawner` exists.
  - Update `Assets/Scripts/Networking/ConnectionUI.cs`:
    - Add explicit transport mode (`TransportMode.Steam` / `TransportMode.Lan`).
    - Expose `StartHostSteam(string hostSteamId)`, `StartClientSteam(string hostSteamId)`, `StartHostLan()`, `StartClientLan(string address = null)` (keeping legacy `StartHost()` / `StartClient()` routing cleanly).
    - Set `Multipass.SetClientTransport<FishySteamworks>()` + `FishySteamworks.SetClientAddress(hostSteamId)` before server start so `HandleFishNetSceneLoadEnd()` connects the Host's local client over `FishySteamworks` reliably.
    - Stop the active server/client transport cleanly in `StopConnections()` and expose a `ConnectionsStopped` event for `SteamLobbyManager` to leave the Steam lobby.
- **Verification:**
  - `0` Unity Console compile/runtime errors.
  - All 3 Victoria Bay scenes verified to have identical `NetworkManager` + `Multipass` components and zero `PlayerSpawner`.
  - Existing local `Tugboat` Host/Client + Night/Day/Sunset scene switching still works cleanly.

---

### Phase 2 — `SteamBootstrap` & `SteamLobbyManager` (Lobbies, Friend Invites & Overlay Safety)
**Goal:** Build the decoupled Steamworks runtime layer handling initialization, lobby creation/joining, friend invites, cold-launch invites, arena metadata sync, and overlay input safety.

- **Changes:**
  - Create `Assets/Scripts/Networking/SteamBootstrap.cs`:
    - Singleton (`DontDestroyOnLoad`) calling `SteamAPI.Init()`, pumping `SteamAPI.RunCallbacks()` in `Update()`, and calling `SteamAPI.Shutdown()` on quit.
    - Exposes `IsSteamInitialized`, `LocalSteamId` (`CSteamID` / `ulong`), `LocalPersonaName`, `IsOverlayActive`, and `OverlayStateChanged` event.
    - Hooks `GameOverlayActivated_t` to suspend flight steering & release held fire via `ConnectionUI.SetExternalUiState(...)` while the Steam Overlay is active.
    - Gracefully falls back when Steam client is not running (no crashes, keeps LAN/MPPM usable).
  - Create `Assets/Scripts/Networking/SteamLobbyManager.cs` (attached across all 3 scenes alongside `NetworkManager` via Editor script, `DontDestroyOnLoad`):
    - Handles `LobbyCreated_t`, `GameLobbyJoinRequested_t`, `LobbyEnter_t`, `LobbyDataUpdate_t`, and `LobbyMatchList_t`.
    - `HostSteamLobby(string lobbyName, bool isPrivate, string password, int maxMembers = 16)`:
      1. Normalizes `lobbyName` and `password` to **forced UPPERCASE** (`.ToUpperInvariant()`).
      2. Creates a `k_ELobbyTypePublic` Steam Lobby so both Public and Private (Password) lobbies are searchable by name in the Lobby Browser.
      3. On `LobbyCreated_t`, writes lobby metadata:
         - `"Game"` = `"AIRCROFT_VB_V1"` (isolates AirCroft lobbies from other Spacewar AppID `480` games)
         - `"HostAddress"` = `LocalSteamId`
         - `"HostName"` = `LocalPersonaName`
         - `"LobbyName"` = forced-UPPERCASE lobby name
         - `"IsPrivate"` = `"1"` or `"0"`
         - `"PasswordHash"` = SHA-256 hash of forced-UPPERCASE password (empty if Public)
         - `"Arena"` = `ConnectionUI.SelectedArenaSceneName`
      4. Calls `ConnectionUI.StartHostSteam(hostSteamId)`.
    - **Lobby Browser Query (`RefreshLobbyList()`):**
      - Applies `AddRequestLobbyListStringFilter("Game", "AIRCROFT_VB_V1", k_ELobbyComparisonEqual)`, `k_ELobbyDistanceFilterWorldwide`, and `AddRequestLobbyListResultCountFilter(50)`.
      - Parses results into clean `SteamLobbySummary` entries (`LobbyId`, `LobbyName`, `HostName`, `ArenaScene`, `MemberCount`, `MaxMembers`, `IsPrivate`, `PasswordHash`) and fires `LobbyListUpdated` for the UI to filter by forced-UPPERCASE name substring & Public/Private filter.
    - **Browser Join & Password Verification (`TryJoinLobbyFromBrowser(SteamLobbySummary lobby, string enteredPassword)`):**
      - For Public lobbies (`!IsPrivate`): calls `SteamMatchmaking.JoinLobby(lobby.LobbyId)` directly.
      - For Private lobbies (`IsPrivate`): hashes `enteredPassword.Trim().ToUpperInvariant()` and verifies against `lobby.PasswordHash` before joining (returns clean error message on mismatch).
    - `InviteFriends()`: calls `SteamFriends.ActivateGameOverlayInviteDialog(CurrentLobbyId)`.
    - **Dual Invite-Join Support (bypasses password prompt since Host invited directly):**
      1. *In-game invite:* `GameLobbyJoinRequested_t` -> cleanly calls `ConnectionUI.StopConnections()` if already connected -> `SteamMatchmaking.JoinLobby(evt.m_steamIDLobby)`.
      2. *Cold-launch invite:* parses `Environment.GetCommandLineArgs()` for `+connect_lobby <ulong_lobby_id>` on startup -> joins automatically once Steam is initialized.
    - On `LobbyEnter_t`: if local user is not the lobby owner, reads `"HostAddress"` and calls `ConnectionUI.StartClientSteam(hostSteamId)`.
    - Syncs `"Arena"` lobby metadata + Steam Rich Presence (`SteamFriends.SetRichPresence`) whenever Host changes Night/Day/Sunset.
    - Automatically calls `SteamMatchmaking.LeaveLobby(CurrentLobbyId)` on `ConnectionUI.StopConnections()` or unexpected FishNet client disconnect.
- **Verification:**
  - `0` Unity Console errors.
  - Play Mode with Steam running: initializes AppID `480`, reads Steam persona name, creates a Steam Lobby, writes metadata, and starts FishNet Host on `FishySteamworks`.
  - Play Mode with Steam closed (or simulated offline): gracefully reports Steam offline and allows `Tugboat` LAN/MPPM play without errors.

---

### Phase 3 — UI Toolkit Steam UX (Main Menu, Hangar Lobby & Pause Menu)
**Goal:** Wire Steam Hosting, Friend Invites, Lobby Privacy, Steam Status, and Direct IP / LAN fallback cleanly into the existing Cyberpunk/Kiroshi UI Toolkit screens.

- **Changes (`Assets/UI/Screens/AirCroftRoot.uxml`, `Assets/UI/Styles/AirCroftScreens.uss`, `Assets/Scripts/UI/AirCroftUIController.cs`):**
  - **Main Menu (`main-menu-screen`):**
    - Show Steam online/offline status badge in the brand header (update static `TUGBOAT UDP` subtitle to reflect active networking stack).
    - Auto-fill `lobby-callsign-input` with `SteamBootstrap.LocalPersonaName` when Steam is initialized (still editable).
    - **Host Match Panel:**
      - Transport toggle: **STEAM LOBBY** (default when Steam is online) vs **DIRECT IP (LAN)**.
      - In **STEAM LOBBY** mode:
        - **Lobby Name** input (forced **ALL CAPS** live as you type; auto-defaults to uppercase callsign lobby e.g. `ACE LOBBY`).
        - **Access Toggle:** **`PUBLIC`** vs **`PRIVATE (PASSWORD)`**.
        - **Password** input (shown only when `PRIVATE` is selected; forced **ALL CAPS** live as you type; required before launching Private lobby).
    - **Join Match Panel:**
      - Mode toggle: **STEAM LOBBIES** (default when Steam is online) vs **DIRECT IP (LAN)**.
      - In **STEAM LOBBIES** mode:
        - **Search by Name** input (forced **ALL CAPS** live, filters lobby list immediately by substring match) + **`ALL` / `PUBLIC` / `PRIVATE`** filter chips + **`REFRESH`** button.
        - Scrollable lobby list showing Lobby Name, Host, Arena (`NEON NIGHT` / `COASTAL NOON` / `GOLDEN HOUR`), Player Count (`3/16`), and `PUBLIC` or `LOCKED` badge.
        - Clicking a `PUBLIC` lobby joins immediately; clicking a `PRIVATE` lobby reveals an inline **Password Prompt** (forced **ALL CAPS**) + Join button with clear wrong-password feedback.
      - In **DIRECT IP (LAN)** mode: keeps existing IP + Port fields for local LAN / MPPM testing.
  - **Hangar Lobby (`lobby-screen`):**
    - Add **`INVITE STEAM FRIENDS`** button (visible when in an active Steam Lobby; calls `SteamLobbyManager.InviteFriends()`).
    - Show Lobby Name + `PUBLIC` / `PRIVATE` badge (or LAN Port) inside `lobby-status-pill`.
  - **Pause Menu (`pause-backdrop`):**
    - Add **`INVITE FRIENDS`** button in the footer (visible when in an active Steam Lobby) so players can invite Steam friends mid-match (late-joiners land in Hangar Lobby with instant Spawn).
  - Ensure every new interactive element is a `<ui:Button>` (or has `.gp-interactive`) so the virtual gamepad cursor continues working seamlessly.
- **Verification:**
  - `0` Unity Console errors.
  - Verify Main Menu, Hangar Lobby, and Pause Menu layouts at 1280×720 and 1920×1080 with both Steam online and Steam offline, plus mouse and gamepad navigation.

---

### Phase 4 — Build Pipeline Automation & End-to-End Verification
**Goal:** Automate `steam_appid.txt` packaging in Windows builds and run full end-to-end verification across both Steam P2P and local LAN/MPPM.

- **Changes:**
  - Update `Assets/Editor/AirCroftBuildPipeline.cs`:
    - After `BuildResult.Succeeded`, automatically copy `steam_appid.txt` into `Builds/Windows/steam_appid.txt` (logging a clear warning if the source file is missing).
    - Preserve `BuildVfxShaderEnsurer` and `AirCroftAudioBankSetup` pre-build checks.
- **Verification Checklist:**
  - [ ] `0` Unity Console errors; clean Windows 64-bit build via `AirCroft > Build > Build Windows 64-bit (Release)`.
  - [ ] Confirm `Builds/Windows/steam_appid.txt` is copied beside `AirCroft.exe`.
  - [ ] Local **Tugboat LAN / MPPM** test: Host + Client still connect, switch Night/Day/Sunset, spawn, and fight with zero regressions.
  - [ ] Standalone **Steam P2P** test (2 Steam accounts / 2 PCs):
    - Host launches `AirCroft.exe` -> creates Steam Lobby -> clicks **Invite Steam Friends** (Steam Overlay opens).
    - Friend accepts invite (both in-game and cold-launch `+connect_lobby`) -> joins Hangar Lobby without IP or port forwarding.
    - Host switches Night / Day / Sunset -> synced across clients, `NetworkMatchLobby.IsHostConnectionServer` stays accurate.
    - Host starts match -> both spawn -> flight, weapons, abilities, and Steam Overlay mid-flight pause (`GameOverlayActivated_t`) all work cleanly.
    - Disconnect / Return to Hangar -> leaves Steam Lobby cleanly and allows re-hosting or re-joining.
