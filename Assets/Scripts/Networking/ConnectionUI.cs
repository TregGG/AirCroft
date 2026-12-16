using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet;
using FishNet.Component.Spawning;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using SteamTransport = FishySteamworks.FishySteamworks;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.InputSystem;

namespace AirCroft.Networking
{
    /// <summary>
    /// Connection bar, top-right match feed & chat, War Thunder-style markers/HUD,
    /// 4-slot ability bar, health/respawn overlay, and hitmarkers.
    /// </summary>
    public class ConnectionUI : MonoBehaviour
    {
        public enum TransportMode
        {
            Lan = 0,
            Steam = 1
        }

        public const string SceneNight  = "SampleScene";
        public const string SceneDay    = "SampleScene_Day";
        public const string SceneSunset = "SampleScene_Sunset";
        private const string PrefSelectedArena = "AirCroft_SelectedArenaScene";
        private const string PrefSelectedJet   = "AirCroft_SelectedJetId";

        public static string LocalPlayerName { get; private set; } = "Pilot";
        public static string SelectedArenaSceneName { get; private set; } = SceneNight;
        public static string SelectedJetId { get; private set; } = AircraftCatalogSO.JetIdCyberJet;
        public static TransportMode ActiveTransportMode { get; private set; } = TransportMode.Lan;
        public static event System.Action<string> ArenaSelectionChanged;
        public static event System.Action<string> JetSelectionChanged;
        public static event System.Action ConnectionsStopped;
        public static string SelectedSecondaryAbilityId { get; private set; } = string.Empty;
        public static string SelectedTacticalAbilityId { get; private set; } = string.Empty;
        public static string SelectedUltimateAbilityId { get; private set; } = string.Empty;
        public static bool IsPointerOverConnectionPanel { get; private set; }
        public static bool IsTypingChat { get; private set; }
        public static bool IsPauseMenuOpen { get; private set; }
        public static bool IsSteamOverlayActive { get; private set; }

        public static float HitmarkerUntil => s_hitmarkerUntil;
        public static bool HitmarkerWasKill => s_hitmarkerWasKill;
        public static float CombatBannerUntil => s_combatBannerUntil;
        public static string CombatBannerText => s_combatBannerText;
        public static Color CombatBannerColor => s_combatBannerColor;

        public static event System.Action<bool> HitmarkerTriggered;
        public static event System.Action<string, string> KillConfirmed;
        public static event System.Action<string, Color, float> CombatBannerTriggered;

        private static float s_hitmarkerUntil;
        private static bool s_hitmarkerWasKill;
        private static float s_combatBannerUntil;
        private static string s_combatBannerText = string.Empty;
        private static Color s_combatBannerColor = new Color(0.35f, 0.94f, 1f, 0.95f);

        public static void RegisterHitmarker(bool isKill)
        {
            s_hitmarkerUntil = Time.unscaledTime + (isKill ? 0.42f : 0.16f);
            s_hitmarkerWasKill = isKill;
            HitmarkerTriggered?.Invoke(isKill);
        }

        public static void RegisterKillConfirm(string victimName, string sourceAbilityId)
        {
            KillConfirmed?.Invoke(string.IsNullOrWhiteSpace(victimName) ? "HOSTILE" : victimName, sourceAbilityId ?? string.Empty);
        }

        public static void ShowCombatBanner(string message, Color color, float durationSeconds = 2f)
        {
            if (string.IsNullOrEmpty(message))
                return;

            s_combatBannerText = message;
            s_combatBannerColor = color;
            s_combatBannerUntil = Time.unscaledTime + Mathf.Max(0.4f, durationSeconds);
            CombatBannerTriggered?.Invoke(message, color, durationSeconds);
        }

        public static void SetExternalUiState(bool pointerOverUi, bool typingChat, bool pauseMenuOpen)
        {
            IsPointerOverConnectionPanel = pointerOverUi || pauseMenuOpen || IsSteamOverlayActive;
            IsTypingChat = typingChat;
            IsPauseMenuOpen = pauseMenuOpen || IsSteamOverlayActive;
        }

        public static void SetSteamOverlayActive(bool active)
        {
            IsSteamOverlayActive = active;
            if (active)
            {
                IsPointerOverConnectionPanel = true;
                IsPauseMenuOpen = true;
            }
        }

        public static void SetSelectedAbilityIds(string secondaryId, string tacticalId, string ultimateId)
        {
            SelectedSecondaryAbilityId = secondaryId ?? string.Empty;
            SelectedTacticalAbilityId = tacticalId ?? string.Empty;
            SelectedUltimateAbilityId = ultimateId ?? string.Empty;
        }

        public static string GetShortAbilityLabel(string displayName) => ShortAbilityLabel(displayName);

        [SerializeField] private bool _renderLegacyImGui = false;
        [SerializeField] private string _playerName = "";
        [SerializeField] private string _address = "127.0.0.1";
        [SerializeField] private ushort _port = 7770;
        [SerializeField] private AbilityRegistrySO _abilityRegistry;

        public bool RenderLegacyImGui { get => _renderLegacyImGui; set => _renderLegacyImGui = value; }
        public string PlayerNameInput => _playerName;
        public string ServerAddress => _address;
        public ushort ServerPort => _port;
        public AbilityRegistrySO AbilityRegistry => _abilityRegistry;

        public void SetServerEndpoint(string address, ushort port)
        {
            if (!string.IsNullOrWhiteSpace(address))
                _address = address.Trim();
            _port = port;
        }

        private readonly System.Collections.Generic.List<AbilityDefinitionSO> _basicChoices = new();
        private readonly System.Collections.Generic.List<AbilityDefinitionSO> _secondaryChoices = new();
        private readonly System.Collections.Generic.List<AbilityDefinitionSO> _tacticalChoices = new();
        private readonly System.Collections.Generic.List<AbilityDefinitionSO> _ultimateChoices = new();
        private readonly System.Collections.Generic.List<NetworkAircraft> _leaderboardSort = new();
        private Rect _secondaryPickerRect;
        private Rect _tacticalPickerRect;
        private Rect _ultimatePickerRect;
        private Rect _pausePanelRect;
        private bool _showLeaderboard;

        private NetworkManager _networkManager;
        private Multipass _multipass;
        private SteamTransport _steamTransport;
        private Tugboat _tugboat;
        private PlayerSpawner _playerSpawner;
        private NetworkMatchFeed _matchFeed;
        private bool _pendingHostGlobalScene;
        private bool _pendingHostClientConnect;
        private bool _fishNetEventsBound;
        private string _pendingSteamClientAddress = string.Empty;
        private Texture2D _pixelTex;
        private Texture2D _circleTex;
        private Texture2D _diamondTex;
        private Texture2D _arrowTex;
        private GUIStyle _labelStyle;
        private GUIStyle _boldStyle;
        private GUIStyle _markerLabelStyle;
        private GUIStyle _markerShadowStyle;
        private GUIStyle _distLabelStyle;
        private GUIStyle _distShadowStyle;
        private GUIStyle _slotTitleStyle;
        private GUIStyle _slotSubStyle;
        private GUIStyle _feedStyle;
        private GUIStyle _respawnTitleStyle;

        private Rect _connectionPanelRect;
        private Rect _chatPanelRect;
        private string _chatDraft = string.Empty;
        private Vector2 _chatScroll;

        private NetworkAircraft _cachedOwner;
        private NetworkAbilityLoadout _cachedLoadout;
        private NetworkAircraftHealth _cachedHealth;
        private NetworkTargetLock _cachedTargetLock;
        private NetworkObject _lastGuidedTargetSent;

        private void Awake()
        {
            if (string.IsNullOrWhiteSpace(_playerName))
                _playerName = $"Pilot-{Random.Range(100, 999)}";
            LocalPlayerName = _playerName.Trim();

            _networkManager = FindFirstObjectByType<NetworkManager>();
            if (_networkManager == null)
                _networkManager = InstanceFinder.NetworkManager;

            if (_networkManager != null)
            {
                CacheTransportRefs();
                _playerSpawner = _networkManager.GetComponent<PlayerSpawner>();
                // FishNet PlayerSpawner subscribes in Awake() even when disabled; destroy it so
                // NetworkMatchLobby has full authority over Hangar Lobby deferred spawning.
                if (_playerSpawner != null)
                {
                    Destroy(_playerSpawner);
                    _playerSpawner = null;
                }
            }

            SelectedJetId = PlayerPrefs.GetString(PrefSelectedJet, AircraftCatalogSO.JetIdCyberJet);
            InitializeSelectedArenaFromSceneOrPrefs();
            BindFishNetSceneEvents();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnUnitySceneLoaded;
            RebindSceneSpawnsAndFeed();

            _pixelTex = new Texture2D(1, 1);
            _pixelTex.SetPixel(0, 0, Color.white);
            _pixelTex.Apply();

            _circleTex = CreateCircleTexture(64, 3f);
            _diamondTex = CreateDiamondTexture(32, 2.5f);
            _arrowTex = CreateArrowTexture(32);
        }

        private void OnDestroy()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnUnitySceneLoaded;
            UnbindFishNetSceneEvents();
            if (_pixelTex != null) Destroy(_pixelTex);
            if (_circleTex != null) Destroy(_circleTex);
            if (_diamondTex != null) Destroy(_diamondTex);
            if (_arrowTex != null) Destroy(_arrowTex);
        }

        public static string GetArenaDisplayName(string sceneName)
        {
            switch (sceneName)
            {
                case SceneDay:    return "COASTAL NOON";
                case SceneSunset: return "GOLDEN HOUR";
                default:          return "NEON NIGHT";
            }
        }

        private static bool IsKnownArenaScene(string sceneName)
        {
            return sceneName == SceneNight || sceneName == SceneDay || sceneName == SceneSunset;
        }

        private void InitializeSelectedArenaFromSceneOrPrefs()
        {
            string activeName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (IsKnownArenaScene(activeName))
            {
                SelectedArenaSceneName = activeName;
            }
            else
            {
                string saved = PlayerPrefs.GetString(PrefSelectedArena, SceneNight);
                SelectedArenaSceneName = IsKnownArenaScene(saved) ? saved : SceneNight;
            }
        }

        public void SetSelectedJetId(string jetId)
        {
            if (string.IsNullOrWhiteSpace(jetId))
                jetId = AircraftCatalogSO.JetIdCyberJet;

            SelectedJetId = jetId;
            PlayerPrefs.SetString(PrefSelectedJet, jetId);
            PlayerPrefs.Save();
            JetSelectionChanged?.Invoke(jetId);

            if (NetworkMatchLobby.Active != null && NetworkMatchLobby.Active.IsClientStarted)
                NetworkMatchLobby.Active.UpdateLobbyProfileServerRpc(LocalPlayerName, SelectedJetId);
        }

        public void SelectArenaScene(string sceneName, bool previewInLobby = true)
        {
            if (!IsKnownArenaScene(sceneName))
                sceneName = SceneNight;

            SelectedArenaSceneName = sceneName;
            PlayerPrefs.SetString(PrefSelectedArena, sceneName);
            PlayerPrefs.Save();
            ArenaSelectionChanged?.Invoke(sceneName);

            bool connected = _networkManager != null && (_networkManager.IsServerStarted || _networkManager.IsClientStarted);
            if (connected)
            {
                if (NetworkMatchLobby.Active != null && NetworkMatchLobby.Active.IsLocalPlayerHost)
                    NetworkMatchLobby.Active.SetArenaSceneServerRpc(sceneName);
                return;
            }

            if (!previewInLobby)
                return;

            string activeName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (activeName != sceneName && Application.CanStreamedLevelBeLoaded(sceneName))
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(sceneName, LoadSceneMode.Single);
            }
        }

        private void BindFishNetSceneEvents()
        {
            if (_fishNetEventsBound || _networkManager == null)
                return;

            _fishNetEventsBound = true;
            _networkManager.ServerManager.OnServerConnectionState += HandleServerConnectionState;
            _networkManager.SceneManager.OnLoadEnd += HandleFishNetSceneLoadEnd;
        }

        private void UnbindFishNetSceneEvents()
        {
            if (!_fishNetEventsBound || _networkManager == null)
                return;

            _fishNetEventsBound = false;
            _networkManager.ServerManager.OnServerConnectionState -= HandleServerConnectionState;
            _networkManager.SceneManager.OnLoadEnd -= HandleFishNetSceneLoadEnd;
        }

        private void OnUnitySceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (IsKnownArenaScene(scene.name))
            {
                SelectedArenaSceneName = scene.name;
                ArenaSelectionChanged?.Invoke(scene.name);
            }
            RebindSceneSpawnsAndFeed();
        }

        private void RebindSceneSpawnsAndFeed()
        {
            _matchFeed = FindFirstObjectByType<NetworkMatchFeed>();

            if (_playerSpawner == null && _networkManager != null)
                _playerSpawner = _networkManager.GetComponent<PlayerSpawner>();

            if (_playerSpawner != null)
            {
                GameObject spawnsRoot = GameObject.Find("SpawnPoints");
                if (spawnsRoot != null && spawnsRoot.transform.childCount > 0)
                {
                    int count = spawnsRoot.transform.childCount;
                    Transform[] spawns = new Transform[count];
                    for (int i = 0; i < count; i++)
                        spawns[i] = spawnsRoot.transform.GetChild(i);
                    _playerSpawner.Spawns = spawns;
                }
            }
        }

        private void HandleServerConnectionState(ServerConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Started && _pendingHostGlobalScene)
            {
                _pendingHostGlobalScene = false;
                if (_networkManager != null && Application.CanStreamedLevelBeLoaded(SelectedArenaSceneName))
                {
                    _pendingHostClientConnect = true;
                    SceneLoadData sld = new SceneLoadData(SelectedArenaSceneName)
                    {
                        ReplaceScenes = ReplaceOption.All
                    };
                    _networkManager.SceneManager.LoadGlobalScenes(sld);
                }
                else
                {
                    _pendingHostClientConnect = false;
                    PrepareActiveClientTransport();
                    _networkManager?.ClientManager.StartConnection();
                }
            }
            else if (args.ConnectionState == LocalConnectionState.Stopped)
            {
                _pendingHostGlobalScene = false;
                _pendingHostClientConnect = false;
            }
        }

        private void HandleFishNetSceneLoadEnd(SceneLoadEndEventArgs args)
        {
            RebindSceneSpawnsAndFeed();

            if (_pendingHostClientConnect && args.QueueData.AsServer)
            {
                _pendingHostClientConnect = false;
                if (_networkManager != null && _networkManager.IsServerStarted && !_networkManager.IsClientStarted)
                {
                    PrepareActiveClientTransport();
                    _networkManager.ClientManager.StartConnection();
                }
            }
        }

        public void SetLocalPlayerName(string playerName)
        {
            _playerName = playerName ?? string.Empty;
            LocalPlayerName = _playerName.Trim();
        }

        public void StartHost()
        {
            StartHostLan();
        }

        public void StartClient(string address = null)
        {
            StartClientLan(address);
        }

        public bool StartHostLan()
        {
            if (!EnsureNetworkRefs()) return false;
            BindFishNetSceneEvents();
            ActiveTransportMode = TransportMode.Lan;
            LocalPlayerName = string.IsNullOrWhiteSpace(_playerName) ? "HostPilot" : _playerName.Trim();
            ConfigureTugboat(_address, _port);
            PrepareActiveClientTransport();
            NetworkMatchLobby.ResetServerSessionCache(SelectedArenaSceneName);
            _pendingHostGlobalScene = true;
            _pendingHostClientConnect = false;
            bool started = StartServerOnTransport(_tugboat);
            if (!started)
                _pendingHostGlobalScene = false;
            return started;
        }

        public bool StartClientLan(string address = null)
        {
            if (!EnsureNetworkRefs()) return false;
            BindFishNetSceneEvents();
            ActiveTransportMode = TransportMode.Lan;
            _pendingHostGlobalScene = false;
            _pendingHostClientConnect = false;
            LocalPlayerName = string.IsNullOrWhiteSpace(_playerName) ? $"Pilot-{Random.Range(100, 999)}" : _playerName.Trim();
            if (!string.IsNullOrWhiteSpace(address))
                _address = address.Trim();
            ConfigureTugboat(_address, _port);
            PrepareActiveClientTransport();
            return _networkManager.ClientManager.StartConnection();
        }

        public bool StartHostSteam(string hostSteamId)
        {
            if (!EnsureNetworkRefs()) return false;
            if (_steamTransport == null)
            {
                Debug.LogError("[ConnectionUI] FishySteamworks transport is not configured on NetworkManager.");
                return false;
            }

            BindFishNetSceneEvents();
            ActiveTransportMode = TransportMode.Steam;
            _pendingSteamClientAddress = string.IsNullOrWhiteSpace(hostSteamId) ? string.Empty : hostSteamId.Trim();
            LocalPlayerName = string.IsNullOrWhiteSpace(_playerName) ? "HostPilot" : _playerName.Trim();
            PrepareActiveClientTransport();
            NetworkMatchLobby.ResetServerSessionCache(SelectedArenaSceneName);
            _pendingHostGlobalScene = true;
            _pendingHostClientConnect = false;
            bool started = StartServerOnTransport(_steamTransport);
            if (!started)
                _pendingHostGlobalScene = false;
            return started;
        }

        public bool StartClientSteam(string hostSteamId)
        {
            if (!EnsureNetworkRefs()) return false;
            if (_steamTransport == null)
            {
                Debug.LogError("[ConnectionUI] FishySteamworks transport is not configured on NetworkManager.");
                return false;
            }

            if (string.IsNullOrWhiteSpace(hostSteamId))
            {
                Debug.LogError("[ConnectionUI] Cannot connect over Steam without a valid host SteamID.");
                return false;
            }

            BindFishNetSceneEvents();
            ActiveTransportMode = TransportMode.Steam;
            _pendingHostGlobalScene = false;
            _pendingHostClientConnect = false;
            _pendingSteamClientAddress = hostSteamId.Trim();
            LocalPlayerName = string.IsNullOrWhiteSpace(_playerName) ? $"Pilot-{Random.Range(100, 999)}" : _playerName.Trim();
            PrepareActiveClientTransport();
            return _networkManager.ClientManager.StartConnection();
        }

        public void StopConnections()
        {
            IsPauseMenuOpen = false;
            _showLeaderboard = false;
            _pausePanelRect = Rect.zero;
            _pendingHostGlobalScene = false;
            _pendingHostClientConnect = false;
            if (_networkManager != null)
            {
                if (_networkManager.IsClientStarted)
                    _networkManager.ClientManager.StopConnection();

                StopAllServerTransports();
                NetworkMatchLobby.ResetServerSessionCache(SelectedArenaSceneName);
            }

            ConnectionsStopped?.Invoke();
        }

        private bool EnsureNetworkRefs()
        {
            if (_networkManager == null)
                _networkManager = FindFirstObjectByType<NetworkManager>();
            if (_networkManager != null)
                CacheTransportRefs();
            if (_matchFeed == null)
                _matchFeed = FindFirstObjectByType<NetworkMatchFeed>();
            return _networkManager != null;
        }

        private void CacheTransportRefs()
        {
            if (_networkManager == null)
                return;

            if (_multipass == null)
                _multipass = _networkManager.GetComponent<Multipass>();

            if (_steamTransport == null)
                _steamTransport = _multipass != null
                    ? _multipass.GetTransport<SteamTransport>()
                    : _networkManager.GetComponent<SteamTransport>();

            if (_tugboat == null)
                _tugboat = _multipass != null
                    ? _multipass.GetTransport<Tugboat>()
                    : _networkManager.GetComponent<Tugboat>();
        }

        private int GetMultipassTransportIndex(Transport target)
        {
            if (_multipass == null || target == null || _multipass.Transports == null)
                return -1;

            for (int i = 0; i < _multipass.Transports.Count; i++)
            {
                if (_multipass.Transports[i] == target)
                    return i;
            }

            return -1;
        }

        private void PrepareActiveClientTransport()
        {
            if (ActiveTransportMode == TransportMode.Steam && _steamTransport != null)
            {
                if (!string.IsNullOrWhiteSpace(_pendingSteamClientAddress))
                    _steamTransport.SetClientAddress(_pendingSteamClientAddress);
                if (_multipass != null)
                    _multipass.SetClientTransport(_steamTransport);
            }
            else if (_tugboat != null)
            {
                ConfigureTugboat(_address, _port);
                if (_multipass != null)
                    _multipass.SetClientTransport(_tugboat);
            }
        }

        private bool StartServerOnTransport(Transport target)
        {
            if (_networkManager == null)
                return false;

            if (_multipass != null && !_multipass.GlobalServerActions)
            {
                int idx = GetMultipassTransportIndex(target);
                if (idx < 0)
                {
                    Debug.LogError($"[ConnectionUI] Transport '{target?.GetType().Name ?? "null"}' not found inside Multipass.");
                    return false;
                }

                return _multipass.StartConnection(true, idx);
            }

            return _networkManager.ServerManager.StartConnection();
        }

        private void StopAllServerTransports()
        {
            if (_networkManager == null)
                return;

            if (_multipass != null && !_multipass.GlobalServerActions && _multipass.Transports != null)
            {
                for (int i = 0; i < _multipass.Transports.Count; i++)
                {
                    Transport t = _multipass.Transports[i];
                    if (t != null && t.GetConnectionState(true) != LocalConnectionState.Stopped)
                        _multipass.StopServerConnection(true, i);
                }
                return;
            }

            if (_networkManager.IsServerStarted)
                _networkManager.ServerManager.StopConnection(true);
        }

        private void ConfigureTugboat(string address, ushort port)
        {
            if (_tugboat == null) return;
            _tugboat.SetClientAddress(address);
            _tugboat.SetPort(port);
        }

        private void Update()
        {
            if (!_renderLegacyImGui)
                return;

            EnsureNetworkRefs();
            bool connected = _networkManager != null && (_networkManager.IsServerStarted || _networkManager.IsClientStarted);
            Keyboard kb = Keyboard.current;

            if (!connected)
            {
                IsPauseMenuOpen = false;
                _showLeaderboard = false;
                _pausePanelRect = Rect.zero;
            }
            else if (kb != null && Application.isFocused)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    if (IsTypingChat)
                        GUI.FocusControl(null);
                    else
                        IsPauseMenuOpen = !IsPauseMenuOpen;
                }

                _showLeaderboard = !IsPauseMenuOpen && !IsTypingChat && kb.tabKey.isPressed;
            }
            else
            {
                _showLeaderboard = false;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                IsPointerOverConnectionPanel = IsPauseMenuOpen;
                return;
            }

            Vector2 mp = mouse.position.ReadValue();
            Vector2 guiMousePos = new Vector2(mp.x, Screen.height - mp.y);
            IsPointerOverConnectionPanel =
                IsPauseMenuOpen
                || _pausePanelRect.Contains(guiMousePos)
                || _connectionPanelRect.Contains(guiMousePos)
                || _chatPanelRect.Contains(guiMousePos)
                || _secondaryPickerRect.Contains(guiMousePos)
                || _tacticalPickerRect.Contains(guiMousePos)
                || _ultimatePickerRect.Contains(guiMousePos);
        }

        private void OnGUI()
        {
            if (!_renderLegacyImGui)
                return;

            EnsureStyles();

            DrawConnectionPanel();
            DrawTopRightMatchFeed();
            DrawFlightHud();
            DrawTabLeaderboard();
            DrawPauseMenu();

            string focused = GUI.GetNameOfFocusedControl();
            IsTypingChat = focused == "ChatInput" || focused == "PilotInput" || focused == "IpInput" || focused == "PortInput";
        }

        private void EnsureStyles()
        {
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    normal = { textColor = Color.white }
                };
            }

            if (_boldStyle == null)
            {
                _boldStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 14,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
            }

            if (_markerLabelStyle == null)
            {
                _markerLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.LowerCenter,
                    normal = { textColor = new Color(1f, 0.55f, 0.35f, 1f) }
                };
            }

            if (_markerShadowStyle == null)
            {
                _markerShadowStyle = new GUIStyle(_markerLabelStyle)
                {
                    normal = { textColor = new Color(0f, 0f, 0f, 0.85f) }
                };
            }

            if (_distLabelStyle == null)
            {
                _distLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    alignment = TextAnchor.UpperCenter,
                    normal = { textColor = new Color(0.72f, 0.74f, 0.78f, 0.9f) }
                };
            }

            if (_distShadowStyle == null)
            {
                _distShadowStyle = new GUIStyle(_distLabelStyle)
                {
                    normal = { textColor = new Color(0f, 0f, 0f, 0.75f) }
                };
            }

            if (_slotTitleStyle == null)
            {
                _slotTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white }
                };
            }

            if (_slotSubStyle == null)
            {
                _slotSubStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(0.85f, 0.92f, 1f, 0.95f) }
                };
            }

            if (_feedStyle == null)
            {
                _feedStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    wordWrap = true,
                    normal = { textColor = Color.white }
                };
            }

            if (_respawnTitleStyle == null)
            {
                _respawnTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 22,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1f, 0.35f, 0.25f, 1f) }
                };
            }
        }

        private void DrawConnectionPanel()
        {
            EnsureNetworkRefs();
            bool serverUp = _networkManager != null && _networkManager.IsServerStarted;
            bool clientUp = _networkManager != null && _networkManager.IsClientStarted;

            RefreshLoadoutChoices();
            int preJoinSecRows = !serverUp && !clientUp && _secondaryChoices.Count > 1 ? Mathf.CeilToInt(_secondaryChoices.Count / 4f) : 0;
            int preJoinTacRows = !serverUp && !clientUp && _tacticalChoices.Count > 1 ? Mathf.CeilToInt(_tacticalChoices.Count / 4f) : 0;
            int preJoinUltRows = !serverUp && !clientUp && _ultimateChoices.Count > 1 ? Mathf.CeilToInt(_ultimateChoices.Count / 4f) : 0;
            int totalPreJoinRows = preJoinSecRows + preJoinTacRows + preJoinUltRows;
            float panelHeight = (!serverUp && !clientUp)
                ? (totalPreJoinRows > 0 ? 190f + totalPreJoinRows * 26f : 185f)
                : 165f + Mathf.Min(NetworkAircraft.ActiveAircraft.Count, 6) * 18f;
            _connectionPanelRect = new Rect(14, 14, 325, panelHeight);
            GUILayout.BeginArea(_connectionPanelRect, GUI.skin.box);
            GUILayout.Label("AirCroft - FishNet / Tugboat", _boldStyle);

            string status = serverUp && clientUp ? "Host (Server + Client)"
                : clientUp ? "Client Connected"
                : serverUp ? "Server Only"
                : "Offline";
            GUILayout.Label($"Status: {status}", _labelStyle);

            if (!serverUp && !clientUp)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Pilot:", GUILayout.Width(42));
                GUI.SetNextControlName("PilotInput");
                string editedName = GUILayout.TextField(_playerName, 18, GUILayout.Width(255));
                if (editedName != _playerName)
                    SetLocalPlayerName(editedName);
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label("IP:", GUILayout.Width(42));
                GUI.SetNextControlName("IpInput");
                _address = GUILayout.TextField(_address, GUILayout.Width(148));
                GUI.SetNextControlName("PortInput");
                if (ushort.TryParse(GUILayout.TextField(_port.ToString(), GUILayout.Width(72)), out ushort parsedPort))
                    _port = parsedPort;
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Host (Play)", GUILayout.Height(28)))
                    StartHost();
                if (GUILayout.Button("Join IP", GUILayout.Height(28)))
                    StartClient();
                GUILayout.EndHorizontal();

                DrawPreJoinSlotPicker("RMB:", _secondaryChoices, new Color(1f, 0.72f, 0.2f), SelectedSecondaryAbilityId, id => SelectedSecondaryAbilityId = id);
                DrawPreJoinSlotPicker("SPC:", _tacticalChoices, new Color(0.35f, 0.88f, 1f), SelectedTacticalAbilityId, id => SelectedTacticalAbilityId = id);
                DrawPreJoinSlotPicker("ULT:", _ultimateChoices, new Color(0.75f, 0.42f, 1f), SelectedUltimateAbilityId, id => SelectedUltimateAbilityId = id);
            }
            else
            {
                string ownName = NetworkAircraft.LocalPlayer != null ? NetworkAircraft.LocalPlayer.PlayerName : LocalPlayerName;
                GUILayout.Label($"Callsign: {ownName}", _labelStyle);

                GUILayout.Label($"Pilots ({NetworkAircraft.ActiveAircraft.Count}):", _labelStyle);
                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count && i < 6; i++)
                {
                    NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                    if (ac == null) continue;
                    NetworkAircraftHealth hp = ac.GetComponent<NetworkAircraftHealth>();
                    string tag = ac.IsOwner ? " (You)" : string.Empty;
                    string kd = hp != null ? $" [{hp.Kills}/{hp.Deaths}]" : string.Empty;
                    GUILayout.Label($"  • {ac.PlayerName}{tag}{kd}", _labelStyle);
                }

                if (GUILayout.Button("Disconnect", GUILayout.Height(26)))
                    StopConnections();
            }

            GUILayout.Label("Aim: Mouse | W/S: Throttle | A/D: Roll | MMB: Lock | Scroll: Zoom | TAB: Board | ESC: Pause", _labelStyle);
            GUILayout.EndArea();
        }

        private void DrawTopRightMatchFeed()
        {
            bool connected = _networkManager != null && (_networkManager.IsServerStarted || _networkManager.IsClientStarted);
            if (!connected)
            {
                _chatPanelRect = Rect.zero;
                return;
            }

            if (_matchFeed == null)
                _matchFeed = FindFirstObjectByType<NetworkMatchFeed>();

            float panelW = 340f;
            float panelH = 240f;
            _chatPanelRect = new Rect(Screen.width - panelW - 14f, 14f, panelW, panelH);
            GUILayout.BeginArea(_chatPanelRect, GUI.skin.box);
            GUILayout.Label("SERVER FEED & CHAT", _boldStyle);

            _chatScroll = GUILayout.BeginScrollView(_chatScroll, GUILayout.Height(168f));
            if (_matchFeed != null)
            {
                for (int i = 0; i < _matchFeed.Entries.Count; i++)
                {
                    NetworkMatchFeed.FeedEntry entry = _matchFeed.Entries[i];
                    _feedStyle.normal.textColor = entry.Category switch
                    {
                        NetworkMatchFeed.FeedCategory.Kill => new Color(1f, 0.52f, 0.28f, 1f),
                        NetworkMatchFeed.FeedCategory.System => new Color(0.45f, 0.88f, 1f, 1f),
                        _ => Color.white
                    };
                    GUILayout.Label(entry.Text, _feedStyle);
                }
            }
            GUILayout.EndScrollView();

            Event e = Event.current;
            bool submitPressed = e.type == EventType.KeyDown
                && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                && GUI.GetNameOfFocusedControl() == "ChatInput";

            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("ChatInput");
            _chatDraft = GUILayout.TextField(_chatDraft, 100, GUILayout.Width(258f));
            bool sendClicked = GUILayout.Button("Send", GUILayout.Width(58f));
            GUILayout.EndHorizontal();

            if ((submitPressed || sendClicked) && _matchFeed != null)
            {
                if (!string.IsNullOrWhiteSpace(_chatDraft))
                {
                    _matchFeed.SendChatMessageServerRpc(_chatDraft);
                    _chatDraft = string.Empty;
                    _chatScroll.y = float.MaxValue;
                }
                GUI.FocusControl(null);
                if (submitPressed)
                    e.Use();
            }

            GUILayout.EndArea();
        }

        private void DrawFlightHud()
        {
            NetworkAircraft local = NetworkAircraft.LocalPlayer;
            if (local == null || local.Stats == null)
            {
                _secondaryPickerRect = Rect.zero;
                _tacticalPickerRect = Rect.zero;
                _ultimatePickerRect = Rect.zero;
                return;
            }

            CacheLocalComponents(local);
            AircraftFlightState state = local.CurrentState;
            Camera cam = Camera.main;

            // 0. Remote player markers + health bars + War Thunder lead indicator.
            Vector2? noseScreenGuiPos = null;
            if (cam != null)
            {
                Vector3 noseWorld = local.VisualTarget.position + local.VisualTarget.forward * local.Stats.AimProjectionDistance;
                Vector3 nosePt = cam.WorldToScreenPoint(noseWorld);
                if (nosePt.z > 0f)
                    noseScreenGuiPos = new Vector2(nosePt.x, Screen.height - nosePt.y);

                DrawRemoteAircraftMarkers(local, cam, noseScreenGuiPos);
            }

            // If destroyed, show respawn overlay and skip active flight reticles.
            if (_cachedHealth != null && !_cachedHealth.IsAlive)
            {
                DrawRespawnOverlay(_cachedHealth);
                DrawAbilitySlotsHud(local);
                return;
            }

            // 1. Reticle: either 360 Railgun free-aim crosshair or normal mouse-aim deadzone + cursor.
            if (local.IsFreeAiming)
            {
                float cx = Screen.width * 0.5f;
                float cy = Screen.height * 0.5f;
                Color railCyan = new Color(0.35f, 0.96f, 1f, 0.95f);
                DrawCrosshair(cx, cy, 16f, railCyan);
                if (_circleTex != null)
                {
                    GUI.color = railCyan;
                    GUI.DrawTexture(new Rect(cx - 24f, cy - 24f, 48f, 48f), _circleTex);
                    GUI.color = Color.white;
                }
                GUI.Label(new Rect(cx - 140f, cy + 32f, 280f, 22f), "360° RAIL AIM — RELEASE RMB TO FIRE", _slotTitleStyle);
            }
            else
            {
                if (_circleTex != null && local.AimDeadzone > 0.001f)
                {
                    float minDim = Mathf.Min(Screen.width, Screen.height);
                    float dzDiameter = local.AimDeadzone * minDim * 2f;
                    float cx = Screen.width * 0.5f;
                    float cy = Screen.height * 0.5f;
                    GUI.color = local.IsInsideDeadzone
                        ? new Color(0.45f, 1f, 0.65f, 0.45f)
                        : new Color(1f, 1f, 1f, 0.25f);
                    GUI.DrawTexture(new Rect(cx - dzDiameter * 0.5f, cy - dzDiameter * 0.5f, dzDiameter, dzDiameter), _circleTex);
                    GUI.color = Color.white;
                }

                // 2. Nose bore-sight reticle + hitmarker.
                if (noseScreenGuiPos.HasValue)
                {
                    float guiX = noseScreenGuiPos.Value.x;
                    float guiY = noseScreenGuiPos.Value.y;
                    DrawCrosshair(guiX, guiY, 10f, new Color(0.3f, 1f, 0.55f, 0.9f));

                    if (Time.unscaledTime < s_hitmarkerUntil)
                        DrawHitmarker(guiX, guiY, s_hitmarkerWasKill ? new Color(1f, 0.25f, 0.2f, 1f) : new Color(1f, 0.92f, 0.35f, 1f));
                }

                // 3. Mouse aim circle (hidden while Pause Menu is open).
                if (!IsPauseMenuOpen && local.HasValidCursorAim && _circleTex != null)
                {
                    float cursorX = local.CursorScreenPos.x;
                    float cursorY = Screen.height - local.CursorScreenPos.y;
                    float size = 34f;
                    GUI.color = new Color(1f, 0.92f, 0.35f, 0.9f);
                    GUI.DrawTexture(new Rect(cursorX - size * 0.5f, cursorY - size * 0.5f, size, size), _circleTex);
                    GUI.color = Color.white;
                }
            }

            // 4. Bottom-left Telemetry + Health + Lock readout.
            Rect hudRect = new Rect(14, Screen.height - 166, 276, 152);
            GUI.Box(hudRect, string.Empty);

            float hpCur = _cachedHealth != null ? _cachedHealth.CurrentHealth : 100f;
            float hpMax = _cachedHealth != null ? _cachedHealth.MaxHealth : 100f;
            float hpFrac = hpMax > 0f ? Mathf.Clamp01(hpCur / hpMax) : 1f;
            string protTag = (_cachedHealth != null && _cachedHealth.IsSpawnProtected) ? " [SHIELD]" : string.Empty;

            GUI.Label(new Rect(24, Screen.height - 160, 256, 22), $"PILOT: {local.PlayerName}{protTag}", _labelStyle);
            bool radarHacked = NetworkHackingDrone.IsAircraftHacked(local, out _);
            string lockLabel = radarHacked
                ? "LOCK: RADAR JAMMED"
                : (_cachedTargetLock != null && _cachedTargetLock.HasLock)
                    ? $"LOCK: {_cachedTargetLock.LockedDisplayName}"
                    : "LOCK: None (MMB)";
            GUI.Label(new Rect(24, Screen.height - 140, 256, 20), lockLabel, _labelStyle);
            GUI.Label(new Rect(24, Screen.height - 120, 256, 20), $"HP: {Mathf.CeilToInt(hpCur)} / {Mathf.RoundToInt(hpMax)}", _boldStyle);
            DrawBar(new Rect(24, Screen.height - 98, 248, 10), hpFrac, Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(0.25f, 0.92f, 0.45f), hpFrac));

            int throttlePct = Mathf.RoundToInt(state.Throttle * 100f);
            int speedKmh = Mathf.RoundToInt(state.Speed * 3.6f);
            int altMeters = Mathf.RoundToInt(state.Position.y);

            GUI.Label(new Rect(24, Screen.height - 82, 256, 20), $"THROTTLE: {throttlePct}%", _boldStyle);
            DrawBar(new Rect(24, Screen.height - 60, 248, 10), state.Throttle, Color.Lerp(new Color(0.25f, 0.8f, 1f), new Color(1f, 0.45f, 0.15f), state.Throttle));
            float zoomRatio = cam != null && local.Stats != null && cam.fieldOfView < local.Stats.BaseFov - 2f
                ? local.Stats.BaseFov / Mathf.Max(10f, cam.fieldOfView)
                : 1f;
            string zoomTag = zoomRatio > 1.08f ? $"  [ZOOM {zoomRatio:F1}x]" : string.Empty;
            GUI.Label(new Rect(24, Screen.height - 42, 256, 22), $"SPD: {speedKmh} km/h  ALT: {altMeters} m{zoomTag}", _labelStyle);

            // 5. Threat / EMP warnings (top-center), active Time Anchor marker & Manual Missile guidance circle.
            DrawCombatWarnings(local);
            DrawTemporalAnchorMarker(local, cam);
            DrawManualMissileGuidance(local, cam, noseScreenGuiPos);

            // 6. 4-Slot Ability HUD bar (bottom-center).
            DrawAbilitySlotsHud(local);
        }

        private void DrawManualMissileGuidance(NetworkAircraft local, Camera cam, Vector2? noseGuiPos)
        {
            if (_cachedLoadout == null || cam == null)
                return;

            NetworkRocketProjectile activeMissile = null;
            float bestFuel = -1f;
            int localOwnerId = local.OwnerId;

            for (int i = 0; i < NetworkRocketProjectile.ActiveProjectiles.Count; i++)
            {
                NetworkRocketProjectile p = NetworkRocketProjectile.ActiveProjectiles[i];
                if (p == null || p.IsDetonated || !p.IsManualGuided || p.AttackerClientId != localOwnerId || !p.HasFuelRemaining)
                    continue;

                float fuel = p.FuelRemainingSeconds;
                if (fuel > bestFuel)
                {
                    bestFuel = fuel;
                    activeMissile = p;
                }
            }

            if (activeMissile == null)
            {
                if (_lastGuidedTargetSent != null)
                {
                    _lastGuidedTargetSent = null;
                    _cachedLoadout.SetManualGuidedTargetServerRpc(null);
                }
                return;
            }

            Vector2 circleCenter = local.IsFreeAiming
                ? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)
                : (noseGuiPos ?? new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            float minDim = Mathf.Min(Screen.width, Screen.height);
            float radiusPx = Mathf.Clamp(activeMissile.HudCircleRatio, 0.03f, 0.45f) * minDim;
            bool radarJammed = NetworkHackingDrone.IsAircraftHacked(local, out _);

            bool anyMissileForward = false;
            for (int i = 0; i < NetworkRocketProjectile.ActiveProjectiles.Count; i++)
            {
                NetworkRocketProjectile p = NetworkRocketProjectile.ActiveProjectiles[i];
                if (p == null || p.IsDetonated || !p.IsManualGuided || p.AttackerClientId != localOwnerId || !p.HasFuelRemaining)
                    continue;

                Vector3 mPt = cam.WorldToScreenPoint(p.transform.position);
                if (mPt.z > 0f)
                {
                    anyMissileForward = true;
                    Vector2 mGui = new Vector2(mPt.x, Screen.height - mPt.y);
                    bool inCircle = Vector2.Distance(mGui, circleCenter) <= radiusPx;

                    if (_diamondTex != null)
                    {
                        GUI.color = inCircle ? new Color(0.35f, 1f, 0.5f, 0.95f) : new Color(1f, 0.7f, 0.25f, 0.95f);
                        GUI.DrawTexture(new Rect(mGui.x - 8f, mGui.y - 8f, 16f, 16f), _diamondTex);
                        GUI.color = Color.white;
                    }
                    DrawShadowedLabel(new Rect(mGui.x - 30f, mGui.y - 24f, 60f, 16f), "MSL", _distLabelStyle, _distShadowStyle);
                }
            }

            NetworkObject bestTargetNob = null;
            Transform bestTargetTransform = null;
            string bestTargetName = string.Empty;
            float bestTargetPx = float.MaxValue;
            NetworkObject lockedCandidateNob = (!radarJammed && _cachedTargetLock != null && _cachedTargetLock.HasLock)
                ? _cachedTargetLock.LockedTargetObject
                : null;

            for (int i = 0; !radarJammed && i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft remote = NetworkAircraft.ActiveAircraft[i];
                if (remote == null || remote == local || remote.NetworkObject == null || remote.IsStealthed)
                    continue;

                NetworkAircraftHealth hp = remote.GetComponent<NetworkAircraftHealth>();
                if (hp != null && !hp.IsAlive)
                    continue;

                Vector3 tPt = cam.WorldToScreenPoint(remote.VisualTarget.position);
                if (tPt.z <= 0f)
                    continue;

                Vector2 tGui = new Vector2(tPt.x, Screen.height - tPt.y);
                float dPx = Vector2.Distance(tGui, circleCenter);
                if (dPx > radiusPx)
                    continue;

                if (remote.NetworkObject == lockedCandidateNob)
                {
                    bestTargetNob = remote.NetworkObject;
                    bestTargetTransform = remote.VisualTarget;
                    bestTargetName = remote.PlayerName;
                    bestTargetPx = -1f;
                    break;
                }

                if (dPx < bestTargetPx)
                {
                    bestTargetPx = dPx;
                    bestTargetNob = remote.NetworkObject;
                    bestTargetTransform = remote.VisualTarget;
                    bestTargetName = remote.PlayerName;
                }
            }

            for (int i = 0; !radarJammed && bestTargetPx >= 0f && i < NetworkHoloClone.ActiveClones.Count; i++)
            {
                NetworkHoloClone clone = NetworkHoloClone.ActiveClones[i];
                if (clone == null || !clone.IsAlive || clone.OwnerClientId == localOwnerId || clone.NetworkObject == null)
                    continue;

                Vector3 tPt = cam.WorldToScreenPoint(clone.transform.position);
                if (tPt.z <= 0f)
                    continue;

                Vector2 tGui = new Vector2(tPt.x, Screen.height - tPt.y);
                float dPx = Vector2.Distance(tGui, circleCenter);
                if (dPx > radiusPx)
                    continue;

                if (clone.NetworkObject == lockedCandidateNob)
                {
                    bestTargetNob = clone.NetworkObject;
                    bestTargetTransform = clone.transform;
                    bestTargetName = clone.DecoyName;
                    break;
                }

                if (dPx < bestTargetPx)
                {
                    bestTargetPx = dPx;
                    bestTargetNob = clone.NetworkObject;
                    bestTargetTransform = clone.transform;
                    bestTargetName = clone.DecoyName;
                }
            }

            NetworkObject desiredTargetNob = anyMissileForward ? bestTargetNob : null;
            if (Event.current.type == EventType.Repaint && desiredTargetNob != _lastGuidedTargetSent)
            {
                _lastGuidedTargetSent = desiredTargetNob;
                _cachedLoadout.SetManualGuidedTargetServerRpc(desiredTargetNob);
            }

            bool isGuiding = desiredTargetNob != null;
            Color ringColor = radarJammed
                ? new Color(0.88f, 0.28f, 1f, 0.85f)
                : (isGuiding ? new Color(0.35f, 1f, 0.5f, 0.9f) : new Color(1f, 0.78f, 0.25f, 0.78f));

            if (_circleTex != null)
            {
                GUI.color = ringColor;
                GUI.DrawTexture(new Rect(circleCenter.x - radiusPx, circleCenter.y - radiusPx, radiusPx * 2f, radiusPx * 2f), _circleTex);
                GUI.color = Color.white;
            }

            if (isGuiding && bestTargetTransform != null)
            {
                Vector3 lockPt = cam.WorldToScreenPoint(bestTargetTransform.position);
                if (lockPt.z > 0f)
                    DrawLockBrackets(new Vector2(lockPt.x, Screen.height - lockPt.y), 38f, new Color(0.35f, 1f, 0.5f, 0.95f));
            }

            string guideText = radarJammed
                ? $"RADAR JAMMED — GUIDANCE OFFLINE  ({bestFuel:F1}s)"
                : (isGuiding
                    ? $"GUIDING: {bestTargetName}  |  FUEL {bestFuel:F1}s"
                    : $"COASTING — AIM TARGET IN CIRCLE  ({bestFuel:F1}s)");
            _markerLabelStyle.fontSize = 12;
            _markerShadowStyle.fontSize = 12;
            _markerLabelStyle.normal.textColor = ringColor;
            _markerShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.9f);
            DrawShadowedLabel(
                new Rect(circleCenter.x - 190f, circleCenter.y + radiusPx + 6f, 380f, 20f),
                guideText,
                _markerLabelStyle,
                _markerShadowStyle);
        }

        private void DrawCombatWarnings(NetworkAircraft local)
        {
            float y = 78f;
            if (NetworkRocketProjectile.IsThreateningAircraft(local, out float threatDist))
            {
                bool flash = Mathf.Sin(Time.unscaledTime * 16f) >= 0f;
                GUI.color = flash ? new Color(1f, 0.22f, 0.18f, 0.95f) : new Color(1f, 0.65f, 0.15f, 0.9f);
                Rect warnBox = new Rect((Screen.width - 280f) * 0.5f, y, 280f, 30f);
                GUI.Box(warnBox, $"! MISSILE INCOMING ({threatDist:F0} m) !");
                GUI.color = Color.white;
                y += 34f;
            }

            if (local.HasFlightModifier("emp_shock"))
            {
                GUI.color = new Color(0.25f, 0.92f, 1f, 0.95f);
                Rect empBox = new Rect((Screen.width - 240f) * 0.5f, y, 240f, 28f);
                GUI.Box(empBox, "EMP STASIS — CONTROLS LOCKED");
                GUI.color = Color.white;
                y += 32f;
            }

            if (NetworkHackingDrone.IsAircraftHacked(local, out NetworkHackingDrone drone))
            {
                float dDist = drone != null ? Vector3.Distance(local.VisualTarget.position, drone.transform.position) : 0f;
                float remSec = drone != null ? drone.HackRemainingSeconds : 0f;
                string shockTag = remSec > 0.05f ? $" | SHOCK {remSec:F1}s" : string.Empty;
                bool flash = Mathf.Sin(Time.unscaledTime * 12f) >= 0f;
                GUI.color = flash ? new Color(0.92f, 0.28f, 1f, 0.95f) : new Color(0.65f, 0.25f, 1f, 0.9f);
                Rect hackBox = new Rect((Screen.width - 360f) * 0.5f, y, 360f, 28f);
                GUI.Box(hackBox, $"! RADAR JAMMED — SHOOT DRONE ({dDist:F0} m{shockTag}) !");
                GUI.color = Color.white;
                y += 32f;
            }

            if (Time.unscaledTime < s_combatBannerUntil && !string.IsNullOrEmpty(s_combatBannerText))
            {
                GUI.color = s_combatBannerColor;
                Rect bannerBox = new Rect((Screen.width - 360f) * 0.5f, y, 360f, 28f);
                GUI.Box(bannerBox, s_combatBannerText);
                GUI.color = Color.white;
                y += 32f;
            }

            if (local.IsStealthed)
            {
                GUI.color = new Color(0.55f, 0.85f, 1f, 0.95f);
                Rect stealthBox = new Rect((Screen.width - 360f) * 0.5f, y, 360f, 28f);
                GUI.Box(stealthBox, $"INVISIBLE ({local.StealthRemainingSeconds:F1}s) — FIRING BREAKS CLOAK");
                GUI.color = Color.white;
                y += 32f;
            }

            if (local.IsKamikazeActive)
            {
                bool flash = Mathf.Sin(Time.unscaledTime * 14f) >= 0f;
                GUI.color = flash ? new Color(1f, 0.42f, 0.12f, 0.96f) : new Color(1f, 0.78f, 0.2f, 0.92f);
                Rect kamiBox = new Rect((Screen.width - 410f) * 0.5f, y, 410f, 28f);
                GUI.Box(kamiBox, $"! KAMIKAZE — RAM ENEMY OR [E] TO DETONATE ({local.KamikazeRemainingSeconds:F1}s) !");
                GUI.color = Color.white;
            }
        }

        private void DrawTemporalAnchorMarker(NetworkAircraft local, Camera cam)
        {
            if (_cachedLoadout == null || cam == null || !_cachedLoadout.HasActiveTemporalAnchor)
                return;

            Vector3 anchorPos = _cachedLoadout.TemporalAnchorPosition;
            float dist = Vector3.Distance(local.VisualTarget.position, anchorPos);
            float rem = _cachedLoadout.TemporalAnchorRemainingSeconds;
            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            ProjectMarkerToScreen(cam, anchorPos, 44f, screenCenter, out Vector2 markerPos, out bool isOnScreen, out Vector2 rawGuiPos);

            Color anchorColor = new Color(0.35f, 0.94f, 1f, 0.95f);
            if (isOnScreen)
            {
                if (_diamondTex != null)
                {
                    GUI.color = anchorColor;
                    GUI.DrawTexture(new Rect(markerPos.x - 10f, markerPos.y - 10f, 20f, 20f), _diamondTex);
                    GUI.color = Color.white;
                }
                DrawLockBrackets(markerPos, 28f, new Color(1f, 0.78f, 0.28f, 0.9f));
            }
            else
            {
                DrawEdgeArrow(markerPos, rawGuiPos, screenCenter, 16f, anchorColor);
            }

            _markerLabelStyle.fontSize = 11;
            _markerShadowStyle.fontSize = 11;
            _markerLabelStyle.normal.textColor = anchorColor;
            _markerShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.9f);
            string label = $"ANCHOR {Mathf.RoundToInt(dist)}m ({rem:F1}s)";
            DrawShadowedLabel(new Rect(Mathf.Clamp(markerPos.x, 85f, Screen.width - 85f) - 80f, markerPos.y - 28f, 160f, 18f), label, _markerLabelStyle, _markerShadowStyle);
        }

        private void RefreshLoadoutChoices()
        {
            AbilityRegistrySO reg = _abilityRegistry != null ? _abilityRegistry : (_cachedLoadout != null ? _cachedLoadout.Registry : null);
            if (reg == null)
            {
                _basicChoices.Clear();
                _secondaryChoices.Clear();
                _tacticalChoices.Clear();
                _ultimateChoices.Clear();
                return;
            }

            reg.FillAbilitiesForSlot(AbilitySlotType.BasicFire, _basicChoices);

            reg.FillAbilitiesForSlot(AbilitySlotType.SecondaryFire, _secondaryChoices);
            if (string.IsNullOrEmpty(SelectedSecondaryAbilityId) && _secondaryChoices.Count > 0)
                SelectedSecondaryAbilityId = _secondaryChoices[0].AbilityId;

            reg.FillAbilitiesForSlot(AbilitySlotType.Tactical, _tacticalChoices);
            if (string.IsNullOrEmpty(SelectedTacticalAbilityId) && _tacticalChoices.Count > 0)
                SelectedTacticalAbilityId = _tacticalChoices[0].AbilityId;

            reg.FillAbilitiesForSlot(AbilitySlotType.Ultimate, _ultimateChoices);
            if (string.IsNullOrEmpty(SelectedUltimateAbilityId) && _ultimateChoices.Count > 0)
                SelectedUltimateAbilityId = _ultimateChoices[0].AbilityId;
        }

        private void DrawPreJoinSlotPicker(
            string prefix,
            System.Collections.Generic.List<AbilityDefinitionSO> choices,
            Color activeTint,
            string selectedId,
            System.Action<string> setSelected)
        {
            if (choices.Count <= 1)
                return;

            for (int rowStart = 0; rowStart < choices.Count; rowStart += 4)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(rowStart == 0 ? prefix : string.Empty, GUILayout.Width(36));
                int rowEnd = Mathf.Min(choices.Count, rowStart + 4);
                for (int i = rowStart; i < rowEnd; i++)
                {
                    AbilityDefinitionSO opt = choices[i];
                    bool active = selectedId == opt.AbilityId || (string.IsNullOrEmpty(selectedId) && i == 0);
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = active ? activeTint : Color.white;
                    if (GUILayout.Button(ShortAbilityLabel(opt.DisplayName), GUILayout.Height(22)))
                        setSelected(opt.AbilityId);
                    GUI.backgroundColor = prevBg;
                }
                GUILayout.EndHorizontal();
            }
        }

        private Rect DrawInFlightSlotStrip(
            string prefix,
            System.Collections.Generic.List<AbilityDefinitionSO> choices,
            AbilitySlotType slot,
            float yPos,
            Color activeTint,
            System.Action<string> onSelect)
        {
            if (choices.Count <= 1)
                return Rect.zero;

            float stripW = Mathf.Max(260f, choices.Count * 74f + 56f);
            Rect rect = new Rect((Screen.width - stripW) * 0.5f, yPos, stripW, 24f);
            AbilityDefinitionSO currentDef = _cachedLoadout.GetSlotDefinition((int)slot);

            GUILayout.BeginArea(rect);
            GUILayout.BeginHorizontal();
            GUILayout.Label(prefix, _slotSubStyle, GUILayout.Width(42));
            for (int c = 0; c < choices.Count; c++)
            {
                AbilityDefinitionSO opt = choices[c];
                bool active = currentDef != null && currentDef.AbilityId == opt.AbilityId;
                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = active ? activeTint : Color.white;
                if (GUILayout.Button(ShortAbilityLabel(opt.DisplayName), GUILayout.Height(21)))
                {
                    onSelect?.Invoke(opt.AbilityId);
                    _cachedLoadout.RequestSwapSlotAbilityServerRpc((byte)slot, opt.AbilityId);
                }
                GUI.backgroundColor = prevBg;
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            return rect;
        }

        private static string ShortAbilityLabel(string displayName)
        {
            if (string.IsNullOrEmpty(displayName)) return "None";
            if (displayName.Contains("Salvo")) return "Salvo";
            if (displayName.Contains("Homing")) return "Homing";
            if (displayName.Contains("Shock")) return "Shock";
            if (displayName.Contains("Rail")) return "Rail";
            if (displayName.Contains("Drone")) return "Drone";
            if (displayName.Contains("Manual")) return "Manual";
            if (displayName.Contains("Afterburn")) return "Afterburn";
            if (displayName.Contains("Cobra")) return "Cobra";
            if (displayName.Contains("Blink")) return "Blink";
            if (displayName.Contains("Temporal") || displayName.Contains("Rewind")) return "Rewind";
            if (displayName.Contains("Clone")) return "Clone";
            if (displayName.Contains("Switch")) return "Switch";
            if (displayName.Contains("Overdrive")) return "Overdrive";
            if (displayName.Contains("Swarm")) return "Swarm";
            if (displayName.Contains("Nova")) return "EMP Nova";
            if (displayName.Contains("Invis")) return "Cloak";
            if (displayName.Contains("Kamikaze")) return "Kamikaze";
            if (displayName.Contains("Squadron") || displayName.Contains("Phantom")) return "Squadron";
            return displayName.Length > 8 ? displayName.Substring(0, 8) : displayName;
        }

        private void CacheLocalComponents(NetworkAircraft local)
        {
            if (_cachedOwner != local)
            {
                _cachedOwner = local;
                _cachedLoadout = local != null ? local.GetComponent<NetworkAbilityLoadout>() : null;
                _cachedHealth = local != null ? local.GetComponent<NetworkAircraftHealth>() : null;
                _cachedTargetLock = local != null ? local.GetComponent<NetworkTargetLock>() : null;
            }
        }

        private void DrawRespawnOverlay(NetworkAircraftHealth health)
        {
            float boxW = 420f;
            float boxH = 86f;
            Rect box = new Rect((Screen.width - boxW) * 0.5f, Screen.height * 0.36f, boxW, boxH);
            GUI.Box(box, string.Empty);

            string killer = string.IsNullOrEmpty(health.LastAttackerName) ? "Enemy Fire" : health.LastAttackerName;
            GUI.Label(new Rect(box.x, box.y + 12f, box.width, 32f), $"SHOT DOWN BY {killer}", _respawnTitleStyle);
            GUI.Label(new Rect(box.x, box.y + 48f, box.width, 24f), $"Respawning in {health.RespawnRemainingSeconds:F1}s...", _slotTitleStyle);
        }

        private void DrawAbilitySlotsHud(NetworkAircraft local)
        {
            if (_cachedLoadout == null)
            {
                _secondaryPickerRect = Rect.zero;
                _tacticalPickerRect = Rect.zero;
                _ultimatePickerRect = Rect.zero;
                return;
            }

            string[] keyLabels = { "LMB", "RMB", "SPACE", "E" };
            string[] slotLabels = { "BASIC", "SECONDARY", "TACTICAL", "ULTIMATE" };

            float cardW = 128f;
            float cardH = 86f;
            float gap = 10f;
            float totalW = NetworkAbilityLoadout.SlotCount * cardW + (NetworkAbilityLoadout.SlotCount - 1) * gap;
            float startX = (Screen.width - totalW) * 0.5f;
            float startY = Screen.height - cardH - 14f;

            bool localRadarJammed = NetworkHackingDrone.IsAircraftHacked(local, out _);
            Transform lockedTransform = !localRadarJammed && _cachedTargetLock != null && _cachedTargetLock.HasLock
                ? _cachedTargetLock.LockedVisualTransform
                : null;
            bool hasLockedTarget = lockedTransform != null;
            float lockedTargetDist = hasLockedTarget
                ? Vector3.Distance(local.VisualTarget.position, lockedTransform.position)
                : float.MaxValue;

            // Quick Secondary (RMB), Tactical (SPACE) & Ultimate (E) switcher strips right above the 4-slot bar.
            RefreshLoadoutChoices();
            float nextStripY = startY - 28f;
            _secondaryPickerRect = DrawInFlightSlotStrip(
                "RMB:",
                _secondaryChoices,
                AbilitySlotType.SecondaryFire,
                nextStripY,
                new Color(1f, 0.72f, 0.2f),
                id => SelectedSecondaryAbilityId = id);
            if (_secondaryPickerRect != Rect.zero)
                nextStripY -= 26f;

            _tacticalPickerRect = DrawInFlightSlotStrip(
                "SPC:",
                _tacticalChoices,
                AbilitySlotType.Tactical,
                nextStripY,
                new Color(0.35f, 0.88f, 1f),
                id => SelectedTacticalAbilityId = id);
            if (_tacticalPickerRect != Rect.zero)
                nextStripY -= 26f;

            _ultimatePickerRect = DrawInFlightSlotStrip(
                "ULT:",
                _ultimateChoices,
                AbilitySlotType.Ultimate,
                nextStripY,
                new Color(0.75f, 0.42f, 1f),
                id => SelectedUltimateAbilityId = id);

            for (int i = 0; i < NetworkAbilityLoadout.SlotCount; i++)
            {
                Rect box = new Rect(startX + i * (cardW + gap), startY, cardW, cardH);
                GUI.Box(box, string.Empty);

                AbilityDefinitionSO def = _cachedLoadout.GetSlotDefinition(i);
                AbilitySlotNetState netState = _cachedLoadout.GetSlotNetState(i);
                AbilityRuntimeBase runtime = _cachedLoadout.GetSlotRuntime(i);

                GUI.Label(new Rect(box.x + 4, box.y + 3, box.width - 8, 18), $"[{keyLabels[i]}] {slotLabels[i]}", _slotSubStyle);
                string abilityTitle = def != null ? def.DisplayName : "Empty";
                GUI.Label(new Rect(box.x + 4, box.y + 21, box.width - 8, 20), abilityTitle, _slotTitleStyle);

                if (def != null && runtime != null)
                {
                    float cd = _cachedLoadout.GetCooldownRemainingSeconds(i);
                    AbilityRuntimeParams p = runtime.EffectiveParams;
                    string statusText;
                    float barFill = 1f;
                    Color barColor = new Color(0.28f, 0.85f, 0.45f, 0.9f);

                    switch (def.ResourceMode)
                    {
                        case AbilityResourceMode.Heat:
                            barFill = Mathf.Clamp01(netState.ResourceValue);
                            if (netState.IsOverheated)
                            {
                                statusText = $"OVERHEAT {cd:F1}s";
                                barColor = new Color(1f, 0.25f, 0.2f, 0.95f);
                            }
                            else
                            {
                                statusText = $"HEAT {Mathf.RoundToInt(barFill * 100f)}%";
                                barColor = Color.Lerp(new Color(0.3f, 0.8f, 1f), new Color(1f, 0.45f, 0.15f), barFill);
                            }
                            break;

                        case AbilityResourceMode.Charges:
                            float regen = _cachedLoadout.GetChargeRegenRemainingSeconds(i);
                            if (netState.Charges < p.MaxCharges && regen > 0.05f)
                                statusText = $"AMMO {netState.Charges}/{p.MaxCharges} (+{regen:F1}s)";
                            else if (cd > 0.05f)
                                statusText = $"AMMO {netState.Charges}/{p.MaxCharges} ({cd:F1}s)";
                            else
                                statusText = $"AMMO {netState.Charges}/{p.MaxCharges}";
                            barFill = p.MaxCharges > 0 ? netState.Charges / (float)p.MaxCharges : 0f;
                            barColor = netState.Charges > 0 ? new Color(1f, 0.72f, 0.2f, 0.95f) : new Color(0.5f, 0.5f, 0.5f, 0.8f);
                            break;

                        case AbilityResourceMode.UltimateCharge:
                            float ultPct = p.UltCost > 0f ? Mathf.Clamp01(netState.ResourceValue / p.UltCost) : 1f;
                            barFill = ultPct;
                            if (ultPct >= 0.999f && cd <= 0.05f)
                            {
                                statusText = "ULT READY!";
                                barColor = new Color(0.75f, 0.42f, 1f, 0.98f);
                            }
                            else
                            {
                                statusText = $"CHARGE {Mathf.RoundToInt(ultPct * 100f)}%";
                                barColor = new Color(0.42f, 0.55f, 0.95f, 0.9f);
                            }
                            break;

                        default:
                            if (cd > 0.05f)
                            {
                                statusText = $"CD {cd:F1}s";
                                barFill = p.CooldownSeconds > 0f ? 1f - Mathf.Clamp01(cd / p.CooldownSeconds) : 0f;
                                barColor = new Color(0.45f, 0.65f, 0.85f, 0.85f);
                            }
                            else
                            {
                                statusText = "READY";
                                barFill = 1f;
                            }
                            break;
                    }

                    if (def is TemporalAnchorAbilitySO && _cachedLoadout.HasActiveTemporalAnchor)
                    {
                        statusText = $"REWIND ({_cachedLoadout.TemporalAnchorRemainingSeconds:F1}s)";
                        barFill = 1f;
                        barColor = new Color(1f, 0.78f, 0.28f, 0.95f);
                    }

                    if (def is InvisibilityAbilitySO && _cachedLoadout.IsStealthed)
                    {
                        statusText = $"CLOAKED ({_cachedLoadout.StealthRemainingSeconds:F1}s)";
                        barFill = 1f;
                        barColor = new Color(0.55f, 0.85f, 1f, 0.95f);
                    }

                    if (_cachedLoadout.IsKamikazeActive)
                    {
                        if (i == (int)AbilitySlotType.Ultimate)
                        {
                            statusText = $"DETONATE ({_cachedLoadout.KamikazeRemainingSeconds:F1}s)";
                            barFill = 1f;
                            barColor = new Color(1f, 0.42f, 0.12f, 0.98f);
                        }
                        else
                        {
                            statusText = "KAMIKAZE LOCK";
                            barFill = 1f;
                            barColor = new Color(0.55f, 0.3f, 0.18f, 0.85f);
                        }
                    }

                    if (def.RequiresRadarLock && localRadarJammed)
                    {
                        statusText = "RADAR JAMMED";
                        barFill = 1f;
                        barColor = new Color(0.88f, 0.28f, 1f, 0.92f);
                    }

                    GUI.Label(new Rect(box.x + 4, box.y + 41, box.width - 8, 18), statusText, _slotSubStyle);
                    DrawBar(new Rect(box.x + 8, box.y + 59, box.width - 16, 6), barFill, barColor);

                    string pendingId = _cachedLoadout.GetPendingRespawnAbilityId(i);
                    bool hasPendingSwap = !string.IsNullOrEmpty(pendingId) && pendingId != def.AbilityId;
                    bool showRange = hasLockedTarget && def.UsesTargetRange && p.Range > 0f && !(def.RequiresRadarLock && localRadarJammed);

                    if (hasPendingSwap)
                    {
                        AbilityDefinitionSO pendingDef = regResolvePending(pendingId);
                        string nextShort = ShortAbilityLabel(pendingDef != null ? pendingDef.DisplayName : pendingId);
                        GUI.color = new Color(0.35f, 0.94f, 1f, 1f);
                        string footer = showRange
                            ? $"NEXT: {nextShort} ({(lockedTargetDist <= p.Range ? "IN" : "OUT")})"
                            : $"NEXT LIFE: {nextShort}";
                        GUI.Label(new Rect(box.x + 4, box.y + 66, box.width - 8, 18), footer, _slotSubStyle);
                        GUI.color = Color.white;
                    }
                    else if (showRange)
                    {
                        bool inRange = lockedTargetDist <= p.Range;
                        GUI.color = inRange
                            ? new Color(0.35f, 1f, 0.45f, 1f)
                            : new Color(0.65f, 0.68f, 0.72f, 0.85f);
                        string rangeText = inRange ? "● IN RANGE" : $"OUT ({Mathf.RoundToInt(p.Range)}m)";
                        GUI.Label(new Rect(box.x + 4, box.y + 66, box.width - 8, 18), rangeText, _slotSubStyle);
                        GUI.color = Color.white;
                    }
                }
            }
        }

        private AbilityDefinitionSO regResolvePending(string abilityId)
        {
            AbilityRegistrySO reg = _abilityRegistry != null ? _abilityRegistry : (_cachedLoadout != null ? _cachedLoadout.Registry : null);
            if (reg != null && reg.TryGetAbility(abilityId, out AbilityDefinitionSO def))
                return def;
            return null;
        }

        private void DrawTabLeaderboard()
        {
            if (!_showLeaderboard)
                return;

            bool connected = _networkManager != null && (_networkManager.IsServerStarted || _networkManager.IsClientStarted);
            if (!connected)
                return;

            _leaderboardSort.Clear();
            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                if (ac != null)
                    _leaderboardSort.Add(ac);
            }

            _leaderboardSort.Sort((a, b) =>
            {
                NetworkAircraftHealth hpA = a.GetComponent<NetworkAircraftHealth>();
                NetworkAircraftHealth hpB = b.GetComponent<NetworkAircraftHealth>();
                int killsA = hpA != null ? hpA.Kills : 0;
                int killsB = hpB != null ? hpB.Kills : 0;
                int cmp = killsB.CompareTo(killsA);
                if (cmp != 0) return cmp;

                int deathsA = hpA != null ? hpA.Deaths : 0;
                int deathsB = hpB != null ? hpB.Deaths : 0;
                cmp = deathsA.CompareTo(deathsB);
                if (cmp != 0) return cmp;

                return string.CompareOrdinal(a.PlayerName, b.PlayerName);
            });

            int rows = Mathf.Max(1, _leaderboardSort.Count);
            float w = 540f;
            float h = 86f + rows * 26f;
            Rect boardRect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.42f, w, h);

            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.Box(boardRect, string.Empty);
            GUI.color = Color.white;

            GUILayout.BeginArea(boardRect);
            GUILayout.Space(8);
            GUILayout.Label("PILOT LEADERBOARD  (HOLD TAB)", _respawnTitleStyle);
            GUILayout.Space(4);

            GUILayout.BeginHorizontal();
            GUILayout.Space(12);
            GUILayout.Label("#", _boldStyle, GUILayout.Width(32));
            GUILayout.Label("PILOT", _boldStyle, GUILayout.Width(190));
            GUILayout.Label("KILLS", _boldStyle, GUILayout.Width(64));
            GUILayout.Label("DEATHS", _boldStyle, GUILayout.Width(72));
            GUILayout.Label("K/D", _boldStyle, GUILayout.Width(64));
            GUILayout.Label("STATUS", _boldStyle, GUILayout.Width(96));
            GUILayout.EndHorizontal();

            for (int i = 0; i < _leaderboardSort.Count; i++)
            {
                NetworkAircraft ac = _leaderboardSort[i];
                NetworkAircraftHealth hp = ac.GetComponent<NetworkAircraftHealth>();
                int kills = hp != null ? hp.Kills : 0;
                int deaths = hp != null ? hp.Deaths : 0;
                float kd = deaths > 0 ? kills / (float)deaths : kills;
                bool isAlive = hp == null || hp.IsAlive;

                Color prev = GUI.contentColor;
                if (ac.IsOwner)
                    GUI.contentColor = new Color(0.38f, 0.96f, 1f, 1f);
                else if (!isAlive)
                    GUI.contentColor = new Color(0.7f, 0.7f, 0.7f, 0.9f);

                GUILayout.BeginHorizontal();
                GUILayout.Space(12);
                GUILayout.Label($"{i + 1}", _labelStyle, GUILayout.Width(32));
                string nameTag = ac.IsOwner ? $"{ac.PlayerName} (You)" : ac.PlayerName;
                GUILayout.Label(nameTag, _labelStyle, GUILayout.Width(190));
                GUILayout.Label(kills.ToString(), _labelStyle, GUILayout.Width(64));
                GUILayout.Label(deaths.ToString(), _labelStyle, GUILayout.Width(72));
                GUILayout.Label($"{kd:F2}", _labelStyle, GUILayout.Width(64));
                GUILayout.Label(isAlive ? "FLYING" : "RESPAWN", _labelStyle, GUILayout.Width(96));
                GUILayout.EndHorizontal();
                GUI.contentColor = prev;
            }

            GUILayout.EndArea();
        }

        private void DrawPauseMenu()
        {
            if (!IsPauseMenuOpen)
            {
                _pausePanelRect = Rect.zero;
                return;
            }

            bool connected = _networkManager != null && (_networkManager.IsServerStarted || _networkManager.IsClientStarted);
            if (!connected)
            {
                IsPauseMenuOpen = false;
                _pausePanelRect = Rect.zero;
                return;
            }

            if (_cachedLoadout == null && NetworkAircraft.LocalPlayer != null)
                CacheLocalComponents(NetworkAircraft.LocalPlayer);

            RefreshLoadoutChoices();

            if (_pixelTex != null)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.55f);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _pixelTex);
                GUI.color = Color.white;
            }

            int basicRows = Mathf.Max(1, Mathf.CeilToInt(_basicChoices.Count / 4f));
            int secRows = Mathf.Max(1, Mathf.CeilToInt(_secondaryChoices.Count / 4f));
            int tacRows = Mathf.Max(1, Mathf.CeilToInt(_tacticalChoices.Count / 4f));
            int ultRows = Mathf.Max(1, Mathf.CeilToInt(_ultimateChoices.Count / 4f));
            float w = 560f;
            float h = Mathf.Min(Screen.height - 40f, 175f + 4f * 24f + (basicRows + secRows + tacRows + ultRows) * 28f);
            _pausePanelRect = new Rect((Screen.width - w) * 0.5f, Mathf.Max(20f, (Screen.height - h) * 0.5f), w, h);

            GUI.Box(_pausePanelRect, string.Empty);
            GUILayout.BeginArea(_pausePanelRect);
            GUILayout.Space(10);
            GUILayout.Label("PAUSE MENU", _respawnTitleStyle);
            GUILayout.Label("Select abilities below to equip on your NEXT RESPAWN (death & respawn):", _slotSubStyle);
            GUILayout.Space(8);

            if (_cachedLoadout != null)
            {
                DrawPauseLoadoutSection("BASIC (LMB)", AbilitySlotType.BasicFire, _basicChoices, new Color(0.35f, 0.85f, 0.45f), null);
                DrawPauseLoadoutSection("SECONDARY (RMB)", AbilitySlotType.SecondaryFire, _secondaryChoices, new Color(1f, 0.72f, 0.2f), id => SelectedSecondaryAbilityId = id);
                DrawPauseLoadoutSection("TACTICAL (SPACE)", AbilitySlotType.Tactical, _tacticalChoices, new Color(0.35f, 0.88f, 1f), id => SelectedTacticalAbilityId = id);
                DrawPauseLoadoutSection("ULTIMATE (E)", AbilitySlotType.Ultimate, _ultimateChoices, new Color(0.75f, 0.42f, 1f), id => SelectedUltimateAbilityId = id);
            }
            else
            {
                GUILayout.Label("Waiting for aircraft spawn...", _labelStyle);
            }

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            GUILayout.Space(14);
            if (GUILayout.Button("Resume (ESC)", GUILayout.Height(30)))
                IsPauseMenuOpen = false;

            if (_cachedLoadout != null && _cachedLoadout.HasAnyPendingRespawnSwaps())
            {
                if (GUILayout.Button("Cancel Pending Swaps", GUILayout.Height(30)))
                    _cachedLoadout.ClearPendingRespawnAbilitiesServerRpc();
            }

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.35f, 0.3f);
            if (GUILayout.Button("Disconnect", GUILayout.Height(30)))
            {
                IsPauseMenuOpen = false;
                _showLeaderboard = false;
                StopConnections();
            }
            GUI.backgroundColor = prevBg;
            GUILayout.Space(14);
            GUILayout.EndHorizontal();
            GUILayout.Space(12);
            GUILayout.EndArea();
        }

        private void DrawPauseLoadoutSection(
            string title,
            AbilitySlotType slot,
            System.Collections.Generic.List<AbilityDefinitionSO> choices,
            Color tint,
            System.Action<string> onSelectId)
        {
            int idx = (int)slot;
            AbilityDefinitionSO activeDef = _cachedLoadout.GetSlotDefinition(idx);
            string pendingId = _cachedLoadout.GetPendingRespawnAbilityId(idx);
            string activeName = activeDef != null ? activeDef.DisplayName : "Empty";
            AbilityDefinitionSO pendingDef = !string.IsNullOrEmpty(pendingId) ? regResolvePending(pendingId) : null;
            string pendingTag = pendingDef != null ? $"   ->   Next Respawn: {pendingDef.DisplayName}" : string.Empty;

            GUILayout.BeginHorizontal();
            GUILayout.Space(14);
            GUILayout.Label($"{title}:  Now: {activeName}{pendingTag}", _labelStyle);
            GUILayout.EndHorizontal();

            if (choices.Count == 0)
                return;

            for (int rowStart = 0; rowStart < choices.Count; rowStart += 4)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Space(18);
                int rowEnd = Mathf.Min(choices.Count, rowStart + 4);
                for (int i = rowStart; i < rowEnd; i++)
                {
                    AbilityDefinitionSO opt = choices[i];
                    bool isActive = activeDef != null && activeDef.AbilityId == opt.AbilityId;
                    bool isQueued = !string.IsNullOrEmpty(pendingId) && pendingId == opt.AbilityId;

                    Color prevBg = GUI.backgroundColor;
                    if (isQueued)
                        GUI.backgroundColor = new Color(0.32f, 0.96f, 1f);
                    else if (isActive)
                        GUI.backgroundColor = tint;

                    string btnText = isQueued ? $"* {ShortAbilityLabel(opt.DisplayName)}" : opt.DisplayName;
                    if (GUILayout.Button(btnText, GUILayout.Width(126), GUILayout.Height(24)))
                    {
                        onSelectId?.Invoke(opt.AbilityId);
                        _cachedLoadout.QueueNextRespawnAbilityServerRpc((byte)slot, opt.AbilityId);
                    }
                    GUI.backgroundColor = prevBg;
                }
                GUILayout.EndHorizontal();
            }
        }

        private void DrawRemoteAircraftMarkers(NetworkAircraft local, Camera cam, Vector2? noseGuiPos)
        {
            const float edgeMargin = 44f;
            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

            // When hacked by a Hacking Drone, black out all enemy aircraft radar markers and show ONLY the drone lock.
            if (NetworkHackingDrone.IsAircraftHacked(local, out NetworkHackingDrone activeHacker))
            {
                DrawHackingDroneMarker(local, cam, activeHacker, edgeMargin, screenCenter);
                return;
            }

            bool isRailFreeAim = local.IsFreeAiming;
            float leadBaseSpeed = 780f;
            float leadMaxRange = 1100f;
            float leadHitRadius = 4.2f;
            if (_cachedLoadout != null)
            {
                AbilityRuntimeBase activeLeadRt = _cachedLoadout.GetSlotRuntime(
                    isRailFreeAim ? (int)AbilitySlotType.SecondaryFire : (int)AbilitySlotType.BasicFire);
                if (activeLeadRt != null)
                {
                    leadBaseSpeed = Mathf.Max(80f, activeLeadRt.EffectiveParams.ProjectileSpeed);
                    leadMaxRange = Mathf.Max(200f, activeLeadRt.EffectiveParams.Range);
                    leadHitRadius = Mathf.Max(0.5f, activeLeadRt.EffectiveParams.HitRadius);
                }
            }
            Vector2? aimReticleGuiPos = isRailFreeAim ? screenCenter : noseGuiPos;

            NetworkObject lockedTargetNob = (_cachedTargetLock != null && _cachedTargetLock.HasLock)
                ? _cachedTargetLock.LockedTargetObject
                : null;

            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft remote = NetworkAircraft.ActiveAircraft[i];
                if (remote == null || remote == local || remote.IsStealthed)
                    continue;

                NetworkAircraftHealth remoteHealth = remote.GetComponent<NetworkAircraftHealth>();
                if (remoteHealth != null && !remoteHealth.IsAlive)
                    continue;

                bool isMarkedByDrone = NetworkHackingDrone.IsAircraftHacked(remote, out NetworkHackingDrone markerDrone);
                int bonusPct = (isMarkedByDrone && markerDrone != null && markerDrone.MarkedDamageMultiplier > 1.001f)
                    ? Mathf.RoundToInt((markerDrone.MarkedDamageMultiplier - 1f) * 100f)
                    : 0;

                DrawEnemyRadarMarker(
                    local,
                    cam,
                    edgeMargin,
                    screenCenter,
                    remote.PlayerName,
                    remote.VisualTarget.position,
                    remote.VisualTarget.forward * Mathf.Max(0f, remote.CurrentState.Speed),
                    remoteHealth != null ? remoteHealth.CurrentHealth : 100f,
                    remoteHealth != null ? remoteHealth.MaxHealth : 100f,
                    remote.NetworkObject != null && remote.NetworkObject == lockedTargetNob,
                    isMarkedByDrone,
                    bonusPct,
                    isRailFreeAim,
                    leadBaseSpeed,
                    leadMaxRange,
                    leadHitRadius,
                    aimReticleGuiPos);
            }

            for (int i = 0; i < NetworkHoloClone.ActiveClones.Count; i++)
            {
                NetworkHoloClone clone = NetworkHoloClone.ActiveClones[i];
                if (clone == null || !clone.IsAlive)
                    continue;

                if (clone.OwnerClientId == local.OwnerId)
                {
                    DrawOwnDecoyMarker(local, cam, clone, edgeMargin, screenCenter);
                    continue;
                }

                DrawEnemyRadarMarker(
                    local,
                    cam,
                    edgeMargin,
                    screenCenter,
                    clone.DecoyName,
                    clone.transform.position,
                    clone.Velocity,
                    clone.CurrentHealth,
                    clone.MaxHealth,
                    clone.NetworkObject != null && clone.NetworkObject == lockedTargetNob,
                    false,
                    0,
                    isRailFreeAim,
                    leadBaseSpeed,
                    leadMaxRange,
                    leadHitRadius,
                    aimReticleGuiPos);
            }
        }

        private void DrawOwnDecoyMarker(
            NetworkAircraft local,
            Camera cam,
            NetworkHoloClone clone,
            float edgeMargin,
            Vector2 screenCenter)
        {
            Vector3 worldPos = clone.transform.position;
            ProjectMarkerToScreen(cam, worldPos, edgeMargin, screenCenter, out Vector2 markerPos, out bool isOnScreen, out Vector2 rawGuiPos);

            Color decoyColor = new Color(0.35f, 0.94f, 1f, 0.8f);
            if (isOnScreen && _diamondTex != null)
            {
                GUI.color = decoyColor;
                GUI.DrawTexture(new Rect(markerPos.x - 8f, markerPos.y - 8f, 16f, 16f), _diamondTex);
                GUI.color = Color.white;
            }
            else if (!isOnScreen)
            {
                DrawEdgeArrow(markerPos, rawGuiPos, screenCenter, 13f, decoyColor);
            }

            _markerLabelStyle.fontSize = 11;
            _markerShadowStyle.fontSize = 11;
            _markerLabelStyle.normal.textColor = decoyColor;
            _markerShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            string label = $"[DECOY {Mathf.CeilToInt(clone.CurrentHealth)}HP]";
            DrawShadowedLabel(new Rect(Mathf.Clamp(markerPos.x, 75f, Screen.width - 75f) - 70f, markerPos.y - 24f, 140f, 18f), label, _markerLabelStyle, _markerShadowStyle);
        }

        private void DrawEnemyRadarMarker(
            NetworkAircraft local,
            Camera cam,
            float edgeMargin,
            Vector2 screenCenter,
            string targetName,
            Vector3 worldPos,
            Vector3 targetVel,
            float currentHealth,
            float maxHealth,
            bool isLocked,
            bool isMarkedByDrone,
            int bonusPct,
            bool isRailFreeAim,
            float leadBaseSpeed,
            float leadMaxRange,
            float leadHitRadius,
            Vector2? aimReticleGuiPos)
        {
            float dist = Vector3.Distance(local.VisualTarget.position, worldPos);
            string distText = dist >= 1000f ? $"{dist / 1000f:F1} km" : $"{Mathf.RoundToInt(dist)} m";

            ProjectMarkerToScreen(cam, worldPos, edgeMargin, screenCenter, out Vector2 markerPos, out bool isOnScreen, out Vector2 rawGuiPos);

            // Scale the plane diamond visibly by distance (28px close -> 11px far) while keeping the name almost fixed (13px -> 11px).
            float distFactor = Mathf.InverseLerp(250f, 4000f, dist);
            float markerSize = isOnScreen ? Mathf.Lerp(28f, 11f, distFactor) : 16f;
            float alpha = isOnScreen ? Mathf.Lerp(0.98f, 0.74f, distFactor) : 0.85f;
            Color markerColor = isLocked
                ? new Color(1f, 0.82f, 0.22f, Mathf.Max(0.9f, alpha))
                : new Color(1f, 0.34f, 0.22f, alpha);

            if (isOnScreen)
            {
                if (_diamondTex != null)
                {
                    GUI.color = markerColor;
                    GUI.DrawTexture(
                        new Rect(markerPos.x - markerSize * 0.5f, markerPos.y - markerSize * 0.5f, markerSize, markerSize),
                        _diamondTex);
                    GUI.color = Color.white;
                }

                if (isLocked)
                    DrawLockBrackets(markerPos, markerSize + 10f, new Color(0.35f, 1f, 0.85f, 0.95f));
            }
            else
            {
                DrawEdgeArrow(markerPos, rawGuiPos, screenCenter, markerSize, markerColor);
            }

            string displayName = bonusPct > 0 ? $"{targetName} [+{bonusPct}% DMG]" : targetName;
            float labelW = bonusPct > 0 ? 210f : 160f;
            float centerX = Mathf.Clamp(markerPos.x, labelW * 0.5f + 6f, Screen.width - labelW * 0.5f - 6f);
            float halfMarker = markerSize * 0.5f;

            int nameFontSize = Mathf.RoundToInt(Mathf.Lerp(13f, 11f, distFactor));
            _markerLabelStyle.fontSize = nameFontSize;
            _markerShadowStyle.fontSize = nameFontSize;
            _markerLabelStyle.normal.textColor = isMarkedByDrone
                ? new Color(0.95f, 0.45f, 1f, Mathf.Max(0.92f, alpha))
                : new Color(1f, 0.55f, 0.35f, alpha);
            _markerShadowStyle.normal.textColor = new Color(0f, 0f, 0f, alpha * 0.9f);

            float nameH = 20f;
            float nameY = Mathf.Max(6f, markerPos.y - halfMarker - nameH - 2f);
            DrawShadowedLabel(new Rect(centerX - labelW * 0.5f, nameY, labelW, nameH), displayName, _markerLabelStyle, _markerShadowStyle);

            float bottomY = markerPos.y + halfMarker + 3f;
            if (maxHealth > 0f)
            {
                float barW = Mathf.Lerp(56f, 34f, distFactor);
                float hpFrac = Mathf.Clamp01(currentHealth / maxHealth);
                DrawBar(new Rect(centerX - barW * 0.5f, bottomY, barW, 3.5f), hpFrac, new Color(1f, 0.32f, 0.24f, alpha));
                bottomY += 5f;
            }

            _distLabelStyle.normal.textColor = new Color(0.72f, 0.74f, 0.78f, alpha * 0.9f);
            _distShadowStyle.normal.textColor = new Color(0f, 0f, 0f, alpha * 0.75f);
            float distH = 16f;
            float distY = Mathf.Min(Screen.height - distH - 6f, bottomY);
            DrawShadowedLabel(new Rect(centerX - labelW * 0.5f, distY, labelW, distH), distText, _distLabelStyle, _distShadowStyle);

            // War Thunder-style Lead Indicator + Inner Precision Hit Circle shown ONLY for the locked-in target.
            if (isLocked && isOnScreen && dist <= leadMaxRange && _circleTex != null)
            {
                Vector3 toTargetDir = (worldPos - local.VisualTarget.position).normalized;
                float forwardInherit = isRailFreeAim
                    ? Mathf.Max(0f, Vector3.Dot(local.VisualTarget.forward * Mathf.Max(0f, local.CurrentState.Speed), toTargetDir))
                    : Mathf.Max(0f, local.CurrentState.Speed);
                float leadBulletSpeed = leadBaseSpeed + forwardInherit;

                if (TryComputeInterceptPoint(local.VisualTarget.position, leadBulletSpeed, worldPos, targetVel, leadMaxRange, out Vector3 leadWorldPos))
                {
                    Vector3 leadPt = cam.WorldToScreenPoint(leadWorldPos);
                    if (leadPt.z > 0f)
                    {
                        Vector2 leadGuiPos = new Vector2(leadPt.x, Screen.height - leadPt.y);

                        float leadDist = Vector3.Distance(cam.transform.position, leadWorldPos);
                        float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                        float pxPerMeter = (Screen.height * 0.5f) / Mathf.Max(0.1f, leadDist * Mathf.Tan(halfFovRad));
                        float innerHitDiameter = Mathf.Clamp(leadHitRadius * 2f * pxPerMeter, 6f, 15f);
                        float innerHitRadiusPx = innerHitDiameter * 0.5f;

                        bool aligned = aimReticleGuiPos.HasValue && Vector2.Distance(aimReticleGuiPos.Value, leadGuiPos) <= Mathf.Max(4f, innerHitRadiusPx);

                        Color lineCol = isRailFreeAim ? new Color(0.35f, 0.96f, 1f, 0.55f) : new Color(1f, 0.72f, 0.28f, 0.45f);
                        DrawConnectingLine(markerPos, leadGuiPos, lineCol, 1.5f);

                        float outerSize = 24f;
                        GUI.color = aligned
                            ? new Color(0.45f, 1f, 0.45f, 0.65f)
                            : (isRailFreeAim ? new Color(0.35f, 0.96f, 1f, 0.7f) : new Color(1f, 0.85f, 0.3f, 0.55f));
                        GUI.DrawTexture(
                            new Rect(leadGuiPos.x - outerSize * 0.5f, leadGuiPos.y - outerSize * 0.5f, outerSize, outerSize),
                            _circleTex);

                        GUI.color = aligned
                            ? new Color(0.35f, 1f, 0.45f, 1f)
                            : (isRailFreeAim ? new Color(0.25f, 0.92f, 1f, 1f) : new Color(1f, 0.35f, 0.22f, 0.98f));
                        GUI.DrawTexture(
                            new Rect(leadGuiPos.x - innerHitRadiusPx, leadGuiPos.y - innerHitRadiusPx, innerHitDiameter, innerHitDiameter),
                            _circleTex);
                        GUI.DrawTexture(new Rect(leadGuiPos.x - 1.5f, leadGuiPos.y - 1.5f, 3f, 3f), _pixelTex);
                        GUI.color = Color.white;
                    }
                }
            }
        }

        private void DrawHackingDroneMarker(
            NetworkAircraft local,
            Camera cam,
            NetworkHackingDrone drone,
            float edgeMargin,
            Vector2 screenCenter)
        {
            if (drone == null)
                return;

            Vector3 worldPos = drone.transform.position;
            float dist = Vector3.Distance(local.VisualTarget.position, worldPos);
            ProjectMarkerToScreen(cam, worldPos, edgeMargin, screenCenter, out Vector2 markerPos, out bool isOnScreen, out Vector2 rawGuiPos);

            Color droneViolet = new Color(0.95f, 0.32f, 1f, 0.98f);
            float markerSize = isOnScreen ? 24f : 18f;
            if (isOnScreen)
            {
                if (_diamondTex != null)
                {
                    GUI.color = droneViolet;
                    GUI.DrawTexture(new Rect(markerPos.x - markerSize * 0.5f, markerPos.y - markerSize * 0.5f, markerSize, markerSize), _diamondTex);
                    GUI.color = Color.white;
                }
                DrawLockBrackets(markerPos, markerSize + 10f, droneViolet);
            }
            else
            {
                DrawEdgeArrow(markerPos, rawGuiPos, screenCenter, markerSize, droneViolet);
            }

            float labelW = 180f;
            float centerX = Mathf.Clamp(markerPos.x, labelW * 0.5f + 6f, Screen.width - labelW * 0.5f - 6f);
            _markerLabelStyle.fontSize = 12;
            _markerShadowStyle.fontSize = 12;
            _markerLabelStyle.normal.textColor = droneViolet;
            _markerShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.9f);
            DrawShadowedLabel(
                new Rect(centerX - labelW * 0.5f, Mathf.Max(6f, markerPos.y - markerSize * 0.5f - 22f), labelW, 20f),
                "HACK DRONE (1 SHOT)",
                _markerLabelStyle,
                _markerShadowStyle);

            _distLabelStyle.normal.textColor = new Color(0.85f, 0.85f, 0.9f, 0.95f);
            _distShadowStyle.normal.textColor = new Color(0f, 0f, 0f, 0.85f);
            DrawShadowedLabel(
                new Rect(centerX - labelW * 0.5f, Mathf.Min(Screen.height - 22f, markerPos.y + markerSize * 0.5f + 4f), labelW, 16f),
                $"{Mathf.RoundToInt(dist)} m",
                _distLabelStyle,
                _distShadowStyle);
        }

        private static void ProjectMarkerToScreen(
            Camera cam,
            Vector3 worldPos,
            float edgeMargin,
            Vector2 screenCenter,
            out Vector2 markerPos,
            out bool isOnScreen,
            out Vector2 rawGuiPos)
        {
            Vector3 screenPt = cam.WorldToScreenPoint(worldPos);
            bool isBehind = screenPt.z < 0f;
            if (isBehind)
            {
                screenPt.x = Screen.width - screenPt.x;
                screenPt.y = Screen.height - screenPt.y;
            }

            float guiX = screenPt.x;
            float guiY = Screen.height - screenPt.y;
            rawGuiPos = new Vector2(guiX, guiY);

            isOnScreen = !isBehind
                && guiX >= edgeMargin && guiX <= Screen.width - edgeMargin
                && guiY >= edgeMargin && guiY <= Screen.height - edgeMargin;

            if (isOnScreen)
            {
                markerPos = rawGuiPos;
                return;
            }

            Vector2 dir = rawGuiPos - screenCenter;
            if (dir.sqrMagnitude < 0.001f)
                dir = Vector2.down;

            float halfW = Mathf.Max(1f, screenCenter.x - edgeMargin);
            float halfH = Mathf.Max(1f, screenCenter.y - edgeMargin);
            float scaleX = Mathf.Abs(dir.x) > 0.0001f ? halfW / Mathf.Abs(dir.x) : float.MaxValue;
            float scaleY = Mathf.Abs(dir.y) > 0.0001f ? halfH / Mathf.Abs(dir.y) : float.MaxValue;
            markerPos = screenCenter + dir * Mathf.Min(scaleX, scaleY);
        }

        private void DrawEdgeArrow(Vector2 markerPos, Vector2 rawGuiPos, Vector2 screenCenter, float markerSize, Color color)
        {
            if (_arrowTex == null)
                return;

            Vector2 dir = (rawGuiPos - screenCenter).normalized;
            float angleDeg = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + 90f;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(angleDeg, markerPos);
            GUI.color = color;
            GUI.DrawTexture(
                new Rect(markerPos.x - markerSize * 0.5f, markerPos.y - markerSize * 0.5f, markerSize, markerSize),
                _arrowTex);
            GUI.color = Color.white;
            GUI.matrix = prevMatrix;
        }

        public static bool TryComputeInterceptPoint(
            Vector3 shooterPos,
            float projectileSpeed,
            Vector3 targetPos,
            Vector3 targetVelocity,
            float maxRange,
            out Vector3 interceptPoint)
        {
            interceptPoint = targetPos;
            if (projectileSpeed <= 1f)
                return false;

            Vector3 r = targetPos - shooterPos;
            float a = Vector3.Dot(targetVelocity, targetVelocity) - projectileSpeed * projectileSpeed;
            float b = 2f * Vector3.Dot(r, targetVelocity);
            float c = Vector3.Dot(r, r);

            float t = -1f;
            if (Mathf.Abs(a) < 0.001f)
            {
                if (Mathf.Abs(b) > 0.0001f)
                    t = -c / b;
            }
            else
            {
                float disc = b * b - 4f * a * c;
                if (disc >= 0f)
                {
                    float sqrtD = Mathf.Sqrt(disc);
                    float t1 = (-b - sqrtD) / (2f * a);
                    float t2 = (-b + sqrtD) / (2f * a);
                    if (t1 > 0f && t2 > 0f) t = Mathf.Min(t1, t2);
                    else if (t1 > 0f) t = t1;
                    else if (t2 > 0f) t = t2;
                }
            }

            if (t <= 0f || t * projectileSpeed > maxRange)
                return false;

            interceptPoint = targetPos + targetVelocity * t;
            return true;
        }

        private void DrawConnectingLine(Vector2 a, Vector2 b, Color color, float thickness)
        {
            Vector2 delta = b - a;
            float len = delta.magnitude;
            if (len < 4f)
                return;

            float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            Matrix4x4 prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.color = color;
            GUI.DrawTexture(new Rect(a.x, a.y - thickness * 0.5f, len, thickness), _pixelTex);
            GUI.color = Color.white;
            GUI.matrix = prev;
        }

        private void DrawLockBrackets(Vector2 center, float size, Color color)
        {
            float half = size * 0.5f;
            float leg = Mathf.Max(5f, size * 0.24f);
            float t = 1.8f;

            GUI.color = color;
            // Top-left
            GUI.DrawTexture(new Rect(center.x - half, center.y - half, leg, t), _pixelTex);
            GUI.DrawTexture(new Rect(center.x - half, center.y - half, t, leg), _pixelTex);
            // Top-right
            GUI.DrawTexture(new Rect(center.x + half - leg, center.y - half, leg, t), _pixelTex);
            GUI.DrawTexture(new Rect(center.x + half - t, center.y - half, t, leg), _pixelTex);
            // Bottom-left
            GUI.DrawTexture(new Rect(center.x - half, center.y + half - t, leg, t), _pixelTex);
            GUI.DrawTexture(new Rect(center.x - half, center.y + half - leg, t, leg), _pixelTex);
            // Bottom-right
            GUI.DrawTexture(new Rect(center.x + half - leg, center.y + half - t, leg, t), _pixelTex);
            GUI.DrawTexture(new Rect(center.x + half - t, center.y + half - leg, t, leg), _pixelTex);
            GUI.color = Color.white;
        }

        private static void DrawShadowedLabel(Rect rect, string text, GUIStyle mainStyle, GUIStyle shadowStyle)
        {
            GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, shadowStyle);
            GUI.Label(rect, text, mainStyle);
        }

        private void DrawBar(Rect rect, float value, Color fillColor)
        {
            GUI.color = new Color(0.12f, 0.12f, 0.12f, 0.9f);
            GUI.DrawTexture(rect, _pixelTex);

            GUI.color = fillColor;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(value), rect.height), _pixelTex);
            GUI.color = Color.white;
        }

        private void DrawCrosshair(float cx, float cy, float radius, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(cx - radius, cy - 1f, radius * 2f, 2f), _pixelTex);
            GUI.DrawTexture(new Rect(cx - 1f, cy - radius, 2f, radius * 2f), _pixelTex);
            GUI.color = Color.white;
        }

        private void DrawHitmarker(float cx, float cy, Color color)
        {
            Matrix4x4 prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));
            GUI.color = color;
            GUI.DrawTexture(new Rect(cx - 13f, cy - 1.5f, 9f, 3f), _pixelTex);
            GUI.DrawTexture(new Rect(cx + 4f, cy - 1.5f, 9f, 3f), _pixelTex);
            GUI.DrawTexture(new Rect(cx - 1.5f, cy - 13f, 3f, 9f), _pixelTex);
            GUI.DrawTexture(new Rect(cx - 1.5f, cy + 4f, 3f, 9f), _pixelTex);
            GUI.color = Color.white;
            GUI.matrix = prev;
        }

        private static Texture2D CreateCircleTexture(int size, float thickness)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            float center = (size - 1) * 0.5f;
            float outerR = center - 1f;
            float innerR = outerR - thickness;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    bool onRing = dist <= outerR && dist >= innerR;
                    tex.SetPixel(x, y, onRing ? Color.white : Color.clear);
                }
            }

            tex.Apply();
            return tex;
        }

        private static Texture2D CreateDiamondTexture(int size, float thickness)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            float center = (size - 1) * 0.5f;
            float outerR = center - 1.5f;
            float innerR = outerR - thickness;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float manhattan = Mathf.Abs(x - center) + Mathf.Abs(y - center);
                    bool onDiamond = manhattan <= outerR && manhattan >= innerR;
                    tex.SetPixel(x, y, onDiamond ? Color.white : Color.clear);
                }
            }

            tex.Apply();
            return tex;
        }

        private static Texture2D CreateArrowTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            for (int y = 0; y < size; y++)
            {
                float v = y / (float)(size - 1);
                float halfWidth = (1f - v) * (size * 0.38f);
                float cx = (size - 1) * 0.5f;
                for (int x = 0; x < size; x++)
                {
                    bool inside = v >= 0.15f && v <= 0.92f && Mathf.Abs(x - cx) <= halfWidth;
                    tex.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            }

            tex.Apply();
            return tex;
        }
    }
}
