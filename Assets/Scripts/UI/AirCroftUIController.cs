using System;
using System.Collections.Generic;
using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.Audio;
using AirCroft.Combat;
using AirCroft.Networking;
using FishNet;
using FishNet.Managing;
using FishNet.Object;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace AirCroft.UI
{
    /// <summary>
    /// UI Toolkit runtime controller replacing legacy IMGUI in ConnectionUI while keeping
    /// all public static focus flags, loadout IDs, hitmarkers, and RPC integration intact.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class AirCroftUIController : MonoBehaviour
    {
        public event Action<string> OnUiSoundCue;

        [SerializeField] private ConnectionUI _connectionUi;
        [SerializeField] private bool _showQuickTestStrips = false;

        private UIDocument _document;
        private VisualElement _root;
        private NetworkManager _networkManager;
        private NetworkMatchFeed _matchFeed;

        // Cached local player components
        private NetworkAircraft _cachedOwner;
        private NetworkAbilityLoadout _cachedLoadout;
        private NetworkAircraftHealth _cachedHealth;
        private NetworkTargetLock _cachedTargetLock;
        private NetworkObject _lastGuidedTargetSent;

        // Main Menu elements (Disconnected)
        private VisualElement _mainMenuScreen;
        private VisualElement _mmPrimaryStack;
        private VisualElement _mmConnectPanel;
        private Label _mmConnectTitle;
        private Button _mmHostBtn;
        private Button _mmJoinBtn;
        private Button _mmQuitBtn;
        private Button _mmConfirmConnectBtn;
        private Button _mmBackBtn;
        private bool _mmHostMode = true;

        // Connected Hangar Lobby elements (Pre-Spawn & Late-Join)
        private VisualElement _lobbyScreen;
        private Label _lobbyStatusPill;
        private Label _hangarMatchStateLabel;
        private Label _hangarPlayerCountLabel;
        private ScrollView _hangarPlayersScroll;
        private VisualElement _hangarHostPanel;
        private VisualElement _hangarClientSectorBox;
        private Label _hangarClientSectorLabel;
        private Button _hangarStartMatchBtn;
        private Button _hangarSpawnBtn;
        private Button _hangarDisconnectBtn;
        private VisualElement _hangarJetRow;
        private readonly List<(string JetId, VisualElement Card)> _jetCards = new List<(string, VisualElement)>(3);
        private string _lastRosterHash = string.Empty;
        private bool _spawnRequestPending;

        private TextField _callsignInput;
        private TextField _ipInput;
        private TextField _portInput;
        private Button _arenaNightBtn;
        private Button _arenaDayBtn;
        private Button _arenaSunsetBtn;
        private ScrollView _lobbyLoadoutScroll;
        private Label _lobbySummaryText;
        private AbilityGlyphElement _inspectorGlyph;
        private Label _inspectorSlotTag;
        private Label _inspectorName;
        private VisualElement _inspectorStatsRow;
        private Label _inspectorDesc;

        private AbilityGlyphElement _pauseInspectorGlyph;
        private Label _pauseInspectorSlotTag;
        private Label _pauseInspectorName;
        private VisualElement _pauseInspectorStatsRow;
        private Label _pauseInspectorDesc;
        private readonly List<string> _telemetryChipBuffer = new(8);

        // HUD elements
        private VisualElement _hudLayer;
        private VisualElement _hudTopLeft;
        private VisualElement _feedPanel;
        private VisualElement _bottomDock;
        private SlantedBarElement _hullBar;
        private Label _hullValueLabel;
        private Label _hudStatusLine;
        private Label _hudLockLine;

        // Kiroshi diegetic parallax & reactive combat FX state
        private Vector2 _parallaxOffset;
        private Vector3 _prevAircraftForward;
        private float _lastHullValue = -1f;
        private float _damageFlash01;

        // Feed & Chat
        private ScrollView _feedScroll;
        private TextField _chatInput;
        private Button _chatSendBtn;
        private Label _feedKdLabel;
        private int _lastFeedCount = -1;
        private string _lastFeedTail = string.Empty;

        // Warnings & Banners
        private Label _warnMissile;
        private Label _warnEmp;
        private Label _warnHacked;
        private Label _warnBanner;
        private Label _warnStealth;
        private Label _warnKamikaze;

        // Bottom Cyberdeck Dock
        private VisualElement _quickStripsContainer;
        private VisualElement _abilityDockRow;
        private readonly HudSlotRefs[] _hudSlots = new HudSlotRefs[NetworkAbilityLoadout.SlotCount];
        private readonly List<QuickStripRefs> _quickStrips = new List<QuickStripRefs>();

        // Respawn modal & Kill popup
        private VisualElement _respawnModal;
        private VisualElement _respawnScanBeam;
        private Label _respawnKillerLabel;
        private Label _respawnTimerLabel;
        private SlantedBarElement _respawnBar;
        private Label _respawnKillsLabel;
        private Label _respawnDeathsLabel;

        private VisualElement _killPopup;
        private VisualElement _killPopupScan;
        private Label _killPopupTitle;
        private Label _killPopupBonus;
        private Label _killPopupVictim;
        private SlantedBarElement _killPopupBar;

        // Phase 5C: Killer & Victim animation timers
        private float _killPopupUntil;
        private float _killPopupDuration = 2.4f;
        private float _killBurstRemaining;
        private float _killPulse01;
        private int _killStreakCount;
        private float _lastKillAt = -100f;
        private bool _wasDead;
        private float _deathElapsedSec;
        private float _rebootFlash01;

        // Leaderboard
        private VisualElement _leaderboardOverlay;
        private VisualElement _leaderboardRows;
        private VisualElement _lbScanBeam;
        private string _lastLeaderboardHash = string.Empty;
        private readonly List<NetworkAircraft> _leaderboardSort = new List<NetworkAircraft>(16);

        // Pause Menu
        private VisualElement _pauseBackdrop;
        private VisualElement _pauseScanBeam;
        private ScrollView _pauseSlotsContainer;
        private Button _pauseResumeBtn;
        private Button _pauseHangarBtn;
        private Button _pauseCancelSwapsBtn;
        private Button _pauseDisconnectBtn;
        private Button _pauseQuitBtn;
        private Button _pauseAudioMuteBtn;
        private Slider _pauseVolMaster;
        private Slider _pauseVolSfx;
        private Slider _pauseVolEngines;
        private Slider _pauseVolUi;
        private Slider _pauseVolAmbience;
        private Label _pauseVolMasterPct;
        private Label _pauseVolSfxPct;
        private Label _pauseVolEnginesPct;
        private Label _pauseVolUiPct;
        private Label _pauseVolAmbiencePct;
        private bool _isPauseMenuOpen;
        private bool _wasPauseMenuOpen;
        private bool _isLeaderboardOpen;
        private bool _tabHeld;

        // Visor + Pooled world-space labels
        private KiroshiVisorElement _visor;
        private VisualElement _visorLabelsLayer;
        private readonly List<Label> _labelPool = new List<Label>(24);
        private int _usedLabelCount;

        // Loadout choices cache
        private readonly List<AbilityDefinitionSO> _basicChoices = new List<AbilityDefinitionSO>();
        private readonly List<AbilityDefinitionSO> _secondaryChoices = new List<AbilityDefinitionSO>();
        private readonly List<AbilityDefinitionSO> _tacticalChoices = new List<AbilityDefinitionSO>();
        private readonly List<AbilityDefinitionSO> _ultimateChoices = new List<AbilityDefinitionSO>();
        private readonly List<LoadoutCardRef> _lobbyCards = new List<LoadoutCardRef>();
        private readonly List<PauseOptRef> _pauseCards = new List<PauseOptRef>();
        private readonly List<Label> _pauseSlotStatusLabels = new List<Label>(4);
        private bool _loadoutBuilt;
        private bool _pauseBuilt;

        private struct HudSlotRefs
        {
            public VisualElement Root;
            public Label KeyLabel;
            public Label StatusLabel;
            public AbilityGlyphElement Glyph;
            public Label NameLabel;
            public SlantedBarElement Bar;
            public Label FooterLabel;
        }

        private struct QuickStripRefs
        {
            public AbilitySlotType Slot;
            public List<QuickBtnRef> Buttons;
        }

        private struct QuickBtnRef
        {
            public string AbilityId;
            public Button Button;
        }

        private struct LoadoutCardRef
        {
            public AbilitySlotType Slot;
            public string AbilityId;
            public VisualElement Card;
            public Label Badge;
        }

        private struct PauseOptRef
        {
            public AbilitySlotType Slot;
            public string AbilityId;
            public VisualElement Card;
            public Label Badge;
        }

        private static readonly Color Cyan = new Color(0.369f, 0.965f, 1f, 1f);
        private static readonly Color Yellow = new Color(0.988f, 0.933f, 0.035f, 1f);
        private static readonly Color Crimson = new Color(1f, 0.231f, 0.361f, 1f);
        private static readonly Color Teal = new Color(0.078f, 0.902f, 0.824f, 1f);
        private static readonly Color Muted = new Color(0.596f, 0.671f, 0.722f, 1f);

        private void Awake()
        {
            _document = GetComponent<UIDocument>();
            if (_connectionUi == null)
                _connectionUi = FindFirstObjectByType<ConnectionUI>();
        }

        // Phase 6C.3: Reactive peripheral ability & VFX visor timers
        private float _empArcs01;
        private float _warpSnap01;
        private Color _warpSnapColor = Cyan;
        private float _chronoRewind01;
        private float _cobraGForce01;
        private float _weaponKick01;
        private Color _weaponKickColor = Cyan;
        private float _blastGlare01;
        private Color _blastGlareColor = new Color(1f, 0.45f, 0.12f, 1f);
        private float _cyberHack01;

        private void OnEnable()
        {
            if (_connectionUi == null)
                _connectionUi = FindFirstObjectByType<ConnectionUI>();
            if (_connectionUi != null)
                _connectionUi.RenderLegacyImGui = false;

            if (_document == null)
                _document = GetComponent<UIDocument>();

            _root = _document != null ? _document.rootVisualElement : null;
            if (_root == null)
                return;

            _loadoutBuilt = false;
            _pauseBuilt = false;
            _lastFeedCount = -1;
            _visor = null;
            BindElements();
            BuildHudSlots();
            TryBuildLoadoutAndPauseMenus();
            OnUiSoundCue += PlayUiSoundCue;
            ConnectionUI.ArenaSelectionChanged += HandleArenaSelectionChanged;
            ConnectionUI.JetSelectionChanged += HandleJetSelectionChanged;
            NetworkMatchLobby.LobbyStateChanged += HandleLobbyStateChanged;
            ConnectionUI.KillConfirmed += HandleKillConfirmed;
            LocalVisualEffectRunner.VisorFxTriggered += HandleWorldVisorFx;
        }

        private void OnDisable()
        {
            OnUiSoundCue -= PlayUiSoundCue;
            ConnectionUI.ArenaSelectionChanged -= HandleArenaSelectionChanged;
            ConnectionUI.JetSelectionChanged -= HandleJetSelectionChanged;
            NetworkMatchLobby.LobbyStateChanged -= HandleLobbyStateChanged;
            ConnectionUI.KillConfirmed -= HandleKillConfirmed;
            LocalVisualEffectRunner.VisorFxTriggered -= HandleWorldVisorFx;
            ConnectionUI.SetExternalUiState(false, false, false);
        }

        private void HandleArenaSelectionChanged(string sceneName)
        {
            RefreshArenaSelectorUi();
        }

        private void HandleJetSelectionChanged(string jetId)
        {
            RefreshJetCardsState();
        }

        private void HandleLobbyStateChanged()
        {
            _lastRosterHash = string.Empty;
            RefreshHangarLobbyState();
        }

        private static void PlayUiSoundCue(string cue)
        {
            switch (cue)
            {
                case "hover":      AirCroftAudioManager.PlayUi(AirCroftSfxId.UiHover, 0.36f, 1.0f); break;
                case "select":     AirCroftAudioManager.PlayUi(AirCroftSfxId.UiClick, 0.56f, 1.0f); break;
                case "menu_open":  AirCroftAudioManager.PlayUi(AirCroftSfxId.UiMenuOpen, 0.54f, 1.0f); break;
                case "menu_close": AirCroftAudioManager.PlayUi(AirCroftSfxId.UiMenuClose, 0.52f, 1.0f); break;
                case "death":      AirCroftAudioManager.PlayUi(AirCroftSfxId.UiMenuClose, 0.68f, 0.76f); break;
                case "reboot":     AirCroftAudioManager.PlayUi(AirCroftSfxId.UiMenuOpen, 0.62f, 1.14f); break;
            }
        }

        private void HandleWorldVisorFx(HudVisorFxKind kind, Vector3 worldPos, Color color, float radius)
        {
            NetworkAircraft local = _cachedOwner;
            if (local == null)
                return;

            float dist = Vector3.Distance(local.VisualTarget.position, worldPos);
            float maxRange = Mathf.Max(26f, radius);
            if (dist > maxRange)
                return;

            float atten = Mathf.Clamp01(1f - (dist / maxRange) * 0.75f);
            switch (kind)
            {
                case HudVisorFxKind.EmpArcs:
                    _empArcs01 = Mathf.Max(_empArcs01, Mathf.Clamp01(atten * 1.1f));
                    break;
                case HudVisorFxKind.WarpSnap:
                    _warpSnap01 = 1f;
                    _warpSnapColor = color;
                    break;
                case HudVisorFxKind.ChronoRewind:
                    _chronoRewind01 = 1f;
                    break;
                case HudVisorFxKind.CobraGForce:
                    _cobraGForce01 = 1f;
                    break;
                case HudVisorFxKind.WeaponKick:
                    _weaponKick01 = 1f;
                    _weaponKickColor = color;
                    break;
                case HudVisorFxKind.BlastGlare:
                    _blastGlare01 = Mathf.Max(_blastGlare01, atten * 0.9f);
                    _blastGlareColor = color;
                    break;
                case HudVisorFxKind.CyberHack:
                    _cyberHack01 = Mathf.Max(_cyberHack01, atten);
                    break;
            }
        }

        private void BindElements()
        {
            _mainMenuScreen = _root.Q<VisualElement>("main-menu-screen");
            _mmPrimaryStack = _root.Q<VisualElement>("main-menu-primary");
            _mmConnectPanel = _root.Q<VisualElement>("main-menu-connect-panel");
            _mmConnectTitle = _root.Q<Label>("mm-connect-title");
            _mmHostBtn = _root.Q<Button>("mm-host-btn");
            _mmJoinBtn = _root.Q<Button>("mm-join-btn");
            _mmQuitBtn = _root.Q<Button>("mm-quit-btn");
            _mmConfirmConnectBtn = _root.Q<Button>("mm-confirm-connect-btn");
            _mmBackBtn = _root.Q<Button>("mm-back-btn");

            _lobbyScreen = _root.Q<VisualElement>("lobby-screen");
            _lobbyStatusPill = _root.Q<Label>("lobby-status-pill");
            _hangarMatchStateLabel = _root.Q<Label>("hangar-match-state-label");
            _hangarPlayerCountLabel = _root.Q<Label>("hangar-player-count");
            _hangarPlayersScroll = _root.Q<ScrollView>("hangar-players-scroll");
            _hangarHostPanel = _root.Q<VisualElement>("hangar-host-panel");
            _hangarClientSectorBox = _root.Q<VisualElement>("hangar-client-sector-box");
            _hangarClientSectorLabel = _root.Q<Label>("hangar-client-sector-label");
            _hangarStartMatchBtn = _root.Q<Button>("hangar-start-match-btn");
            _hangarSpawnBtn = _root.Q<Button>("hangar-spawn-btn");
            _hangarDisconnectBtn = _root.Q<Button>("hangar-disconnect-btn");
            _hangarJetRow = _root.Q<VisualElement>("hangar-jet-row");

            _callsignInput = _root.Q<TextField>("lobby-callsign-input");
            _ipInput = _root.Q<TextField>("lobby-ip-input");
            _portInput = _root.Q<TextField>("lobby-port-input");
            _arenaNightBtn = _root.Q<Button>("lobby-arena-night");
            _arenaDayBtn = _root.Q<Button>("lobby-arena-day");
            _arenaSunsetBtn = _root.Q<Button>("lobby-arena-sunset");
            _lobbyLoadoutScroll = _root.Q<ScrollView>("lobby-loadout-scroll");
            _lobbySummaryText = _root.Q<Label>("lobby-summary-text");
            _inspectorGlyph = _root.Q<AbilityGlyphElement>("inspector-glyph");
            _inspectorSlotTag = _root.Q<Label>("inspector-slot-tag");
            _inspectorName = _root.Q<Label>("inspector-name");
            _inspectorStatsRow = _root.Q<VisualElement>("inspector-stats-row");
            _inspectorDesc = _root.Q<Label>("inspector-desc");

            _pauseInspectorGlyph = _root.Q<AbilityGlyphElement>("pause-inspector-glyph");
            _pauseInspectorSlotTag = _root.Q<Label>("pause-inspector-slot-tag");
            _pauseInspectorName = _root.Q<Label>("pause-inspector-name");
            _pauseInspectorStatsRow = _root.Q<VisualElement>("pause-inspector-stats-row");
            _pauseInspectorDesc = _root.Q<Label>("pause-inspector-desc");

            _hudLayer = _root.Q<VisualElement>("hud-layer");
            _hudTopLeft = _root.Q<VisualElement>("hud-top-left");
            _feedPanel = _root.Q<VisualElement>("feed-panel");
            _bottomDock = _root.Q<VisualElement>("bottom-dock");
            _visorLabelsLayer = _root.Q<VisualElement>("visor-labels-layer");
            _hullBar = _root.Q<SlantedBarElement>("hud-hull-bar");
            _hullValueLabel = _root.Q<Label>("hud-hull-value");
            _hudStatusLine = _root.Q<Label>("hud-status-line");
            _hudLockLine = _root.Q<Label>("hud-lock-line");

            _feedScroll = _root.Q<ScrollView>("feed-scroll");
            _chatInput = _root.Q<TextField>("chat-input");
            _chatSendBtn = _root.Q<Button>("chat-send-btn");
            _feedKdLabel = _root.Q<Label>("feed-kd-label");

            _warnMissile = _root.Q<Label>("warn-missile");
            _warnEmp = _root.Q<Label>("warn-emp");
            _warnHacked = _root.Q<Label>("warn-hacked");
            _warnBanner = _root.Q<Label>("warn-banner");
            _warnStealth = _root.Q<Label>("warn-stealth");
            _warnKamikaze = _root.Q<Label>("warn-kamikaze");

            _quickStripsContainer = _root.Q<VisualElement>("quick-strips-container");
            _abilityDockRow = _root.Q<VisualElement>("ability-dock-row");

            _respawnModal = _root.Q<VisualElement>("respawn-modal");
            _respawnScanBeam = _root.Q<VisualElement>("respawn-scan-beam");
            _respawnKillerLabel = _root.Q<Label>("respawn-killer-label");
            _respawnTimerLabel = _root.Q<Label>("respawn-timer-label");
            _respawnBar = _root.Q<SlantedBarElement>("respawn-bar");
            _respawnKillsLabel = _root.Q<Label>("respawn-kills");
            _respawnDeathsLabel = _root.Q<Label>("respawn-deaths");

            _killPopup = _root.Q<VisualElement>("kill-popup");
            _killPopupScan = _root.Q<VisualElement>("kill-popup-scan");
            _killPopupTitle = _root.Q<Label>("kill-popup-title");
            _killPopupBonus = _root.Q<Label>("kill-popup-bonus");
            _killPopupVictim = _root.Q<Label>("kill-popup-victim");
            _killPopupBar = _root.Q<SlantedBarElement>("kill-popup-bar");

            _leaderboardOverlay = _root.Q<VisualElement>("leaderboard-overlay");
            _leaderboardRows = _root.Q<VisualElement>("leaderboard-rows");
            _lbScanBeam = _root.Q<VisualElement>("lb-scan-beam");

            _pauseBackdrop = _root.Q<VisualElement>("pause-backdrop");
            _pauseScanBeam = _root.Q<VisualElement>("pause-scan-beam");
            _pauseSlotsContainer = _root.Q<ScrollView>("pause-slots-container");
            _pauseResumeBtn = _root.Q<Button>("pause-resume-btn");
            _pauseHangarBtn = _root.Q<Button>("pause-hangar-btn");
            _pauseCancelSwapsBtn = _root.Q<Button>("pause-cancel-swaps-btn");
            _pauseDisconnectBtn = _root.Q<Button>("pause-disconnect-btn");
            _pauseQuitBtn = _root.Q<Button>("pause-quit-btn");

            _pauseAudioMuteBtn = _root.Q<Button>("pause-audio-mute-btn");
            _pauseVolMaster = _root.Q<Slider>("pause-vol-master");
            _pauseVolSfx = _root.Q<Slider>("pause-vol-sfx");
            _pauseVolEngines = _root.Q<Slider>("pause-vol-engines");
            _pauseVolUi = _root.Q<Slider>("pause-vol-ui");
            _pauseVolAmbience = _root.Q<Slider>("pause-vol-ambience");
            _pauseVolMasterPct = _root.Q<Label>("pause-vol-master-pct");
            _pauseVolSfxPct = _root.Q<Label>("pause-vol-sfx-pct");
            _pauseVolEnginesPct = _root.Q<Label>("pause-vol-engines-pct");
            _pauseVolUiPct = _root.Q<Label>("pause-vol-ui-pct");
            _pauseVolAmbiencePct = _root.Q<Label>("pause-vol-ambience-pct");
            BindAudioMixerControls();

            // Insert Painter2D KiroshiVisor behind HUD panels
            if (_hudLayer != null && _visor == null)
            {
                _visor = new KiroshiVisorElement();
                _hudLayer.Insert(0, _visor);
            }

            // Initialize Lobby field values from ConnectionUI
            if (_connectionUi != null)
            {
                if (_callsignInput != null)
                    _callsignInput.SetValueWithoutNotify(ConnectionUI.LocalPlayerName);
                if (_ipInput != null)
                    _ipInput.SetValueWithoutNotify(_connectionUi.ServerAddress);
                if (_portInput != null)
                    _portInput.SetValueWithoutNotify(_connectionUi.ServerPort.ToString());
            }

            if (_callsignInput != null)
            {
                _callsignInput.RegisterValueChangedCallback(evt =>
                {
                    if (_connectionUi != null)
                        _connectionUi.SetLocalPlayerName(evt.newValue);
                });
            }

            if (_ipInput != null)
            {
                _ipInput.RegisterValueChangedCallback(evt => SyncEndpointFromInputs());
            }

            if (_portInput != null)
            {
                _portInput.RegisterValueChangedCallback(evt => SyncEndpointFromInputs());
            }

            // Main Menu 3-Option Navigation (Host / Join / Quit)
            BindHoverCue(_mmHostBtn);
            BindHoverCue(_mmJoinBtn);
            BindHoverCue(_mmQuitBtn);
            BindHoverCue(_mmConfirmConnectBtn);
            BindHoverCue(_mmBackBtn);
            BindHoverCue(_hangarStartMatchBtn);
            BindHoverCue(_hangarSpawnBtn);
            BindHoverCue(_hangarDisconnectBtn);

            if (_mmHostBtn != null)
                _mmHostBtn.clicked += () => OpenMainMenuConnectPanel(hostMode: true);
            if (_mmJoinBtn != null)
                _mmJoinBtn.clicked += () => OpenMainMenuConnectPanel(hostMode: false);
            if (_mmQuitBtn != null)
                _mmQuitBtn.clicked += QuitApplication;
            if (_mmBackBtn != null)
                _mmBackBtn.clicked += CloseMainMenuConnectPanel;

            if (_mmConfirmConnectBtn != null)
            {
                _mmConfirmConnectBtn.clicked += () =>
                {
                    SyncEndpointFromInputs();
                    if (_callsignInput != null && _connectionUi != null)
                        _connectionUi.SetLocalPlayerName(_callsignInput.value);
                    OnUiSoundCue?.Invoke("select");
                    _spawnRequestPending = false;
                    if (_mmHostMode)
                        _connectionUi?.StartHost();
                    else
                        _connectionUi?.StartClient(_ipInput != null ? _ipInput.value : null);
                };
            }

            if (_hangarStartMatchBtn != null)
            {
                _hangarStartMatchBtn.clicked += () =>
                {
                    NetworkMatchLobby lobby = NetworkMatchLobby.Active;
                    if (lobby != null && lobby.IsLocalPlayerHost && !lobby.MatchStarted)
                    {
                        OnUiSoundCue?.Invoke("select");
                        lobby.StartMatchServerRpc();
                    }
                };
            }

            if (_hangarSpawnBtn != null)
            {
                _hangarSpawnBtn.clicked += () =>
                {
                    NetworkMatchLobby lobby = NetworkMatchLobby.Active;
                    if (lobby != null && lobby.MatchStarted && !lobby.IsLocalPlayerDeployed)
                    {
                        OnUiSoundCue?.Invoke("select");
                        _spawnRequestPending = true;
                        lobby.RequestSpawnServerRpc(ConnectionUI.SelectedJetId, ConnectionUI.LocalPlayerName);
                        RefreshHangarLobbyState();
                    }
                };
            }

            if (_hangarDisconnectBtn != null)
            {
                _hangarDisconnectBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("menu_close");
                    _spawnRequestPending = false;
                    CloseMainMenuConnectPanel();
                    _connectionUi?.StopConnections();
                };
            }

            BuildHangarJetCards();
            BindArenaButton(_arenaNightBtn,  ConnectionUI.SceneNight);
            BindArenaButton(_arenaDayBtn,    ConnectionUI.SceneDay);
            BindArenaButton(_arenaSunsetBtn, ConnectionUI.SceneSunset);
            RefreshArenaSelectorUi();

            if (_chatSendBtn != null)
                _chatSendBtn.clicked += SubmitChat;

            if (_chatInput != null)
            {
                _chatInput.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                    {
                        SubmitChat();
                        evt.StopPropagation();
                    }
                });
            }

            if (_pauseResumeBtn != null)
            {
                _pauseResumeBtn.clicked += () =>
                {
                    SetPauseMenuOpen(false);
                    OnUiSoundCue?.Invoke("menu_close");
                };
            }

            if (_pauseHangarBtn != null)
            {
                _pauseHangarBtn.clicked += () =>
                {
                    SetPauseMenuOpen(false);
                    SetLeaderboardOpen(false);
                    _spawnRequestPending = false;
                    OnUiSoundCue?.Invoke("menu_close");
                    NetworkMatchLobby.Active?.RequestReturnToHangarServerRpc();
                };
            }

            if (_pauseCancelSwapsBtn != null)
            {
                _pauseCancelSwapsBtn.clicked += () =>
                {
                    _cachedLoadout?.ClearPendingRespawnAbilitiesServerRpc();
                    OnUiSoundCue?.Invoke("select");
                };
            }

            if (_pauseDisconnectBtn != null)
            {
                _pauseDisconnectBtn.clicked += () =>
                {
                    SetPauseMenuOpen(false);
                    SetLeaderboardOpen(false);
                    _connectionUi?.StopConnections();
                    OnUiSoundCue?.Invoke("menu_close");
                };
            }

            if (_pauseQuitBtn != null)
                _pauseQuitBtn.clicked += QuitApplication;
        }

        private void BindHoverCue(VisualElement el)
        {
            if (el == null) return;
            el.RegisterCallback<PointerEnterEvent>(_ => OnUiSoundCue?.Invoke("hover"));
        }

        private void OpenMainMenuConnectPanel(bool hostMode)
        {
            _mmHostMode = hostMode;
            OnUiSoundCue?.Invoke("menu_open");
            _mmPrimaryStack?.AddToClassList("hidden");
            _mmConnectPanel?.RemoveFromClassList("hidden");

            if (_mmConnectTitle != null)
                _mmConnectTitle.text = hostMode ? "/// HOST NEW SERVER" : "/// JOIN EXISTING SERVER";
            if (_mmConfirmConnectBtn != null)
                _mmConfirmConnectBtn.text = hostMode ? "LAUNCH SERVER" : "CONNECT TO SERVER";
            if (_ipInput != null)
                _ipInput.EnableInClassList("hidden", hostMode);
        }

        private void CloseMainMenuConnectPanel()
        {
            OnUiSoundCue?.Invoke("menu_close");
            _mmConnectPanel?.AddToClassList("hidden");
            _mmPrimaryStack?.RemoveFromClassList("hidden");
        }

        private void BuildHangarJetCards()
        {
            if (_hangarJetRow == null)
                return;

            _hangarJetRow.Clear();
            _jetCards.Clear();

            AircraftCatalogSO catalog = AircraftCatalogSO.LoadDefault();
            if (catalog == null || catalog.Jets == null || catalog.Jets.Length == 0)
                return;

            for (int i = 0; i < catalog.Jets.Length; i++)
            {
                AircraftCatalogSO.JetEntry entry = catalog.Jets[i];
                VisualElement card = new VisualElement();
                card.AddToClassList("jet-card");
                if (i == catalog.Jets.Length - 1)
                    card.AddToClassList("jet-card--last");
                card.style.borderLeftColor = entry.AccentColor;

                VisualElement header = new VisualElement();
                header.AddToClassList("jet-card-header");
                Label title = new Label(entry.DisplayName);
                title.AddToClassList("cp-heading");
                title.style.fontSize = 13;
                title.style.color = new Color(0.95f, 0.98f, 1f);
                VisualElement swatch = new VisualElement();
                swatch.AddToClassList("jet-swatch");
                swatch.style.backgroundColor = entry.AccentColor;
                header.Add(title);
                header.Add(swatch);
                card.Add(header);

                Label desig = new Label(entry.Designation);
                desig.AddToClassList("cp-micro-bold");
                desig.style.color = entry.SecondaryColor;
                card.Add(desig);

                Label desc = new Label(entry.Description);
                desc.AddToClassList("jet-card-desc");
                card.Add(desc);

                string jetId = entry.JetId;
                card.RegisterCallback<PointerEnterEvent>(_ => OnUiSoundCue?.Invoke("hover"));
                card.RegisterCallback<ClickEvent>(_ =>
                {
                    OnUiSoundCue?.Invoke("select");
                    if (_connectionUi == null)
                        _connectionUi = FindFirstObjectByType<ConnectionUI>();
                    _connectionUi?.SetSelectedJetId(jetId);
                    RefreshJetCardsState();
                });

                _hangarJetRow.Add(card);
                _jetCards.Add((jetId, card));
            }

            RefreshJetCardsState();
        }

        private void RefreshJetCardsState()
        {
            string selected = ConnectionUI.SelectedJetId;
            for (int i = 0; i < _jetCards.Count; i++)
            {
                bool isSelected = string.Equals(_jetCards[i].JetId, selected, StringComparison.OrdinalIgnoreCase);
                _jetCards[i].Card.EnableInClassList("is-selected", isSelected);
            }
        }

        private void RefreshHangarLobbyState()
        {
            NetworkMatchLobby lobby = NetworkMatchLobby.Active;
            bool hasLobby = lobby != null && lobby.IsSpawned;
            bool isHost = hasLobby && lobby.IsLocalPlayerHost;
            bool matchStarted = hasLobby && lobby.MatchStarted;
            string activeArena = hasLobby ? lobby.SelectedArenaScene : ConnectionUI.SelectedArenaSceneName;

            if (_hangarMatchStateLabel != null)
            {
                _hangarMatchStateLabel.text = matchStarted ? "MATCH LIVE // CLEARED TO SPAWN" : "WAITING FOR HOST TO START";
                _hangarMatchStateLabel.style.color = matchStarted ? new Color(0.18f, 0.90f, 0.62f) : new Color(1f, 0.23f, 0.36f);
            }

            if (_lobbyStatusPill != null)
            {
                ushort port = _connectionUi != null ? _connectionUi.ServerPort : (ushort)7770;
                _lobbyStatusPill.text = $"{ConnectionUI.GetArenaDisplayName(activeArena)} // PORT {port}";
            }

            // Host-only arena settings vs Client read-only sector badge
            _hangarHostPanel?.EnableInClassList("hidden", !isHost);
            _hangarClientSectorBox?.EnableInClassList("hidden", isHost);

            if (_hangarClientSectorLabel != null)
                _hangarClientSectorLabel.text = $"VICTORIA BAY // {ConnectionUI.GetArenaDisplayName(activeArena)}";

            _arenaNightBtn?.SetEnabled(isHost && !matchStarted);
            _arenaDayBtn?.SetEnabled(isHost && !matchStarted);
            _arenaSunsetBtn?.SetEnabled(isHost && !matchStarted);
            _arenaNightBtn?.EnableInClassList("is-selected", activeArena == ConnectionUI.SceneNight);
            _arenaDayBtn?.EnableInClassList("is-selected", activeArena == ConnectionUI.SceneDay);
            _arenaSunsetBtn?.EnableInClassList("is-selected", activeArena == ConnectionUI.SceneSunset);

            if (_hangarStartMatchBtn != null)
            {
                _hangarStartMatchBtn.SetEnabled(isHost && !matchStarted);
                _hangarStartMatchBtn.text = matchStarted ? "MATCH IN PROGRESS" : "START MATCH // OPEN AIRSPACE";
            }

            if (_hangarSpawnBtn != null)
            {
                bool canSpawn = matchStarted && !_spawnRequestPending;
                _hangarSpawnBtn.SetEnabled(canSpawn);
                _hangarSpawnBtn.EnableInClassList("cp-btn--spawn-locked", !canSpawn);
                if (!matchStarted)
                    _hangarSpawnBtn.text = "WAITING FOR HOST TO START...";
                else if (_spawnRequestPending)
                    _hangarSpawnBtn.text = "DEPLOYING AIRCRAFT...";
                else
                    _hangarSpawnBtn.text = "SPAWN // DEPLOY TO VICTORIA BAY";
            }

            RefreshConnectedPlayersRoster(lobby);
            RefreshJetCardsState();
        }

        private void RefreshConnectedPlayersRoster(NetworkMatchLobby lobby)
        {
            if (_hangarPlayersScroll == null)
                return;

            if (lobby == null || !lobby.IsSpawned)
            {
                if (_hangarPlayerCountLabel != null)
                    _hangarPlayerCountLabel.text = "CONNECTING...";
                return;
            }

            int count = lobby.Players.Count;
            if (_hangarPlayerCountLabel != null)
                _hangarPlayerCountLabel.text = $"{count} PILOT{(count == 1 ? "" : "S")} ONLINE";

            int localClientId = (_networkManager != null && _networkManager.ClientManager != null && _networkManager.ClientManager.Connection != null)
                ? _networkManager.ClientManager.Connection.ClientId
                : -999;

            System.Text.StringBuilder hash = new System.Text.StringBuilder(128);
            hash.Append(localClientId).Append('|').Append(count);
            for (int i = 0; i < count; i++)
            {
                var p = lobby.Players[i];
                hash.Append(';').Append(p.ClientId).Append(':').Append(p.PlayerName)
                    .Append(':').Append(p.SelectedJetId).Append(':').Append(p.IsHost ? 1 : 0)
                    .Append(':').Append(p.IsDeployed ? 1 : 0);
            }

            string nextHash = hash.ToString();
            if (nextHash == _lastRosterHash)
                return;
            _lastRosterHash = nextHash;

            _hangarPlayersScroll.Clear();
            for (int i = 0; i < count; i++)
            {
                NetworkMatchLobby.LobbyPlayerEntry p = lobby.Players[i];
                bool isLocal = p.ClientId == localClientId;

                VisualElement row = new VisualElement();
                row.AddToClassList("roster-row");
                if (isLocal)
                    row.AddToClassList("roster-row--local");

                VisualElement pilotCol = new VisualElement();
                pilotCol.AddToClassList("roster-pilot-col");

                VisualElement nameLine = new VisualElement();
                nameLine.AddToClassList("roster-name-line");
                Label nameLbl = new Label(isLocal ? $"{p.PlayerName} (YOU)" : p.PlayerName);
                nameLbl.AddToClassList("cp-micro-bold");
                nameLbl.style.color = isLocal ? new Color(0.99f, 0.93f, 0.04f) : new Color(0.95f, 0.98f, 1f);
                nameLine.Add(nameLbl);

                if (p.IsHost)
                {
                    Label hostTag = new Label("HOST");
                    hostTag.AddToClassList("roster-host-tag");
                    nameLine.Add(hostTag);
                }

                Label jetLbl = new Label(AircraftCatalogSO.GetDisplayNameStatic(p.SelectedJetId));
                jetLbl.AddToClassList("cp-micro");
                jetLbl.style.color = new Color(0.55f, 0.78f, 0.88f);

                pilotCol.Add(nameLine);
                pilotCol.Add(jetLbl);
                row.Add(pilotCol);

                Label statusBadge = new Label(p.IsDeployed ? "IN FLIGHT" : "IN HANGAR");
                statusBadge.AddToClassList("roster-status-badge");
                if (p.IsDeployed)
                    statusBadge.AddToClassList("roster-status-badge--deployed");
                row.Add(statusBadge);

                _hangarPlayersScroll.Add(row);
            }
        }

        private void BindArenaButton(Button btn, string sceneName)
        {
            if (btn == null)
                return;

            btn.RegisterCallback<PointerEnterEvent>(_ => OnUiSoundCue?.Invoke("hover"));
            btn.clicked += () =>
            {
                NetworkMatchLobby lobby = NetworkMatchLobby.Active;
                if (lobby != null && (!lobby.IsLocalPlayerHost || lobby.MatchStarted))
                    return;

                OnUiSoundCue?.Invoke("select");
                if (_connectionUi == null)
                    _connectionUi = FindFirstObjectByType<ConnectionUI>();
                _connectionUi?.SelectArenaScene(sceneName, previewInLobby: false);
                RefreshArenaSelectorUi();
            };
        }

        private void RefreshArenaSelectorUi()
        {
            NetworkMatchLobby lobby = NetworkMatchLobby.Active;
            string cur = (lobby != null && lobby.IsSpawned) ? lobby.SelectedArenaScene : ConnectionUI.SelectedArenaSceneName;
            _arenaNightBtn?.EnableInClassList("is-selected", cur == ConnectionUI.SceneNight);
            _arenaDayBtn?.EnableInClassList("is-selected", cur == ConnectionUI.SceneDay);
            _arenaSunsetBtn?.EnableInClassList("is-selected", cur == ConnectionUI.SceneSunset);

            if (_lobbyStatusPill != null)
            {
                ushort port = _connectionUi != null ? _connectionUi.ServerPort : (ushort)7770;
                _lobbyStatusPill.text = $"{ConnectionUI.GetArenaDisplayName(cur)} // PORT {port}";
            }
        }

        private void BindAudioMixerControls()
        {
            BindAudioSlider(_pauseVolMaster,   _pauseVolMasterPct,   AirCroftAudioBus.Master);
            BindAudioSlider(_pauseVolSfx,      _pauseVolSfxPct,      AirCroftAudioBus.Sfx);
            BindAudioSlider(_pauseVolEngines,  _pauseVolEnginesPct,  AirCroftAudioBus.Engines);
            BindAudioSlider(_pauseVolUi,       _pauseVolUiPct,       AirCroftAudioBus.Ui);
            BindAudioSlider(_pauseVolAmbience, _pauseVolAmbiencePct, AirCroftAudioBus.Ambience);

            if (_pauseAudioMuteBtn != null)
            {
                _pauseAudioMuteBtn.clicked += () =>
                {
                    AirCroftAudioManager mgr = AirCroftAudioManager.EnsureInstance();
                    if (mgr == null) return;
                    mgr.SetMuted(!mgr.IsMuted);
                    RefreshAudioMixerUi();
                    if (!mgr.IsMuted)
                        OnUiSoundCue?.Invoke("select");
                };
            }

            RefreshAudioMixerUi();
        }

        private void BindAudioSlider(Slider slider, Label pctLabel, AirCroftAudioBus bus)
        {
            if (slider == null)
                return;

            slider.RegisterValueChangedCallback(evt =>
            {
                AirCroftAudioManager mgr = AirCroftAudioManager.EnsureInstance();
                if (mgr != null)
                    mgr.SetBusVolume(bus, Mathf.Clamp01(evt.newValue * 0.01f));
                if (pctLabel != null)
                    pctLabel.text = $"{Mathf.RoundToInt(evt.newValue)}%";
            });
        }

        private void RefreshAudioMixerUi()
        {
            AirCroftAudioManager mgr = AirCroftAudioManager.EnsureInstance();
            if (mgr == null)
                return;

            SyncAudioSlider(_pauseVolMaster,   _pauseVolMasterPct,   mgr.GetBusVolume(AirCroftAudioBus.Master));
            SyncAudioSlider(_pauseVolSfx,      _pauseVolSfxPct,      mgr.GetBusVolume(AirCroftAudioBus.Sfx));
            SyncAudioSlider(_pauseVolEngines,  _pauseVolEnginesPct,  mgr.GetBusVolume(AirCroftAudioBus.Engines));
            SyncAudioSlider(_pauseVolUi,       _pauseVolUiPct,       mgr.GetBusVolume(AirCroftAudioBus.Ui));
            SyncAudioSlider(_pauseVolAmbience, _pauseVolAmbiencePct, mgr.GetBusVolume(AirCroftAudioBus.Ambience));

            if (_pauseAudioMuteBtn != null)
            {
                bool muted = mgr.IsMuted;
                _pauseAudioMuteBtn.text = muted ? "AUDIO: MUTED" : "AUDIO: ACTIVE";
                _pauseAudioMuteBtn.EnableInClassList("pause-mute-btn--muted", muted);
            }
        }

        private static void SyncAudioSlider(Slider slider, Label pctLabel, float normalized01)
        {
            int pct = Mathf.RoundToInt(Mathf.Clamp01(normalized01) * 100f);
            if (slider != null)
                slider.SetValueWithoutNotify(pct);
            if (pctLabel != null)
                pctLabel.text = $"{pct}%";
        }

        private void QuitApplication()
        {
            OnUiSoundCue?.Invoke("menu_close");
            SetPauseMenuOpen(false);
            SetLeaderboardOpen(false);
            _connectionUi?.StopConnections();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void SyncEndpointFromInputs()
        {
            if (_connectionUi == null)
                return;

            string ip = _ipInput != null ? _ipInput.value : _connectionUi.ServerAddress;
            ushort port = _connectionUi.ServerPort;
            if (_portInput != null && ushort.TryParse(_portInput.value, out ushort parsed))
                port = parsed;
            _connectionUi.SetServerEndpoint(ip, port);
            if (_lobbyStatusPill != null)
                _lobbyStatusPill.text = $"{ConnectionUI.GetArenaDisplayName(ConnectionUI.SelectedArenaSceneName)} // PORT {port}";
        }

        private void Update()
        {
            if (_root == null)
                return;

            EnsureNetworkRefs();
            TryBuildLoadoutAndPauseMenus();

            bool connected = _networkManager != null && (_networkManager.IsServerStarted || _networkManager.IsClientStarted);
            bool isDeployed = connected && NetworkAircraft.LocalPlayer != null && NetworkAircraft.LocalPlayer.IsSpawned;
            if (isDeployed)
                _spawnRequestPending = false;

            bool typingChat = IsAnyTextFieldFocused();
            Keyboard kb = Keyboard.current;

            if (!connected)
            {
                _spawnRequestPending = false;
                SetPauseMenuOpen(false);
                SetLeaderboardOpen(false);
                _mainMenuScreen?.RemoveFromClassList("hidden");
                _lobbyScreen?.AddToClassList("hidden");
                _hudLayer?.AddToClassList("hidden");
            }
            else if (!isDeployed)
            {
                SetPauseMenuOpen(false);
                SetLeaderboardOpen(false);
                _mainMenuScreen?.AddToClassList("hidden");
                _lobbyScreen?.RemoveFromClassList("hidden");
                _hudLayer?.AddToClassList("hidden");
                RefreshLobbyCardsState();
                RefreshHangarLobbyState();
            }
            else
            {
                _mainMenuScreen?.AddToClassList("hidden");
                _lobbyScreen?.AddToClassList("hidden");
                _hudLayer?.RemoveFromClassList("hidden");

                if (kb != null && Application.isFocused)
                {
                    if (kb.escapeKey.wasPressedThisFrame)
                    {
                        if (typingChat)
                        {
                            _root.panel?.focusController?.focusedElement?.Blur();
                            typingChat = false;
                        }
                        else
                        {
                            SetPauseMenuOpen(!_isPauseMenuOpen);
                            OnUiSoundCue?.Invoke(_isPauseMenuOpen ? "menu_open" : "menu_close");
                        }
                    }
                    else if (!typingChat && !_isPauseMenuOpen && kb.tKey.wasPressedThisFrame && _chatInput != null)
                    {
                        _chatInput.Focus();
                        typingChat = true;
                    }

                    bool tabHeldNow = !_isPauseMenuOpen && !typingChat && kb.tabKey.isPressed;
                    if (tabHeldNow != _tabHeld)
                    {
                        _tabHeld = tabHeldNow;
                        SetLeaderboardOpen(tabHeldNow);
                    }
                }
                else if (_tabHeld)
                {
                    _tabHeld = false;
                    SetLeaderboardOpen(false);
                }

                if (_isLeaderboardOpen)
                    RefreshLeaderboardRows();

                UpdateFeedAndChat();
                UpdateFlightHud(_isLeaderboardOpen);
                if (_isPauseMenuOpen)
                    RefreshPauseMenuState();
            }

            bool pointerOverUi = _isPauseMenuOpen || !connected || IsPointerOverInteractiveElement();
            ConnectionUI.SetExternalUiState(pointerOverUi, typingChat, _isPauseMenuOpen);
        }

        private bool IsAnyTextFieldFocused()
        {
            Focusable focused = _root?.panel?.focusController?.focusedElement;
            if (focused == null)
                return false;
            return focused is TextField || focused is TextInputBaseField<string>;
        }

        private bool IsPointerOverInteractiveElement()
        {
            if (_root?.panel == null || Mouse.current == null)
                return _isPauseMenuOpen;

            Vector2 mp = Mouse.current.position.ReadValue();
            Vector2 topLeftScreen = new Vector2(mp.x, Screen.height - mp.y);
            Vector2 panelPos = RuntimePanelUtils.ScreenToPanel(_root.panel, topLeftScreen);
            VisualElement picked = _root.panel.Pick(panelPos);
            return picked != null && picked.pickingMode == PickingMode.Position;
        }

        private void EnsureNetworkRefs()
        {
            if (_networkManager == null)
                _networkManager = FindFirstObjectByType<NetworkManager>();
            if (_networkManager == null)
                _networkManager = InstanceFinder.NetworkManager;
            if (_matchFeed == null)
                _matchFeed = FindFirstObjectByType<NetworkMatchFeed>();
        }

        private AbilityRegistrySO ResolveRegistry()
        {
            if (_connectionUi != null && _connectionUi.AbilityRegistry != null)
                return _connectionUi.AbilityRegistry;
            if (_cachedLoadout != null && _cachedLoadout.Registry != null)
                return _cachedLoadout.Registry;
            return null;
        }

        private void TryBuildLoadoutAndPauseMenus()
        {
            AbilityRegistrySO reg = ResolveRegistry();
            if (reg == null)
                return;

            reg.FillAbilitiesForSlot(AbilitySlotType.BasicFire, _basicChoices);
            reg.FillAbilitiesForSlot(AbilitySlotType.SecondaryFire, _secondaryChoices);
            reg.FillAbilitiesForSlot(AbilitySlotType.Tactical, _tacticalChoices);
            reg.FillAbilitiesForSlot(AbilitySlotType.Ultimate, _ultimateChoices);

            if (string.IsNullOrEmpty(ConnectionUI.SelectedSecondaryAbilityId) && _secondaryChoices.Count > 0)
            {
                ConnectionUI.SetSelectedAbilityIds(
                    _secondaryChoices[0].AbilityId,
                    _tacticalChoices.Count > 0 ? _tacticalChoices[0].AbilityId : string.Empty,
                    _ultimateChoices.Count > 0 ? _ultimateChoices[0].AbilityId : string.Empty);
            }

            if ((!_loadoutBuilt || (_lobbyLoadoutScroll != null && _lobbyLoadoutScroll.contentContainer.childCount == 0)) && _lobbyLoadoutScroll != null && _secondaryChoices.Count > 0)
            {
                BuildLobbyLoadoutUi();
                BuildQuickTestStrips();
                _loadoutBuilt = true;
            }

            if ((!_pauseBuilt || (_pauseSlotsContainer != null && _pauseSlotsContainer.contentContainer.childCount == 0)) && _pauseSlotsContainer != null && _secondaryChoices.Count > 0)
            {
                BuildPauseMenuUi();
                _pauseBuilt = true;
            }
        }

        private void BuildLobbyLoadoutUi()
        {
            _lobbyLoadoutScroll.Clear();
            _lobbyCards.Clear();

            AddLobbySlotSection("/// [RMB] SECONDARY FIRE", AbilitySlotType.SecondaryFire, _secondaryChoices, Cyan, string.Empty);
            AddLobbySlotSection("/// [SPC] TACTICAL THRUST", AbilitySlotType.Tactical, _tacticalChoices, Yellow, "loadout-card--yellow");
            AddLobbySlotSection("/// [E] ULTIMATE SYSTEM", AbilitySlotType.Ultimate, _ultimateChoices, Crimson, "loadout-card--crimson");
            RefreshLobbyCardsState();

            if (_secondaryChoices.Count > 0)
                InspectAbility(AbilitySlotType.SecondaryFire, _secondaryChoices[0], Cyan);
        }

        private void AddLobbySlotSection(
            string title,
            AbilitySlotType slot,
            List<AbilityDefinitionSO> choices,
            Color accent,
            string variantClass)
        {
            VisualElement group = new VisualElement();
            group.AddToClassList("slot-group");

            Label hdr = new Label(title);
            hdr.AddToClassList("slot-group-header");
            hdr.style.color = accent;
            group.Add(hdr);

            VisualElement grid = new VisualElement();
            grid.AddToClassList("slot-cards-grid");
            group.Add(grid);

            for (int i = 0; i < choices.Count; i++)
            {
                AbilityDefinitionSO def = choices[i];
                VisualElement card = new VisualElement();
                card.pickingMode = PickingMode.Position;
                card.AddToClassList("loadout-card");
                if (!string.IsNullOrEmpty(variantClass))
                    card.AddToClassList(variantClass);

                VisualElement topRow = new VisualElement();
                topRow.pickingMode = PickingMode.Ignore;
                topRow.AddToClassList("loadout-card-top");

                Label badge = new Label(slot == AbilitySlotType.SecondaryFire ? "RMB" : slot == AbilitySlotType.Tactical ? "SPC" : "E");
                badge.pickingMode = PickingMode.Ignore;
                badge.AddToClassList("loadout-card-badge");

                Label tag = new Label(ConnectionUI.GetShortAbilityLabel(def.DisplayName).ToUpperInvariant());
                tag.pickingMode = PickingMode.Ignore;
                tag.AddToClassList("cp-micro");

                topRow.Add(badge);
                topRow.Add(tag);

                VisualElement mainRow = new VisualElement();
                mainRow.pickingMode = PickingMode.Ignore;
                mainRow.AddToClassList("loadout-card-main");

                VisualElement glyphWrap = new VisualElement();
                glyphWrap.pickingMode = PickingMode.Ignore;
                glyphWrap.AddToClassList("card-glyph-box");
                AbilityGlyphElement glyph = new AbilityGlyphElement();
                glyph.SetGlyph(def.AbilityId, accent);
                glyph.style.width = 24;
                glyph.style.height = 24;
                glyphWrap.Add(glyph);

                Label nameLbl = new Label(def.DisplayName);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("cp-label");
                nameLbl.style.flexShrink = 1;

                mainRow.Add(glyphWrap);
                mainRow.Add(nameLbl);

                card.Add(topRow);
                card.Add(mainRow);

                string abilityId = def.AbilityId;
                AbilityDefinitionSO capturedDef = def;
                Color capturedAccent = accent;
                card.RegisterCallback<ClickEvent>(_ =>
                {
                    SelectPreJoinAbility(slot, abilityId);
                    InspectAbility(slot, capturedDef, capturedAccent);
                    FlashCard(card);
                    OnUiSoundCue?.Invoke("select");
                });
                card.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    InspectAbility(slot, capturedDef, capturedAccent);
                    OnUiSoundCue?.Invoke("hover");
                });

                grid.Add(card);
                _lobbyCards.Add(new LoadoutCardRef { Slot = slot, AbilityId = abilityId, Card = card, Badge = badge });
            }

            _lobbyLoadoutScroll.Add(group);
        }

        private void SelectPreJoinAbility(AbilitySlotType slot, string abilityId)
        {
            string sec = ConnectionUI.SelectedSecondaryAbilityId;
            string tac = ConnectionUI.SelectedTacticalAbilityId;
            string ult = ConnectionUI.SelectedUltimateAbilityId;

            switch (slot)
            {
                case AbilitySlotType.SecondaryFire: sec = abilityId; break;
                case AbilitySlotType.Tactical: tac = abilityId; break;
                case AbilitySlotType.Ultimate: ult = abilityId; break;
            }

            ConnectionUI.SetSelectedAbilityIds(sec, tac, ult);
            RefreshLobbyCardsState();
        }

        private void RefreshLobbyCardsState()
        {
            for (int i = 0; i < _lobbyCards.Count; i++)
            {
                LoadoutCardRef c = _lobbyCards[i];
                string selectedId = c.Slot switch
                {
                    AbilitySlotType.SecondaryFire => ConnectionUI.SelectedSecondaryAbilityId,
                    AbilitySlotType.Tactical => ConnectionUI.SelectedTacticalAbilityId,
                    AbilitySlotType.Ultimate => ConnectionUI.SelectedUltimateAbilityId,
                    _ => string.Empty
                };

                bool selected = c.AbilityId == selectedId;
                c.Card.EnableInClassList("loadout-card--selected", selected);
                c.Badge.text = selected
                    ? "EQUIPPED"
                    : (c.Slot == AbilitySlotType.SecondaryFire ? "RMB" : c.Slot == AbilitySlotType.Tactical ? "SPC" : "E");
            }

            if (_lobbySummaryText != null)
            {
                string sec = ResolveAbilityName(ConnectionUI.SelectedSecondaryAbilityId, "Secondary");
                string tac = ResolveAbilityName(ConnectionUI.SelectedTacticalAbilityId, "Tactical");
                string ult = ResolveAbilityName(ConnectionUI.SelectedUltimateAbilityId, "Ultimate");
                _lobbySummaryText.text = $"DECK // AUTOCANNON  //  {sec.ToUpperInvariant()}  //  {tac.ToUpperInvariant()}  //  {ult.ToUpperInvariant()}";
            }
        }

        private void BuildHudSlots()
        {
            if (_abilityDockRow == null)
                return;

            _abilityDockRow.Clear();
            string[] keys = { "LMB", "RMB", "SPC", "E" };
            string[] names = { "AUTOCANNON", "SECONDARY", "TACTICAL", "ULTIMATE" };

            for (int i = 0; i < NetworkAbilityLoadout.SlotCount; i++)
            {
                VisualElement card = new VisualElement();
                card.pickingMode = PickingMode.Ignore;
                card.AddToClassList("hud-slot-card");

                VisualElement top = new VisualElement();
                top.pickingMode = PickingMode.Ignore;
                top.AddToClassList("hud-slot-top");

                Label keyLbl = new Label(keys[i]);
                keyLbl.pickingMode = PickingMode.Ignore;
                keyLbl.AddToClassList("hud-slot-key");

                Label statusLbl = new Label("READY");
                statusLbl.pickingMode = PickingMode.Ignore;
                statusLbl.AddToClassList("hud-slot-status");

                top.Add(keyLbl);
                top.Add(statusLbl);

                VisualElement mid = new VisualElement();
                mid.pickingMode = PickingMode.Ignore;
                mid.AddToClassList("hud-slot-mid");

                AbilityGlyphElement glyph = new AbilityGlyphElement();
                glyph.AddToClassList("hud-slot-glyph");
                glyph.SetGlyph(string.Empty, Cyan);

                Label nameLbl = new Label(names[i]);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("cp-label");

                mid.Add(glyph);
                mid.Add(nameLbl);

                SlantedBarElement bar = new SlantedBarElement
                {
                    SegmentCount = 10,
                    FillFraction = 1f,
                    ActiveColor = Cyan,
                    SkewPixels = 3f,
                    GapPixels = 3f
                };
                bar.style.height = 7;

                Label footerLbl = new Label(string.Empty);
                footerLbl.pickingMode = PickingMode.Ignore;
                footerLbl.AddToClassList("hud-slot-footer");

                card.Add(top);
                card.Add(mid);
                card.Add(bar);
                card.Add(footerLbl);
                _abilityDockRow.Add(card);

                _hudSlots[i] = new HudSlotRefs
                {
                    Root = card,
                    KeyLabel = keyLbl,
                    StatusLabel = statusLbl,
                    Glyph = glyph,
                    NameLabel = nameLbl,
                    Bar = bar,
                    FooterLabel = footerLbl
                };
            }
        }

        private void BuildQuickTestStrips()
        {
            if (_quickStripsContainer == null)
                return;

            // Live mid-flight ability switching is intentionally disabled; players swap via
            // Hangar Lobby before spawning or queue swaps in the ESC Pause Menu for next respawn.
            _quickStripsContainer.Clear();
            _quickStrips.Clear();
            _quickStripsContainer.AddToClassList("hidden");
        }

        private void AddQuickStrip(string prefix, AbilitySlotType slot, List<AbilityDefinitionSO> choices)
        {
            if (choices.Count <= 1)
                return;

            VisualElement row = new VisualElement();
            row.pickingMode = PickingMode.Position;
            row.AddToClassList("quick-strip-row");

            Label lbl = new Label(prefix);
            lbl.pickingMode = PickingMode.Ignore;
            lbl.AddToClassList("quick-strip-label");
            row.Add(lbl);

            List<QuickBtnRef> btns = new List<QuickBtnRef>(choices.Count);
            for (int i = 0; i < choices.Count; i++)
            {
                AbilityDefinitionSO opt = choices[i];
                string id = opt.AbilityId;
                Button b = new Button(() =>
                {
                    SelectPreJoinAbility(slot, id);
                    _cachedLoadout?.RequestSwapSlotAbilityServerRpc((byte)slot, id);
                    OnUiSoundCue?.Invoke("select");
                })
                {
                    text = ConnectionUI.GetShortAbilityLabel(opt.DisplayName)
                };
                b.AddToClassList("quick-strip-btn");
                row.Add(b);
                btns.Add(new QuickBtnRef { AbilityId = id, Button = b });
            }

            _quickStripsContainer.Add(row);
            _quickStrips.Add(new QuickStripRefs { Slot = slot, Buttons = btns });
        }

        private void BuildPauseMenuUi()
        {
            _pauseSlotsContainer.Clear();
            _pauseCards.Clear();
            _pauseSlotStatusLabels.Clear();

            AddPauseSlotGroup("BASIC [LMB]", AbilitySlotType.BasicFire, _basicChoices, 0);
            AddPauseSlotGroup("SECONDARY [RMB]", AbilitySlotType.SecondaryFire, _secondaryChoices, 1);
            AddPauseSlotGroup("TACTICAL [SPACE]", AbilitySlotType.Tactical, _tacticalChoices, 2);
            AddPauseSlotGroup("ULTIMATE [E]", AbilitySlotType.Ultimate, _ultimateChoices, 3);

            if (_secondaryChoices.Count > 0)
                InspectPauseAbility(AbilitySlotType.SecondaryFire, _secondaryChoices[0], Cyan);
        }

        private void AddPauseSlotGroup(string title, AbilitySlotType slot, List<AbilityDefinitionSO> choices, int delayIdx)
        {
            VisualElement wrap = new VisualElement();
            wrap.AddToClassList("pause-slot-row");
            wrap.AddToClassList($"pause-slot-delay-{Mathf.Clamp(delayIdx, 0, 3)}");

            VisualElement hdrRow = new VisualElement();
            hdrRow.style.flexDirection = FlexDirection.Row;
            hdrRow.style.alignItems = Align.Center;

            Label titleLbl = new Label(title);
            titleLbl.AddToClassList("cp-label");
            titleLbl.style.color = Yellow;
            titleLbl.style.marginRight = 14;

            Label statusLbl = new Label("NOW: -");
            statusLbl.AddToClassList("cp-micro-bold");
            statusLbl.style.color = Cyan;
            _pauseSlotStatusLabels.Add(statusLbl);

            hdrRow.Add(titleLbl);
            hdrRow.Add(statusLbl);
            wrap.Add(hdrRow);

            VisualElement grid = new VisualElement();
            grid.AddToClassList("pause-opt-grid");
            wrap.Add(grid);

            for (int i = 0; i < choices.Count; i++)
            {
                AbilityDefinitionSO opt = choices[i];
                string abilityId = opt.AbilityId;

                VisualElement card = new VisualElement();
                card.pickingMode = PickingMode.Position;
                card.AddToClassList("pause-opt-card");

                Label badge = new Label(string.Empty);
                badge.pickingMode = PickingMode.Ignore;
                badge.AddToClassList("cp-micro-bold");

                VisualElement nameRow = new VisualElement();
                nameRow.pickingMode = PickingMode.Ignore;
                nameRow.style.flexDirection = FlexDirection.Row;
                nameRow.style.alignItems = Align.Center;

                AbilityGlyphElement optGlyph = new AbilityGlyphElement();
                optGlyph.style.width = 18;
                optGlyph.style.height = 18;
                optGlyph.style.marginRight = 6;
                optGlyph.style.flexShrink = 0;
                Color slotCol = slot == AbilitySlotType.Ultimate ? Crimson : (slot == AbilitySlotType.Tactical ? Yellow : Cyan);
                optGlyph.SetGlyph(abilityId, slotCol);

                Label nameLbl = new Label(opt.DisplayName);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("cp-body");

                nameRow.Add(optGlyph);
                nameRow.Add(nameLbl);

                card.Add(badge);
                card.Add(nameRow);

                AbilityDefinitionSO capturedOpt = opt;
                Color capturedSlotCol = slotCol;

                card.RegisterCallback<PointerEnterEvent>(_ =>
                {
                    InspectPauseAbility(slot, capturedOpt, capturedSlotCol);
                    OnUiSoundCue?.Invoke("hover");
                });

                card.RegisterCallback<ClickEvent>(_ =>
                {
                    InspectPauseAbility(slot, capturedOpt, capturedSlotCol);
                    if (_cachedLoadout != null)
                    {
                        SelectPreJoinAbility(slot, abilityId);
                        _cachedLoadout.QueueNextRespawnAbilityServerRpc((byte)slot, abilityId);
                        FlashCard(card);
                        OnUiSoundCue?.Invoke("select");
                    }
                });

                grid.Add(card);
                _pauseCards.Add(new PauseOptRef { Slot = slot, AbilityId = abilityId, Card = card, Badge = badge });
            }

            _pauseSlotsContainer.Add(wrap);
        }

        private void RefreshPauseMenuState()
        {
            if (_cachedLoadout == null)
                return;

            for (int s = 0; s < _pauseSlotStatusLabels.Count; s++)
            {
                AbilityDefinitionSO activeDef = _cachedLoadout.GetSlotDefinition(s);
                string pendingId = _cachedLoadout.GetPendingRespawnAbilityId(s);
                string activeName = activeDef != null ? activeDef.DisplayName : "Empty";
                string nextPart = !string.IsNullOrEmpty(pendingId)
                    ? $"   ▸   NEXT RESPAWN: {ResolveAbilityName(pendingId, pendingId)}"
                    : string.Empty;
                _pauseSlotStatusLabels[s].text = $"NOW: {activeName}{nextPart}";
            }

            for (int i = 0; i < _pauseCards.Count; i++)
            {
                PauseOptRef opt = _pauseCards[i];
                int slotIdx = (int)opt.Slot;
                AbilityDefinitionSO activeDef = _cachedLoadout.GetSlotDefinition(slotIdx);
                string pendingId = _cachedLoadout.GetPendingRespawnAbilityId(slotIdx);

                bool isActive = activeDef != null && activeDef.AbilityId == opt.AbilityId;
                bool isQueued = !string.IsNullOrEmpty(pendingId) && pendingId == opt.AbilityId;

                opt.Card.EnableInClassList("pause-opt-card--queued", isQueued);
                opt.Card.EnableInClassList("pause-opt-card--active", !isQueued && isActive);

                if (isQueued)
                {
                    opt.Badge.text = "NEXT LIFE";
                    opt.Badge.style.color = Yellow;
                }
                else if (isActive)
                {
                    opt.Badge.text = "ACTIVE";
                    opt.Badge.style.color = Cyan;
                }
                else
                {
                    opt.Badge.text = string.Empty;
                }
            }

            if (_pauseCancelSwapsBtn != null)
                _pauseCancelSwapsBtn.EnableInClassList("hidden", !_cachedLoadout.HasAnyPendingRespawnSwaps());
        }

        public void SetPauseMenuOpen(bool open)
        {
            _isPauseMenuOpen = open;
            if (_pauseBackdrop == null || open == _wasPauseMenuOpen)
                return;

            _wasPauseMenuOpen = open;
            if (open)
            {
                RefreshAudioMixerUi();
                _pauseBackdrop.RemoveFromClassList("hidden");
                _pauseBackdrop.schedule.Execute(() =>
                {
                    if (_isPauseMenuOpen)
                    {
                        _pauseBackdrop.AddToClassList("is-open");
                        TriggerScanBeam(_pauseScanBeam);
                    }
                }).StartingIn(12);
            }
            else
            {
                _pauseBackdrop.RemoveFromClassList("is-open");
                _pauseBackdrop.schedule.Execute(() =>
                {
                    if (!_isPauseMenuOpen)
                        _pauseBackdrop.AddToClassList("hidden");
                }).StartingIn(210);
            }
        }

        public void SetLeaderboardOpen(bool open)
        {
            _isLeaderboardOpen = open;
            if (_leaderboardOverlay == null)
                return;

            if (open)
            {
                _lastLeaderboardHash = string.Empty;
                RefreshLeaderboardRows();
                if (_leaderboardOverlay.ClassListContains("hidden"))
                {
                    _leaderboardOverlay.RemoveFromClassList("hidden");
                    _leaderboardOverlay.schedule.Execute(() =>
                    {
                        if (_isLeaderboardOpen)
                        {
                            _leaderboardOverlay.AddToClassList("is-open");
                            TriggerScanBeam(_lbScanBeam);
                        }
                    }).StartingIn(12);
                }
                else
                {
                    _leaderboardOverlay.AddToClassList("is-open");
                }
            }
            else if (!_leaderboardOverlay.ClassListContains("hidden"))
            {
                _leaderboardOverlay.RemoveFromClassList("is-open");
                _leaderboardOverlay.schedule.Execute(() =>
                {
                    if (!_isLeaderboardOpen)
                        _leaderboardOverlay.AddToClassList("hidden");
                }).StartingIn(180);
            }
        }

        private static void TriggerScanBeam(VisualElement beam)
        {
            if (beam == null)
                return;

            beam.RemoveFromClassList("is-scanning");
            beam.AddToClassList("is-scan-prime");
            beam.schedule.Execute(() =>
            {
                beam.RemoveFromClassList("is-scan-prime");
                beam.AddToClassList("is-scanning");
            }).StartingIn(20);
        }

        private void RefreshLeaderboardRows()
        {
            if (_leaderboardRows == null)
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

            // Skip rebuilding rows if scores/status haven't changed so stagger animations don't reset each frame
            System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
            for (int i = 0; i < _leaderboardSort.Count; i++)
            {
                NetworkAircraft ac = _leaderboardSort[i];
                NetworkAircraftHealth hp = ac.GetComponent<NetworkAircraftHealth>();
                sb.Append(ac.PlayerName).Append('|').Append(hp != null ? hp.Kills : 0).Append('|')
                  .Append(hp != null ? hp.Deaths : 0).Append('|').Append(hp == null || hp.IsAlive ? '1' : '0').Append(';');
            }
            string hash = sb.ToString();
            if (hash == _lastLeaderboardHash && _leaderboardRows.childCount == _leaderboardSort.Count)
                return;
            _lastLeaderboardHash = hash;

            _leaderboardRows.Clear();
            for (int i = 0; i < _leaderboardSort.Count; i++)
            {
                NetworkAircraft ac = _leaderboardSort[i];
                NetworkAircraftHealth hp = ac.GetComponent<NetworkAircraftHealth>();
                int kills = hp != null ? hp.Kills : 0;
                int deaths = hp != null ? hp.Deaths : 0;
                float kd = deaths > 0 ? kills / (float)deaths : kills;
                bool isAlive = hp == null || hp.IsAlive;

                VisualElement row = new VisualElement();
                row.pickingMode = PickingMode.Ignore;
                row.AddToClassList("lb-row");
                row.AddToClassList($"lb-row-delay-{Mathf.Min(i, 5)}");
                if (ac.IsOwner)
                    row.AddToClassList("lb-row--self");

                Color c = ac.IsOwner ? Cyan : (isAlive ? new Color(0.902f, 0.965f, 1f, 1f) : Muted);
                AddLbCell(row, $"{i + 1:00}", "lb-col-rank", c);
                AddLbCell(row, ac.IsOwner ? $"{ac.PlayerName} (You)" : ac.PlayerName, "lb-col-pilot", c);
                AddLbCell(row, kills.ToString(), "lb-col-num", c);
                AddLbCell(row, deaths.ToString(), "lb-col-num", c);
                AddLbCell(row, $"{kd:F2}", "lb-col-num", c);
                AddLbCell(row, isAlive ? "FLYING" : "RESPAWN", "lb-col-status", isAlive ? Cyan : Crimson);
                _leaderboardRows.Add(row);
            }
        }

        private static void AddLbCell(VisualElement row, string text, string colClass, Color color)
        {
            Label l = new Label(text);
            l.pickingMode = PickingMode.Ignore;
            l.AddToClassList("cp-micro-bold");
            l.AddToClassList(colClass);
            l.style.color = color;
            row.Add(l);
        }

        private void UpdateFeedAndChat()
        {
            if (_feedScroll == null || _matchFeed == null)
                return;

            int count = _matchFeed.Entries.Count;
            string tail = count > 0 ? _matchFeed.Entries[count - 1].Text : string.Empty;
            if (count != _lastFeedCount || tail != _lastFeedTail)
            {
                _lastFeedCount = count;
                _lastFeedTail = tail;
                _feedScroll.Clear();
                for (int i = 0; i < count; i++)
                {
                    NetworkMatchFeed.FeedEntry entry = _matchFeed.Entries[i];
                    Label line = new Label(entry.Text);
                    line.pickingMode = PickingMode.Ignore;
                    line.AddToClassList("feed-entry");
                    line.style.color = entry.Category switch
                    {
                        NetworkMatchFeed.FeedCategory.Kill => Crimson,
                        NetworkMatchFeed.FeedCategory.System => Cyan,
                        _ => new Color(0.902f, 0.965f, 1f, 1f)
                    };
                    _feedScroll.Add(line);
                }
                if (count > 0)
                    _feedScroll.schedule.Execute(() => _feedScroll.scrollOffset = new Vector2(0f, 99999f)).StartingIn(20);
            }
        }

        private void SubmitChat()
        {
            if (_chatInput == null)
                return;

            string msg = _chatInput.value;
            if (!string.IsNullOrWhiteSpace(msg) && _matchFeed != null)
            {
                _matchFeed.SendChatMessageServerRpc(msg);
                _chatInput.SetValueWithoutNotify(string.Empty);
            }
            _chatInput.Blur();
        }

        private void UpdateFlightHud(bool suppressVisor)
        {
            NetworkAircraft local = NetworkAircraft.LocalPlayer;
            _usedLabelCount = 0;

            if (local == null || local.Stats == null)
            {
                if (_visor != null)
                {
                    _visor.ShowFlightTapes = false;
                    _visor.ShowCenterVisor = false;
                    _visor.Diamonds.Clear();
                    _visor.ManualGuidanceCircle = default;
                    _visor.LeadIndicator = default;
                    _visor.MarkDirtyRepaint();
                }
                HideUnusedVisorLabels();
                return;
            }

            if (_cachedOwner != local)
            {
                _cachedOwner = local;
                _cachedLoadout = local.GetComponent<NetworkAbilityLoadout>();
                _cachedHealth = local.GetComponent<NetworkAircraftHealth>();
                _cachedTargetLock = local.GetComponent<NetworkTargetLock>();
            }

            // Top-left Hull & Status
            float hpCur = _cachedHealth != null ? _cachedHealth.CurrentHealth : 100f;
            float hpMax = _cachedHealth != null ? _cachedHealth.MaxHealth : 100f;
            float hpFrac = hpMax > 0f ? Mathf.Clamp01(hpCur / hpMax) : 1f;
            bool spawnShield = _cachedHealth != null && _cachedHealth.IsSpawnProtected;

            if (_hullBar != null)
                _hullBar.SetProgress(hpFrac, spawnShield ? Teal : Color.Lerp(Crimson, Cyan, hpFrac > 0.45f ? 0f : 0f));
            if (_hullValueLabel != null)
                _hullValueLabel.text = $"{Mathf.CeilToInt(hpCur)} / {Mathf.RoundToInt(hpMax)}{(spawnShield ? " [SHIELD]" : string.Empty)}";

            bool serverUp = _networkManager != null && _networkManager.IsServerStarted;
            int kills = _cachedHealth != null ? _cachedHealth.Kills : 0;
            int deaths = _cachedHealth != null ? _cachedHealth.Deaths : 0;
            if (_hudStatusLine != null)
                _hudStatusLine.text = $"{(serverUp ? "HOST" : "CLIENT")} // {local.PlayerName} // K:{kills} D:{deaths} // [ESC] MENU";
            if (_feedKdLabel != null)
                _feedKdLabel.text = $"K:{kills}  D:{deaths}";

            bool radarHacked = NetworkHackingDrone.IsAircraftHacked(local, out NetworkHackingDrone activeHacker);
            if (_hudLockLine != null)
            {
                if (radarHacked)
                {
                    _hudLockLine.text = "LOCK: RADAR JAMMED";
                    _hudLockLine.style.color = Yellow;
                }
                else if (_cachedTargetLock != null && _cachedTargetLock.HasLock)
                {
                    Transform lockedTr = _cachedTargetLock.LockedVisualTransform;
                    if (lockedTr != null && EvaluateLockWeaponRange(local, lockedTr.position, out string rangeTag, out Color rangeCol, out _, out _, out _, out _))
                    {
                        _hudLockLine.text = $"LOCK: {_cachedTargetLock.LockedDisplayName} // {rangeTag}";
                        _hudLockLine.style.color = rangeCol;
                    }
                    else
                    {
                        _hudLockLine.text = $"LOCK: {_cachedTargetLock.LockedDisplayName}";
                        _hudLockLine.style.color = Crimson;
                    }
                }
                else
                {
                    _hudLockLine.text = "LOCK: NONE (MMB)";
                    _hudLockLine.style.color = Cyan;
                }
            }

            // Respawn Modal vs Active Flight Visor
            bool isDead = _cachedHealth != null && !_cachedHealth.IsAlive;
            UpdateKiroshiParallaxAndFx(local, hpCur, hpFrac, isDead, radarHacked);
            UpdateKillAndDeathAnimations(isDead);
            UpdateRespawnModal(isDead);
            UpdateWarningsAndBanners(local, radarHacked, activeHacker);
            UpdateAbilityDock(local, radarHacked);
            UpdateQuickTestStrips();

            Camera cam = Camera.main;
            if (_visor != null)
            {
                _visor.Diamonds.Clear();
                _visor.ManualGuidanceCircle = default;
                _visor.LeadIndicator = default;
                _visor.LocalRadarJammed = radarHacked;
                _visor.LockSpinDegrees = (Time.unscaledTime * 90f) % 360f;

                if (isDead || suppressVisor || _isPauseMenuOpen || cam == null)
                {
                    _visor.ShowFlightTapes = false;
                    _visor.ShowCenterVisor = false;
                }
                else
                {
                    PopulateVisor(local, cam, radarHacked, activeHacker);
                }

                _visor.MarkDirtyRepaint();
            }

            HideUnusedVisorLabels();
        }

        private void UpdateRespawnModal(bool isDead)
        {
            if (_respawnModal == null)
                return;

            if (isDead && _cachedHealth != null)
            {
                bool justOpened = _respawnModal.ClassListContains("hidden");
                if (justOpened)
                {
                    _respawnModal.RemoveFromClassList("hidden");
                    _respawnModal.schedule.Execute(() =>
                    {
                        if (_wasDead)
                        {
                            _respawnModal.AddToClassList("is-open");
                            TriggerScanBeam(_respawnScanBeam);
                        }
                    }).StartingIn(15);
                }
                else
                {
                    _respawnModal.AddToClassList("is-open");
                }
                string killer = string.IsNullOrEmpty(_cachedHealth.LastAttackerName) ? "ENEMY FIRE" : _cachedHealth.LastAttackerName.ToUpperInvariant();
                if (_respawnKillerLabel != null) _respawnKillerLabel.text = $"TERMINATED BY: {killer}";
                if (_respawnTimerLabel != null) _respawnTimerLabel.text = $"{_cachedHealth.RespawnRemainingSeconds:F1}s";
                if (_respawnKillsLabel != null) _respawnKillsLabel.text = _cachedHealth.Kills.ToString();
                if (_respawnDeathsLabel != null) _respawnDeathsLabel.text = _cachedHealth.Deaths.ToString();
                if (_respawnBar != null)
                {
                    float total = Mathf.Max(0.5f, _cachedOwner != null && _cachedOwner.Stats != null ? _cachedOwner.Stats.RespawnDelaySeconds : 3f);
                    _respawnBar.SetProgress(1f - Mathf.Clamp01(_cachedHealth.RespawnRemainingSeconds / total), Crimson);
                }
            }
            else if (!_respawnModal.ClassListContains("hidden"))
            {
                _respawnModal.RemoveFromClassList("is-open");
                _respawnModal.AddToClassList("hidden");
            }
        }

        private void HandleKillConfirmed(string victimName, string sourceAbilityId)
        {
            float now = Time.unscaledTime;
            _killStreakCount = (now - _lastKillAt <= 8f) ? (_killStreakCount + 1) : 1;
            _lastKillAt = now;

            _killBurstRemaining = 0.55f;
            _killPulse01 = 1f;
            _killPopupDuration = 2.4f;
            _killPopupUntil = now + _killPopupDuration;
            OnUiSoundCue?.Invoke("kill");

            if (_killPopup == null)
                return;

            string title = _killStreakCount switch
            {
                1 => "TARGET FLATLINED",
                2 => "DOUBLE KILL // 2X",
                3 => "TRIPLE KILL // 3X",
                _ => $"CYBERPSYCHO // {_killStreakCount}X"
            };
            string weaponName = !string.IsNullOrEmpty(sourceAbilityId)
                ? ResolveAbilityName(sourceAbilityId, sourceAbilityId).ToUpperInvariant()
                : "WEAPONS";

            if (_killPopupTitle != null)
                _killPopupTitle.text = title;
            if (_killPopupBonus != null)
                _killPopupBonus.text = _killStreakCount > 1 ? $"+28% ULT // {_killStreakCount}X" : "+28% ULT";
            if (_killPopupVictim != null)
                _killPopupVictim.text = $"ELIMINATED: {victimName.ToUpperInvariant()}  //  {weaponName}";
            if (_killPopupBar != null)
                _killPopupBar.SetProgress(1f, Yellow);

            _killPopup.RemoveFromClassList("hidden");
            _killPopup.RemoveFromClassList("is-open");
            _killPopup.schedule.Execute(() =>
            {
                if (Time.unscaledTime < _killPopupUntil)
                {
                    _killPopup.AddToClassList("is-open");
                    TriggerScanBeam(_killPopupScan);
                }
            }).StartingIn(12);
        }

        private void UpdateKillAndDeathAnimations(bool isDead)
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);

            // Victim death & respawn reboot transitions
            if (isDead && !_wasDead)
            {
                _deathElapsedSec = 0f;
                _killStreakCount = 0;
                OnUiSoundCue?.Invoke("death");
            }
            else if (!isDead && _wasDead)
            {
                _rebootFlash01 = 1f;
                OnUiSoundCue?.Invoke("reboot");
            }
            _wasDead = isDead;

            if (isDead)
                _deathElapsedSec += dt;
            else
                _deathElapsedSec = 0f;

            _rebootFlash01 = Mathf.MoveTowards(_rebootFlash01, 0f, dt * 2.8f);

            // Killer burst & visor edge flash timers
            if (_killBurstRemaining > 0f)
                _killBurstRemaining = Mathf.Max(0f, _killBurstRemaining - dt);
            _killPulse01 = Mathf.MoveTowards(_killPulse01, 0f, dt * 3.8f);

            // Kill popup countdown bar & auto-hide
            if (_killPopup != null)
            {
                float rem = _killPopupUntil - Time.unscaledTime;
                if (rem > 0f)
                {
                    if (_killPopupBar != null)
                    {
                        float frac = Mathf.Clamp01(rem / Mathf.Max(0.1f, _killPopupDuration));
                        _killPopupBar.SetProgress(frac, frac > 0.3f ? Yellow : Crimson);
                    }
                }
                else if (_killPopup.ClassListContains("is-open"))
                {
                    _killPopup.RemoveFromClassList("is-open");
                    _killPopup.schedule.Execute(() =>
                    {
                        if (Time.unscaledTime >= _killPopupUntil)
                            _killPopup.AddToClassList("hidden");
                    }).StartingIn(160);
                }
            }

            if (_visor != null)
            {
                _visor.KillBurstProgress01 = _killBurstRemaining > 0f ? (1f - (_killBurstRemaining / 0.55f)) : 0f;
                _visor.KillPulse01 = _killPulse01;
                _visor.DeathFxActive = isDead;
                _visor.DeathElapsedSec = _deathElapsedSec;
                _visor.RebootFlash01 = _rebootFlash01;
            }
        }

        private void UpdateWarningsAndBanners(NetworkAircraft local, bool radarHacked, NetworkHackingDrone drone)
        {
            bool missileThreat = NetworkRocketProjectile.IsThreateningAircraft(local, out float threatDist);
            ToggleBanner(_warnMissile, missileThreat, $"! MISSILE INCOMING ({threatDist:F0} M) !");

            bool empShock = local.HasFlightModifier("emp_shock");
            ToggleBanner(_warnEmp, empShock, "EMP STASIS — CONTROLS LOCKED");

            if (radarHacked)
            {
                float dDist = drone != null ? Vector3.Distance(local.VisualTarget.position, drone.transform.position) : 0f;
                float rem = drone != null ? drone.HackRemainingSeconds : 0f;
                string shockTag = rem > 0.05f ? $" | SHOCK {rem:F1}s" : string.Empty;
                ToggleBanner(_warnHacked, true, $"! RADAR JAMMED — SHOOT DRONE ({dDist:F0}M{shockTag}) !");
            }
            else
            {
                ToggleBanner(_warnHacked, false, string.Empty);
            }

            bool hasCombatBanner = Time.unscaledTime < ConnectionUI.CombatBannerUntil && !string.IsNullOrEmpty(ConnectionUI.CombatBannerText);
            if (_warnBanner != null)
            {
                ToggleBanner(_warnBanner, hasCombatBanner, ConnectionUI.CombatBannerText);
                if (hasCombatBanner)
                {
                    _warnBanner.style.color = ConnectionUI.CombatBannerColor;
                    _warnBanner.style.borderLeftColor = ConnectionUI.CombatBannerColor;
                }
            }

            ToggleBanner(_warnStealth, local.IsStealthed, $"INVISIBLE ({local.StealthRemainingSeconds:F1}s) — FIRING BREAKS CLOAK");
            ToggleBanner(_warnKamikaze, local.IsKamikazeActive, $"! KAMIKAZE — RAM OR [E] DETONATE ({local.KamikazeRemainingSeconds:F1}s) !");
        }

        private static void ToggleBanner(Label lbl, bool active, string text)
        {
            if (lbl == null)
                return;
            lbl.EnableInClassList("hidden", !active);
            if (active)
                lbl.text = text;
        }

        private void UpdateAbilityDock(NetworkAircraft local, bool radarJammed)
        {
            if (_cachedLoadout == null)
                return;

            Transform lockedTransform = !radarJammed && _cachedTargetLock != null && _cachedTargetLock.HasLock
                ? _cachedTargetLock.LockedVisualTransform
                : null;
            bool hasLocked = lockedTransform != null;
            float lockedDist = hasLocked ? Vector3.Distance(local.VisualTarget.position, lockedTransform.position) : float.MaxValue;

            for (int i = 0; i < NetworkAbilityLoadout.SlotCount; i++)
            {
                HudSlotRefs slotUi = _hudSlots[i];
                if (slotUi.Root == null)
                    continue;

                AbilityDefinitionSO def = _cachedLoadout.GetSlotDefinition(i);
                AbilitySlotNetState netState = _cachedLoadout.GetSlotNetState(i);
                AbilityRuntimeBase runtime = _cachedLoadout.GetSlotRuntime(i);
                slotUi.NameLabel.text = def != null ? def.DisplayName : "Empty";

                string statusText = "READY";
                float barFill = 1f;
                Color barColor = Cyan;
                bool isActiveState = false;
                bool isCooldownState = false;
                bool isJammedState = false;
                string footer = string.Empty;

                if (def != null && runtime != null)
                {
                    float cd = _cachedLoadout.GetCooldownRemainingSeconds(i);
                    AbilityRuntimeParams p = runtime.EffectiveParams;

                    switch (def.ResourceMode)
                    {
                        case AbilityResourceMode.Heat:
                            barFill = Mathf.Clamp01(netState.ResourceValue);
                            if (netState.IsOverheated)
                            {
                                statusText = $"OVERHEAT {cd:F1}s";
                                barColor = Crimson;
                                isJammedState = true;
                            }
                            else
                            {
                                statusText = $"HEAT {Mathf.RoundToInt(barFill * 100f)}%";
                                barColor = Color.Lerp(Cyan, Yellow, barFill);
                                isActiveState = barFill > 0.05f;
                            }
                            break;

                        case AbilityResourceMode.Charges:
                            float regen = _cachedLoadout.GetChargeRegenRemainingSeconds(i);
                            statusText = (netState.Charges < p.MaxCharges && regen > 0.05f)
                                ? $"{netState.Charges}/{p.MaxCharges} (+{regen:F1}s)"
                                : $"{netState.Charges}/{p.MaxCharges}";
                            barFill = p.MaxCharges > 0 ? netState.Charges / (float)p.MaxCharges : 0f;
                            barColor = netState.Charges > 0 ? Yellow : Muted;
                            isCooldownState = netState.Charges == 0;
                            break;

                        case AbilityResourceMode.UltimateCharge:
                            float ultPct = p.UltCost > 0f ? Mathf.Clamp01(netState.ResourceValue / p.UltCost) : 1f;
                            barFill = ultPct;
                            if (ultPct >= 0.999f && cd <= 0.05f)
                            {
                                statusText = "ULT READY!";
                                barColor = Yellow;
                                isActiveState = true;
                            }
                            else
                            {
                                statusText = $"{Mathf.RoundToInt(ultPct * 100f)}% ULT";
                                barColor = Cyan;
                            }
                            break;

                        default:
                            if (cd > 0.05f)
                            {
                                statusText = $"{cd:F1}s";
                                barFill = p.CooldownSeconds > 0f ? 1f - Mathf.Clamp01(cd / p.CooldownSeconds) : 0f;
                                barColor = Muted;
                                isCooldownState = true;
                            }
                            break;
                    }

                    if (def is TemporalAnchorAbilitySO && _cachedLoadout.HasActiveTemporalAnchor)
                    {
                        statusText = $"REWIND {_cachedLoadout.TemporalAnchorRemainingSeconds:F1}s";
                        barFill = 1f;
                        barColor = Yellow;
                        isActiveState = true;
                    }
                    if (def is InvisibilityAbilitySO && _cachedLoadout.IsStealthed)
                    {
                        statusText = $"CLOAK {_cachedLoadout.StealthRemainingSeconds:F1}s";
                        barFill = 1f;
                        barColor = Teal;
                        isActiveState = true;
                    }
                    if (_cachedLoadout.IsKamikazeActive)
                    {
                        if (i == (int)AbilitySlotType.Ultimate)
                        {
                            statusText = $"DETONATE {_cachedLoadout.KamikazeRemainingSeconds:F1}s";
                            barFill = 1f;
                            barColor = Crimson;
                            isJammedState = true;
                        }
                        else
                        {
                            statusText = "LOCKED";
                            barFill = 1f;
                            barColor = Muted;
                            isCooldownState = true;
                        }
                    }
                    if (def.RequiresRadarLock && radarJammed)
                    {
                        statusText = "JAMMED";
                        barFill = 1f;
                        barColor = Crimson;
                        isJammedState = true;
                    }

                    string pendingId = _cachedLoadout.GetPendingRespawnAbilityId(i);
                    bool hasPending = !string.IsNullOrEmpty(pendingId) && pendingId != def.AbilityId;
                    bool showRange = hasLocked && def.UsesTargetRange && p.Range > 0f && !(def.RequiresRadarLock && radarJammed);
                    bool slotInRange = false;
                    bool slotOffBore = false;
                    if (hasPending)
                    {
                        footer = $"NEXT LIFE: {ConnectionUI.GetShortAbilityLabel(ResolveAbilityName(pendingId, pendingId))}";
                    }
                    else if (showRange)
                    {
                        bool distOk = lockedDist <= p.Range;
                        bool coneOk = IsTargetInWeaponCone(local, lockedTransform.position, def);
                        slotInRange = distOk && coneOk;
                        slotOffBore = distOk && !coneOk;
                        if (slotInRange)
                            footer = $"[IN RANGE] {Mathf.RoundToInt(lockedDist)}M";
                        else if (slotOffBore)
                            footer = "[ALIGN NOSE]";
                        else
                            footer = $"[OUT > {Mathf.RoundToInt(p.Range)}M]";
                    }

                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--ready", !hasPending && showRange && slotInRange);
                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--warn", !hasPending && showRange && slotOffBore);
                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--out", !hasPending && showRange && !slotInRange && !slotOffBore);
                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--pending", hasPending);
                }
                else
                {
                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--ready", false);
                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--warn", false);
                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--out", false);
                    slotUi.FooterLabel.EnableInClassList("hud-slot-footer--pending", false);
                }

                slotUi.StatusLabel.text = statusText;
                slotUi.StatusLabel.style.color = barColor;
                slotUi.Glyph?.SetGlyph(def != null ? def.AbilityId : string.Empty, barColor);
                slotUi.FooterLabel.text = footer;
                slotUi.FooterLabel.EnableInClassList("hidden", string.IsNullOrEmpty(footer));
                slotUi.Bar.SetProgress(barFill, barColor);

                slotUi.Root.EnableInClassList("hud-slot-card--jammed", isJammedState);
                slotUi.Root.EnableInClassList("hud-slot-card--active", !isJammedState && isActiveState);
                slotUi.Root.EnableInClassList("hud-slot-card--cooldown", !isJammedState && !isActiveState && isCooldownState);
            }
        }

        private void UpdateQuickTestStrips()
        {
            if (!_showQuickTestStrips || _cachedLoadout == null)
                return;

            for (int s = 0; s < _quickStrips.Count; s++)
            {
                QuickStripRefs strip = _quickStrips[s];
                AbilityDefinitionSO cur = _cachedLoadout.GetSlotDefinition((int)strip.Slot);
                string curId = cur != null ? cur.AbilityId : string.Empty;
                for (int b = 0; b < strip.Buttons.Count; b++)
                {
                    bool active = strip.Buttons[b].AbilityId == curId;
                    strip.Buttons[b].Button.EnableInClassList("quick-strip-btn--active", active);
                }
            }
        }

        private void PopulateVisor(NetworkAircraft local, Camera cam, bool radarJammed, NetworkHackingDrone activeHacker)
        {
            IPanel panel = _root.panel;
            Vector2 panelSize = new Vector2(_visor.contentRect.width, _visor.contentRect.height);
            if (panelSize.x < 10f || panelSize.y < 10f)
                panelSize = new Vector2(1920f, 1080f);
            Vector2 panelCenter = panelSize * 0.5f;

            AircraftFlightState state = local.CurrentState;
            _visor.ShowFlightTapes = true;
            _visor.ShowCenterVisor = true;
            _visor.SpeedKmh = Mathf.RoundToInt(state.Speed * 3.6f);
            _visor.Throttle01 = state.Throttle;
            _visor.AltitudeMeters = Mathf.RoundToInt(state.Position.y);
            _visor.IsFreeAiming = local.IsFreeAiming;
            _visor.IsInsideDeadzone = local.IsInsideDeadzone;

            float minPanelDim = Mathf.Min(panelSize.x, panelSize.y);
            _visor.DeadzoneRadiusPx = local.AimDeadzone * minPanelDim;

            // Side tape numeric labels
            float tapeOffsetX = Mathf.Min(290f, panelSize.x * 0.19f);
            PlaceVisorLabel(new Vector2(panelCenter.x - tapeOffsetX - 48f, panelCenter.y - 6f), $"SPD {_visor.SpeedKmh:0}\nTHR {Mathf.RoundToInt(state.Throttle * 100f)}%", Cyan, 90f);
            PlaceVisorLabel(new Vector2(panelCenter.x + tapeOffsetX + 48f, panelCenter.y - 6f), $"ALT {_visor.AltitudeMeters:0}M", new Color(0.902f, 0.965f, 1f, 1f), 84f);

            Vector2? nosePanelPos = null;
            Vector3 noseWorld = local.VisualTarget.position + local.VisualTarget.forward * local.Stats.AimProjectionDistance;
            Vector3 nosePt = cam.WorldToScreenPoint(noseWorld);
            if (nosePt.z > 0f)
            {
                nosePanelPos = ScreenToPanelTopLeft(panel, nosePt);
                _visor.HasNosePos = true;
                _visor.NosePos = nosePanelPos.Value;
            }
            else
            {
                _visor.HasNosePos = false;
            }

            if (!local.IsFreeAiming && local.HasValidCursorAim)
            {
                _visor.HasCursorPos = true;
                _visor.CursorPos = ScreenToPanelTopLeft(panel, local.CursorScreenPos);
            }
            else
            {
                _visor.HasCursorPos = false;
            }

            if (local.IsFreeAiming)
            {
                bool isRailHold = _cachedLoadout != null && _cachedLoadout.IsWeaponFreeAimActive;
                string freeLabel = isRailHold
                    ? "360° RAIL AIM — RELEASE RMB"
                    : "360° FREE LOOK [HOLD C] — MMB LOCK";
                PlaceVisorLabel(panelCenter + new Vector2(0f, 44f), freeLabel, isRailHold ? Cyan : Yellow, 280f);
            }

            // Hitmarker
            float hitRem = ConnectionUI.HitmarkerUntil - Time.unscaledTime;
            _visor.ShowHitmarker = hitRem > 0f;
            if (_visor.ShowHitmarker)
            {
                float maxDur = ConnectionUI.HitmarkerWasKill ? 0.28f : 0.16f;
                float t = Mathf.Clamp01(hitRem / maxDur);
                _visor.HitmarkerIsKill = ConnectionUI.HitmarkerWasKill;
                _visor.HitmarkerAlpha = t;
                _visor.HitmarkerScale = Mathf.Lerp(1f, 1.32f, t);
            }

            // World-space targets, drones, decoys, anchor, and manual missile guidance
            PopulateWorldMarkers(local, cam, panel, panelSize, panelCenter, nosePanelPos, radarJammed, activeHacker);
        }

        private void PopulateWorldMarkers(
            NetworkAircraft local,
            Camera cam,
            IPanel panel,
            Vector2 panelSize,
            Vector2 panelCenter,
            Vector2? nosePanelPos,
            bool radarJammed,
            NetworkHackingDrone activeHacker)
        {
            const float edgeMargin = 52f;

            // Temporal Anchor marker
            if (_cachedLoadout != null && _cachedLoadout.HasActiveTemporalAnchor)
            {
                Vector3 ap = _cachedLoadout.TemporalAnchorPosition;
                float dist = Vector3.Distance(local.VisualTarget.position, ap);
                ProjectToPanel(cam, panel, panelSize, panelCenter, ap, edgeMargin, out Vector2 mPos, out bool onScreen, out Vector2 rawPos);
                _visor.Diamonds.Add(new KiroshiVisorElement.DiamondMarker
                {
                    ScreenPos = mPos, RawPos = rawPos, Size = 18f, Color = Cyan,
                    OnScreen = onScreen, DrawLockBrackets = onScreen, LockedStyle = false
                });
                PlaceVisorLabel(mPos + new Vector2(0f, -24f), $"ANCHOR {Mathf.RoundToInt(dist)}m ({_cachedLoadout.TemporalAnchorRemainingSeconds:F1}s)", Cyan, 170f);
            }

            // Manual Missile HUD Circle
            UpdateManualMissileHud(local, cam, panel, panelSize, nosePanelPos, radarJammed);

            if (radarJammed)
            {
                if (activeHacker != null)
                {
                    float dist = Vector3.Distance(local.VisualTarget.position, activeHacker.transform.position);
                    ProjectToPanel(cam, panel, panelSize, panelCenter, activeHacker.transform.position, edgeMargin, out Vector2 mPos, out bool onScreen, out Vector2 rawPos);
                    Color violet = new Color(0.95f, 0.32f, 1f, 0.98f);
                    _visor.Diamonds.Add(new KiroshiVisorElement.DiamondMarker
                    {
                        ScreenPos = mPos, RawPos = rawPos, Size = onScreen ? 22f : 16f, Color = violet,
                        OnScreen = onScreen, DrawLockBrackets = onScreen, LockedStyle = true
                    });
                    PlaceVisorLabel(mPos + new Vector2(0f, -24f), $"HACK DRONE (1 SHOT) • {Mathf.RoundToInt(dist)}m", violet, 200f);
                }
                return;
            }

            bool isRailFreeAim = _cachedLoadout != null && _cachedLoadout.IsWeaponFreeAimActive;
            float leadSpeed = 780f;
            float leadRange = 1100f;
            float leadHitRadius = 4.2f;
            if (_cachedLoadout != null)
            {
                AbilityRuntimeBase rt = _cachedLoadout.GetSlotRuntime(isRailFreeAim ? (int)AbilitySlotType.SecondaryFire : (int)AbilitySlotType.BasicFire);
                if (rt != null)
                {
                    leadSpeed = Mathf.Max(80f, rt.EffectiveParams.ProjectileSpeed);
                    leadRange = Mathf.Max(200f, rt.EffectiveParams.Range);
                    leadHitRadius = Mathf.Max(0.5f, rt.EffectiveParams.HitRadius);
                }
            }
            Vector2? aimPos = isRailFreeAim ? panelCenter : nosePanelPos;
            NetworkObject lockedNob = (_cachedTargetLock != null && _cachedTargetLock.HasLock) ? _cachedTargetLock.LockedTargetObject : null;

            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft remote = NetworkAircraft.ActiveAircraft[i];
                if (remote == null || remote == local || remote.IsStealthed)
                    continue;

                NetworkAircraftHealth hp = remote.GetComponent<NetworkAircraftHealth>();
                if (hp != null && !hp.IsAlive)
                    continue;

                bool marked = NetworkHackingDrone.IsAircraftHacked(remote, out NetworkHackingDrone d);
                int bonusPct = marked && d != null && d.MarkedDamageMultiplier > 1.001f ? Mathf.RoundToInt((d.MarkedDamageMultiplier - 1f) * 100f) : 0;
                bool isLocked = lockedNob != null && remote.NetworkObject == lockedNob;
                float hpCur = hp != null ? hp.CurrentHealth : 100f;
                float hpMax = hp != null ? hp.MaxHealth : 100f;

                Vector3 remoteVel = remote.VisualTarget.forward * Mathf.Max(0f, remote.CurrentState.Speed);
                AddEnemyMarker(local, cam, panel, panelSize, panelCenter, remote.VisualTarget.position, remoteVel, remote.PlayerName,
                    hpCur, hpMax, isLocked, marked, bonusPct, isRailFreeAim, leadSpeed, leadRange, leadHitRadius, aimPos, edgeMargin);
            }

            int localOwnerId = local.OwnerId;
            for (int i = 0; i < NetworkHoloClone.ActiveClones.Count; i++)
            {
                NetworkHoloClone clone = NetworkHoloClone.ActiveClones[i];
                if (clone == null || !clone.IsAlive)
                    continue;

                if (clone.OwnerClientId == localOwnerId)
                {
                    float dist = Vector3.Distance(local.VisualTarget.position, clone.transform.position);
                    ProjectToPanel(cam, panel, panelSize, panelCenter, clone.transform.position, edgeMargin, out Vector2 mPos, out bool onScreen, out Vector2 rawPos);
                    _visor.Diamonds.Add(new KiroshiVisorElement.DiamondMarker
                    {
                        ScreenPos = mPos, RawPos = rawPos, Size = 16f, Color = Teal, OnScreen = onScreen
                    });
                    PlaceVisorLabel(mPos + new Vector2(0f, -20f), $"[DECOY {Mathf.CeilToInt(clone.CurrentHealth)}HP] {Mathf.RoundToInt(dist)}m", Teal, 170f);
                }
                else
                {
                    bool isLocked = lockedNob != null && clone.NetworkObject == lockedNob;
                    AddEnemyMarker(local, cam, panel, panelSize, panelCenter, clone.transform.position, clone.Velocity, clone.DecoyName,
                        clone.CurrentHealth, clone.MaxHealth, isLocked, false, 0, isRailFreeAim, leadSpeed, leadRange, leadHitRadius, aimPos, edgeMargin);
                }
            }
        }

        private void AddEnemyMarker(
            NetworkAircraft local,
            Camera cam,
            IPanel panel,
            Vector2 panelSize,
            Vector2 panelCenter,
            Vector3 worldPos,
            Vector3 targetVel,
            string targetName,
            float hpCur,
            float hpMax,
            bool isLocked,
            bool marked,
            int bonusPct,
            bool isRailFreeAim,
            float leadSpeed,
            float leadRange,
            float leadHitRadius,
            Vector2? aimPos,
            float edgeMargin)
        {
            float dist = Vector3.Distance(local.VisualTarget.position, worldPos);
            ProjectToPanel(cam, panel, panelSize, panelCenter, worldPos, edgeMargin, out Vector2 mPos, out bool onScreen, out Vector2 rawPos);
            float distFactor = Mathf.Clamp01(dist / 2500f);
            float size = onScreen ? Mathf.Lerp(32f, 20f, distFactor) : (isLocked ? 28f : 24f);
            Color col = marked ? new Color(1f, 0.32f, 1f, 1f) : (isLocked ? Crimson : new Color(1f, 0.32f, 0.22f, 1f));

            bool showRangeGauge = false;
            bool weaponInRange = false;
            bool weaponOffBore = false;
            float rangeProximity01 = 0f;
            string lockRangeText = string.Empty;
            Color lockRangeColor = Muted;
            if (isLocked && onScreen)
            {
                showRangeGauge = EvaluateLockWeaponRange(local, worldPos, out lockRangeText, out lockRangeColor, out weaponInRange, out weaponOffBore, out rangeProximity01, out _);
            }

            _visor.Diamonds.Add(new KiroshiVisorElement.DiamondMarker
            {
                ScreenPos = mPos,
                RawPos = rawPos,
                Size = size,
                Color = col,
                OnScreen = onScreen,
                DrawLockBrackets = onScreen && isLocked,
                LockedStyle = isLocked,
                ShowHealthBar = onScreen && hpMax > 0f,
                HealthFraction = hpMax > 0f ? hpCur / hpMax : 1f,
                ShowRangeGauge = showRangeGauge,
                WeaponInRange = weaponInRange,
                WeaponOffBore = weaponOffBore,
                RangeProximity01 = rangeProximity01
            });

            string labelTitle = bonusPct > 0 ? $"{targetName} [+{bonusPct}%]" : targetName;
            Vector2 labelAnchor = mPos;
            if (!onScreen)
            {
                labelAnchor.x = Mathf.Clamp(labelAnchor.x, 96f, Mathf.Max(96f, panelSize.x - 96f));
                labelAnchor.y = Mathf.Clamp(labelAnchor.y, 34f, Mathf.Max(34f, panelSize.y - 34f));
            }
            float topOffset = onScreen ? (size * 0.5f + (isLocked ? 26f : 20f)) : (size * 0.5f + 16f);
            float botOffset = onScreen ? (size * 0.5f + (showRangeGauge ? 29f : 24f)) : (size * 0.5f + 16f);
            Color distColor = dist <= 700f ? Yellow : new Color(0.95f, 0.97f, 1f, 0.98f);

            PlaceVisorLabel(labelAnchor + new Vector2(0f, -topOffset), labelTitle, col, 210f);
            if (isLocked && onScreen && showRangeGauge)
                PlaceVisorLabel(labelAnchor + new Vector2(0f, botOffset), lockRangeText, lockRangeColor, 260f);
            else
                PlaceVisorLabel(labelAnchor + new Vector2(0f, botOffset), $"{Mathf.RoundToInt(dist)}m", distColor, 110f);

            if (isLocked && onScreen && dist <= leadRange)
            {
                Vector3 toTarget = (worldPos - local.VisualTarget.position).normalized;
                float fwdInherit = isRailFreeAim
                    ? Mathf.Max(0f, Vector3.Dot(local.VisualTarget.forward * Mathf.Max(0f, local.CurrentState.Speed), toTarget))
                    : Mathf.Max(0f, local.CurrentState.Speed);
                float bulletSpd = leadSpeed + fwdInherit;

                if (ConnectionUI.TryComputeInterceptPoint(local.VisualTarget.position, bulletSpd, worldPos, targetVel, leadRange, out Vector3 leadWorld))
                {
                    Vector3 leadPt = cam.WorldToScreenPoint(leadWorld);
                    if (leadPt.z > 0f)
                    {
                        Vector2 leadPos = ScreenToPanelTopLeft(panel, leadPt);
                        float leadDist = Vector3.Distance(cam.transform.position, leadWorld);
                        float halfFovRad = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                        float pxPerMeter = (panelSize.y * 0.5f) / Mathf.Max(0.1f, leadDist * Mathf.Tan(halfFovRad));
                        float innerRad = Mathf.Clamp(leadHitRadius * pxPerMeter, 3f, 8f);
                        bool aligned = aimPos.HasValue && Vector2.Distance(aimPos.Value, leadPos) <= Mathf.Max(4f, innerRad);

                        _visor.LeadIndicator = new KiroshiVisorElement.LeadIndicatorData
                        {
                            Active = true,
                            TargetPos = mPos,
                            LeadPos = leadPos,
                            InnerRadius = innerRad,
                            Aligned = aligned,
                            FreeAim = isRailFreeAim
                        };
                    }
                }
            }
        }

        private void UpdateManualMissileHud(
            NetworkAircraft local,
            Camera cam,
            IPanel panel,
            Vector2 panelSize,
            Vector2? nosePanelPos,
            bool radarJammed)
        {
            if (_cachedLoadout == null)
                return;

            NetworkRocketProjectile activeMissile = null;
            float bestFuel = -1f;
            int localOwnerId = local.OwnerId;

            for (int i = 0; i < NetworkRocketProjectile.ActiveProjectiles.Count; i++)
            {
                NetworkRocketProjectile p = NetworkRocketProjectile.ActiveProjectiles[i];
                if (p == null || p.IsDetonated || !p.IsManualGuided || p.AttackerClientId != localOwnerId || !p.HasFuelRemaining)
                    continue;
                if (p.FuelRemainingSeconds > bestFuel)
                {
                    bestFuel = p.FuelRemainingSeconds;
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

            Vector2 circleCenter = local.IsFreeAiming ? panelSize * 0.5f : (nosePanelPos ?? panelSize * 0.5f);
            float radiusPx = Mathf.Clamp(activeMissile.HudCircleRatio, 0.03f, 0.45f) * Mathf.Min(panelSize.x, panelSize.y);

            bool anyForward = false;
            for (int i = 0; i < NetworkRocketProjectile.ActiveProjectiles.Count; i++)
            {
                NetworkRocketProjectile p = NetworkRocketProjectile.ActiveProjectiles[i];
                if (p == null || p.IsDetonated || !p.IsManualGuided || p.AttackerClientId != localOwnerId || !p.HasFuelRemaining)
                    continue;
                Vector3 mPt = cam.WorldToScreenPoint(p.transform.position);
                if (mPt.z > 0f)
                {
                    anyForward = true;
                    Vector2 mPos = ScreenToPanelTopLeft(panel, mPt);
                    bool inCircle = Vector2.Distance(mPos, circleCenter) <= radiusPx;
                    Color mc = inCircle ? new Color(0.18f, 0.95f, 0.55f, 0.95f) : Yellow;
                    _visor.Diamonds.Add(new KiroshiVisorElement.DiamondMarker { ScreenPos = mPos, RawPos = mPos, Size = 14f, Color = mc, OnScreen = true });
                    PlaceVisorLabel(mPos + new Vector2(0f, -16f), "MSL", mc, 60f);
                }
            }

            NetworkObject bestTargetNob = null;
            string bestTargetName = string.Empty;
            float bestTargetDist = float.MaxValue;
            NetworkObject lockedNob = (!radarJammed && _cachedTargetLock != null && _cachedTargetLock.HasLock) ? _cachedTargetLock.LockedTargetObject : null;

            for (int i = 0; !radarJammed && i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft r = NetworkAircraft.ActiveAircraft[i];
                if (r == null || r == local || r.NetworkObject == null || r.IsStealthed) continue;
                NetworkAircraftHealth hp = r.GetComponent<NetworkAircraftHealth>();
                if (hp != null && !hp.IsAlive) continue;

                Vector3 pt = cam.WorldToScreenPoint(r.VisualTarget.position);
                if (pt.z <= 0f) continue;
                float d = Vector2.Distance(ScreenToPanelTopLeft(panel, pt), circleCenter);
                if (d > radiusPx) continue;
                if (r.NetworkObject == lockedNob) { bestTargetNob = r.NetworkObject; bestTargetName = r.PlayerName; bestTargetDist = -1f; break; }
                if (d < bestTargetDist) { bestTargetDist = d; bestTargetNob = r.NetworkObject; bestTargetName = r.PlayerName; }
            }

            for (int i = 0; !radarJammed && bestTargetDist >= 0f && i < NetworkHoloClone.ActiveClones.Count; i++)
            {
                NetworkHoloClone c = NetworkHoloClone.ActiveClones[i];
                if (c == null || !c.IsAlive || c.OwnerClientId == localOwnerId || c.NetworkObject == null) continue;
                Vector3 pt = cam.WorldToScreenPoint(c.transform.position);
                if (pt.z <= 0f) continue;
                float d = Vector2.Distance(ScreenToPanelTopLeft(panel, pt), circleCenter);
                if (d > radiusPx) continue;
                if (c.NetworkObject == lockedNob) { bestTargetNob = c.NetworkObject; bestTargetName = c.DecoyName; break; }
                if (d < bestTargetDist) { bestTargetDist = d; bestTargetNob = c.NetworkObject; bestTargetName = c.DecoyName; }
            }

            NetworkObject desired = anyForward ? bestTargetNob : null;
            if (desired != _lastGuidedTargetSent)
            {
                _lastGuidedTargetSent = desired;
                _cachedLoadout.SetManualGuidedTargetServerRpc(desired);
            }

            bool guiding = desired != null;
            Color ringCol = radarJammed ? Crimson : (guiding ? new Color(0.18f, 0.95f, 0.55f, 0.92f) : Yellow);
            _visor.ManualGuidanceCircle = new KiroshiVisorElement.LineAndCircle
            {
                Active = true,
                Center = circleCenter,
                Radius = radiusPx,
                Color = ringCol,
                Dashed = !guiding
            };

            string msg = radarJammed
                ? $"RADAR JAMMED — GUIDANCE OFFLINE ({bestFuel:F1}s)"
                : (guiding ? $"GUIDING: {bestTargetName} | {bestFuel:F1}s" : $"AIM TARGET IN CIRCLE ({bestFuel:F1}s)");
            PlaceVisorLabel(circleCenter + new Vector2(0f, radiusPx + 14f), msg, ringCol, 320f);
        }

        private static Vector2 ScreenToPanelTopLeft(IPanel panel, Vector3 unityScreenPos)
        {
            Vector2 topLeftScreen = new Vector2(unityScreenPos.x, Screen.height - unityScreenPos.y);
            return panel != null ? RuntimePanelUtils.ScreenToPanel(panel, topLeftScreen) : topLeftScreen;
        }

        private static void ProjectToPanel(
            Camera cam,
            IPanel panel,
            Vector2 panelSize,
            Vector2 panelCenter,
            Vector3 worldPos,
            float edgeMargin,
            out Vector2 markerPos,
            out bool isOnScreen,
            out Vector2 rawPanelPos)
        {
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            bool behind = sp.z < 0f;
            if (behind)
            {
                sp.x = Screen.width - sp.x;
                sp.y = Screen.height - sp.y;
            }

            rawPanelPos = ScreenToPanelTopLeft(panel, sp);
            isOnScreen = !behind
                && rawPanelPos.x >= edgeMargin && rawPanelPos.x <= panelSize.x - edgeMargin
                && rawPanelPos.y >= edgeMargin && rawPanelPos.y <= panelSize.y - edgeMargin;

            if (isOnScreen)
            {
                markerPos = rawPanelPos;
                return;
            }

            Vector2 dir = rawPanelPos - panelCenter;
            if (dir.sqrMagnitude < 0.001f)
                dir = Vector2.down;

            float halfW = Mathf.Max(1f, panelCenter.x - edgeMargin);
            float halfH = Mathf.Max(1f, panelCenter.y - edgeMargin);
            float sx = Mathf.Abs(dir.x) > 0.0001f ? halfW / Mathf.Abs(dir.x) : float.MaxValue;
            float sy = Mathf.Abs(dir.y) > 0.0001f ? halfH / Mathf.Abs(dir.y) : float.MaxValue;
            markerPos = panelCenter + dir * Mathf.Min(sx, sy);
        }

        private void PlaceVisorLabel(Vector2 centerPos, string text, Color color, float width)
        {
            if (_visorLabelsLayer == null)
                return;

            Label lbl;
            if (_usedLabelCount < _labelPool.Count)
            {
                lbl = _labelPool[_usedLabelCount];
            }
            else
            {
                lbl = new Label();
                lbl.pickingMode = PickingMode.Ignore;
                lbl.AddToClassList("visor-label");
                _visorLabelsLayer.Add(lbl);
                _labelPool.Add(lbl);
            }

            _usedLabelCount++;
            lbl.RemoveFromClassList("hidden");
            lbl.text = text;
            lbl.style.color = color;
            lbl.style.width = width;
            lbl.style.left = centerPos.x - width * 0.5f;
            lbl.style.top = centerPos.y - 9f;
        }

        private void HideUnusedVisorLabels()
        {
            for (int i = _usedLabelCount; i < _labelPool.Count; i++)
                _labelPool[i].AddToClassList("hidden");
        }

        private void FlashCard(VisualElement card)
        {
            if (card == null)
                return;
            card.AddToClassList("loadout-card--flash");
            card.schedule.Execute(() => card.RemoveFromClassList("loadout-card--flash")).StartingIn(130);
        }

        private bool EvaluateLockWeaponRange(
            NetworkAircraft local,
            Vector3 targetWorldPos,
            out string rangeLabel,
            out Color rangeColor,
            out bool inRange,
            out bool offBore,
            out float proximity01,
            out float weaponRange)
        {
            rangeLabel = string.Empty;
            rangeColor = Muted;
            inRange = false;
            offBore = false;
            proximity01 = 0f;
            weaponRange = 0f;

            if (local == null || _cachedLoadout == null)
                return false;

            // Prioritize Secondary (missiles/rail/drone), then Ultimate (swarm), then Basic (autocannon)
            int chosenSlot = -1;
            AbilityDefinitionSO chosenDef = null;
            AbilityRuntimeParams chosenParams = default;

            int[] prioritySlots = { (int)AbilitySlotType.SecondaryFire, (int)AbilitySlotType.Ultimate, (int)AbilitySlotType.BasicFire };
            for (int idx = 0; idx < prioritySlots.Length; idx++)
            {
                int slot = prioritySlots[idx];
                AbilityDefinitionSO def = _cachedLoadout.GetSlotDefinition(slot);
                AbilityRuntimeBase rt = _cachedLoadout.GetSlotRuntime(slot);
                if (def != null && rt != null && def.UsesTargetRange && rt.EffectiveParams.Range > 0f)
                {
                    chosenSlot = slot;
                    chosenDef = def;
                    chosenParams = rt.EffectiveParams;
                    break;
                }
            }

            if (chosenDef == null)
                return false;

            float dist = Vector3.Distance(local.VisualTarget.position, targetWorldPos);
            weaponRange = chosenParams.Range;
            bool distOk = dist <= weaponRange;
            bool coneOk = IsTargetInWeaponCone(local, targetWorldPos, chosenDef);
            inRange = distOk && coneOk;
            offBore = distOk && !coneOk;
            proximity01 = weaponRange > 1f ? Mathf.Clamp01(1f - (dist / weaponRange)) : 0f;

            string slotTag = chosenSlot == (int)AbilitySlotType.SecondaryFire
                ? ConnectionUI.GetShortAbilityLabel(chosenDef.DisplayName).ToUpperInvariant()
                : (chosenSlot == (int)AbilitySlotType.Ultimate ? "ULT" : "GUN");

            if (inRange)
            {
                rangeLabel = $"{slotTag} IN RANGE • {Mathf.RoundToInt(dist)}M";
                rangeColor = new Color(0.18f, 0.9f, 0.62f, 1f);
            }
            else if (offBore)
            {
                rangeLabel = $"{slotTag} ALIGN NOSE • {Mathf.RoundToInt(dist)}M";
                rangeColor = Yellow;
            }
            else
            {
                rangeLabel = $"{slotTag} OUT • {Mathf.RoundToInt(dist)}M / {Mathf.RoundToInt(weaponRange)}M";
                rangeColor = new Color(1f, 0.42f, 0.32f, 1f);
            }

            return true;
        }

        private static bool IsTargetInWeaponCone(NetworkAircraft local, Vector3 targetWorldPos, AbilityDefinitionSO def)
        {
            if (local == null || def == null)
                return true;

            float coneHalfAngle = 0f;
            if (def is HomingMissileAbilitySO homing)
                coneHalfAngle = homing.LockConeHalfAngleDeg;
            else if (def is MissileSwarmAbilitySO swarm)
                coneHalfAngle = swarm.ConeHalfAngleDeg;

            if (coneHalfAngle <= 0.1f)
                return true;

            Vector3 toTarget = targetWorldPos - local.VisualTarget.position;
            if (toTarget.sqrMagnitude < 0.01f)
                return true;

            return Vector3.Angle(local.VisualTarget.forward, toTarget.normalized) <= coneHalfAngle;
        }

        private void InspectAbility(AbilitySlotType slot, AbilityDefinitionSO def, Color accent)
        {
            PopulateTelemetryInspector(
                slot,
                def,
                accent,
                _inspectorGlyph,
                _inspectorSlotTag,
                _inspectorName,
                _inspectorStatsRow,
                _inspectorDesc);
        }

        private void InspectPauseAbility(AbilitySlotType slot, AbilityDefinitionSO def, Color accent)
        {
            PopulateTelemetryInspector(
                slot,
                def,
                accent,
                _pauseInspectorGlyph,
                _pauseInspectorSlotTag,
                _pauseInspectorName,
                _pauseInspectorStatsRow,
                _pauseInspectorDesc);
        }

        private void PopulateTelemetryInspector(
            AbilitySlotType slot,
            AbilityDefinitionSO def,
            Color accent,
            AbilityGlyphElement glyph,
            Label slotTag,
            Label nameLabel,
            VisualElement statsRow,
            Label descLabel)
        {
            if (def == null)
                return;

            glyph?.SetGlyph(def.AbilityId, accent);

            if (slotTag != null)
            {
                string keyTag = slot == AbilitySlotType.SecondaryFire ? "RMB // SECONDARY"
                    : slot == AbilitySlotType.Tactical ? "SPACE // TACTICAL"
                    : slot == AbilitySlotType.Ultimate ? "E // ULTIMATE"
                    : "LMB // BASIC";
                slotTag.text = $"SYSTEM TELEMETRY // {keyTag}";
                slotTag.style.color = accent;
            }

            if (nameLabel != null)
                nameLabel.text = def.DisplayName.ToUpperInvariant();

            if (statsRow != null)
            {
                statsRow.Clear();
                def.FillTelemetryChips(_telemetryChipBuffer);
                for (int i = 0; i < _telemetryChipBuffer.Count; i++)
                {
                    Label chip = new Label(_telemetryChipBuffer[i]);
                    chip.AddToClassList("inspector-stat-chip");
                    if (i == 0)
                        chip.AddToClassList("inspector-stat-chip--primary");
                    else
                        chip.style.borderLeftColor = accent;
                    statsRow.Add(chip);
                }
            }

            if (descLabel != null)
            {
                string desc = !string.IsNullOrWhiteSpace(def.Description)
                    ? def.Description
                    : (def.RequiresRadarLock
                        ? "Lock-guided combat system. Acquire target with [MMB] and watch the Kiroshi range gauge before firing."
                        : "Modular Cyberdeck flight combat system. Armed immediately on launch.");
                descLabel.text = desc;
            }
        }

        private void UpdateKiroshiParallaxAndFx(NetworkAircraft local, float hpCur, float hpFrac, bool isDead, bool radarHacked)
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);

            // Hull damage impact detection -> brief crimson retinal flash + chromatic glitch bars
            if (_lastHullValue >= 0f && hpCur < _lastHullValue - 0.1f && !isDead)
                _damageFlash01 = 1f;
            _lastHullValue = hpCur;
            _damageFlash01 = Mathf.MoveTowards(_damageFlash01, 0f, dt * 3.8f);

            // Compute subtle flight inertia + aim parallax offset (tightly clamped so HUD stays razor-sharp)
            Vector2 targetParallax = Vector2.zero;
            if (!isDead && !_isPauseMenuOpen && local != null && local.VisualTarget != null)
            {
                Vector3 fwd = local.VisualTarget.forward;
                Vector3 right = local.VisualTarget.right;
                Vector3 up = local.VisualTarget.up;
                if (_prevAircraftForward.sqrMagnitude > 0.5f)
                {
                    Vector3 deltaFwd = (fwd - _prevAircraftForward) / dt;
                    float yawRate = Vector3.Dot(deltaFwd, right);
                    float pitchRate = Vector3.Dot(deltaFwd, up);
                    targetParallax.x -= Mathf.Clamp(yawRate * 3.2f, -6f, 6f);
                    targetParallax.y += Mathf.Clamp(pitchRate * 3.2f, -5f, 5f);
                }
                _prevAircraftForward = fwd;

                Mouse mouse = Mouse.current;
                if (mouse != null && Screen.width > 10 && Screen.height > 10)
                {
                    Vector2 m = mouse.position.ReadValue();
                    float nx = (m.x / Screen.width) * 2f - 1f;
                    float ny = (m.y / Screen.height) * 2f - 1f;
                    targetParallax.x -= Mathf.Clamp(nx * 4.5f, -4.5f, 4.5f);
                    targetParallax.y += Mathf.Clamp(ny * 3.5f, -3.5f, 3.5f);
                }

                // Add brief micro-jitter during hull damage impact
                if (_damageFlash01 > 0.1f)
                {
                    float t = Time.unscaledTime * 85f;
                    targetParallax.x += Mathf.Sin(t) * 4.5f * _damageFlash01;
                    targetParallax.y += Mathf.Cos(t * 1.3f) * 2.5f * _damageFlash01;
                }

                targetParallax.x = Mathf.Clamp(targetParallax.x, -10f, 10f);
                targetParallax.y = Mathf.Clamp(targetParallax.y, -8f, 8f);
            }
            else
            {
                _prevAircraftForward = Vector3.zero;
            }

            _parallaxOffset = Vector2.Lerp(_parallaxOffset, targetParallax, 1f - Mathf.Exp(-10f * dt));

            // Apply layered Kiroshi parallax sway to outer HUD wings
            if (_hudTopLeft != null)
                _hudTopLeft.style.translate = new Translate(_parallaxOffset.x * 0.85f, _parallaxOffset.y * 0.85f);
            if (_feedPanel != null)
                _feedPanel.style.translate = new Translate(_parallaxOffset.x * 0.75f, _parallaxOffset.y * 0.75f);
            if (_bottomDock != null)
                _bottomDock.style.translate = new Translate(_parallaxOffset.x * 0.55f, _parallaxOffset.y * 0.45f);

            // Decay Phase 6C.3 light peripheral ability visor timers
            _empArcs01      = Mathf.MoveTowards(_empArcs01,      0f, dt * 1.35f);
            _warpSnap01     = Mathf.MoveTowards(_warpSnap01,     0f, dt * 3.1f);
            _chronoRewind01 = Mathf.MoveTowards(_chronoRewind01, 0f, dt * 2.1f);
            _cobraGForce01  = Mathf.MoveTowards(_cobraGForce01,  0f, dt * 2.4f);
            _weaponKick01   = Mathf.MoveTowards(_weaponKick01,   0f, dt * 6.5f);
            _blastGlare01   = Mathf.MoveTowards(_blastGlare01,   0f, dt * 2.6f);
            _cyberHack01    = Mathf.MoveTowards(_cyberHack01,    0f, dt * 1.9f);

            // Feed reactive state into KiroshiVisorElement
            if (_visor != null)
            {
                bool empShock = local != null && local.HasFlightModifier("emp_shock");
                bool boostMod = local != null && (local.HasFlightModifier("afterburner") || local.HasFlightModifier("overdrive"));
                bool overdriveMod = local != null && local.HasFlightModifier("overdrive");
                bool kamikazeMod = local != null && local.IsKamikazeActive;
                bool stealthMod = local != null && local.IsStealthed;
                float throttleBoost = local != null ? Mathf.InverseLerp(0.84f, 1f, local.CurrentState.Throttle) : 0f;
                float lowHull = (!isDead && hpFrac < 0.30f)
                    ? (0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 7.5f)))
                    : 0f;

                _visor.ParallaxOffset = _parallaxOffset;
                _visor.DamageFlash01 = _damageFlash01;
                _visor.LowHullPulse01 = lowHull;
                _visor.BoostIntensity01 = isDead ? 0f : Mathf.Clamp01(boostMod ? 1f : throttleBoost * 0.65f);
                _visor.JamStatic01 = isDead ? 0f : ((radarHacked || empShock) ? 1f : 0f);

                _visor.EmpArcs01 = isDead ? 0f : Mathf.Max(_empArcs01, empShock ? 0.65f : 0f);
                _visor.WarpSnap01 = isDead ? 0f : _warpSnap01;
                _visor.WarpSnapColor = _warpSnapColor;
                _visor.ChronoRewind01 = isDead ? 0f : _chronoRewind01;
                _visor.CobraGForce01 = isDead ? 0f : _cobraGForce01;
                _visor.KamikazeOverlay01 = isDead ? 0f : (kamikazeMod ? 1f : 0f);
                _visor.StealthOverlay01 = isDead ? 0f : (stealthMod ? 1f : 0f);
                _visor.OverdriveOverlay01 = isDead ? 0f : (overdriveMod ? 1f : 0f);
                _visor.WeaponKick01 = isDead ? 0f : _weaponKick01;
                _visor.WeaponKickColor = _weaponKickColor;
                _visor.BlastGlare01 = isDead ? 0f : _blastGlare01;
                _visor.BlastGlareColor = _blastGlareColor;
                _visor.CyberHack01 = isDead ? 0f : Mathf.Max(_cyberHack01, radarHacked ? 0.55f : 0f);
                _visor.TimeSec = Time.unscaledTime;
            }
        }

        private string ResolveAbilityName(string abilityId, string fallback)
        {
            AbilityRegistrySO reg = ResolveRegistry();
            if (reg != null && !string.IsNullOrEmpty(abilityId) && reg.TryGetAbility(abilityId, out AbilityDefinitionSO def) && def != null)
                return def.DisplayName;
            return fallback;
        }
    }
}
