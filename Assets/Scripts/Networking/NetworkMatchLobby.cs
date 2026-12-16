using System;
using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Connection;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;

namespace AirCroft.Networking
{
    /// <summary>
    /// Server-authoritative pre-match & late-join Hangar Lobby coordinator.
    /// Syncs the connected player roster, Host-only arena time-of-day setting, match-start gate,
    /// 3-jet selection, deferred spawning, and mid-match Return-to-Hangar despawn cleanly across
    /// FishNet global scene switches.
    /// </summary>
    public class NetworkMatchLobby : NetworkBehaviour
    {
        [Serializable]
        public struct LobbyPlayerEntry
        {
            public int ClientId;
            public string PlayerName;
            public string SelectedJetId;
            public bool IsHost;
            public bool IsDeployed;
        }

        private struct CachedProfile
        {
            public string PlayerName;
            public string SelectedJetId;
        }

        public static NetworkMatchLobby Active { get; private set; }
        public static event Action LobbyStateChanged;

        // Server-side cache surviving FishNet global scene reloads (Night / Day / Sunset switches)
        private static bool s_cachedMatchStarted;
        private static string s_cachedArenaScene = ConnectionUI.SceneNight;
        private static int s_cachedHostClientId = -1;
        private static readonly Dictionary<int, CachedProfile> s_cachedProfiles = new Dictionary<int, CachedProfile>();

        private readonly SyncVar<bool> _matchStarted = new SyncVar<bool>();
        private readonly SyncVar<string> _selectedArenaScene = new SyncVar<string>(ConnectionUI.SceneNight);
        private readonly SyncList<LobbyPlayerEntry> _players = new SyncList<LobbyPlayerEntry>();

        public bool MatchStarted => _matchStarted.Value;
        public string SelectedArenaScene => string.IsNullOrEmpty(_selectedArenaScene.Value) ? ConnectionUI.SceneNight : _selectedArenaScene.Value;
        public SyncList<LobbyPlayerEntry> Players => _players;

        public bool IsLocalPlayerHost
        {
            get
            {
                if (!IsClientStarted || ClientManager == null || ClientManager.Connection == null)
                    return false;
                if (IsServerStarted)
                    return true;
                int localId = ClientManager.Connection.ClientId;
                for (int i = 0; i < _players.Count; i++)
                {
                    if (_players[i].ClientId == localId)
                        return _players[i].IsHost;
                }
                return false;
            }
        }

        public bool IsLocalPlayerDeployed
        {
            get
            {
                if (NetworkAircraft.LocalPlayer != null && NetworkAircraft.LocalPlayer.IsSpawned)
                    return true;
                if (!IsClientStarted || ClientManager == null || ClientManager.Connection == null)
                    return false;

                int localId = ClientManager.Connection.ClientId;
                for (int i = 0; i < _players.Count; i++)
                {
                    if (_players[i].ClientId == localId)
                        return _players[i].IsDeployed;
                }
                return false;
            }
        }

        /// <summary>
        /// Clears cached server lobby session state when starting a brand-new Host session or stopping the server.
        /// </summary>
        public static void ResetServerSessionCache(string initialArenaScene)
        {
            s_cachedMatchStarted = false;
            s_cachedArenaScene = string.IsNullOrWhiteSpace(initialArenaScene) ? ConnectionUI.SceneNight : initialArenaScene;
            s_cachedHostClientId = -1;
            s_cachedProfiles.Clear();
        }

        private void Awake()
        {
            _matchStarted.OnChange += OnMatchStartedChanged;
            _selectedArenaScene.OnChange += OnSelectedArenaChanged;
            _players.OnChange += OnPlayersChanged;
        }

        private void OnDestroy()
        {
            _matchStarted.OnChange -= OnMatchStartedChanged;
            _selectedArenaScene.OnChange -= OnSelectedArenaChanged;
            _players.OnChange -= OnPlayersChanged;
            if (Active == this)
                Active = null;
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            Active = this;
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            if (Active == this)
                Active = null;
            LobbyStateChanged?.Invoke();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            Active = this;

            string activeSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (string.IsNullOrWhiteSpace(s_cachedArenaScene))
                s_cachedArenaScene = activeSceneName;

            _matchStarted.Value = s_cachedMatchStarted;
            _selectedArenaScene.Value = s_cachedArenaScene;
            _players.Clear();

            ServerManager.OnRemoteConnectionState += OnRemoteConnectionStateServer;

            // Populate any clients already connected across a global scene switch
            foreach (KeyValuePair<int, NetworkConnection> kv in ServerManager.Clients)
            {
                if (kv.Value != null && kv.Value.IsActive)
                    RegisterOrUpdateClientServer(kv.Value);
            }

            LobbyStateChanged?.Invoke();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (ServerManager != null)
                ServerManager.OnRemoteConnectionState -= OnRemoteConnectionStateServer;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Active = this;

            // On a listen-server (both Tugboat & FishySteamworks), lock the Host's authoritative ClientId
            // as soon as the local client connection is ready and reconcile any early roster entries.
            if (IsServerStarted && ClientManager != null && ClientManager.Connection != null && ClientManager.Connection.IsValid)
            {
                s_cachedHostClientId = ClientManager.Connection.ClientId;
                ReconcileHostFlagsServer();
            }

            UpdateLobbyProfileServerRpc(ConnectionUI.LocalPlayerName, ConnectionUI.SelectedJetId);
            LobbyStateChanged?.Invoke();
        }

        private void OnMatchStartedChanged(bool prev, bool next, bool asServer)
        {
            LobbyStateChanged?.Invoke();
        }

        private void OnSelectedArenaChanged(string prev, string next, bool asServer)
        {
            LobbyStateChanged?.Invoke();
        }

        private void OnPlayersChanged(SyncListOperation op, int index, LobbyPlayerEntry oldItem, LobbyPlayerEntry newItem, bool asServer)
        {
            LobbyStateChanged?.Invoke();
        }

        private void OnRemoteConnectionStateServer(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (conn == null)
                return;

            if (args.ConnectionState == RemoteConnectionState.Started)
            {
                RegisterOrUpdateClientServer(conn);
            }
            else if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                RemoveClientServer(conn.ClientId);
            }
        }

        [Server]
        private void RegisterOrUpdateClientServer(NetworkConnection conn)
        {
            if (conn == null)
                return;

            int cid = conn.ClientId;
            if (ClientManager != null && ClientManager.Connection != null && ClientManager.Connection.IsValid && ClientManager.Connection.ClientId == cid)
            {
                s_cachedHostClientId = cid;
            }
            else if (s_cachedHostClientId < 0 && cid == 0 && (ClientManager == null || ClientManager.Connection == null || !ClientManager.Connection.IsValid))
            {
                s_cachedHostClientId = cid;
            }

            bool isHost = IsHostConnectionServer(conn);
            string name = $"Pilot-{cid}";
            string jetId = AircraftCatalogSO.JetIdCyberJet;

            if (s_cachedProfiles.TryGetValue(cid, out CachedProfile cached))
            {
                if (!string.IsNullOrWhiteSpace(cached.PlayerName))
                    name = cached.PlayerName;
                if (!string.IsNullOrWhiteSpace(cached.SelectedJetId))
                    jetId = cached.SelectedJetId;
            }

            bool deployed = FindOwnedAircraftServer(conn) != null;
            int idx = FindPlayerIndex(cid);
            LobbyPlayerEntry entry = new LobbyPlayerEntry
            {
                ClientId = cid,
                PlayerName = name,
                SelectedJetId = jetId,
                IsHost = isHost,
                IsDeployed = deployed
            };

            if (idx >= 0)
                _players[idx] = entry;
            else
                _players.Add(entry);
        }

        [Server]
        private void RemoveClientServer(int clientId)
        {
            s_cachedProfiles.Remove(clientId);
            int idx = FindPlayerIndex(clientId);
            if (idx >= 0)
                _players.RemoveAt(idx);
        }

        [Server]
        private bool IsHostConnectionServer(NetworkConnection conn)
        {
            if (conn == null)
                return false;
            if (ClientManager != null && ClientManager.Connection != null && ClientManager.Connection.IsValid)
            {
                s_cachedHostClientId = ClientManager.Connection.ClientId;
                return conn.ClientId == s_cachedHostClientId;
            }
            return s_cachedHostClientId >= 0 && conn.ClientId == s_cachedHostClientId;
        }

        [Server]
        private void ReconcileHostFlagsServer()
        {
            if (s_cachedHostClientId < 0)
                return;

            for (int i = 0; i < _players.Count; i++)
            {
                LobbyPlayerEntry entry = _players[i];
                bool shouldBeHost = entry.ClientId == s_cachedHostClientId;
                if (entry.IsHost != shouldBeHost)
                {
                    entry.IsHost = shouldBeHost;
                    _players[i] = entry;
                }
            }
        }

        // =========================================================================
        // CLIENT -> SERVER RPCS (PROFILE, HOST SETTINGS, START MATCH, SPAWN, HANGAR)
        // =========================================================================
        [ServerRpc(RequireOwnership = false)]
        public void UpdateLobbyProfileServerRpc(string callsign, string jetId, NetworkConnection sender = null)
        {
            if (sender == null)
                return;

            int cid = sender.ClientId;
            string cleanName = SanitizeCallsign(callsign, cid);
            string cleanJet = SanitizeJetId(jetId);

            s_cachedProfiles[cid] = new CachedProfile
            {
                PlayerName = cleanName,
                SelectedJetId = cleanJet
            };

            bool isHost = IsHostConnectionServer(sender);
            bool deployed = FindOwnedAircraftServer(sender) != null;

            LobbyPlayerEntry entry = new LobbyPlayerEntry
            {
                ClientId = cid,
                PlayerName = cleanName,
                SelectedJetId = cleanJet,
                IsHost = isHost,
                IsDeployed = deployed
            };

            int idx = FindPlayerIndex(cid);
            if (idx >= 0)
                _players[idx] = entry;
            else
                _players.Add(entry);
        }

        [ServerRpc(RequireOwnership = false)]
        public void SetArenaSceneServerRpc(string sceneName, NetworkConnection sender = null)
        {
            if (sender == null || !IsHostConnectionServer(sender))
                return;

            if (_matchStarted.Value)
                return;

            if (sceneName != ConnectionUI.SceneNight && sceneName != ConnectionUI.SceneDay && sceneName != ConnectionUI.SceneSunset)
                sceneName = ConnectionUI.SceneNight;

            if (_selectedArenaScene.Value == sceneName && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == sceneName)
                return;

            s_cachedArenaScene = sceneName;
            _selectedArenaScene.Value = sceneName;

            if (NetworkManager != null && Application.CanStreamedLevelBeLoaded(sceneName))
            {
                SceneLoadData sld = new SceneLoadData(sceneName)
                {
                    ReplaceScenes = ReplaceOption.All
                };
                NetworkManager.SceneManager.LoadGlobalScenes(sld);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void StartMatchServerRpc(NetworkConnection sender = null)
        {
            if (sender == null || !IsHostConnectionServer(sender))
                return;

            if (_matchStarted.Value)
                return;

            s_cachedMatchStarted = true;
            _matchStarted.Value = true;

            NetworkMatchFeed feed = FindFirstObjectByType<NetworkMatchFeed>();
            feed?.BroadcastSystemMessageServer(
                $"MATCH STARTED // {ConnectionUI.GetArenaDisplayName(SelectedArenaScene)} — PILOTS CLEARED TO DEPLOY",
                NetworkMatchFeed.FeedCategory.System);
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestSpawnServerRpc(string jetId, string callsign, NetworkConnection sender = null)
        {
            if (sender == null || !_matchStarted.Value)
                return;

            if (FindOwnedAircraftServer(sender) != null)
                return;

            int cid = sender.ClientId;
            string cleanName = SanitizeCallsign(callsign, cid);
            string cleanJet = SanitizeJetId(jetId);
            s_cachedProfiles[cid] = new CachedProfile { PlayerName = cleanName, SelectedJetId = cleanJet };

            AircraftCatalogSO catalog = AircraftCatalogSO.LoadDefault();
            NetworkObject prefab = catalog != null ? catalog.ResolvePrefab(cleanJet) : null;
            if (prefab == null)
            {
                Debug.LogError($"[NetworkMatchLobby] Could not resolve aircraft prefab for jetId '{cleanJet}'.");
                return;
            }

            SelectSafestSpawnPoint(out Vector3 spawnPos, out Quaternion spawnRot);
            NetworkObject nob = NetworkManager.GetPooledInstantiated(prefab, spawnPos, spawnRot, true);
            ServerManager.Spawn(nob, sender);

            SetPlayerDeployedServer(cid, cleanName, cleanJet, IsHostConnectionServer(sender), deployed: true);
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestReturnToHangarServerRpc(NetworkConnection sender = null)
        {
            if (sender == null)
                return;

            NetworkAircraft owned = FindOwnedAircraftServer(sender);
            if (owned != null && owned.NetworkObject != null && owned.NetworkObject.IsSpawned)
                ServerManager.Despawn(owned.NetworkObject);

            int cid = sender.ClientId;
            int idx = FindPlayerIndex(cid);
            if (idx >= 0)
            {
                LobbyPlayerEntry cur = _players[idx];
                cur.IsDeployed = false;
                _players[idx] = cur;
            }
        }

        // =========================================================================
        // SERVER HELPERS
        // =========================================================================
        [Server]
        private void SetPlayerDeployedServer(int cid, string name, string jetId, bool isHost, bool deployed)
        {
            LobbyPlayerEntry entry = new LobbyPlayerEntry
            {
                ClientId = cid,
                PlayerName = name,
                SelectedJetId = jetId,
                IsHost = isHost,
                IsDeployed = deployed
            };

            int idx = FindPlayerIndex(cid);
            if (idx >= 0)
                _players[idx] = entry;
            else
                _players.Add(entry);
        }

        private int FindPlayerIndex(int clientId)
        {
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i].ClientId == clientId)
                    return i;
            }
            return -1;
        }

        private static NetworkAircraft FindOwnedAircraftServer(NetworkConnection conn)
        {
            if (conn == null)
                return null;

            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                if (ac != null && ac.Owner == conn && ac.IsSpawned)
                    return ac;
            }
            return null;
        }

        private static string SanitizeCallsign(string raw, int clientId)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return $"Pilot-{clientId}";
            string trimmed = raw.Trim();
            if (trimmed.Length > 18)
                trimmed = trimmed.Substring(0, 18).Trim();
            return string.IsNullOrEmpty(trimmed) ? $"Pilot-{clientId}" : trimmed;
        }

        private static string SanitizeJetId(string jetId)
        {
            AircraftCatalogSO cat = AircraftCatalogSO.LoadDefault();
            if (cat != null && cat.TryGetJet(jetId, out AircraftCatalogSO.JetEntry entry))
                return entry.JetId;
            return AircraftCatalogSO.JetIdCyberJet;
        }

        public static void SelectSafestSpawnPoint(out Vector3 pos, out Quaternion rot)
        {
            List<Transform> spawns = new List<Transform>(12);
            GameObject spawnsRoot = GameObject.Find("SpawnPoints");
            if (spawnsRoot != null)
            {
                for (int i = 0; i < spawnsRoot.transform.childCount; i++)
                {
                    Transform ch = spawnsRoot.transform.GetChild(i);
                    if (ch != null) spawns.Add(ch);
                }
            }

            if (spawns.Count == 0)
            {
                pos = new Vector3(UnityEngine.Random.Range(-180f, 180f), 175f, -520f);
                rot = Quaternion.identity;
                return;
            }

            // If no active aircraft yet, pick a randomized scenic spawn point so players don't stack at index 0.
            bool anyActive = false;
            for (int j = 0; j < NetworkAircraft.ActiveAircraft.Count; j++)
            {
                NetworkAircraft ac = NetworkAircraft.ActiveAircraft[j];
                if (ac == null || !ac.IsSpawned) continue;
                NetworkAircraftHealth hp = ac.GetComponent<NetworkAircraftHealth>();
                if (hp == null || hp.IsAlive)
                {
                    anyActive = true;
                    break;
                }
            }

            if (!anyActive)
            {
                Transform pick = spawns[UnityEngine.Random.Range(0, spawns.Count)];
                pos = pick.position;
                rot = pick.rotation;
                return;
            }

            Transform best = spawns[0];
            float bestMinEnemyDist = -1f;
            for (int i = 0; i < spawns.Count; i++)
            {
                Transform candidate = spawns[i];
                float nearest = float.MaxValue;
                for (int j = 0; j < NetworkAircraft.ActiveAircraft.Count; j++)
                {
                    NetworkAircraft other = NetworkAircraft.ActiveAircraft[j];
                    if (other == null || !other.IsSpawned) continue;
                    NetworkAircraftHealth otherHp = other.GetComponent<NetworkAircraftHealth>();
                    if (otherHp != null && !otherHp.IsAlive) continue;

                    float d = Vector3.Distance(candidate.position, other.transform.position);
                    if (d < nearest) nearest = d;
                }

                if (nearest > bestMinEnemyDist)
                {
                    bestMinEnemyDist = nearest;
                    best = candidate;
                }
            }

            pos = best.position;
            rot = best.rotation;
        }
    }
}
