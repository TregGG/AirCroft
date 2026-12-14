# AirCroft Networking Architecture & Decision Record

- **Unity Version:** `6000.3.11f1`
- **Netcode Stack:** **FishNet** (`com.firstgeargames.fishnet` `4.7.5`)
- **Current Transport:** **Tugboat** (UDP/IP, default port `7770`, `_maximumClients: 4095` — uncapped for playtesting)
- **Planned Transport (Future):** **Steamworks.NET + FishySteamworks** (Steam Lobbies & NAT-traversed P2P relay)
- **Multi-Client Local Testing:** Unity Multiplayer Play Mode (`com.unity.multiplayer.playmode` `2.0.2`)

---

## Why FishNet
1. **Standard `MonoBehaviour` / `GameObject` workflow:** Keeps Unity prefabs, `ScriptableObject` stats, and URP visuals cleanly decoupled without migrating to ECS.
2. **Built-in prediction & reconciliation:** `[Replicate]` / `[Reconcile]` in `NetworkAircraft` delivers responsive local flight controls with strict server authority.
3. **Lag-compensated PvP ballistics:** `ServerBallisticManager` + `AircraftRollbackHistory` handle accurate hit detection for high-velocity Autocannon, Rail Gun, and Phantom Wingman rounds.
4. **Swappable transport layer:** All gameplay scripts (`NetworkAircraft`, `NetworkAbilityLoadout`, `NetworkMatchLobby`, `NetworkRocketProjectile`) sit cleanly above `Tugboat` so Steam transport can drop in later without gameplay rewrites.

---

## Authority, Topology & Session Flow
- **Topology:** Client-hosted **Listen Server** (Host = Server + Local Client; remote players connect by IP/port).
- **Simulation Rate:** 60 Hz (`TimeManager`), server-authoritative flight, combat, missile guidance, building collisions, and damage.
- **No `PlayerSpawner`:** FishNet's `PlayerSpawner` is **intentionally removed** from `NetworkManager` across all three Victoria Bay scenes (and defensively destroyed in `ConnectionUI.Awake()`), because `PlayerSpawner.Awake()` auto-spawns players immediately upon scene load even when disabled.
- **Hangar Lobby & Deferred Spawning (`NetworkMatchLobby.cs`):**
  - Attached to the persistent `MatchFeed` `NetworkObject` in `SampleScene`, `SampleScene_Day`, and `SampleScene_Sunset`.
  - Replicates connected pilots (`SyncList<LobbyPlayerEntry>`), `MatchStarted`, and Host-only `SelectedArenaScene`.
  - Players stay in the Hangar Lobby until the Host clicks **START MATCH** (late-joiners also enter the Hangar Lobby with an immediate **SPAWN / DEPLOY** button) and spawn via `RequestSpawnServerRpc(...)` using their chosen jet prefab from `AircraftCatalog.asset`.
  - Players can return to the Hangar mid-match via `ESC -> Return to Hangar` (`RequestReturnToHangarServerRpc`).
- **Synced Arena Switching (Night / Day / Sunset):**
  - Host selects `SampleScene` (Night), `SampleScene_Day` (Coastal Noon), or `SampleScene_Sunset` (Golden Hour) via `ConnectionUI.SwitchArenaSceneServer(...)`, triggering a FishNet global scene reload.
  - `NetworkMatchLobby` preserves connected player profiles, Host identity, and match state across global scene reloads via static server-side caches, and `AircraftChaseCamera` automatically rebinds to the newly spawned local jet.
- **Prefab Registration:** Every dynamically spawned `NetworkObject` (3 jets, 5 missile types, Hacking Drone, Holo-Clone, Phantom Wingman) is registered in `Assets/DefaultPrefabObjects.asset`.

---

## Performance & Network Targets
- **Tick Rate:** 60 Hz (`TimeManager`).
- **Player Cap:** Currently uncapped (`Tugboat` default `4095`; designed comfortably for 2–16+ players per arena).
- **Bandwidth Target:** ~30–60 KB/s per client in typical dogfights.
