using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using FishNet.Managing;
using FishNet.Transporting;
using Steamworks;
using UnityEngine;

namespace AirCroft.Networking
{
    /// <summary>
    /// Decoupled Steam Matchmaking Lobby manager for AirCroft.
    /// Supports searchable Public & Private (SHA-256 password-protected, forced UPPERCASE) lobbies,
    /// Spacewar AppID 480 isolation filtering, Steam Overlay Friend Invites, in-game & cold-launch
    /// invite acceptance, arena metadata & Rich Presence sync, and automatic leave-lobby cleanup.
    /// </summary>
    [DefaultExecutionOrder(-400)]
    public class SteamLobbyManager : MonoBehaviour
    {
        public const string GameFilterKey   = "Game";
        public const string GameFilterValue = "AIRCROFT_VB_V1";
        public const string KeyHostAddress  = "HostAddress";
        public const string KeyHostName     = "HostName";
        public const string KeyLobbyName    = "LobbyName";
        public const string KeyIsPrivate    = "IsPrivate";
        public const string KeyPasswordHash = "PasswordHash";
        public const string KeyArena        = "Arena";
        public const int DefaultMaxMembers  = 16;

        [Serializable]
        public struct SteamLobbySummary
        {
            public CSteamID LobbyId;
            public string LobbyName;
            public string HostName;
            public string HostAddress;
            public string ArenaScene;
            public int MemberCount;
            public int MaxMembers;
            public bool IsPrivate;
            public string PasswordHash;
        }

        [Serializable]
        public struct SteamFriendInfo
        {
            public CSteamID SteamId;
            public string PersonaName;
            public EPersonaState PersonaState;
            public bool IsOnline;
            public bool IsInGame;
            public bool IsInSameGame;
            public string StatusLabel;
        }

        public static SteamLobbyManager Instance { get; private set; }

        public CSteamID CurrentLobbyId { get; private set; } = CSteamID.Nil;
        public bool IsInLobby => CurrentLobbyId.IsValid() && CurrentLobbyId != CSteamID.Nil;
        public bool IsLocalUserLobbyOwner =>
            IsInLobby && SteamBootstrap.IsSteamInitialized &&
            SteamMatchmaking.GetLobbyOwner(CurrentLobbyId) == SteamBootstrap.LocalSteamId;

        public string CurrentLobbyName { get; private set; } = string.Empty;
        public bool CurrentLobbyIsPrivate { get; private set; }
        public bool IsRefreshingLobbies { get; private set; }
        public bool IsConnectingLobby { get; private set; }
        public string LastStatusMessage { get; private set; } = string.Empty;
        public IReadOnlyList<SteamLobbySummary> DiscoveredLobbies => _discoveredLobbies;

        public event Action<IReadOnlyList<SteamLobbySummary>> LobbyListUpdated;
        public event Action LobbyStateChanged;
        public event Action<string> LobbyStatusMessageChanged;

        private readonly List<SteamLobbySummary> _discoveredLobbies = new List<SteamLobbySummary>(32);
        private readonly List<CSteamID> _pendingLobbyIds = new List<CSteamID>(32);

        private ConnectionUI _connectionUi;
        private NetworkManager _networkManager;

        private Callback<LobbyCreated_t> _lobbyCreatedCb;
        private Callback<GameLobbyJoinRequested_t> _joinRequestedCb;
        private Callback<LobbyEnter_t> _lobbyEnteredCb;
        private Callback<LobbyMatchList_t> _lobbyMatchListCb;
        private Callback<LobbyDataUpdate_t> _lobbyDataUpdateCb;
        private bool _steamCallbacksBound;

        private string _pendingHostLobbyName = string.Empty;
        private bool _pendingHostIsPrivate;
        private string _pendingHostPasswordHash = string.Empty;
        private bool _suppressLeaveOnStop;
        private ulong _coldLaunchLobbyId;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            if (transform.parent == null)
                DontDestroyOnLoad(gameObject);

            ParseColdLaunchLobbyArg();
        }

        private void OnEnable()
        {
            SteamBootstrap.SteamInitializedChanged += HandleSteamInitializedChanged;
            ConnectionUI.ArenaSelectionChanged += HandleArenaSelectionChanged;
            ConnectionUI.ConnectionsStopped += HandleConnectionsStopped;
        }

        private void Start()
        {
            EnsureRefs();
            BindFishNetClientEvents();
            if (SteamBootstrap.IsSteamInitialized)
            {
                BindSteamCallbacks();
                TryProcessColdLaunchLobby();
            }
        }

        private void OnDisable()
        {
            SteamBootstrap.SteamInitializedChanged -= HandleSteamInitializedChanged;
            ConnectionUI.ArenaSelectionChanged -= HandleArenaSelectionChanged;
            ConnectionUI.ConnectionsStopped -= HandleConnectionsStopped;
        }

        private void OnDestroy()
        {
            UnbindFishNetClientEvents();
            DisposeSteamCallbacks();
            if (Instance == this)
            {
                LeaveCurrentLobby();
                Instance = null;
            }
        }

        // =========================================================================
        // NORMALIZATION & PASSWORD HASHING (FORCED ALL CAPS)
        // =========================================================================
        public static string NormalizeUppercase(string raw, int maxLength = 28)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return string.Empty;

            string upper = raw.Trim().ToUpperInvariant();
            if (upper.Length > maxLength)
                upper = upper.Substring(0, maxLength).Trim();
            return upper;
        }

        public static string HashPassword(string rawPassword)
        {
            string normalized = NormalizeUppercase(rawPassword, 24);
            if (string.IsNullOrEmpty(normalized))
                return string.Empty;

            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = Encoding.UTF8.GetBytes("AIRCROFT_PW_V1:" + normalized);
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                    sb.Append(hash[i].ToString("X2"));
                return sb.ToString();
            }
        }

        public static bool VerifyPassword(SteamLobbySummary lobby, string enteredPassword)
        {
            if (!lobby.IsPrivate)
                return true;

            if (string.IsNullOrEmpty(lobby.PasswordHash))
                return true;

            string candidateHash = HashPassword(enteredPassword);
            return string.Equals(candidateHash, lobby.PasswordHash, StringComparison.OrdinalIgnoreCase);
        }

        // =========================================================================
        // PUBLIC API — HOST, BROWSE, JOIN, INVITE, LEAVE
        // =========================================================================
        public bool HostSteamLobby(string lobbyName, bool isPrivate, string password, int maxMembers = DefaultMaxMembers)
        {
            EnsureRefs();
            if (!SteamBootstrap.IsSteamInitialized)
            {
                SetStatus("STEAM IS OFFLINE — USE DIRECT IP (LAN)");
                return false;
            }

            BindSteamCallbacks();
            BindFishNetClientEvents();

            string fallbackName = string.IsNullOrWhiteSpace(ConnectionUI.LocalPlayerName)
                ? SteamBootstrap.LocalPersonaName
                : ConnectionUI.LocalPlayerName;
            string cleanLobbyName = NormalizeUppercase(lobbyName, 28);
            if (string.IsNullOrEmpty(cleanLobbyName))
                cleanLobbyName = NormalizeUppercase($"{fallbackName} LOBBY", 28);
            if (string.IsNullOrEmpty(cleanLobbyName))
                cleanLobbyName = "VICTORIA BAY LOBBY";

            string cleanPasswordHash = string.Empty;
            if (isPrivate)
            {
                string cleanPassword = NormalizeUppercase(password, 24);
                if (string.IsNullOrEmpty(cleanPassword))
                {
                    SetStatus("ENTER A PASSWORD FOR PRIVATE LOBBY");
                    return false;
                }
                cleanPasswordHash = HashPassword(cleanPassword);
            }

            // Tear down any prior connection/lobby cleanly before creating a new one.
            DisconnectBeforeNewLobby();

            _pendingHostLobbyName = cleanLobbyName;
            _pendingHostIsPrivate = isPrivate;
            _pendingHostPasswordHash = cleanPasswordHash;
            IsConnectingLobby = true;

            int clampedMax = Mathf.Clamp(maxMembers, 2, 16);
            SetStatus($"CREATING {(isPrivate ? "PRIVATE" : "PUBLIC")} STEAM LOBBY…");
            LobbyStateChanged?.Invoke();

            // Always create as k_ELobbyTypePublic so both Public and Private (password-protected)
            // lobbies remain searchable by name in the Steam Lobby Browser.
            SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic, clampedMax);
            return true;
        }

        public bool RefreshLobbyList()
        {
            if (!SteamBootstrap.IsSteamInitialized)
            {
                _discoveredLobbies.Clear();
                LobbyListUpdated?.Invoke(_discoveredLobbies);
                SetStatus("STEAM OFFLINE — LOBBY BROWSER UNAVAILABLE");
                return false;
            }

            BindSteamCallbacks();
            IsRefreshingLobbies = true;
            SetStatus("SCANNING AIRCROFT STEAM LOBBIES…");
            LobbyStateChanged?.Invoke();

            SteamMatchmaking.AddRequestLobbyListStringFilter(
                GameFilterKey,
                GameFilterValue,
                ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(50);
            SteamMatchmaking.RequestLobbyList();
            return true;
        }

        public bool TryJoinLobbyFromBrowser(SteamLobbySummary lobby, string enteredPassword, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (!SteamBootstrap.IsSteamInitialized)
            {
                errorMessage = "STEAM IS OFFLINE";
                SetStatus(errorMessage);
                return false;
            }

            if (!lobby.LobbyId.IsValid() || lobby.LobbyId == CSteamID.Nil)
            {
                errorMessage = "INVALID STEAM LOBBY";
                SetStatus(errorMessage);
                return false;
            }

            if (lobby.IsPrivate && !VerifyPassword(lobby, enteredPassword))
            {
                errorMessage = "INCORRECT LOBBY PASSWORD";
                SetStatus(errorMessage);
                return false;
            }

            return JoinLobbyById(lobby.LobbyId, $"JOINING {lobby.LobbyName}…");
        }

        public bool JoinLobbyById(CSteamID lobbyId, string statusLabel = "JOINING STEAM LOBBY…")
        {
            EnsureRefs();
            if (!SteamBootstrap.IsSteamInitialized || !lobbyId.IsValid() || lobbyId == CSteamID.Nil)
                return false;

            BindSteamCallbacks();
            BindFishNetClientEvents();
            DisconnectBeforeNewLobby();

            IsConnectingLobby = true;
            SetStatus(statusLabel);
            LobbyStateChanged?.Invoke();

            SteamMatchmaking.JoinLobby(lobbyId);
            return true;
        }

        public bool IsSteamOverlayAvailable =>
            SteamBootstrap.IsSteamInitialized && SteamUtils.IsOverlayEnabled();

        public List<SteamFriendInfo> GetSteamFriends()
        {
            List<SteamFriendInfo> result = new List<SteamFriendInfo>(32);
            if (!SteamBootstrap.IsSteamInitialized)
                return result;

            AppId_t currentAppId = SteamUtils.GetAppID();
            int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < count; i++)
            {
                CSteamID fid = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
                if (!fid.IsValid())
                    continue;

                string name = SteamFriends.GetFriendPersonaName(fid);
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                EPersonaState state = SteamFriends.GetFriendPersonaState(fid);
                bool isOnline = state != EPersonaState.k_EPersonaStateOffline
                    && state != EPersonaState.k_EPersonaStateInvisible;

                bool inGame = SteamFriends.GetFriendGamePlayed(fid, out FriendGameInfo_t gameInfo)
                    && gameInfo.m_gameID.IsValid();
                bool inSameGame = inGame && gameInfo.m_gameID.AppID() == currentAppId;

                string statusLabel = inSameGame ? "IN AIRCROFT"
                    : inGame ? "IN GAME"
                    : state switch
                    {
                        EPersonaState.k_EPersonaStateOnline => "ONLINE",
                        EPersonaState.k_EPersonaStateLookingToPlay => "READY TO PLAY",
                        EPersonaState.k_EPersonaStateLookingToTrade => "ONLINE",
                        EPersonaState.k_EPersonaStateAway => "AWAY",
                        EPersonaState.k_EPersonaStateSnooze => "SNOOZE",
                        EPersonaState.k_EPersonaStateBusy => "BUSY",
                        _ => "OFFLINE"
                    };

                result.Add(new SteamFriendInfo
                {
                    SteamId = fid,
                    PersonaName = name.Trim(),
                    PersonaState = state,
                    IsOnline = isOnline || inGame,
                    IsInGame = inGame,
                    IsInSameGame = inSameGame,
                    StatusLabel = statusLabel
                });
            }

            result.Sort((a, b) =>
            {
                int sameCmp = b.IsInSameGame.CompareTo(a.IsInSameGame);
                if (sameCmp != 0) return sameCmp;
                int gameCmp = b.IsInGame.CompareTo(a.IsInGame);
                if (gameCmp != 0) return gameCmp;
                int onlineCmp = b.IsOnline.CompareTo(a.IsOnline);
                if (onlineCmp != 0) return onlineCmp;
                return string.Compare(a.PersonaName, b.PersonaName, StringComparison.OrdinalIgnoreCase);
            });

            return result;
        }

        public bool InviteFriendToLobby(CSteamID friendSteamId)
        {
            if (!SteamBootstrap.IsSteamInitialized || !IsInLobby || !friendSteamId.IsValid())
                return false;

            bool sent = SteamMatchmaking.InviteUserToLobby(CurrentLobbyId, friendSteamId);
            if (sent)
            {
                string fname = SteamFriends.GetFriendPersonaName(friendSteamId);
                Debug.Log($"[SteamLobbyManager] Sent direct Steam lobby invite to '{fname}' ({friendSteamId.m_SteamID}) for lobby {CurrentLobbyId.m_SteamID}");
                SetStatus($"INVITE SENT TO {NormalizeUppercase(fname, 20)}");
            }
            return sent;
        }

        public string GetSteamJoinLink()
        {
            if (!SteamBootstrap.IsSteamInitialized || !IsInLobby)
                return string.Empty;

            return $"steam://joinlobby/{SteamUtils.GetAppID().m_AppId}/{CurrentLobbyId.m_SteamID}/{SteamBootstrap.LocalSteamId64}";
        }

        public bool InviteFriends()
        {
            return OpenSteamOverlayInvite();
        }

        public bool OpenSteamOverlayInvite()
        {
            if (!SteamBootstrap.IsSteamInitialized || !IsInLobby)
            {
                SetStatus("START A STEAM LOBBY FIRST TO INVITE FRIENDS");
                return false;
            }

            if (!SteamUtils.IsOverlayEnabled())
            {
                SetStatus("STEAM OVERLAY UNAVAILABLE (LAUNCH VIA STEAM) — USE FRIEND LIST OR COPY LINK");
                return false;
            }

            SteamFriends.ActivateGameOverlayInviteDialog(CurrentLobbyId);
            return true;
        }

        public void LeaveCurrentLobby()
        {
            bool hadLobby = IsInLobby;
            CSteamID prevLobby = CurrentLobbyId;
            CurrentLobbyId = CSteamID.Nil;
            CurrentLobbyName = string.Empty;
            CurrentLobbyIsPrivate = false;
            IsConnectingLobby = false;

            if (hadLobby && SteamBootstrap.IsSteamInitialized)
            {
                try
                {
                    SteamMatchmaking.LeaveLobby(prevLobby);
                    SteamFriends.ClearRichPresence();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SteamLobbyManager] LeaveLobby failed: {ex.Message}");
                }
            }

            if (hadLobby)
                LobbyStateChanged?.Invoke();
        }

        // =========================================================================
        // STEAM CALLBACKS
        // =========================================================================
        private void OnLobbyCreated(LobbyCreated_t evt)
        {
            if (evt.m_eResult != EResult.k_EResultOK)
            {
                IsConnectingLobby = false;
                SetStatus($"STEAM LOBBY FAILED ({evt.m_eResult})");
                Debug.LogError($"[SteamLobbyManager] CreateLobby failed: {evt.m_eResult}");
                LobbyStateChanged?.Invoke();
                return;
            }

            CSteamID lobbyId = new CSteamID(evt.m_ulSteamIDLobby);
            CurrentLobbyId = lobbyId;
            CurrentLobbyName = _pendingHostLobbyName;
            CurrentLobbyIsPrivate = _pendingHostIsPrivate;

            string hostSteamId = SteamBootstrap.LocalSteamId64.ToString();
            string hostName = NormalizeUppercase(
                string.IsNullOrWhiteSpace(ConnectionUI.LocalPlayerName)
                    ? SteamBootstrap.LocalPersonaName
                    : ConnectionUI.LocalPlayerName,
                22);
            if (string.IsNullOrEmpty(hostName))
                hostName = "HOST PILOT";

            SteamMatchmaking.SetLobbyData(lobbyId, GameFilterKey, GameFilterValue);
            SteamMatchmaking.SetLobbyData(lobbyId, KeyHostAddress, hostSteamId);
            SteamMatchmaking.SetLobbyData(lobbyId, KeyHostName, hostName);
            SteamMatchmaking.SetLobbyData(lobbyId, KeyLobbyName, CurrentLobbyName);
            SteamMatchmaking.SetLobbyData(lobbyId, KeyIsPrivate, CurrentLobbyIsPrivate ? "1" : "0");
            SteamMatchmaking.SetLobbyData(lobbyId, KeyPasswordHash, _pendingHostPasswordHash ?? string.Empty);
            SteamMatchmaking.SetLobbyData(lobbyId, KeyArena, ConnectionUI.SelectedArenaSceneName);

            UpdateRichPresence(ConnectionUI.SelectedArenaSceneName);

            EnsureRefs();
            bool started = _connectionUi != null && _connectionUi.StartHostSteam(hostSteamId);
            IsConnectingLobby = false;
            if (!started)
            {
                SetStatus("FAILED TO START STEAM HOST TRANSPORT");
                LeaveCurrentLobby();
                return;
            }

            SetStatus($"HOSTING {CurrentLobbyName} ({(CurrentLobbyIsPrivate ? "PRIVATE" : "PUBLIC")})");
            Debug.Log($"[SteamLobbyManager] Hosting Steam Lobby '{CurrentLobbyName}' (ID={lobbyId.m_SteamID}, Private={CurrentLobbyIsPrivate}, HostSteamID={hostSteamId})");
            LobbyStateChanged?.Invoke();
        }

        private void OnGameLobbyJoinRequested(GameLobbyJoinRequested_t evt)
        {
            Debug.Log($"[SteamLobbyManager] Accepted Steam Friend Invite -> Lobby {evt.m_steamIDLobby.m_SteamID}");
            JoinLobbyById(evt.m_steamIDLobby, "ACCEPTING STEAM INVITE…");
        }

        private void OnLobbyEntered(LobbyEnter_t evt)
        {
            CSteamID lobbyId = new CSteamID(evt.m_ulSteamIDLobby);
            EChatRoomEnterResponse response = (EChatRoomEnterResponse)evt.m_EChatRoomEnterResponse;
            if (response != EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                IsConnectingLobby = false;
                SetStatus($"COULD NOT JOIN LOBBY ({response})");
                Debug.LogWarning($"[SteamLobbyManager] LobbyEnter failed: {response}");
                LobbyStateChanged?.Invoke();
                return;
            }

            CurrentLobbyId = lobbyId;
            string lobbyName = SteamMatchmaking.GetLobbyData(lobbyId, KeyLobbyName);
            if (!string.IsNullOrWhiteSpace(lobbyName))
                CurrentLobbyName = NormalizeUppercase(lobbyName, 28);
            CurrentLobbyIsPrivate = SteamMatchmaking.GetLobbyData(lobbyId, KeyIsPrivate) == "1";

            string hostAddress = SteamMatchmaking.GetLobbyData(lobbyId, KeyHostAddress);
            string arena = SteamMatchmaking.GetLobbyData(lobbyId, KeyArena);
            UpdateRichPresence(string.IsNullOrWhiteSpace(arena) ? ConnectionUI.SelectedArenaSceneName : arena);

            // If we are the Host, OnLobbyCreated already started our FishNet listen-server.
            bool isHost = string.Equals(hostAddress, SteamBootstrap.LocalSteamId64.ToString(), StringComparison.Ordinal)
                || (_networkManager != null && _networkManager.IsServerStarted);
            if (isHost)
            {
                IsConnectingLobby = false;
                LobbyStateChanged?.Invoke();
                return;
            }

            if (string.IsNullOrWhiteSpace(hostAddress))
            {
                IsConnectingLobby = false;
                SetStatus("LOBBY MISSING HOST ADDRESS");
                Debug.LogError($"[SteamLobbyManager] Joined lobby {lobbyId.m_SteamID} but '{KeyHostAddress}' metadata was empty.");
                LeaveCurrentLobby();
                return;
            }

            EnsureRefs();
            bool started = _connectionUi != null && _connectionUi.StartClientSteam(hostAddress);
            IsConnectingLobby = false;
            if (!started)
            {
                SetStatus("FAILED TO CONNECT TO STEAM HOST");
                LeaveCurrentLobby();
                return;
            }

            SetStatus($"CONNECTED TO {(string.IsNullOrEmpty(CurrentLobbyName) ? "STEAM LOBBY" : CurrentLobbyName)}");
            Debug.Log($"[SteamLobbyManager] Connecting FishNet client to Steam Host {hostAddress} (Lobby '{CurrentLobbyName}')");
            LobbyStateChanged?.Invoke();
        }

        private void OnLobbyMatchList(LobbyMatchList_t evt)
        {
            IsRefreshingLobbies = false;
            _pendingLobbyIds.Clear();
            _discoveredLobbies.Clear();

            uint count = evt.m_nLobbiesMatching;
            for (int i = 0; i < count; i++)
            {
                CSteamID lobbyId = SteamMatchmaking.GetLobbyByIndex(i);
                if (!lobbyId.IsValid())
                    continue;

                _pendingLobbyIds.Add(lobbyId);
                string hostAddress = SteamMatchmaking.GetLobbyData(lobbyId, KeyHostAddress);
                if (string.IsNullOrWhiteSpace(hostAddress))
                    SteamMatchmaking.RequestLobbyData(lobbyId);
            }

            RebuildDiscoveredLobbiesList();
            SetStatus(_discoveredLobbies.Count == 0
                ? "NO ACTIVE AIRCROFT LOBBIES FOUND"
                : $"FOUND {_discoveredLobbies.Count} AIRCROFT LOBB{(_discoveredLobbies.Count == 1 ? "Y" : "IES")}");
            LobbyListUpdated?.Invoke(_discoveredLobbies);
            LobbyStateChanged?.Invoke();
        }

        private void OnLobbyDataUpdate(LobbyDataUpdate_t evt)
        {
            if (evt.m_bSuccess == 0)
                return;

            CSteamID updatedId = new CSteamID(evt.m_ulSteamIDLobby);
            if (IsInLobby && updatedId == CurrentLobbyId)
            {
                string updatedName = SteamMatchmaking.GetLobbyData(CurrentLobbyId, KeyLobbyName);
                if (!string.IsNullOrWhiteSpace(updatedName))
                    CurrentLobbyName = NormalizeUppercase(updatedName, 28);
                CurrentLobbyIsPrivate = SteamMatchmaking.GetLobbyData(CurrentLobbyId, KeyIsPrivate) == "1";
                string arena = SteamMatchmaking.GetLobbyData(CurrentLobbyId, KeyArena);
                if (!string.IsNullOrWhiteSpace(arena))
                    UpdateRichPresence(arena);
                LobbyStateChanged?.Invoke();
            }

            if (_pendingLobbyIds.Contains(updatedId))
            {
                RebuildDiscoveredLobbiesList();
                LobbyListUpdated?.Invoke(_discoveredLobbies);
            }
        }

        // =========================================================================
        // INTERNAL HELPERS
        // =========================================================================
        private void RebuildDiscoveredLobbiesList()
        {
            _discoveredLobbies.Clear();
            if (!SteamBootstrap.IsSteamInitialized)
                return;

            for (int i = 0; i < _pendingLobbyIds.Count; i++)
            {
                CSteamID id = _pendingLobbyIds[i];
                if (!id.IsValid())
                    continue;

                string gameTag = SteamMatchmaking.GetLobbyData(id, GameFilterKey);
                if (!string.Equals(gameTag, GameFilterValue, StringComparison.Ordinal))
                    continue;

                string hostAddress = SteamMatchmaking.GetLobbyData(id, KeyHostAddress);
                if (string.IsNullOrWhiteSpace(hostAddress))
                    continue;

                int members = SteamMatchmaking.GetNumLobbyMembers(id);
                int maxMembers = SteamMatchmaking.GetLobbyMemberLimit(id);
                if (maxMembers <= 0)
                    maxMembers = DefaultMaxMembers;

                string rawName = SteamMatchmaking.GetLobbyData(id, KeyLobbyName);
                string hostName = SteamMatchmaking.GetLobbyData(id, KeyHostName);
                string arena = SteamMatchmaking.GetLobbyData(id, KeyArena);
                bool isPrivate = SteamMatchmaking.GetLobbyData(id, KeyIsPrivate) == "1";
                string pwHash = SteamMatchmaking.GetLobbyData(id, KeyPasswordHash);

                _discoveredLobbies.Add(new SteamLobbySummary
                {
                    LobbyId = id,
                    LobbyName = string.IsNullOrWhiteSpace(rawName) ? "AIRCROFT LOBBY" : NormalizeUppercase(rawName, 28),
                    HostName = string.IsNullOrWhiteSpace(hostName) ? "HOST" : NormalizeUppercase(hostName, 22),
                    HostAddress = hostAddress,
                    ArenaScene = string.IsNullOrWhiteSpace(arena) ? ConnectionUI.SceneNight : arena,
                    MemberCount = members,
                    MaxMembers = maxMembers,
                    IsPrivate = isPrivate,
                    PasswordHash = pwHash ?? string.Empty
                });
            }

            _discoveredLobbies.Sort((a, b) =>
            {
                int countCmp = b.MemberCount.CompareTo(a.MemberCount);
                if (countCmp != 0)
                    return countCmp;
                return string.Compare(a.LobbyName, b.LobbyName, StringComparison.Ordinal);
            });
        }

        private void HandleSteamInitializedChanged(bool initialized)
        {
            if (initialized)
            {
                BindSteamCallbacks();
                TryProcessColdLaunchLobby();
            }
            else
            {
                DisposeSteamCallbacks();
                CurrentLobbyId = CSteamID.Nil;
                CurrentLobbyName = string.Empty;
                CurrentLobbyIsPrivate = false;
                IsRefreshingLobbies = false;
                IsConnectingLobby = false;
            }
            LobbyStateChanged?.Invoke();
        }

        private void HandleArenaSelectionChanged(string sceneName)
        {
            if (!IsInLobby || !SteamBootstrap.IsSteamInitialized)
                return;

            if (IsLocalUserLobbyOwner)
                SteamMatchmaking.SetLobbyData(CurrentLobbyId, KeyArena, sceneName);

            UpdateRichPresence(sceneName);
        }

        private void HandleConnectionsStopped()
        {
            if (_suppressLeaveOnStop)
                return;

            LeaveCurrentLobby();
        }

        private void HandleClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Stopped)
                return;

            if (_suppressLeaveOnStop || IsConnectingLobby)
                return;

            // Leave lobby if a client disconnects unexpectedly while not hosting.
            if (IsInLobby && (_networkManager == null || !_networkManager.IsServerStarted))
                LeaveCurrentLobby();
        }

        private void DisconnectBeforeNewLobby()
        {
            LeaveCurrentLobby();
            EnsureRefs();
            if (_connectionUi != null && _networkManager != null && (_networkManager.IsServerStarted || _networkManager.IsClientStarted))
            {
                _suppressLeaveOnStop = true;
                try
                {
                    _connectionUi.StopConnections();
                }
                finally
                {
                    _suppressLeaveOnStop = false;
                }
            }
        }

        private void ParseColdLaunchLobbyArg()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "+connect_lobby", StringComparison.OrdinalIgnoreCase)
                    && ulong.TryParse(args[i + 1], out ulong lobbyId)
                    && lobbyId != 0)
                {
                    _coldLaunchLobbyId = lobbyId;
                    Debug.Log($"[SteamLobbyManager] Detected cold-launch Steam invite arg: +connect_lobby {lobbyId}");
                    break;
                }
            }
        }

        private void TryProcessColdLaunchLobby()
        {
            if (_coldLaunchLobbyId == 0 || !SteamBootstrap.IsSteamInitialized)
                return;

            ulong targetId = _coldLaunchLobbyId;
            _coldLaunchLobbyId = 0;
            JoinLobbyById(new CSteamID(targetId), "JOINING INVITED STEAM LOBBY…");
        }

        private void UpdateRichPresence(string arenaScene)
        {
            if (!SteamBootstrap.IsSteamInitialized || !IsInLobby)
                return;

            string arenaLabel = ConnectionUI.GetArenaDisplayName(arenaScene);
            string privacy = CurrentLobbyIsPrivate ? "PRIVATE" : "PUBLIC";
            SteamFriends.SetRichPresence("status", $"{arenaLabel} • {privacy} LOBBY");
            SteamFriends.SetRichPresence("connect", $"+connect_lobby {CurrentLobbyId.m_SteamID}");
        }

        private void BindSteamCallbacks()
        {
            if (_steamCallbacksBound || !SteamBootstrap.IsSteamInitialized)
                return;

            _lobbyCreatedCb = Callback<LobbyCreated_t>.Create(OnLobbyCreated);
            _joinRequestedCb = Callback<GameLobbyJoinRequested_t>.Create(OnGameLobbyJoinRequested);
            _lobbyEnteredCb = Callback<LobbyEnter_t>.Create(OnLobbyEntered);
            _lobbyMatchListCb = Callback<LobbyMatchList_t>.Create(OnLobbyMatchList);
            _lobbyDataUpdateCb = Callback<LobbyDataUpdate_t>.Create(OnLobbyDataUpdate);
            _steamCallbacksBound = true;
        }

        private void DisposeSteamCallbacks()
        {
            _lobbyCreatedCb?.Dispose();
            _joinRequestedCb?.Dispose();
            _lobbyEnteredCb?.Dispose();
            _lobbyMatchListCb?.Dispose();
            _lobbyDataUpdateCb?.Dispose();
            _lobbyCreatedCb = null;
            _joinRequestedCb = null;
            _lobbyEnteredCb = null;
            _lobbyMatchListCb = null;
            _lobbyDataUpdateCb = null;
            _steamCallbacksBound = false;
        }

        private void EnsureRefs()
        {
            if (_connectionUi == null)
                _connectionUi = FindFirstObjectByType<ConnectionUI>();
            if (_networkManager == null)
                _networkManager = FindFirstObjectByType<NetworkManager>();
        }

        private void BindFishNetClientEvents()
        {
            if (_networkManager != null)
            {
                _networkManager.ClientManager.OnClientConnectionState -= HandleClientConnectionState;
                _networkManager.ClientManager.OnClientConnectionState += HandleClientConnectionState;
            }
        }

        private void UnbindFishNetClientEvents()
        {
            if (_networkManager != null)
                _networkManager.ClientManager.OnClientConnectionState -= HandleClientConnectionState;
        }

        private void SetStatus(string message)
        {
            LastStatusMessage = message ?? string.Empty;
            LobbyStatusMessageChanged?.Invoke(LastStatusMessage);
        }
    }
}
