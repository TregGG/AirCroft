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

        // Main Menu & Split Lobby Browser elements (Disconnected — v3)
        private VisualElement _mainMenuScreen;
        private VisualElement _mmCard;
        private Label _mmSteamStatusPill;
        private VisualElement _mmPrimaryStack;
        private Button _mmPlayBtn;
        private Button _mmSettingsBtn;
        private Button _mmQuitBtn;

        private VisualElement _playBrowserScreen;
        private Label _browserSteamStatusPill;
        private Label _browserLobbyCountLabel;
        private Button _browserBackBtn;
        private Button _browserHostBtn;
        private Button _browserLanToggleBtn;
        private Button _lanHostBtn;
        private Button _lanJoinBtn;
        private VisualElement _mmLanSection;
        private TextField _mmLobbySearchInput;
        private Button _mmLobbyRefreshBtn;
        private Button _mmFilterAllBtn;
        private Button _mmFilterPublicBtn;
        private Button _mmFilterPrivateBtn;
        private ScrollView _mmLobbyBrowserScroll;
        private VisualElement _mmJoinPasswordBox;
        private Label _mmJoinPasswordTitle;
        private TextField _mmJoinPasswordInput;
        private Button _mmJoinPasswordSubmitBtn;
        private Button _mmJoinPasswordCancelBtn;
        private Label _mmSteamFeedbackLabel;

        // Host Setup Popup Modal (Phase 5B)
        private VisualElement _hostSetupBackdrop;
        private TextField _hostPopupCallsignInput;
        private TextField _mmLobbyNameInput;
        private Button _mmPrivacyPublicBtn;
        private Button _mmPrivacyPrivateBtn;
        private TextField _mmLobbyPasswordInput;
        private Button _hostMax4Btn;
        private Button _hostMax8Btn;
        private Button _hostMax12Btn;
        private Button _hostMax16Btn;
        private Button _hostArenaNightBtn;
        private Button _hostArenaDayBtn;
        private Button _hostArenaSunsetBtn;
        private Label _hostPopupFeedback;
        private Button _hostPopupCancelBtn;
        private Button _mmConfirmConnectBtn;

        // Main Menu Settings Modal (Phase 5B)
        private VisualElement _settingsBackdrop;
        private Button _settingsCloseBtn;
        private Button _mmAudioMuteBtn;
        private Button _mmRumbleBtn;
        private Button _mmInvertYBtn;
        private Button _mmGfxQualityBtn;
        private Label _mmGamepadStatus;
        private Slider _mmVolMaster;
        private Slider _mmVolSfx;
        private Slider _mmVolEngines;
        private Slider _mmVolUi;
        private Slider _mmVolAmbience;
        private Label _mmVolMasterPct;
        private Label _mmVolSfxPct;
        private Label _mmVolEnginesPct;
        private Label _mmVolUiPct;
        private Label _mmVolAmbiencePct;
        private Slider _mmCamShake;
        private Label _mmCamShakePct;

        private bool _isPlayBrowserOpen;
        private bool _isHostSetupOpen;
        private bool _isSettingsModalOpen;
        private bool _isLanDrawerOpen;
        private bool _mmHostPrivate;
        private int _hostMaxPlayers = SteamLobbyManager.DefaultMaxMembers;
        private int _mmBrowserFilter; // 0 = All, 1 = Public, 2 = Private
        private bool _userEditedCallsign;
        private SteamLobbyManager.SteamLobbySummary? _selectedPrivateLobby;
        private SteamLobbyManager _steamLobbyMgr;
        private bool _steamEventsBound;

        // Invite Steam Friends Modal elements (Phase 5A)
        private VisualElement _inviteFriendsBackdrop;
        private Label _inviteModalLobbyLabel;
        private TextField _inviteFriendSearchInput;
        private Button _inviteFriendRefreshBtn;
        private ScrollView _inviteFriendsScroll;
        private Label _inviteModalFeedback;
        private Button _inviteCopyLinkBtn;
        private Button _inviteOverlayBtn;
        private Button _inviteCloseBtn;
        private bool _isInviteModalOpen;
        private readonly HashSet<ulong> _invitedFriendIds = new HashSet<ulong>();
        private List<SteamLobbyManager.SteamFriendInfo> _cachedSteamFriends = new List<SteamLobbyManager.SteamFriendInfo>();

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
        private Button _hangarInviteSteamBtn;
        private Button _hangarDisconnectBtn;
        private VisualElement _hangarJetRow;
        private VisualElement _hangarDeckStrip;
        private readonly List<(string JetId, VisualElement Card, Label ActivePill)> _jetCards = new List<(string, VisualElement, Label)>(3);
        private string _lastRosterHash = string.Empty;
        private string _lastHangarDeckHash = string.Empty;
        private string _lastRespawnDeckHash = string.Empty;
        private string _lastPauseDeckHash = string.Empty;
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
        private VisualElement _inspectorChipsRow;
        private VisualElement _inspectorStatsRow;
        private Label _inspectorDesc;

        private AbilityGlyphElement _pauseInspectorGlyph;
        private Label _pauseInspectorSlotTag;
        private Label _pauseInspectorName;
        private VisualElement _pauseInspectorChipsRow;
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
        private Label _hudHullSubLabel;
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
        private VisualElement _respawnDeckStrip;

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
        private Label _lbMetaLabel;
        private string _lastLeaderboardHash = string.Empty;
        private readonly List<NetworkAircraft> _leaderboardSort = new List<NetworkAircraft>(16);

        // Pause Menu (2-Column Tabbed v2)
        private VisualElement _pauseBackdrop;
        private VisualElement _pauseScanBeam;
        private Button _pauseTabLoadout;
        private Button _pauseTabAudio;
        private VisualElement _pausePaneLoadout;
        private VisualElement _pausePaneAudio;
        private VisualElement _pauseSlotSelectorRow;
        private Label _pauseSlotOptionsTitle;
        private VisualElement _pauseOptionsGrid;
        private VisualElement _pauseQueuedDeckCol;
        private AbilitySlotType _pauseActiveSlot = AbilitySlotType.SecondaryFire;
        private ScrollView _pauseSlotsContainer;
        private Button _pauseResumeBtn;
        private Button _pauseHangarBtn;
        private Button _pauseInviteSteamBtn;
        private Button _pauseCancelSwapsBtn;
        private Button _pauseDisconnectBtn;
        private Button _pauseQuitBtn;
        private Button _pauseAudioMuteBtn;
        private Button _pauseRumbleBtn;
        private Button _pauseInvertYBtn;
        private Button _pauseGfxQualityBtn;
        private Label _pauseGamepadStatus;
        private VisualElement _gamepadCursor;
        private Vector2 _gamepadCursorPos;
        private bool _gamepadCursorInit;
        private VisualElement _gamepadHoveredEl;
        private bool _wasDeadForHaptics;
        private bool _wasEmpForHaptics;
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
        private Slider _pauseCamShake;
        private Label _pauseCamShakePct;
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
            public VisualElement CooldownSweep;
            public Label KeyLabel;
            public Label UltReadyPill;
            public Label StatusLabel;
            public AbilityGlyphElement Glyph;
            public Label NameLabel;
            public SlantedBarElement Bar;
            public VisualElement FooterContainer;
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

        private static readonly Color White = new Color(0.949f, 0.980f, 1f, 1f);
        private static readonly Color Cyan = new Color(0.369f, 0.965f, 1f, 1f);
        private static readonly Color Yellow = new Color(0.988f, 0.933f, 0.035f, 1f);
        private static readonly Color Crimson = new Color(1f, 0.231f, 0.361f, 1f);
        private static readonly Color Teal = new Color(0.078f, 0.902f, 0.824f, 1f);
        private static readonly Color ReadyGreen = new Color(0.180f, 0.898f, 0.616f, 1f);
        private static readonly Color Muted = new Color(0.604f, 0.690f, 0.745f, 1f);
        private static readonly Color BarTrackDark = new Color(0.165f, 0.078f, 0.118f, 0.92f);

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
            SteamBootstrap.SteamInitializedChanged += HandleSteamInitializedChanged;
            BindSteamLobbyEvents();
            ApplyDefaultSteamCallsignAndLobbyName();
            RefreshSteamStatusUi();
        }

        private void OnDisable()
        {
            OnUiSoundCue -= PlayUiSoundCue;
            ConnectionUI.ArenaSelectionChanged -= HandleArenaSelectionChanged;
            ConnectionUI.JetSelectionChanged -= HandleJetSelectionChanged;
            NetworkMatchLobby.LobbyStateChanged -= HandleLobbyStateChanged;
            ConnectionUI.KillConfirmed -= HandleKillConfirmed;
            LocalVisualEffectRunner.VisorFxTriggered -= HandleWorldVisorFx;
            SteamBootstrap.SteamInitializedChanged -= HandleSteamInitializedChanged;
            UnbindSteamLobbyEvents();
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
            _mmCard = _root.Q<VisualElement>("main-menu-card");
            _mmSteamStatusPill = _root.Q<Label>("mm-steam-status-pill");
            _mmPrimaryStack = _root.Q<VisualElement>("main-menu-primary");
            _mmPlayBtn = _root.Q<Button>("mm-play-btn");
            _mmSettingsBtn = _root.Q<Button>("mm-settings-btn");
            _mmQuitBtn = _root.Q<Button>("mm-quit-btn");

            _playBrowserScreen = _root.Q<VisualElement>("play-browser-screen");
            _browserSteamStatusPill = _root.Q<Label>("browser-steam-status-pill");
            _browserLobbyCountLabel = _root.Q<Label>("browser-lobby-count");
            _browserBackBtn = _root.Q<Button>("browser-back-btn");
            _browserHostBtn = _root.Q<Button>("browser-host-btn");
            _browserLanToggleBtn = _root.Q<Button>("browser-lan-toggle-btn");
            _lanHostBtn = _root.Q<Button>("lan-host-btn");
            _lanJoinBtn = _root.Q<Button>("lan-join-btn");
            _mmLanSection = _root.Q<VisualElement>("mm-lan-section");
            _mmLobbySearchInput = _root.Q<TextField>("mm-lobby-search-input");
            _mmLobbyRefreshBtn = _root.Q<Button>("mm-lobby-refresh-btn");
            _mmFilterAllBtn = _root.Q<Button>("mm-filter-all-btn");
            _mmFilterPublicBtn = _root.Q<Button>("mm-filter-public-btn");
            _mmFilterPrivateBtn = _root.Q<Button>("mm-filter-private-btn");
            _mmLobbyBrowserScroll = _root.Q<ScrollView>("mm-lobby-browser-scroll");
            _mmJoinPasswordBox = _root.Q<VisualElement>("mm-join-password-box");
            _mmJoinPasswordTitle = _root.Q<Label>("mm-join-password-title");
            _mmJoinPasswordInput = _root.Q<TextField>("mm-join-password-input");
            _mmJoinPasswordSubmitBtn = _root.Q<Button>("mm-join-password-submit-btn");
            _mmJoinPasswordCancelBtn = _root.Q<Button>("mm-join-password-cancel-btn");
            _mmSteamFeedbackLabel = _root.Q<Label>("mm-steam-feedback-label");

            _hostSetupBackdrop = _root.Q<VisualElement>("host-setup-backdrop");
            _hostPopupCallsignInput = _root.Q<TextField>("host-popup-callsign-input");
            _mmLobbyNameInput = _root.Q<TextField>("mm-lobby-name-input");
            _mmPrivacyPublicBtn = _root.Q<Button>("mm-privacy-public-btn");
            _mmPrivacyPrivateBtn = _root.Q<Button>("mm-privacy-private-btn");
            _mmLobbyPasswordInput = _root.Q<TextField>("mm-lobby-password-input");
            _hostMax4Btn = _root.Q<Button>("host-max-4");
            _hostMax8Btn = _root.Q<Button>("host-max-8");
            _hostMax12Btn = _root.Q<Button>("host-max-12");
            _hostMax16Btn = _root.Q<Button>("host-max-16");
            _hostArenaNightBtn = _root.Q<Button>("host-arena-night");
            _hostArenaDayBtn = _root.Q<Button>("host-arena-day");
            _hostArenaSunsetBtn = _root.Q<Button>("host-arena-sunset");
            _hostPopupFeedback = _root.Q<Label>("host-popup-feedback");
            _hostPopupCancelBtn = _root.Q<Button>("host-popup-cancel-btn");
            _mmConfirmConnectBtn = _root.Q<Button>("mm-confirm-connect-btn");

            _settingsBackdrop = _root.Q<VisualElement>("settings-backdrop");
            _settingsCloseBtn = _root.Q<Button>("settings-close-btn");
            _mmAudioMuteBtn = _root.Q<Button>("mm-audio-mute-btn");
            _mmRumbleBtn = _root.Q<Button>("mm-rumble-btn");
            _mmInvertYBtn = _root.Q<Button>("mm-invert-y-btn");
            _mmGfxQualityBtn = _root.Q<Button>("mm-gfx-quality-btn");
            _mmGamepadStatus = _root.Q<Label>("mm-gamepad-status");
            _mmVolMaster = _root.Q<Slider>("mm-vol-master");
            _mmVolSfx = _root.Q<Slider>("mm-vol-sfx");
            _mmVolEngines = _root.Q<Slider>("mm-vol-engines");
            _mmVolUi = _root.Q<Slider>("mm-vol-ui");
            _mmVolAmbience = _root.Q<Slider>("mm-vol-ambience");
            _mmVolMasterPct = _root.Q<Label>("mm-vol-master-pct");
            _mmVolSfxPct = _root.Q<Label>("mm-vol-sfx-pct");
            _mmVolEnginesPct = _root.Q<Label>("mm-vol-engines-pct");
            _mmVolUiPct = _root.Q<Label>("mm-vol-ui-pct");
            _mmVolAmbiencePct = _root.Q<Label>("mm-vol-ambience-pct");
            _mmCamShake = _root.Q<Slider>("mm-cam-shake");
            _mmCamShakePct = _root.Q<Label>("mm-cam-shake-pct");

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
            _hangarInviteSteamBtn = _root.Q<Button>("hangar-invite-steam-btn");
            _hangarDisconnectBtn = _root.Q<Button>("hangar-disconnect-btn");
            _hangarJetRow = _root.Q<VisualElement>("hangar-jet-row");
            _hangarDeckStrip = _root.Q<VisualElement>("hangar-deck-strip");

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
            _inspectorChipsRow = _root.Q<VisualElement>("inspector-chips-row");
            _inspectorStatsRow = _root.Q<VisualElement>("inspector-stats-row");
            _inspectorDesc = _root.Q<Label>("inspector-desc");

            _pauseInspectorGlyph = _root.Q<AbilityGlyphElement>("pause-inspector-glyph");
            _pauseInspectorSlotTag = _root.Q<Label>("pause-inspector-slot-tag");
            _pauseInspectorName = _root.Q<Label>("pause-inspector-name");
            _pauseInspectorChipsRow = _root.Q<VisualElement>("pause-inspector-chips-row");
            _pauseInspectorStatsRow = _root.Q<VisualElement>("pause-inspector-stats-row");
            _pauseInspectorDesc = _root.Q<Label>("pause-inspector-desc");

            _hudLayer = _root.Q<VisualElement>("hud-layer");
            _hudTopLeft = _root.Q<VisualElement>("hud-top-left");
            _feedPanel = _root.Q<VisualElement>("feed-panel");
            _bottomDock = _root.Q<VisualElement>("bottom-dock");
            _visorLabelsLayer = _root.Q<VisualElement>("visor-labels-layer");
            _hullBar = _root.Q<SlantedBarElement>("hud-hull-bar");
            _hullValueLabel = _root.Q<Label>("hud-hull-value");
            _hudHullSubLabel = _root.Q<Label>("hud-hull-sub");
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
            _respawnDeckStrip = _root.Q<VisualElement>("respawn-deck-strip");

            _killPopup = _root.Q<VisualElement>("kill-popup");
            _killPopupScan = _root.Q<VisualElement>("kill-popup-scan");
            _killPopupTitle = _root.Q<Label>("kill-popup-title");
            _killPopupBonus = _root.Q<Label>("kill-popup-bonus");
            _killPopupVictim = _root.Q<Label>("kill-popup-victim");
            _killPopupBar = _root.Q<SlantedBarElement>("kill-popup-bar");

            _leaderboardOverlay = _root.Q<VisualElement>("leaderboard-overlay");
            _leaderboardRows = _root.Q<VisualElement>("leaderboard-rows");
            _lbScanBeam = _root.Q<VisualElement>("lb-scan-beam");
            _lbMetaLabel = _root.Q<Label>("lb-meta-label");

            _pauseBackdrop = _root.Q<VisualElement>("pause-backdrop");
            _pauseScanBeam = _root.Q<VisualElement>("pause-scan-beam");
            _pauseTabLoadout = _root.Q<Button>("pause-tab-loadout");
            _pauseTabAudio = _root.Q<Button>("pause-tab-audio");
            _pausePaneLoadout = _root.Q<VisualElement>("pause-pane-loadout");
            _pausePaneAudio = _root.Q<VisualElement>("pause-pane-audio");
            _pauseSlotSelectorRow = _root.Q<VisualElement>("pause-slot-selector-row");
            _pauseSlotOptionsTitle = _root.Q<Label>("pause-slot-options-title");
            _pauseOptionsGrid = _root.Q<VisualElement>("pause-options-grid");
            _pauseQueuedDeckCol = _root.Q<VisualElement>("pause-queued-deck-col");
            _pauseSlotsContainer = _root.Q<ScrollView>("pause-slots-container");

            if (_pauseTabLoadout != null) _pauseTabLoadout.clicked += () => SetPauseTab(false);
            if (_pauseTabAudio != null) _pauseTabAudio.clicked += () => SetPauseTab(true);
            _pauseResumeBtn = _root.Q<Button>("pause-resume-btn");
            _pauseHangarBtn = _root.Q<Button>("pause-hangar-btn");
            _pauseInviteSteamBtn = _root.Q<Button>("pause-invite-steam-btn");
            _pauseCancelSwapsBtn = _root.Q<Button>("pause-cancel-swaps-btn");

            _inviteFriendsBackdrop = _root.Q<VisualElement>("invite-friends-backdrop");
            _inviteModalLobbyLabel = _root.Q<Label>("invite-modal-lobby-label");
            _inviteFriendSearchInput = _root.Q<TextField>("invite-friend-search-input");
            _inviteFriendRefreshBtn = _root.Q<Button>("invite-friend-refresh-btn");
            _inviteFriendsScroll = _root.Q<ScrollView>("invite-friends-scroll");
            _inviteModalFeedback = _root.Q<Label>("invite-modal-feedback");
            _inviteCopyLinkBtn = _root.Q<Button>("invite-copy-link-btn");
            _inviteOverlayBtn = _root.Q<Button>("invite-overlay-btn");
            _inviteCloseBtn = _root.Q<Button>("invite-close-btn");
            _pauseDisconnectBtn = _root.Q<Button>("pause-disconnect-btn");
            _pauseQuitBtn = _root.Q<Button>("pause-quit-btn");

            _pauseAudioMuteBtn = _root.Q<Button>("pause-audio-mute-btn");
            _pauseRumbleBtn = _root.Q<Button>("pause-rumble-btn");
            _pauseInvertYBtn = _root.Q<Button>("pause-invert-y-btn");
            _pauseGfxQualityBtn = _root.Q<Button>("pause-gfx-quality-btn");
            _pauseGamepadStatus = _root.Q<Label>("pause-gamepad-status");
            _gamepadCursor = _root.Q<VisualElement>("gamepad-cursor");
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
            _pauseCamShake = _root.Q<Slider>("pause-cam-shake");
            _pauseCamShakePct = _root.Q<Label>("pause-cam-shake-pct");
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
                if (_hostPopupCallsignInput != null)
                    _hostPopupCallsignInput.SetValueWithoutNotify(ConnectionUI.LocalPlayerName);
                if (_ipInput != null)
                    _ipInput.SetValueWithoutNotify(_connectionUi.ServerAddress);
                if (_portInput != null)
                    _portInput.SetValueWithoutNotify(_connectionUi.ServerPort.ToString());
            }

            if (_callsignInput != null)
            {
                _callsignInput.RegisterValueChangedCallback(evt =>
                {
                    _userEditedCallsign = true;
                    _hostPopupCallsignInput?.SetValueWithoutNotify(evt.newValue);
                    if (_connectionUi != null)
                        _connectionUi.SetLocalPlayerName(evt.newValue);
                });
            }

            if (_hostPopupCallsignInput != null)
            {
                _hostPopupCallsignInput.RegisterValueChangedCallback(evt =>
                {
                    _userEditedCallsign = true;
                    _callsignInput?.SetValueWithoutNotify(evt.newValue);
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

            // Forced ALL CAPS Steam lobby inputs
            BindUppercaseTextField(_mmLobbyNameInput);
            BindUppercaseTextField(_mmLobbyPasswordInput);
            BindUppercaseTextField(_mmLobbySearchInput, _ => RebuildSteamLobbyBrowserRows());
            BindUppercaseTextField(_mmJoinPasswordInput);

            if (_mmJoinPasswordInput != null)
            {
                _mmJoinPasswordInput.RegisterCallback<KeyDownEvent>(evt =>
                {
                    if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                    {
                        SubmitPrivateLobbyPassword();
                        evt.StopPropagation();
                    }
                });
            }

            // Main Menu (PLAY / SETTINGS / QUIT), Split Lobby Browser, Host Setup Popup, & Settings Modal
            BindHoverCue(_mmPlayBtn);
            BindHoverCue(_mmSettingsBtn);
            BindHoverCue(_mmQuitBtn);
            BindHoverCue(_browserBackBtn);
            BindHoverCue(_browserHostBtn);
            BindHoverCue(_browserLanToggleBtn);
            BindHoverCue(_lanHostBtn);
            BindHoverCue(_lanJoinBtn);
            BindHoverCue(_mmLobbyRefreshBtn);
            BindHoverCue(_mmFilterAllBtn);
            BindHoverCue(_mmFilterPublicBtn);
            BindHoverCue(_mmFilterPrivateBtn);
            BindHoverCue(_mmJoinPasswordSubmitBtn);
            BindHoverCue(_mmJoinPasswordCancelBtn);
            BindHoverCue(_mmPrivacyPublicBtn);
            BindHoverCue(_mmPrivacyPrivateBtn);
            BindHoverCue(_hostMax4Btn);
            BindHoverCue(_hostMax8Btn);
            BindHoverCue(_hostMax12Btn);
            BindHoverCue(_hostMax16Btn);
            BindHoverCue(_hostArenaNightBtn);
            BindHoverCue(_hostArenaDayBtn);
            BindHoverCue(_hostArenaSunsetBtn);
            BindHoverCue(_hostPopupCancelBtn);
            BindHoverCue(_mmConfirmConnectBtn);
            BindHoverCue(_settingsCloseBtn);
            BindHoverCue(_hangarStartMatchBtn);
            BindHoverCue(_hangarSpawnBtn);
            BindHoverCue(_hangarInviteSteamBtn);
            BindHoverCue(_hangarDisconnectBtn);
            BindHoverCue(_pauseInviteSteamBtn);

            if (_mmPlayBtn != null)
                _mmPlayBtn.clicked += OpenPlayBrowserScreen;
            if (_mmSettingsBtn != null)
                _mmSettingsBtn.clicked += OpenSettingsModal;
            if (_mmQuitBtn != null)
                _mmQuitBtn.clicked += QuitApplication;

            if (_browserBackBtn != null)
                _browserBackBtn.clicked += ClosePlayBrowserScreen;
            if (_browserHostBtn != null)
                _browserHostBtn.clicked += OpenHostSetupModal;
            if (_browserLanToggleBtn != null)
            {
                _browserLanToggleBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("select");
                    SetLanDrawerOpen(!_isLanDrawerOpen);
                };
            }

            if (_lanHostBtn != null)
            {
                _lanHostBtn.clicked += () =>
                {
                    SyncEndpointFromInputs();
                    if (_callsignInput != null && _connectionUi != null)
                        _connectionUi.SetLocalPlayerName(_callsignInput.value);
                    OnUiSoundCue?.Invoke("select");
                    _spawnRequestPending = false;
                    _connectionUi?.StartHostLan();
                };
            }

            if (_lanJoinBtn != null)
            {
                _lanJoinBtn.clicked += () =>
                {
                    SyncEndpointFromInputs();
                    if (_callsignInput != null && _connectionUi != null)
                        _connectionUi.SetLocalPlayerName(_callsignInput.value);
                    OnUiSoundCue?.Invoke("select");
                    _spawnRequestPending = false;
                    _connectionUi?.StartClientLan(_ipInput != null ? _ipInput.value : null);
                };
            }

            if (_mmPrivacyPublicBtn != null)
                _mmPrivacyPublicBtn.clicked += () => SetHostPrivacy(isPrivate: false);
            if (_mmPrivacyPrivateBtn != null)
                _mmPrivacyPrivateBtn.clicked += () => SetHostPrivacy(isPrivate: true);

            if (_hostMax4Btn != null) _hostMax4Btn.clicked += () => SetHostMaxPlayers(4);
            if (_hostMax8Btn != null) _hostMax8Btn.clicked += () => SetHostMaxPlayers(8);
            if (_hostMax12Btn != null) _hostMax12Btn.clicked += () => SetHostMaxPlayers(12);
            if (_hostMax16Btn != null) _hostMax16Btn.clicked += () => SetHostMaxPlayers(16);

            if (_hostArenaNightBtn != null) _hostArenaNightBtn.clicked += () => SetHostPopupArena(ConnectionUI.SceneNight);
            if (_hostArenaDayBtn != null) _hostArenaDayBtn.clicked += () => SetHostPopupArena(ConnectionUI.SceneDay);
            if (_hostArenaSunsetBtn != null) _hostArenaSunsetBtn.clicked += () => SetHostPopupArena(ConnectionUI.SceneSunset);

            if (_hostPopupCancelBtn != null)
                _hostPopupCancelBtn.clicked += CloseHostSetupModal;

            if (_settingsCloseBtn != null)
                _settingsCloseBtn.clicked += CloseSettingsModal;

            if (_mmLobbyRefreshBtn != null)
            {
                _mmLobbyRefreshBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("select");
                    HidePrivatePasswordPrompt();
                    EnsureSteamLobbyManager()?.RefreshLobbyList();
                };
            }

            if (_mmFilterAllBtn != null)
                _mmFilterAllBtn.clicked += () => SetBrowserPrivacyFilter(0);
            if (_mmFilterPublicBtn != null)
                _mmFilterPublicBtn.clicked += () => SetBrowserPrivacyFilter(1);
            if (_mmFilterPrivateBtn != null)
                _mmFilterPrivateBtn.clicked += () => SetBrowserPrivacyFilter(2);

            if (_mmJoinPasswordSubmitBtn != null)
                _mmJoinPasswordSubmitBtn.clicked += SubmitPrivateLobbyPassword;
            if (_mmJoinPasswordCancelBtn != null)
            {
                _mmJoinPasswordCancelBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("menu_close");
                    HidePrivatePasswordPrompt();
                };
            }

            if (_mmConfirmConnectBtn != null)
            {
                _mmConfirmConnectBtn.clicked += () =>
                {
                    string callsign = _hostPopupCallsignInput != null
                        ? _hostPopupCallsignInput.value
                        : (_callsignInput != null ? _callsignInput.value : ConnectionUI.LocalPlayerName);
                    if (_connectionUi != null)
                        _connectionUi.SetLocalPlayerName(callsign);
                    _callsignInput?.SetValueWithoutNotify(callsign);

                    OnUiSoundCue?.Invoke("select");
                    _spawnRequestPending = false;
                    SetHostPopupFeedback(string.Empty, isError: false);

                    SteamLobbyManager mgr = EnsureSteamLobbyManager();
                    if (mgr == null)
                    {
                        SetHostPopupFeedback("STEAM LOBBY MANAGER UNAVAILABLE", isError: true);
                        return;
                    }

                    string lobbyName = _mmLobbyNameInput != null ? _mmLobbyNameInput.value : string.Empty;
                    string password = _mmLobbyPasswordInput != null ? _mmLobbyPasswordInput.value : string.Empty;
                    if (!mgr.HostSteamLobby(lobbyName, _mmHostPrivate, password, _hostMaxPlayers))
                    {
                        SetHostPopupFeedback(mgr.LastStatusMessage, isError: true);
                        return;
                    }

                    SetHostPopupFeedback("CREATING STEAM LOBBY — ROUTING TO DEPLOYMENT BAY…", isError: false);
                };
            }

            if (_hangarInviteSteamBtn != null)
            {
                _hangarInviteSteamBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("menu_open");
                    OpenInviteFriendsModal();
                };
            }

            if (_pauseInviteSteamBtn != null)
            {
                _pauseInviteSteamBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("menu_open");
                    OpenInviteFriendsModal();
                };
            }

            BindUppercaseTextField(_inviteFriendSearchInput, _ => RebuildInviteFriendsRows());
            BindHoverCue(_inviteFriendRefreshBtn);
            BindHoverCue(_inviteCopyLinkBtn);
            BindHoverCue(_inviteOverlayBtn);
            BindHoverCue(_inviteCloseBtn);

            if (_inviteFriendRefreshBtn != null)
            {
                _inviteFriendRefreshBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("select");
                    RefreshInviteFriendsList();
                };
            }

            if (_inviteCopyLinkBtn != null)
            {
                _inviteCopyLinkBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("select");
                    SteamLobbyManager mgr = EnsureSteamLobbyManager();
                    string link = mgr != null ? mgr.GetSteamJoinLink() : string.Empty;
                    if (!string.IsNullOrEmpty(link))
                    {
                        GUIUtility.systemCopyBuffer = link;
                        SetInviteModalFeedback("COPIED STEAM JOIN LINK TO CLIPBOARD ✓", isError: false);
                    }
                    else
                    {
                        SetInviteModalFeedback("NO ACTIVE STEAM LOBBY LINK AVAILABLE", isError: true);
                    }
                };
            }

            if (_inviteOverlayBtn != null)
            {
                _inviteOverlayBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("select");
                    SteamLobbyManager mgr = EnsureSteamLobbyManager();
                    if (mgr != null && !mgr.OpenSteamOverlayInvite())
                        SetInviteModalFeedback(mgr.LastStatusMessage, isError: true);
                };
            }

            if (_inviteCloseBtn != null)
            {
                _inviteCloseBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("menu_close");
                    CloseInviteFriendsModal();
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
                    if (lobby == null || !lobby.IsSpawned)
                        return;

                    if (lobby.IsLocalPlayerHost && !lobby.MatchStarted)
                    {
                        OnUiSoundCue?.Invoke("select");
                        lobby.StartMatchServerRpc();
                        RefreshHangarLobbyState();
                        return;
                    }

                    if (lobby.MatchStarted && !lobby.IsLocalPlayerDeployed && !_spawnRequestPending)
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
                    CloseInviteFriendsModal();
                    CloseHostSetupModal();
                    _isPlayBrowserOpen = false;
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

        private void OpenPlayBrowserScreen()
        {
            OnUiSoundCue?.Invoke("menu_open");
            _isPlayBrowserOpen = true;
            _isSettingsModalOpen = false;
            _settingsBackdrop?.AddToClassList("hidden");
            CloseHostSetupModal(silent: true);
            HidePrivatePasswordPrompt();
            ClearSteamFeedback();
            ApplyDefaultSteamCallsignAndLobbyName();

            // Auto-expand LAN drawer only if Steam is offline so offline/MPPM users immediately see IP/Port.
            SetLanDrawerOpen(!SteamBootstrap.IsSteamInitialized);
            RefreshBrowserFilterChips();
            RefreshSteamStatusUi();

            _mainMenuScreen?.AddToClassList("hidden");
            _playBrowserScreen?.RemoveFromClassList("hidden");

            if (SteamBootstrap.IsSteamInitialized)
                EnsureSteamLobbyManager()?.RefreshLobbyList();
            else
                RebuildSteamLobbyBrowserRows();
        }

        private void ClosePlayBrowserScreen()
        {
            OnUiSoundCue?.Invoke("menu_close");
            _isPlayBrowserOpen = false;
            CloseHostSetupModal(silent: true);
            HidePrivatePasswordPrompt();
            ClearSteamFeedback();
            _playBrowserScreen?.AddToClassList("hidden");
            _mainMenuScreen?.RemoveFromClassList("hidden");
        }

        private void OpenHostSetupModal()
        {
            OnUiSoundCue?.Invoke("menu_open");
            _isHostSetupOpen = true;
            HidePrivatePasswordPrompt();
            ApplyDefaultSteamCallsignAndLobbyName();
            if (_hostPopupCallsignInput != null)
                _hostPopupCallsignInput.SetValueWithoutNotify(ConnectionUI.LocalPlayerName);

            SetHostPopupFeedback(
                SteamBootstrap.IsSteamInitialized
                    ? string.Empty
                    : "STEAM IS OFFLINE — USE DIRECT IP (LAN) IN THE LOBBY BROWSER",
                isError: !SteamBootstrap.IsSteamInitialized);

            RefreshHostPopupUi();
            _hostSetupBackdrop?.RemoveFromClassList("hidden");
        }

        private void CloseHostSetupModal()
        {
            CloseHostSetupModal(silent: false);
        }

        private void CloseHostSetupModal(bool silent)
        {
            if (_isHostSetupOpen && !silent)
                OnUiSoundCue?.Invoke("menu_close");
            _isHostSetupOpen = false;
            _hostSetupBackdrop?.AddToClassList("hidden");
            SetHostPopupFeedback(string.Empty, isError: false);
        }

        private void OpenSettingsModal()
        {
            OnUiSoundCue?.Invoke("menu_open");
            _isSettingsModalOpen = true;
            RefreshAudioMixerUi();
            RefreshControllerSettingsUi();
            _settingsBackdrop?.RemoveFromClassList("hidden");
        }

        private void CloseSettingsModal()
        {
            if (_isSettingsModalOpen)
                OnUiSoundCue?.Invoke("menu_close");
            _isSettingsModalOpen = false;
            _settingsBackdrop?.AddToClassList("hidden");
        }

        private void SetLanDrawerOpen(bool open)
        {
            _isLanDrawerOpen = open;
            _mmLanSection?.EnableInClassList("hidden", !open);
            if (_browserLanToggleBtn != null)
                _browserLanToggleBtn.text = open ? "03 // DIRECT IP (LAN)  ▾" : "03 // DIRECT IP (LAN)  ▸";
        }

        private void SetHostPrivacy(bool isPrivate)
        {
            _mmHostPrivate = isPrivate;
            OnUiSoundCue?.Invoke("select");
            SetHostPopupFeedback(string.Empty, isError: false);
            RefreshHostPopupUi();
        }

        private void SetHostMaxPlayers(int maxPlayers)
        {
            _hostMaxPlayers = maxPlayers;
            OnUiSoundCue?.Invoke("select");
            RefreshHostPopupUi();
        }

        private void SetHostPopupArena(string sceneName)
        {
            OnUiSoundCue?.Invoke("select");
            if (_connectionUi == null)
                _connectionUi = FindFirstObjectByType<ConnectionUI>();
            _connectionUi?.SelectArenaScene(sceneName, previewInLobby: false);
            RefreshHostPopupUi();
        }

        private void RefreshHostPopupUi()
        {
            _mmPrivacyPublicBtn?.EnableInClassList("is-active", !_mmHostPrivate);
            _mmPrivacyPrivateBtn?.EnableInClassList("is-active-private", _mmHostPrivate);
            _mmLobbyPasswordInput?.EnableInClassList("hidden", !_mmHostPrivate);

            _hostMax4Btn?.EnableInClassList("is-active", _hostMaxPlayers == 4);
            _hostMax8Btn?.EnableInClassList("is-active", _hostMaxPlayers == 8);
            _hostMax12Btn?.EnableInClassList("is-active", _hostMaxPlayers == 12);
            _hostMax16Btn?.EnableInClassList("is-active", _hostMaxPlayers == 16);

            string arena = ConnectionUI.SelectedArenaSceneName;
            _hostArenaNightBtn?.EnableInClassList("is-active", arena == ConnectionUI.SceneNight);
            _hostArenaDayBtn?.EnableInClassList("is-active", arena == ConnectionUI.SceneDay);
            _hostArenaSunsetBtn?.EnableInClassList("is-active", arena == ConnectionUI.SceneSunset);

            if (_mmConfirmConnectBtn != null)
                _mmConfirmConnectBtn.text = _mmHostPrivate ? "CREATE PRIVATE LOBBY" : "CREATE PUBLIC LOBBY";
        }

        private void SetHostPopupFeedback(string message, bool isError)
        {
            if (_hostPopupFeedback == null)
                return;

            if (string.IsNullOrWhiteSpace(message))
            {
                _hostPopupFeedback.AddToClassList("hidden");
                return;
            }

            _hostPopupFeedback.text = message.ToUpperInvariant();
            _hostPopupFeedback.EnableInClassList("steam-feedback-label--error", isError);
            _hostPopupFeedback.RemoveFromClassList("hidden");
        }

        private void SetBrowserPrivacyFilter(int filterMode)
        {
            _mmBrowserFilter = filterMode;
            OnUiSoundCue?.Invoke("select");
            HidePrivatePasswordPrompt();
            RefreshBrowserFilterChips();
            RebuildSteamLobbyBrowserRows();
        }

        private void RefreshBrowserFilterChips()
        {
            _mmFilterAllBtn?.EnableInClassList("is-active", _mmBrowserFilter == 0);
            _mmFilterPublicBtn?.EnableInClassList("is-active", _mmBrowserFilter == 1);
            _mmFilterPrivateBtn?.EnableInClassList("is-active", _mmBrowserFilter == 2);
        }

        private static void BindUppercaseTextField(TextField field, System.Action<string> onUpperChanged = null)
        {
            if (field == null)
                return;

            field.RegisterValueChangedCallback(evt =>
            {
                string raw = evt.newValue ?? string.Empty;
                string upper = raw.ToUpperInvariant();
                if (!string.Equals(raw, upper, System.StringComparison.Ordinal))
                    field.SetValueWithoutNotify(upper);
                onUpperChanged?.Invoke(upper);
            });
        }

        private SteamLobbyManager EnsureSteamLobbyManager()
        {
            if (_steamLobbyMgr == null)
                _steamLobbyMgr = SteamLobbyManager.Instance != null
                    ? SteamLobbyManager.Instance
                    : FindFirstObjectByType<SteamLobbyManager>();

            if (_steamLobbyMgr != null && !_steamEventsBound)
                BindSteamLobbyEvents();

            return _steamLobbyMgr;
        }

        private void BindSteamLobbyEvents()
        {
            if (_steamEventsBound)
                return;

            if (_steamLobbyMgr == null)
                _steamLobbyMgr = SteamLobbyManager.Instance != null
                    ? SteamLobbyManager.Instance
                    : FindFirstObjectByType<SteamLobbyManager>();

            if (_steamLobbyMgr == null)
                return;

            _steamLobbyMgr.LobbyListUpdated += HandleSteamLobbyListUpdated;
            _steamLobbyMgr.LobbyStateChanged += HandleSteamLobbyStateChanged;
            _steamLobbyMgr.LobbyStatusMessageChanged += HandleSteamStatusMessageChanged;
            _steamEventsBound = true;
        }

        private void UnbindSteamLobbyEvents()
        {
            if (!_steamEventsBound || _steamLobbyMgr == null)
                return;

            _steamLobbyMgr.LobbyListUpdated -= HandleSteamLobbyListUpdated;
            _steamLobbyMgr.LobbyStateChanged -= HandleSteamLobbyStateChanged;
            _steamLobbyMgr.LobbyStatusMessageChanged -= HandleSteamStatusMessageChanged;
            _steamEventsBound = false;
        }

        private void HandleSteamInitializedChanged(bool initialized)
        {
            ApplyDefaultSteamCallsignAndLobbyName();
            RefreshSteamStatusUi();
        }

        private void HandleSteamLobbyListUpdated(IReadOnlyList<SteamLobbyManager.SteamLobbySummary> lobbies)
        {
            RebuildSteamLobbyBrowserRows();
        }

        private void HandleSteamLobbyStateChanged()
        {
            RefreshSteamStatusUi();
            RefreshHangarLobbyState();
        }

        private void HandleSteamStatusMessageChanged(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
                return;

            bool isErr = message.Contains("FAILED") || message.Contains("INCORRECT") || message.Contains("OFFLINE") || message.Contains("ENTER A PASSWORD") || message.Contains("COULD NOT");
            SetSteamFeedback(message, isError: isErr);
        }

        private void ApplyDefaultSteamCallsignAndLobbyName()
        {
            if (SteamBootstrap.IsSteamInitialized && !string.IsNullOrWhiteSpace(SteamBootstrap.LocalPersonaName))
            {
                string persona = SteamBootstrap.LocalPersonaName.Trim();
                if (persona.Length > 18)
                    persona = persona.Substring(0, 18).Trim();

                if (!_userEditedCallsign && !string.IsNullOrEmpty(persona))
                {
                    _callsignInput?.SetValueWithoutNotify(persona);
                    _hostPopupCallsignInput?.SetValueWithoutNotify(persona);
                    _connectionUi?.SetLocalPlayerName(persona);
                }

                if (_mmLobbyNameInput != null && string.IsNullOrWhiteSpace(_mmLobbyNameInput.value))
                {
                    string defaultLobby = SteamLobbyManager.NormalizeUppercase($"{persona} LOBBY", 28);
                    _mmLobbyNameInput.SetValueWithoutNotify(defaultLobby);
                }
            }
            else if (_mmLobbyNameInput != null && string.IsNullOrWhiteSpace(_mmLobbyNameInput.value))
            {
                _mmLobbyNameInput.SetValueWithoutNotify("VICTORIA BAY LOBBY");
            }
        }

        private void RefreshSteamStatusUi()
        {
            bool online = SteamBootstrap.IsSteamInitialized;
            string statusText = online
                ? $"● STEAM ONLINE // {SteamLobbyManager.NormalizeUppercase(SteamBootstrap.LocalPersonaName, 18)}"
                : "○ STEAM OFFLINE // LAN MODE";

            if (_mmSteamStatusPill != null)
            {
                _mmSteamStatusPill.text = statusText;
                _mmSteamStatusPill.EnableInClassList("steam-status-pill--online", online);
            }

            if (_browserSteamStatusPill != null)
            {
                _browserSteamStatusPill.text = statusText;
                _browserSteamStatusPill.EnableInClassList("steam-status-pill--online", online);
            }

            SteamLobbyManager mgr = EnsureSteamLobbyManager();
            bool canInvite = online && mgr != null && mgr.IsInLobby;
            _hangarInviteSteamBtn?.EnableInClassList("hidden", !canInvite);
            _pauseInviteSteamBtn?.EnableInClassList("hidden", !canInvite);
        }

        private void RebuildSteamLobbyBrowserRows()
        {
            if (_mmLobbyBrowserScroll == null)
                return;

            _mmLobbyBrowserScroll.Clear();

            if (!SteamBootstrap.IsSteamInitialized)
            {
                Label offLbl = new Label("STEAM CLIENT OFFLINE — SWITCH TO DIRECT IP (LAN)");
                offLbl.AddToClassList("type-micro-bold");
                offLbl.style.color = Yellow;
                offLbl.style.marginTop = 14;
                offLbl.style.marginLeft = 8;
                _mmLobbyBrowserScroll.Add(offLbl);
                return;
            }

            SteamLobbyManager mgr = EnsureSteamLobbyManager();
            if (mgr == null)
                return;

            if (mgr.IsRefreshingLobbies)
            {
                Label scanLbl = new Label("SCANNING AIRCROFT STEAM LOBBIES…");
                scanLbl.AddToClassList("type-micro-bold");
                scanLbl.style.color = Cyan;
                scanLbl.style.marginTop = 14;
                scanLbl.style.marginLeft = 8;
                _mmLobbyBrowserScroll.Add(scanLbl);
                return;
            }

            string searchQuery = _mmLobbySearchInput != null
                ? SteamLobbyManager.NormalizeUppercase(_mmLobbySearchInput.value, 28)
                : string.Empty;

            IReadOnlyList<SteamLobbyManager.SteamLobbySummary> all = mgr.DiscoveredLobbies;
            int shown = 0;

            for (int i = 0; i < all.Count; i++)
            {
                SteamLobbyManager.SteamLobbySummary lobby = all[i];
                if (_mmBrowserFilter == 1 && lobby.IsPrivate)
                    continue;
                if (_mmBrowserFilter == 2 && !lobby.IsPrivate)
                    continue;

                if (!string.IsNullOrEmpty(searchQuery))
                {
                    bool nameMatch = !string.IsNullOrEmpty(lobby.LobbyName)
                        && lobby.LobbyName.IndexOf(searchQuery, System.StringComparison.OrdinalIgnoreCase) >= 0;
                    bool hostMatch = !string.IsNullOrEmpty(lobby.HostName)
                        && lobby.HostName.IndexOf(searchQuery, System.StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!nameMatch && !hostMatch)
                        continue;
                }

                shown++;
                Button rowBtn = new Button();
                rowBtn.AddToClassList("steam-lobby-row");
                if (lobby.IsPrivate)
                    rowBtn.AddToClassList("steam-lobby-row--private");
                if (_selectedPrivateLobby.HasValue && _selectedPrivateLobby.Value.LobbyId == lobby.LobbyId)
                    rowBtn.AddToClassList("is-selected");
                BindHoverCue(rowBtn);

                VisualElement top = new VisualElement();
                top.pickingMode = PickingMode.Ignore;
                top.AddToClassList("steam-lobby-row-top");

                Label nameLbl = new Label(lobby.LobbyName);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("type-body");
                nameLbl.style.color = new Color(0.95f, 0.98f, 1f, 1f);
                top.Add(nameLbl);

                Label badge = new Label(lobby.IsPrivate ? "PRIVATE // LOCKED" : "PUBLIC");
                badge.pickingMode = PickingMode.Ignore;
                badge.AddToClassList("steam-lobby-badge");
                badge.AddToClassList(lobby.IsPrivate ? "steam-lobby-badge--private" : "steam-lobby-badge--public");
                top.Add(badge);

                VisualElement bottom = new VisualElement();
                bottom.pickingMode = PickingMode.Ignore;
                bottom.AddToClassList("steam-lobby-row-bottom");

                string arenaName = ConnectionUI.GetArenaDisplayName(lobby.ArenaScene);
                Label metaLbl = new Label($"HOST: {lobby.HostName}  •  {arenaName}");
                metaLbl.pickingMode = PickingMode.Ignore;
                metaLbl.AddToClassList("type-micro");
                bottom.Add(metaLbl);

                Label playersLbl = new Label($"{lobby.MemberCount}/{lobby.MaxMembers} PILOTS");
                playersLbl.pickingMode = PickingMode.Ignore;
                playersLbl.AddToClassList("type-micro-bold");
                playersLbl.style.color = Cyan;
                bottom.Add(playersLbl);

                rowBtn.Add(top);
                rowBtn.Add(bottom);

                SteamLobbyManager.SteamLobbySummary captured = lobby;
                rowBtn.clicked += () => OnSteamLobbyRowClicked(captured);
                _mmLobbyBrowserScroll.Add(rowBtn);
            }

            if (_browserLobbyCountLabel != null)
                _browserLobbyCountLabel.text = $"{shown} LOBB{(shown == 1 ? "Y" : "IES")}";

            if (shown == 0)
            {
                string emptyText = string.IsNullOrEmpty(searchQuery)
                    ? "NO ACTIVE AIRCROFT LOBBIES FOUND — CLICK REFRESH OR HOST ONE"
                    : $"NO LOBBIES MATCHING \"{searchQuery}\"";
                Label emptyLbl = new Label(emptyText);
                emptyLbl.AddToClassList("type-micro");
                emptyLbl.style.color = new Color(0.60f, 0.69f, 0.75f, 0.92f);
                emptyLbl.style.marginTop = 14;
                emptyLbl.style.marginLeft = 8;
                emptyLbl.style.whiteSpace = WhiteSpace.Normal;
                _mmLobbyBrowserScroll.Add(emptyLbl);
            }
        }

        private void OnSteamLobbyRowClicked(SteamLobbyManager.SteamLobbySummary lobby)
        {
            OnUiSoundCue?.Invoke("select");
            if (_callsignInput != null && _connectionUi != null)
                _connectionUi.SetLocalPlayerName(_callsignInput.value);

            if (lobby.IsPrivate)
            {
                _selectedPrivateLobby = lobby;
                ClearSteamFeedback();
                if (_mmJoinPasswordTitle != null)
                    _mmJoinPasswordTitle.text = $"ENTER PASSWORD FOR {lobby.LobbyName}";
                _mmJoinPasswordInput?.SetValueWithoutNotify(string.Empty);
                _mmJoinPasswordBox?.RemoveFromClassList("hidden");
                _mmJoinPasswordInput?.Focus();
                RebuildSteamLobbyBrowserRows();
                return;
            }

            HidePrivatePasswordPrompt();
            SteamLobbyManager mgr = EnsureSteamLobbyManager();
            if (mgr != null && !mgr.TryJoinLobbyFromBrowser(lobby, string.Empty, out string err))
                SetSteamFeedback(err, isError: true);
        }

        private void SubmitPrivateLobbyPassword()
        {
            if (!_selectedPrivateLobby.HasValue)
                return;

            OnUiSoundCue?.Invoke("select");
            if (_callsignInput != null && _connectionUi != null)
                _connectionUi.SetLocalPlayerName(_callsignInput.value);

            string entered = _mmJoinPasswordInput != null ? _mmJoinPasswordInput.value : string.Empty;
            SteamLobbyManager mgr = EnsureSteamLobbyManager();
            if (mgr == null)
                return;

            if (!mgr.TryJoinLobbyFromBrowser(_selectedPrivateLobby.Value, entered, out string err))
            {
                SetSteamFeedback(err, isError: true);
                return;
            }

            HidePrivatePasswordPrompt();
        }

        private void HidePrivatePasswordPrompt()
        {
            _selectedPrivateLobby = null;
            _mmJoinPasswordBox?.AddToClassList("hidden");
            _mmJoinPasswordInput?.SetValueWithoutNotify(string.Empty);
        }

        private void SetSteamFeedback(string message, bool isError)
        {
            if (_mmSteamFeedbackLabel == null)
                return;

            if (string.IsNullOrWhiteSpace(message))
            {
                _mmSteamFeedbackLabel.AddToClassList("hidden");
                return;
            }

            _mmSteamFeedbackLabel.text = message.ToUpperInvariant();
            _mmSteamFeedbackLabel.EnableInClassList("steam-feedback-label--error", isError);
            _mmSteamFeedbackLabel.RemoveFromClassList("hidden");
        }

        private void ClearSteamFeedback()
        {
            _mmSteamFeedbackLabel?.AddToClassList("hidden");
        }

        private void OpenInviteFriendsModal()
        {
            SteamLobbyManager mgr = EnsureSteamLobbyManager();
            if (mgr == null || !mgr.IsInLobby || !SteamBootstrap.IsSteamInitialized)
                return;

            _isInviteModalOpen = true;
            _invitedFriendIds.Clear();
            _inviteFriendSearchInput?.SetValueWithoutNotify(string.Empty);
            if (_inviteModalLobbyLabel != null)
            {
                string lobbyName = string.IsNullOrWhiteSpace(mgr.CurrentLobbyName) ? "STEAM LOBBY" : mgr.CurrentLobbyName;
                _inviteModalLobbyLabel.text = $"{lobbyName} • {(mgr.CurrentLobbyIsPrivate ? "PRIVATE" : "PUBLIC")}";
            }

            if (_inviteOverlayBtn != null)
            {
                bool overlayOk = mgr.IsSteamOverlayAvailable;
                _inviteOverlayBtn.text = overlayOk ? "STEAM OVERLAY" : "OVERLAY (STEAM LAUNCH)";
            }

            SetInviteModalFeedback(string.Empty, isError: false);
            _inviteFriendsBackdrop?.RemoveFromClassList("hidden");
            RefreshInviteFriendsList();
        }

        private void CloseInviteFriendsModal()
        {
            _isInviteModalOpen = false;
            _inviteFriendsBackdrop?.AddToClassList("hidden");
        }

        private void RefreshInviteFriendsList()
        {
            SteamLobbyManager mgr = EnsureSteamLobbyManager();
            _cachedSteamFriends = mgr != null
                ? mgr.GetSteamFriends()
                : new List<SteamLobbyManager.SteamFriendInfo>();
            RebuildInviteFriendsRows();
        }

        private void RebuildInviteFriendsRows()
        {
            if (_inviteFriendsScroll == null)
                return;

            _inviteFriendsScroll.Clear();
            string query = _inviteFriendSearchInput != null
                ? SteamLobbyManager.NormalizeUppercase(_inviteFriendSearchInput.value, 28)
                : string.Empty;

            int shown = 0;
            for (int i = 0; i < _cachedSteamFriends.Count; i++)
            {
                SteamLobbyManager.SteamFriendInfo friend = _cachedSteamFriends[i];
                if (!string.IsNullOrEmpty(query)
                    && friend.PersonaName.IndexOf(query, System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                shown++;
                VisualElement row = new VisualElement();
                row.AddToClassList("friend-row-v2");
                if (friend.IsInGame)
                    row.AddToClassList("friend-row-v2--ingame");
                else if (friend.IsOnline)
                    row.AddToClassList("friend-row-v2--online");

                VisualElement info = new VisualElement();
                info.AddToClassList("friend-info-col");

                Label nameLbl = new Label(friend.PersonaName);
                nameLbl.AddToClassList("type-body");
                nameLbl.style.color = friend.IsOnline
                    ? new Color(0.95f, 0.98f, 1f, 1f)
                    : new Color(0.60f, 0.68f, 0.74f, 0.85f);
                info.Add(nameLbl);

                Label statusLbl = new Label(friend.StatusLabel);
                statusLbl.AddToClassList("type-micro-bold");
                statusLbl.style.color = friend.IsInSameGame ? ReadyGreen
                    : friend.IsInGame ? Cyan
                    : friend.IsOnline ? Yellow
                    : new Color(0.50f, 0.56f, 0.62f, 0.8f);
                info.Add(statusLbl);

                bool alreadySent = _invitedFriendIds.Contains(friend.SteamId.m_SteamID);
                Button invBtn = new Button();
                invBtn.text = alreadySent ? "SENT ✓" : "INVITE";
                invBtn.AddToClassList("btn-v2");
                invBtn.AddToClassList(alreadySent ? "btn-v2--secondary" : "btn-v2--primary");
                invBtn.AddToClassList("friend-invite-btn");
                invBtn.SetEnabled(!alreadySent);
                BindHoverCue(invBtn);

                SteamLobbyManager.SteamFriendInfo captured = friend;
                invBtn.clicked += () =>
                {
                    OnUiSoundCue?.Invoke("select");
                    SteamLobbyManager mgr = EnsureSteamLobbyManager();
                    if (mgr != null && mgr.InviteFriendToLobby(captured.SteamId))
                    {
                        _invitedFriendIds.Add(captured.SteamId.m_SteamID);
                        invBtn.text = "SENT ✓";
                        invBtn.RemoveFromClassList("btn-v2--primary");
                        invBtn.AddToClassList("btn-v2--secondary");
                        invBtn.SetEnabled(false);
                        SetInviteModalFeedback($"STEAM INVITE SENT TO {captured.PersonaName.ToUpperInvariant()} ✓", isError: false);
                    }
                    else
                    {
                        SetInviteModalFeedback($"FAILED TO INVITE {captured.PersonaName.ToUpperInvariant()}", isError: true);
                    }
                };

                row.Add(info);
                row.Add(invBtn);
                _inviteFriendsScroll.Add(row);
            }

            if (_browserLobbyCountLabel != null)
                _browserLobbyCountLabel.text = $"{shown} LOBB{(shown == 1 ? "Y" : "IES")}";

            if (shown == 0)
            {
                Label emptyLbl = new Label(string.IsNullOrEmpty(query)
                    ? "NO STEAM FRIENDS FOUND — USE 'COPY JOIN LINK' TO SHARE DIRECTLY"
                    : $"NO FRIENDS MATCHING \"{query}\"");
                emptyLbl.AddToClassList("type-micro");
                emptyLbl.style.color = new Color(0.60f, 0.69f, 0.75f, 0.92f);
                emptyLbl.style.marginTop = 14;
                emptyLbl.style.marginLeft = 8;
                emptyLbl.style.whiteSpace = WhiteSpace.Normal;
                _inviteFriendsScroll.Add(emptyLbl);
            }
        }

        private void SetInviteModalFeedback(string message, bool isError)
        {
            if (_inviteModalFeedback == null)
                return;

            if (string.IsNullOrWhiteSpace(message))
            {
                _inviteModalFeedback.AddToClassList("hidden");
                return;
            }

            _inviteModalFeedback.text = message.ToUpperInvariant();
            _inviteModalFeedback.EnableInClassList("steam-feedback-label--error", isError);
            _inviteModalFeedback.RemoveFromClassList("hidden");
        }

        private string FormatLobbyStatusPill(string activeArena, bool matchStarted, bool isHost)
        {
            string arenaLabel = ConnectionUI.GetArenaDisplayName(activeArena);
            string stateTag = matchStarted ? "MATCH LIVE" : (isHost ? "PRE-MATCH" : "WAITING");

            SteamLobbyManager mgr = EnsureSteamLobbyManager();
            if (ConnectionUI.ActiveTransportMode == ConnectionUI.TransportMode.Steam && mgr != null && mgr.IsInLobby)
            {
                string lobbyName = string.IsNullOrWhiteSpace(mgr.CurrentLobbyName) ? "STEAM LOBBY" : mgr.CurrentLobbyName;
                string privacy = mgr.CurrentLobbyIsPrivate ? "PRIVATE" : "PUBLIC";
                return $"{lobbyName}  •  {privacy}  •  {arenaLabel}  •  {stateTag}";
            }

            ushort port = _connectionUi != null ? _connectionUi.ServerPort : (ushort)7770;
            return $"{arenaLabel}  •  LAN PORT {port}  •  {stateTag}";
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
                card.pickingMode = PickingMode.Position;
                card.AddToClassList("jet-card-v2");
                if (i == catalog.Jets.Length - 1)
                    card.AddToClassList("jet-card-v2--last");
                card.style.borderLeftColor = entry.AccentColor;

                VisualElement info = new VisualElement();
                info.pickingMode = PickingMode.Ignore;
                info.AddToClassList("jet-card-info");

                VisualElement top = new VisualElement();
                top.pickingMode = PickingMode.Ignore;
                top.AddToClassList("jet-card-top");

                Label title = new Label(entry.DisplayName);
                title.pickingMode = PickingMode.Ignore;
                title.AddToClassList("type-h3");

                Label activePill = new Label("ACTIVE");
                activePill.pickingMode = PickingMode.Ignore;
                activePill.AddToClassList("jet-active-pill");
                activePill.AddToClassList("hidden");

                top.Add(title);
                top.Add(activePill);

                info.Add(top);

                VisualElement stage = new VisualElement();
                stage.pickingMode = PickingMode.Ignore;
                stage.AddToClassList("jet-preview-stage");

                VisualElement img = new VisualElement();
                img.pickingMode = PickingMode.Ignore;
                img.AddToClassList("jet-preview-img");
                if (entry.PreviewTexture != null)
                    img.style.backgroundImage = new StyleBackground(entry.PreviewTexture);
                stage.Add(img);

                card.Add(info);
                card.Add(stage);

                string jetId = entry.JetId;
                card.AddToClassList("gp-interactive");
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
                _jetCards.Add((jetId, card, activePill));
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
                _jetCards[i].ActivePill?.EnableInClassList("hidden", !isSelected);
            }
        }

        private void RefreshHangarLobbyState()
        {
            NetworkMatchLobby lobby = NetworkMatchLobby.Active;
            bool hasLobby = lobby != null && lobby.IsSpawned;
            bool isHost = hasLobby && lobby.IsLocalPlayerHost;
            bool matchStarted = hasLobby && lobby.MatchStarted;
            string activeArena = hasLobby ? lobby.SelectedArenaScene : ConnectionUI.SelectedArenaSceneName;

            if (_lobbyStatusPill != null)
            {
                _lobbyStatusPill.text = FormatLobbyStatusPill(activeArena, matchStarted, isHost);
                _lobbyStatusPill.EnableInClassList("lobby-status-pill--live", matchStarted);
            }

            RefreshSteamStatusUi();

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

            if (_hangarSpawnBtn != null)
            {
                bool canHostStart = isHost && !matchStarted;
                bool canSpawn = matchStarted && !_spawnRequestPending;
                bool active = canHostStart || canSpawn;
                _hangarSpawnBtn.SetEnabled(active);
                _hangarSpawnBtn.EnableInClassList("btn-v2--primary", active);
                _hangarSpawnBtn.EnableInClassList("btn-v2--disabled", !active);

                if (canHostStart)
                    _hangarSpawnBtn.text = "START MATCH // OPEN AIRSPACE";
                else if (!matchStarted)
                    _hangarSpawnBtn.text = "WAITING FOR HOST TO START…";
                else if (_spawnRequestPending)
                    _hangarSpawnBtn.text = "DEPLOYING AIRCRAFT…";
                else
                    _hangarSpawnBtn.text = "DEPLOY TO VICTORIA BAY";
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
                    _hangarPlayerCountLabel.text = "CONNECTING…";
                return;
            }

            int count = lobby.Players.Count;
            int minSeats = Mathf.Max(4, count);
            if (_hangarPlayerCountLabel != null)
                _hangarPlayerCountLabel.text = $"{count} / {minSeats} ONLINE";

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
                nameLine.AddToClassList("roster-name-row");
                Label nameLbl = new Label(isLocal ? $"{p.PlayerName} (YOU)" : p.PlayerName);
                nameLbl.AddToClassList("type-body");
                nameLine.Add(nameLbl);

                if (p.IsHost)
                {
                    Label hostTag = new Label("HOST");
                    hostTag.AddToClassList("roster-badge-host");
                    nameLine.Add(hostTag);
                }

                Label jetLbl = new Label(AircraftCatalogSO.GetDisplayNameStatic(p.SelectedJetId));
                jetLbl.AddToClassList("type-micro");

                pilotCol.Add(nameLine);
                pilotCol.Add(jetLbl);
                row.Add(pilotCol);

                Label statusBadge = new Label(p.IsDeployed ? "IN FLIGHT" : "IN HANGAR");
                statusBadge.AddToClassList("roster-status-chip");
                statusBadge.AddToClassList(p.IsDeployed ? "roster-status-chip--ready" : "roster-status-chip--hangar");
                row.Add(statusBadge);

                _hangarPlayersScroll.Add(row);
            }

            for (int slotIdx = count + 1; slotIdx <= 4; slotIdx++)
            {
                VisualElement openRow = new VisualElement();
                openRow.AddToClassList("roster-row");
                openRow.AddToClassList("roster-row--open");
                Label openLbl = new Label($"SLOT {slotIdx:00} — OPEN UPLINK");
                openLbl.AddToClassList("type-micro");
                openLbl.style.color = new Color(0.49f, 0.56f, 0.61f, 0.72f);
                openRow.Add(openLbl);
                _hangarPlayersScroll.Add(openRow);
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
                bool matchStarted = lobby != null && lobby.IsSpawned && lobby.MatchStarted;
                bool isHost = lobby != null && lobby.IsSpawned && lobby.IsLocalPlayerHost;
                _lobbyStatusPill.text = FormatLobbyStatusPill(cur, matchStarted, isHost);
            }
        }

        private void BindAudioMixerControls()
        {
            BindAudioSlider(_pauseVolMaster,   _pauseVolMasterPct,   AirCroftAudioBus.Master);
            BindAudioSlider(_pauseVolSfx,      _pauseVolSfxPct,      AirCroftAudioBus.Sfx);
            BindAudioSlider(_pauseVolEngines,  _pauseVolEnginesPct,  AirCroftAudioBus.Engines);
            BindAudioSlider(_pauseVolUi,       _pauseVolUiPct,       AirCroftAudioBus.Ui);
            BindAudioSlider(_pauseVolAmbience, _pauseVolAmbiencePct, AirCroftAudioBus.Ambience);

            BindAudioSlider(_mmVolMaster,   _mmVolMasterPct,   AirCroftAudioBus.Master);
            BindAudioSlider(_mmVolSfx,      _mmVolSfxPct,      AirCroftAudioBus.Sfx);
            BindAudioSlider(_mmVolEngines,  _mmVolEnginesPct,  AirCroftAudioBus.Engines);
            BindAudioSlider(_mmVolUi,       _mmVolUiPct,       AirCroftAudioBus.Ui);
            BindAudioSlider(_mmVolAmbience, _mmVolAmbiencePct, AirCroftAudioBus.Ambience);

            BindMuteButton(_pauseAudioMuteBtn);
            BindMuteButton(_mmAudioMuteBtn);
            BindRumbleButton(_pauseRumbleBtn);
            BindRumbleButton(_mmRumbleBtn);
            BindInvertYButton(_pauseInvertYBtn);
            BindInvertYButton(_mmInvertYBtn);
            BindGraphicsQualityButton(_pauseGfxQualityBtn);
            BindGraphicsQualityButton(_mmGfxQualityBtn);
            BindCameraShakeSlider(_pauseCamShake, _pauseCamShakePct);
            BindCameraShakeSlider(_mmCamShake, _mmCamShakePct);

            AirCroftGraphicsQuality.ApplyToActiveScene();
            RefreshAudioMixerUi();
            RefreshControllerSettingsUi();
        }

        private void BindGraphicsQualityButton(Button btn)
        {
            if (btn == null) return;
            BindHoverCue(btn);
            btn.clicked += () =>
            {
                AirCroftGraphicsQuality.CycleTier();
                RefreshControllerSettingsUi();
                OnUiSoundCue?.Invoke("select");
            };
        }

        private void BindCameraShakeSlider(Slider slider, Label pctLabel)
        {
            if (slider == null) return;
            slider.RegisterValueChangedCallback(evt =>
            {
                float scale = Mathf.Clamp01(evt.newValue * 0.01f);
                AirCroftCameraFeel.ShakeScale = scale;
                if (pctLabel != null)
                    pctLabel.text = $"{Mathf.RoundToInt(evt.newValue)}%";
                RefreshCameraShakeUi();
            });
        }

        private void RefreshCameraShakeUi()
        {
            float pct = Mathf.Round(AirCroftCameraFeel.ShakeScale * 100f);
            if (_pauseCamShake != null) _pauseCamShake.SetValueWithoutNotify(pct);
            if (_mmCamShake != null)    _mmCamShake.SetValueWithoutNotify(pct);
            if (_pauseCamShakePct != null) _pauseCamShakePct.text = $"{Mathf.RoundToInt(pct)}%";
            if (_mmCamShakePct != null)    _mmCamShakePct.text    = $"{Mathf.RoundToInt(pct)}%";
        }

        private void BindMuteButton(Button btn)
        {
            if (btn == null) return;
            BindHoverCue(btn);
            btn.clicked += () =>
            {
                AirCroftAudioManager mgr = AirCroftAudioManager.EnsureInstance();
                if (mgr == null) return;
                mgr.SetMuted(!mgr.IsMuted);
                RefreshAudioMixerUi();
                if (!mgr.IsMuted)
                    OnUiSoundCue?.Invoke("select");
            };
        }

        private void BindRumbleButton(Button btn)
        {
            if (btn == null) return;
            BindHoverCue(btn);
            btn.clicked += () =>
            {
                AirCroftGamepadHaptics.Enabled = !AirCroftGamepadHaptics.Enabled;
                RefreshControllerSettingsUi();
                OnUiSoundCue?.Invoke("select");
                if (AirCroftGamepadHaptics.Enabled)
                    AirCroftGamepadHaptics.Pulse(0.28f, 0.36f, 0.10f);
            };
        }

        private void BindInvertYButton(Button btn)
        {
            if (btn == null) return;
            BindHoverCue(btn);
            btn.clicked += () =>
            {
                AirCroftInput.InvertPitchY = !AirCroftInput.InvertPitchY;
                RefreshControllerSettingsUi();
                OnUiSoundCue?.Invoke("select");
            };
        }

        private void RefreshControllerSettingsUi()
        {
            bool on = AirCroftGamepadHaptics.Enabled;
            ApplyToggleButton(_pauseRumbleBtn, on, "RUMBLE: ON", "RUMBLE: OFF");
            ApplyToggleButton(_mmRumbleBtn,    on, "RUMBLE: ON", "RUMBLE: OFF");

            bool inv = AirCroftInput.InvertPitchY;
            ApplyToggleButton(_pauseInvertYBtn, inv, "INVERT PITCH Y: ON", "INVERT PITCH Y: OFF");
            ApplyToggleButton(_mmInvertYBtn,    inv, "INVERT PITCH Y: ON", "INVERT PITCH Y: OFF");

            string gfxText = $"GRAPHICS: {AirCroftGraphicsQuality.CurrentLabel}";
            bool isHigh = AirCroftGraphicsQuality.CurrentTier == GraphicsQualityTier.High;
            ApplyToggleButton(_pauseGfxQualityBtn, isHigh, gfxText, gfxText);
            ApplyToggleButton(_mmGfxQualityBtn,    isHigh, gfxText, gfxText);

            RefreshCameraShakeUi();

            string gpText;
            Color gpColor;
            if (AirCroftInput.HasGamepadConnected)
            {
                string modeTag = AirCroftInput.IsGamepadActive ? "ACTIVE" : "STANDBY";
                gpText = $"GAMEPAD: {AirCroftInput.ConnectedGamepadName.ToUpperInvariant()}  •  {modeTag}";
                gpColor = ReadyGreen;
            }
            else
            {
                gpText = "GAMEPAD: NOT DETECTED (CONNECT XBOX / PS CONTROLLER TO AUTO-SWITCH)";
                gpColor = Yellow;
            }

            if (_pauseGamepadStatus != null)
            {
                _pauseGamepadStatus.text = gpText;
                _pauseGamepadStatus.style.color = gpColor;
            }

            if (_mmGamepadStatus != null)
            {
                _mmGamepadStatus.text = gpText;
                _mmGamepadStatus.style.color = gpColor;
            }
        }

        private static void ApplyToggleButton(Button btn, bool active, string onText, string offText)
        {
            if (btn == null) return;
            btn.text = active ? onText : offText;
            btn.EnableInClassList("btn-v2--primary", active);
            btn.EnableInClassList("btn-v2--secondary", !active);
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
                RefreshAudioMixerUi();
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

            SyncAudioSlider(_mmVolMaster,   _mmVolMasterPct,   mgr.GetBusVolume(AirCroftAudioBus.Master));
            SyncAudioSlider(_mmVolSfx,      _mmVolSfxPct,      mgr.GetBusVolume(AirCroftAudioBus.Sfx));
            SyncAudioSlider(_mmVolEngines,  _mmVolEnginesPct,  mgr.GetBusVolume(AirCroftAudioBus.Engines));
            SyncAudioSlider(_mmVolUi,       _mmVolUiPct,       mgr.GetBusVolume(AirCroftAudioBus.Ui));
            SyncAudioSlider(_mmVolAmbience, _mmVolAmbiencePct, mgr.GetBusVolume(AirCroftAudioBus.Ambience));

            bool muted = mgr.IsMuted;
            ApplyMuteButton(_pauseAudioMuteBtn, muted);
            ApplyMuteButton(_mmAudioMuteBtn,    muted);
        }

        private static void ApplyMuteButton(Button btn, bool muted)
        {
            if (btn == null) return;
            btn.text = muted ? "AUDIO: MUTED" : "AUDIO: ACTIVE";
            btn.EnableInClassList("btn-v2--danger", muted);
            btn.EnableInClassList("btn-v2--secondary", !muted);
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
            {
                NetworkMatchLobby lobby = NetworkMatchLobby.Active;
                bool matchStarted = lobby != null && lobby.IsSpawned && lobby.MatchStarted;
                bool isHost = lobby != null && lobby.IsSpawned && lobby.IsLocalPlayerHost;
                _lobbyStatusPill.text = FormatLobbyStatusPill(ConnectionUI.SelectedArenaSceneName, matchStarted, isHost);
            }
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

            AirCroftInput.Poll();
            bool typingChat = IsAnyTextFieldFocused();
            Keyboard kb = Keyboard.current;

            if (!connected)
            {
                _spawnRequestPending = false;
                CloseInviteFriendsModal();
                SetPauseMenuOpen(false);
                SetLeaderboardOpen(false);
                _mainMenuScreen?.EnableInClassList("hidden", _isPlayBrowserOpen);
                _playBrowserScreen?.EnableInClassList("hidden", !_isPlayBrowserOpen);
                _lobbyScreen?.AddToClassList("hidden");
                _hudLayer?.AddToClassList("hidden");

                if (_isSettingsModalOpen)
                    RefreshControllerSettingsUi();

                if (Application.isFocused && kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    if (typingChat)
                    {
                        _root.panel?.focusController?.focusedElement?.Blur();
                    }
                    else if (_isHostSetupOpen)
                    {
                        CloseHostSetupModal();
                    }
                    else if (_isSettingsModalOpen)
                    {
                        CloseSettingsModal();
                    }
                    else if (_selectedPrivateLobby.HasValue)
                    {
                        OnUiSoundCue?.Invoke("menu_close");
                        HidePrivatePasswordPrompt();
                    }
                    else if (_isPlayBrowserOpen)
                    {
                        ClosePlayBrowserScreen();
                    }
                }
            }
            else if (!isDeployed)
            {
                _isPlayBrowserOpen = false;
                CloseHostSetupModal(silent: true);
                CloseSettingsModal();
                SetPauseMenuOpen(false);
                SetLeaderboardOpen(false);
                _mainMenuScreen?.AddToClassList("hidden");
                _playBrowserScreen?.AddToClassList("hidden");
                _lobbyScreen?.RemoveFromClassList("hidden");
                _hudLayer?.AddToClassList("hidden");
                RefreshLobbyCardsState();
                RefreshHangarLobbyState();

                if (_isInviteModalOpen && Application.isFocused && kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    if (typingChat)
                        _root.panel?.focusController?.focusedElement?.Blur();
                    else
                    {
                        CloseInviteFriendsModal();
                        OnUiSoundCue?.Invoke("menu_close");
                    }
                }
            }
            else
            {
                _isPlayBrowserOpen = false;
                CloseHostSetupModal(silent: true);
                CloseSettingsModal();
                _mainMenuScreen?.AddToClassList("hidden");
                _playBrowserScreen?.AddToClassList("hidden");
                _lobbyScreen?.AddToClassList("hidden");
                _hudLayer?.RemoveFromClassList("hidden");

                if (Application.isFocused)
                {
                    bool pausePressed = (kb != null && kb.escapeKey.wasPressedThisFrame) || AirCroftInput.WasGamepadPausePressed();
                    if (pausePressed)
                    {
                        if (typingChat)
                        {
                            _root.panel?.focusController?.focusedElement?.Blur();
                            typingChat = false;
                        }
                        else if (_isInviteModalOpen)
                        {
                            CloseInviteFriendsModal();
                            OnUiSoundCue?.Invoke("menu_close");
                        }
                        else
                        {
                            SetPauseMenuOpen(!_isPauseMenuOpen);
                            OnUiSoundCue?.Invoke(_isPauseMenuOpen ? "menu_open" : "menu_close");
                        }
                    }
                    else if (!typingChat && !_isPauseMenuOpen && kb != null && kb.tKey.wasPressedThisFrame && _chatInput != null)
                    {
                        _chatInput.Focus();
                        typingChat = true;
                    }

                    bool tabHeldNow = !_isPauseMenuOpen && !typingChat
                        && ((kb != null && kb.tabKey.isPressed) || AirCroftInput.IsGamepadLeaderboardHeld());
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
                {
                    RefreshPauseMenuState();
                    RefreshControllerSettingsUi();
                }
            }

            bool menuActive = !connected || !isDeployed || _isPauseMenuOpen || _isInviteModalOpen;
            if (_isPauseMenuOpen && !_wasPauseMenuOpen)
                AirCroftGamepadHaptics.StopImmediate();
            UpdateGamepadMenuNavigation(menuActive, connected, isDeployed, typingChat);
            AirCroftGamepadHaptics.Tick();

            bool pointerOverUi = _isPauseMenuOpen || _isInviteModalOpen || !connected || IsPointerOverInteractiveElement();
            ConnectionUI.SetExternalUiState(pointerOverUi, typingChat, _isPauseMenuOpen || _isInviteModalOpen);
        }

        private void UpdateGamepadMenuNavigation(bool menuActive, bool connected, bool isDeployed, bool typingChat)
        {
            Gamepad gp = Gamepad.current;
            if (!menuActive || !AirCroftInput.IsGamepadActive || gp == null || !Application.isFocused || _root?.panel == null)
            {
                _gamepadCursor?.AddToClassList("hidden");
                ClearGamepadHover();
                return;
            }

            Vector2 panelSize = _root.layout.size;
            if (panelSize.x < 10f || panelSize.y < 10f)
                return;

            if (!_gamepadCursorInit || (_gamepadCursor != null && _gamepadCursor.ClassListContains("hidden")))
            {
                _gamepadCursorPos = panelSize * 0.5f;
                _gamepadCursorInit = true;
            }

            // Quick B-button back navigation (closes Pause Menu or Main Menu connect form)
            if (gp.buttonEast.wasPressedThisFrame)
            {
                if (typingChat)
                {
                    _root.panel.focusController?.focusedElement?.Blur();
                    return;
                }
                if (_isInviteModalOpen)
                {
                    CloseInviteFriendsModal();
                    OnUiSoundCue?.Invoke("menu_close");
                    return;
                }
                if (_isPauseMenuOpen)
                {
                    SetPauseMenuOpen(false);
                    OnUiSoundCue?.Invoke("menu_close");
                    return;
                }
                if (!connected)
                {
                    if (_isHostSetupOpen)
                    {
                        CloseHostSetupModal();
                        return;
                    }
                    if (_isSettingsModalOpen)
                    {
                        CloseSettingsModal();
                        return;
                    }
                    if (_selectedPrivateLobby.HasValue)
                    {
                        OnUiSoundCue?.Invoke("menu_close");
                        HidePrivatePasswordPrompt();
                        return;
                    }
                    if (_isPlayBrowserOpen)
                    {
                        ClosePlayBrowserScreen();
                        return;
                    }
                }
            }

            // Pause Menu LB / RB quick tab switching (Cyberdeck <-> Audio & Gamepad)
            if (_isPauseMenuOpen)
            {
                if (gp.leftShoulder.wasPressedThisFrame)
                    SetPauseTab(false);
                else if (gp.rightShoulder.wasPressedThisFrame)
                    SetPauseTab(true);
            }

            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);
            Vector2 stick = AirCroftInput.GetSteerStick();
            Vector2 dpad = gp.dpad.ReadValue();

            // If hovering a Slider, D-Pad Left/Right adjusts value cleanly without moving cursor off the slider
            Slider hoveredSlider = _gamepadHoveredEl as Slider;
            bool dpadUsedForSlider = hoveredSlider != null && Mathf.Abs(dpad.x) > 0.25f;
            if (dpadUsedForSlider)
            {
                float step = (hoveredSlider.highValue - hoveredSlider.lowValue) * 0.55f * dt * Mathf.Sign(dpad.x);
                hoveredSlider.value = Mathf.Clamp(hoveredSlider.value + step, hoveredSlider.lowValue, hoveredSlider.highValue);
            }

            Vector2 move = stick;
            if (move.sqrMagnitude < 0.0001f && !dpadUsedForSlider && dpad.sqrMagnitude > 0.04f)
                move = dpad.normalized * 0.65f;

            // Subtle magnetic slowdown when hovering an interactive target (Console-menu aim assist)
            float speed = _gamepadHoveredEl != null ? 460f : 960f;
            _gamepadCursorPos.x = Mathf.Clamp(_gamepadCursorPos.x + move.x * speed * dt, 8f, panelSize.x - 8f);
            _gamepadCursorPos.y = Mathf.Clamp(_gamepadCursorPos.y - move.y * speed * dt, 8f, panelSize.y - 8f);

            if (_gamepadCursor != null)
            {
                _gamepadCursor.RemoveFromClassList("hidden");
                _gamepadCursor.style.left = _gamepadCursorPos.x;
                _gamepadCursor.style.top = _gamepadCursorPos.y;
            }

            // Right Stick Y scrolls any ScrollView under the cursor
            Vector2 rightStick = AirCroftInput.GetRightStick(0.16f);
            VisualElement picked = _root.panel.Pick(_gamepadCursorPos);
            if (Mathf.Abs(rightStick.y) > 0.05f && picked != null)
            {
                ScrollView sv = FindAncestorOfType<ScrollView>(picked);
                if (sv != null)
                {
                    Vector2 off = sv.scrollOffset;
                    off.y = Mathf.Max(0f, off.y - rightStick.y * 620f * dt);
                    sv.scrollOffset = off;
                }
            }

            VisualElement interactive = FindInteractiveAncestor(picked);
            if (interactive != _gamepadHoveredEl)
            {
                ClearGamepadHover();
                _gamepadHoveredEl = interactive;
                if (_gamepadHoveredEl != null)
                {
                    _gamepadHoveredEl.AddToClassList("gp-hover");
                    using (PointerEnterEvent enterEvt = PointerEnterEvent.GetPooled())
                    {
                        enterEvt.target = _gamepadHoveredEl;
                        _gamepadHoveredEl.SendEvent(enterEvt);
                    }
                }
            }

            _gamepadCursor?.EnableInClassList("gamepad-cursor--hover", _gamepadHoveredEl != null);

            // Hold A on a Slider to drag smoothly along track
            if (gp.buttonSouth.isPressed && _gamepadHoveredEl is Slider dragSlider)
            {
                Rect wb = dragSlider.worldBound;
                if (wb.width > 10f)
                {
                    float t = Mathf.Clamp01((_gamepadCursorPos.x - wb.xMin) / wb.width);
                    dragSlider.value = Mathf.Lerp(dragSlider.lowValue, dragSlider.highValue, t);
                }
            }

            // Press A to activate Button / TextField / Clickable Card
            if (gp.buttonSouth.wasPressedThisFrame && _gamepadHoveredEl != null)
            {
                if (_gamepadHoveredEl is Button btn)
                {
                    btn.Focus();
                    using (NavigationSubmitEvent submitEvt = NavigationSubmitEvent.GetPooled())
                    {
                        submitEvt.target = btn;
                        btn.SendEvent(submitEvt);
                    }
                    AirCroftGamepadHaptics.PulseUiClick();
                }
                else if (_gamepadHoveredEl is TextField tf)
                {
                    tf.Focus();
                    AirCroftGamepadHaptics.PulseUiClick();
                }
                else if (!(_gamepadHoveredEl is Slider))
                {
                    using (ClickEvent clickEvt = ClickEvent.GetPooled())
                    {
                        clickEvt.target = _gamepadHoveredEl;
                        _gamepadHoveredEl.SendEvent(clickEvt);
                    }
                    AirCroftGamepadHaptics.PulseUiClick();
                }
            }
        }

        private void ClearGamepadHover()
        {
            if (_gamepadHoveredEl != null)
            {
                _gamepadHoveredEl.RemoveFromClassList("gp-hover");
                _gamepadHoveredEl = null;
            }
        }

        private static VisualElement FindInteractiveAncestor(VisualElement el)
        {
            VisualElement cur = el;
            while (cur != null)
            {
                if (cur.enabledInHierarchy && !cur.ClassListContains("hidden"))
                {
                    if (cur is Button || cur is Slider || cur is TextField || cur.ClassListContains("gp-interactive"))
                        return cur;
                }
                cur = cur.parent;
            }
            return null;
        }

        private static T FindAncestorOfType<T>(VisualElement el) where T : VisualElement
        {
            VisualElement cur = el;
            while (cur != null)
            {
                if (cur is T match)
                    return match;
                cur = cur.parent;
            }
            return null;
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

            if ((!_pauseBuilt || (_pauseSlotSelectorRow != null && _pauseSlotSelectorRow.childCount == 0)) && _pauseSlotSelectorRow != null && _secondaryChoices.Count > 0)
            {
                BuildPauseMenuUi();
                _pauseBuilt = true;
            }
        }

        private void BuildLobbyLoadoutUi()
        {
            _lobbyLoadoutScroll.Clear();
            _lobbyCards.Clear();

            AddLobbySlotSection("RMB", "SECONDARY FIRE", AbilitySlotType.SecondaryFire, _secondaryChoices, Cyan, "slot-key-pill--secondary");
            AddLobbySlotSection("SPC", "TACTICAL THRUST", AbilitySlotType.Tactical, _tacticalChoices, Yellow, "slot-key-pill--tactical");
            AddLobbySlotSection("E", "ULTIMATE SYSTEM", AbilitySlotType.Ultimate, _ultimateChoices, Crimson, "slot-key-pill--ultimate");
            RefreshLobbyCardsState();

            if (_secondaryChoices.Count > 0)
                InspectAbility(AbilitySlotType.SecondaryFire, _secondaryChoices[0], Cyan);
        }

        private void AddLobbySlotSection(
            string keyLabel,
            string title,
            AbilitySlotType slot,
            List<AbilityDefinitionSO> choices,
            Color accent,
            string pillClass)
        {
            VisualElement group = new VisualElement();
            group.AddToClassList("slot-group-v2");

            VisualElement hdr = new VisualElement();
            hdr.AddToClassList("slot-group-hdr-v2");

            Label pill = new Label(keyLabel);
            pill.AddToClassList("slot-key-pill");
            pill.AddToClassList(pillClass);

            Label t = new Label(title);
            t.AddToClassList("type-label");
            t.style.color = accent;

            hdr.Add(pill);
            hdr.Add(t);
            group.Add(hdr);

            VisualElement grid = new VisualElement();
            grid.AddToClassList("slot-cards-row-v2");
            group.Add(grid);

            for (int i = 0; i < choices.Count; i++)
            {
                AbilityDefinitionSO def = choices[i];
                VisualElement card = new VisualElement();
                card.pickingMode = PickingMode.Position;
                card.AddToClassList("ability-card-v2");
                if (i == choices.Count - 1)
                    card.AddToClassList("ability-card-v2--last");

                VisualElement topRow = new VisualElement();
                topRow.pickingMode = PickingMode.Ignore;
                topRow.AddToClassList("ability-card-top");

                Label badge = new Label(keyLabel);
                badge.pickingMode = PickingMode.Ignore;
                badge.AddToClassList("ability-equipped-tag");
                badge.style.backgroundColor = new Color(0.133f, 0.086f, 0.125f, 1f);
                badge.style.color = Muted;

                Label statLbl = new Label(def.TelemetryHeadlineStat);
                statLbl.pickingMode = PickingMode.Ignore;
                statLbl.AddToClassList("type-micro-bold");
                statLbl.style.color = Muted;

                topRow.Add(badge);
                topRow.Add(statLbl);

                VisualElement mainRow = new VisualElement();
                mainRow.pickingMode = PickingMode.Ignore;
                mainRow.AddToClassList("ability-card-body");

                VisualElement glyphWrap = new VisualElement();
                glyphWrap.pickingMode = PickingMode.Ignore;
                glyphWrap.AddToClassList("ability-glyph-wrap");
                AbilityGlyphElement glyph = new AbilityGlyphElement();
                glyph.SetGlyph(def.AbilityId, accent);
                glyph.style.width = 22;
                glyph.style.height = 22;
                glyphWrap.Add(glyph);

                Label nameLbl = new Label(def.DisplayName);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("type-body");
                nameLbl.style.flexShrink = 1;

                mainRow.Add(glyphWrap);
                mainRow.Add(nameLbl);

                Label miniLbl = new Label(FormatUniqueChipsSummary(def));
                miniLbl.pickingMode = PickingMode.Ignore;
                miniLbl.AddToClassList("ability-card-mini");

                card.Add(topRow);
                card.Add(mainRow);
                card.Add(miniLbl);

                string abilityId = def.AbilityId;
                AbilityDefinitionSO capturedDef = def;
                Color capturedAccent = accent;
                card.AddToClassList("gp-interactive");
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
                string selClass = c.Slot == AbilitySlotType.SecondaryFire ? "ability-card-v2--selected-secondary"
                    : c.Slot == AbilitySlotType.Tactical ? "ability-card-v2--selected-tactical"
                    : "ability-card-v2--selected-ultimate";
                c.Card.EnableInClassList(selClass, selected);
                c.Badge.RemoveFromClassList("hidden");
                if (selected)
                {
                    c.Badge.text = "EQUIPPED";
                    c.Badge.style.backgroundColor = SlotColor(c.Slot);
                    c.Badge.style.color = new Color(0.035f, 0.024f, 0.039f, 1f);
                }
                else
                {
                    c.Badge.text = SlotKey(c.Slot);
                    c.Badge.style.backgroundColor = new Color(0.133f, 0.086f, 0.125f, 1f);
                    c.Badge.style.color = Muted;
                }
            }

            string deckHash = $"{ConnectionUI.SelectedSecondaryAbilityId}|{ConnectionUI.SelectedTacticalAbilityId}|{ConnectionUI.SelectedUltimateAbilityId}";
            if (_hangarDeckStrip != null && deckHash != _lastHangarDeckHash)
            {
                _lastHangarDeckHash = deckHash;
                PopulateDeckStrip(
                    _hangarDeckStrip,
                    _basicChoices.Count > 0 ? _basicChoices[0].AbilityId : "proto_autocannon",
                    ConnectionUI.SelectedSecondaryAbilityId,
                    ConnectionUI.SelectedTacticalAbilityId,
                    ConnectionUI.SelectedUltimateAbilityId);
            }
        }

        private void BuildHudSlots()
        {
            if (_abilityDockRow == null)
                return;

            _abilityDockRow.Clear();
            AbilitySlotType[] slots = { AbilitySlotType.BasicFire, AbilitySlotType.SecondaryFire, AbilitySlotType.Tactical, AbilitySlotType.Ultimate };
            string[] keys = { "LMB", "RMB", "SPC", "E" };
            string[] names = { "Autocannon", "Secondary", "Tactical", "Ultimate" };
            string[] cardVariantClasses = { "hud-slot-v2--basic", "hud-slot-v2--secondary", "hud-slot-v2--tactical", "hud-slot-v2--ultimate" };
            string[] pillVariantClasses = { "slot-key-pill--basic", "slot-key-pill--secondary", "slot-key-pill--tactical", "slot-key-pill--ultimate" };

            for (int i = 0; i < NetworkAbilityLoadout.SlotCount; i++)
            {
                bool isUlt = slots[i] == AbilitySlotType.Ultimate;
                Color slotAccent = SlotColor(slots[i]);

                VisualElement card = new VisualElement();
                card.pickingMode = PickingMode.Ignore;
                card.AddToClassList("hud-slot-v2");
                card.AddToClassList(cardVariantClasses[i]);

                VisualElement sweep = new VisualElement();
                sweep.pickingMode = PickingMode.Ignore;
                sweep.AddToClassList("hud-cooldown-sweep");
                sweep.style.width = Length.Percent(0f);
                card.Add(sweep);

                VisualElement top = new VisualElement();
                top.pickingMode = PickingMode.Ignore;
                top.AddToClassList("hud-slot-top");

                Label keyLbl = new Label(keys[i]);
                keyLbl.pickingMode = PickingMode.Ignore;
                keyLbl.AddToClassList("slot-key-pill");
                keyLbl.AddToClassList(pillVariantClasses[i]);
                top.Add(keyLbl);

                Label ultReadyPill = null;
                Label statusLbl = new Label("READY");
                statusLbl.pickingMode = PickingMode.Ignore;

                if (isUlt)
                {
                    VisualElement rightGrp = new VisualElement();
                    rightGrp.pickingMode = PickingMode.Ignore;
                    rightGrp.style.flexDirection = FlexDirection.Row;
                    rightGrp.style.alignItems = Align.Center;

                    ultReadyPill = new Label("READY");
                    ultReadyPill.pickingMode = PickingMode.Ignore;
                    ultReadyPill.AddToClassList("slot-key-pill");
                    ultReadyPill.AddToClassList("hidden");
                    ultReadyPill.style.backgroundColor = Yellow;
                    ultReadyPill.style.color = new Color(0.035f, 0.024f, 0.039f, 1f);
                    ultReadyPill.style.marginRight = 8;

                    statusLbl.text = "0%";
                    statusLbl.AddToClassList("hud-ult-pct");

                    rightGrp.Add(ultReadyPill);
                    rightGrp.Add(statusLbl);
                    top.Add(rightGrp);
                }
                else
                {
                    statusLbl.AddToClassList("type-label");
                    top.Add(statusLbl);
                }

                VisualElement mid = new VisualElement();
                mid.pickingMode = PickingMode.Ignore;
                mid.AddToClassList("hud-slot-main");

                AbilityGlyphElement glyph = new AbilityGlyphElement();
                glyph.style.width = 26;
                glyph.style.height = 26;
                glyph.SetGlyph(string.Empty, slotAccent);

                VisualElement nameCol = new VisualElement();
                nameCol.pickingMode = PickingMode.Ignore;
                nameCol.AddToClassList("hud-slot-name-col");

                Label nameLbl = new Label(names[i]);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("type-body");
                nameCol.Add(nameLbl);

                mid.Add(glyph);
                mid.Add(nameCol);

                SlantedBarElement bar = new SlantedBarElement
                {
                    SegmentCount = isUlt ? 14 : 10,
                    FillFraction = 1f,
                    ActiveColor = slotAccent,
                    InactiveColor = BarTrackDark,
                    SkewPixels = 4f,
                    GapPixels = 2.5f
                };
                bar.style.height = isUlt ? 9 : 7;

                VisualElement footerStrip = new VisualElement();
                footerStrip.pickingMode = PickingMode.Ignore;
                footerStrip.AddToClassList("hud-slot-footer-v2");
                footerStrip.AddToClassList("hud-slot-footer-v2--idle");

                Label footerLbl = new Label("STANDBY");
                footerLbl.pickingMode = PickingMode.Ignore;
                footerLbl.AddToClassList("hud-slot-footer-label");
                footerLbl.style.color = Muted;
                footerStrip.Add(footerLbl);

                card.Add(top);
                card.Add(mid);
                card.Add(bar);
                card.Add(footerStrip);
                _abilityDockRow.Add(card);

                _hudSlots[i] = new HudSlotRefs
                {
                    Root = card,
                    CooldownSweep = sweep,
                    KeyLabel = keyLbl,
                    UltReadyPill = ultReadyPill,
                    StatusLabel = statusLbl,
                    Glyph = glyph,
                    NameLabel = nameLbl,
                    Bar = bar,
                    FooterContainer = footerStrip,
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

        private void SetPauseTab(bool showAudio)
        {
            OnUiSoundCue?.Invoke("select");
            _pauseTabLoadout?.EnableInClassList("pause-tab-btn--active", !showAudio);
            _pauseTabAudio?.EnableInClassList("pause-tab-btn--active", showAudio);
            _pausePaneLoadout?.EnableInClassList("hidden", showAudio);
            _pausePaneAudio?.EnableInClassList("hidden", !showAudio);
            if (showAudio)
                RefreshAudioMixerUi();
        }

        private void BuildPauseMenuUi()
        {
            _lastPauseDeckHash = string.Empty;
            RebuildPauseSlotSelectorsAndGrid();

            if (_secondaryChoices.Count > 0)
                InspectPauseAbility(AbilitySlotType.SecondaryFire, _secondaryChoices[0], Cyan);
        }

        private void RebuildPauseSlotSelectorsAndGrid()
        {
            if (_pauseSlotSelectorRow == null || _pauseOptionsGrid == null)
                return;

            _pauseSlotSelectorRow.Clear();
            _pauseCards.Clear();

            AbilitySlotType[] slots = { AbilitySlotType.BasicFire, AbilitySlotType.SecondaryFire, AbilitySlotType.Tactical, AbilitySlotType.Ultimate };
            for (int i = 0; i < slots.Length; i++)
            {
                AbilitySlotType slot = slots[i];
                Color accent = SlotColor(slot);
                AbilityDefinitionSO activeDef = _cachedLoadout != null ? _cachedLoadout.GetSlotDefinition((int)slot) : null;
                string pendingId = _cachedLoadout != null ? _cachedLoadout.GetPendingRespawnAbilityId((int)slot) : string.Empty;
                string displayName = !string.IsNullOrEmpty(pendingId)
                    ? ResolveAbilityName(pendingId, pendingId)
                    : (activeDef != null ? activeDef.DisplayName : ResolveFallbackSlotName(slot));

                VisualElement btn = new VisualElement();
                btn.pickingMode = PickingMode.Position;
                btn.AddToClassList("pause-slot-btn");
                if (i == slots.Length - 1) btn.AddToClassList("pause-slot-btn--last");
                btn.style.borderLeftColor = accent;
                if (slot == _pauseActiveSlot)
                {
                    btn.AddToClassList("pause-slot-btn--active");
                    btn.style.borderTopColor = accent;
                    btn.style.borderRightColor = accent;
                    btn.style.borderBottomColor = accent;
                }

                Label k = new Label($"{SlotKey(slot)}  •  {SlotShortTitle(slot)}");
                k.pickingMode = PickingMode.Ignore;
                k.AddToClassList("type-micro-bold");
                k.style.color = accent;

                Label n = new Label(displayName);
                n.pickingMode = PickingMode.Ignore;
                n.AddToClassList("type-body");

                btn.Add(k);
                btn.Add(n);

                AbilitySlotType capSlot = slot;
                btn.AddToClassList("gp-interactive");
                btn.RegisterCallback<PointerEnterEvent>(_ => OnUiSoundCue?.Invoke("hover"));
                btn.RegisterCallback<ClickEvent>(_ =>
                {
                    _pauseActiveSlot = capSlot;
                    OnUiSoundCue?.Invoke("select");
                    _lastPauseDeckHash = string.Empty;
                    RebuildPauseSlotSelectorsAndGrid();
                });

                _pauseSlotSelectorRow.Add(btn);
            }

            _pauseOptionsGrid.Clear();
            List<AbilityDefinitionSO> choices = GetChoicesForSlot(_pauseActiveSlot);
            Color activeAccent = SlotColor(_pauseActiveSlot);
            if (_pauseSlotOptionsTitle != null)
            {
                _pauseSlotOptionsTitle.text = $"{SlotName(_pauseActiveSlot)} OPTIONS [{SlotKey(_pauseActiveSlot)}]";
                _pauseSlotOptionsTitle.style.color = activeAccent;
            }

            AbilityDefinitionSO slotActiveDef = _cachedLoadout != null ? _cachedLoadout.GetSlotDefinition((int)_pauseActiveSlot) : null;
            string slotPendingId = _cachedLoadout != null ? _cachedLoadout.GetPendingRespawnAbilityId((int)_pauseActiveSlot) : string.Empty;

            int totalRows = Mathf.Max(1, Mathf.CeilToInt(choices.Count / 3f));
            for (int rIdx = 0; rIdx < totalRows; rIdx++)
            {
                VisualElement rowEl = new VisualElement();
                rowEl.AddToClassList("pause-options-row");
                if (rIdx == totalRows - 1) rowEl.AddToClassList("pause-options-row--last");

                for (int cIdx = 0; cIdx < 3; cIdx++)
                {
                    int idx = rIdx * 3 + cIdx;
                    if (idx >= choices.Count)
                    {
                        VisualElement spacer = new VisualElement();
                        spacer.AddToClassList("pause-option-card");
                        spacer.AddToClassList("pause-option-card--spacer");
                        if (cIdx == 2) spacer.AddToClassList("pause-option-card--rowend");
                        rowEl.Add(spacer);
                        continue;
                    }

                    AbilityDefinitionSO opt = choices[idx];
                    string abilityId = opt.AbilityId;
                    bool isQueued = !string.IsNullOrEmpty(slotPendingId) && slotPendingId == abilityId;
                    bool isActive = !isQueued && slotActiveDef != null && slotActiveDef.AbilityId == abilityId;

                    VisualElement card = new VisualElement();
                    card.pickingMode = PickingMode.Position;
                    card.AddToClassList("pause-option-card");
                    if (cIdx == 2) card.AddToClassList("pause-option-card--rowend");

                    if (isQueued || isActive)
                    {
                        Color hiCol = isQueued ? Yellow : activeAccent;
                        card.style.backgroundColor = new Color(0.110f, 0.086f, 0.102f, 0.98f);
                        card.style.borderTopWidth = 2;
                        card.style.borderRightWidth = 2;
                        card.style.borderBottomWidth = 2;
                        card.style.borderLeftWidth = 5;
                        card.style.borderTopColor = hiCol;
                        card.style.borderRightColor = hiCol;
                        card.style.borderBottomColor = hiCol;
                        card.style.borderLeftColor = hiCol;
                    }

                    VisualElement top = new VisualElement();
                    top.pickingMode = PickingMode.Ignore;
                    top.AddToClassList("ability-card-top");

                    Label badge = new Label(isQueued ? "NEXT LIFE" : (isActive ? "ACTIVE" : SlotKey(_pauseActiveSlot)));
                    badge.pickingMode = PickingMode.Ignore;
                    if (isQueued || isActive)
                    {
                        badge.AddToClassList("ability-equipped-tag");
                        badge.style.backgroundColor = isQueued ? Yellow : activeAccent;
                    }
                    else
                    {
                        badge.AddToClassList("type-micro-bold");
                        badge.style.color = Muted;
                    }
                    Label optStat = new Label(opt.TelemetryHeadlineStat);
                    optStat.pickingMode = PickingMode.Ignore;
                    optStat.AddToClassList("type-micro-bold");
                    optStat.style.color = Muted;
                    top.Add(badge);
                    top.Add(optStat);

                    VisualElement body = new VisualElement();
                    body.pickingMode = PickingMode.Ignore;
                    body.AddToClassList("ability-card-body");

                    AbilityGlyphElement optGlyph = new AbilityGlyphElement();
                    optGlyph.style.width = 22;
                    optGlyph.style.height = 22;
                    optGlyph.style.marginRight = 8;
                    optGlyph.SetGlyph(abilityId, activeAccent);

                    Label nameLbl = new Label(opt.DisplayName);
                    nameLbl.pickingMode = PickingMode.Ignore;
                    nameLbl.AddToClassList("type-body");

                    body.Add(optGlyph);
                    body.Add(nameLbl);

                    Label optMini = new Label(FormatUniqueChipsSummary(opt));
                    optMini.pickingMode = PickingMode.Ignore;
                    optMini.AddToClassList("ability-card-mini");
                    optMini.style.color = activeAccent;

                    card.Add(top);
                    card.Add(body);
                    card.Add(optMini);

                    AbilityDefinitionSO capturedOpt = opt;
                    AbilitySlotType capturedSlot = _pauseActiveSlot;
                    Color capturedAccent = activeAccent;
                    card.AddToClassList("gp-interactive");

                    card.RegisterCallback<PointerEnterEvent>(_ =>
                    {
                        InspectPauseAbility(capturedSlot, capturedOpt, capturedAccent);
                        OnUiSoundCue?.Invoke("hover");
                    });
                    card.RegisterCallback<ClickEvent>(_ =>
                    {
                        InspectPauseAbility(capturedSlot, capturedOpt, capturedAccent);
                        if (_cachedLoadout != null)
                        {
                            SelectPreJoinAbility(capturedSlot, abilityId);
                            _cachedLoadout.QueueNextRespawnAbilityServerRpc((byte)capturedSlot, abilityId);
                            FlashCard(card);
                            OnUiSoundCue?.Invoke("select");
                            _lastPauseDeckHash = string.Empty;
                        }
                    });

                    rowEl.Add(card);
                    _pauseCards.Add(new PauseOptRef { Slot = capturedSlot, AbilityId = abilityId, Card = card, Badge = badge });
                }

                _pauseOptionsGrid.Add(rowEl);
            }

            // Right-column queued next-respawn deck
            if (_pauseQueuedDeckCol != null)
            {
                _pauseQueuedDeckCol.Clear();
                for (int i = 0; i < slots.Length; i++)
                {
                    AbilitySlotType slot = slots[i];
                    AbilityDefinitionSO activeDef = _cachedLoadout != null ? _cachedLoadout.GetSlotDefinition((int)slot) : null;
                    string pendingId = _cachedLoadout != null ? _cachedLoadout.GetPendingRespawnAbilityId((int)slot) : string.Empty;
                    bool hasSwap = !string.IsNullOrEmpty(pendingId) && (activeDef == null || pendingId != activeDef.AbilityId);
                    string labelName = hasSwap
                        ? $"{ResolveAbilityName(pendingId, pendingId)} (NEXT)"
                        : (activeDef != null ? activeDef.DisplayName : ResolveFallbackSlotName(slot));

                    VisualElement r = new VisualElement();
                    r.style.flexDirection = FlexDirection.Row;
                    r.style.justifyContent = Justify.SpaceBetween;
                    r.style.alignItems = Align.Center;
                    r.style.marginBottom = i == slots.Length - 1 ? 0 : 6;
                    r.style.paddingLeft = 8;
                    r.style.borderLeftWidth = 3;
                    r.style.borderLeftColor = SlotColor(slot);

                    Label kl = new Label(SlotKey(slot));
                    kl.AddToClassList("type-micro-bold");
                    kl.style.color = SlotColor(slot);

                    Label nl = new Label(labelName);
                    nl.AddToClassList("type-body-sm");
                    nl.style.color = hasSwap ? Yellow : White;

                    r.Add(kl);
                    r.Add(nl);
                    _pauseQueuedDeckCol.Add(r);
                }
            }

            if (slotActiveDef != null)
                InspectPauseAbility(_pauseActiveSlot, slotActiveDef, activeAccent);
            else if (choices.Count > 0)
                InspectPauseAbility(_pauseActiveSlot, choices[0], activeAccent);
        }

        private void RefreshPauseMenuState()
        {
            if (_cachedLoadout == null)
                return;

            System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
            sb.Append((int)_pauseActiveSlot);
            for (int s = 0; s < NetworkAbilityLoadout.SlotCount; s++)
            {
                AbilityDefinitionSO activeDef = _cachedLoadout.GetSlotDefinition(s);
                string pendingId = _cachedLoadout.GetPendingRespawnAbilityId(s);
                sb.Append('|').Append(activeDef != null ? activeDef.AbilityId : "").Append('>').Append(pendingId ?? "");
            }

            string nextHash = sb.ToString();
            if (nextHash != _lastPauseDeckHash)
            {
                _lastPauseDeckHash = nextHash;
                RebuildPauseSlotSelectorsAndGrid();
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
                _lastPauseDeckHash = string.Empty;
                RefreshPauseMenuState();
                RefreshAudioMixerUi();
                RefreshSteamStatusUi();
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

            if (_lbMetaLabel != null)
            {
                NetworkMatchLobby lobby = NetworkMatchLobby.Active;
                string activeArena = (lobby != null && lobby.IsSpawned) ? lobby.SelectedArenaScene : ConnectionUI.SelectedArenaSceneName;
                int pCount = _leaderboardSort.Count;
                _lbMetaLabel.text = $"{ConnectionUI.GetArenaDisplayName(activeArena)}  •  {pCount} PILOT{(pCount == 1 ? "" : "S")}";
            }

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
                row.AddToClassList("lb-row-v2");
                if (i == 0) row.AddToClassList("lb-row-v2--rank1");
                if (ac.IsOwner) row.AddToClassList("lb-row-v2--you");

                Label rankLbl = new Label($"#{i + 1:00}");
                rankLbl.pickingMode = PickingMode.Ignore;
                rankLbl.AddToClassList("type-label");
                rankLbl.AddToClassList("lb-col-rank");
                rankLbl.style.color = i == 0 ? Yellow : Muted;
                row.Add(rankLbl);

                VisualElement pilotCol = new VisualElement();
                pilotCol.pickingMode = PickingMode.Ignore;
                pilotCol.AddToClassList("lb-col-pilot");
                Label pilotLbl = new Label(ac.PlayerName);
                pilotLbl.pickingMode = PickingMode.Ignore;
                pilotLbl.AddToClassList("type-body");
                pilotLbl.style.color = isAlive ? White : Muted;
                pilotCol.Add(pilotLbl);
                if (ac.IsOwner)
                {
                    Label youBadge = new Label("YOU");
                    youBadge.pickingMode = PickingMode.Ignore;
                    youBadge.AddToClassList("lb-you-badge");
                    pilotCol.Add(youBadge);
                }
                row.Add(pilotCol);

                AddLbCell(row, kills.ToString(), "lb-col-num", isAlive ? White : Muted);
                AddLbCell(row, deaths.ToString(), "lb-col-num", Muted);
                AddLbCell(row, $"{kd:F2}", "lb-col-num", ac.IsOwner ? Cyan : White);
                AddLbCell(row, isAlive ? "FLYING" : "RESPAWN", "lb-col-status", isAlive ? ReadyGreen : Crimson);
                _leaderboardRows.Add(row);
            }
        }

        private static void AddLbCell(VisualElement row, string text, string colClass, Color color)
        {
            Label l = new Label(text);
            l.pickingMode = PickingMode.Ignore;
            l.AddToClassList("type-body");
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
                _hullBar.SetProgress(hpFrac, spawnShield ? Teal : Crimson);
            if (_hullValueLabel != null)
                _hullValueLabel.text = $"{Mathf.CeilToInt(hpCur)} / {Mathf.RoundToInt(hpMax)}{(spawnShield ? " [SHIELD]" : string.Empty)}";
            if (_hudHullSubLabel != null)
                _hudHullSubLabel.text = $"{AircraftCatalogSO.GetDisplayNameStatic(ConnectionUI.SelectedJetId)}  •  60HZ";

            int kills = _cachedHealth != null ? _cachedHealth.Kills : 0;
            int deaths = _cachedHealth != null ? _cachedHealth.Deaths : 0;
            if (_feedKdLabel != null)
                _feedKdLabel.text = $"K: {kills}   D: {deaths}";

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
                    _hudLockLine.text = $"LOCK: NONE ({AirCroftInput.GetLockPrompt()})";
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
                if (_respawnTimerLabel != null) _respawnTimerLabel.text = $"{_cachedHealth.RespawnRemainingSeconds:F1}S";
                if (_respawnKillsLabel != null) _respawnKillsLabel.text = _cachedHealth.Kills.ToString();
                if (_respawnDeathsLabel != null) _respawnDeathsLabel.text = _cachedHealth.Deaths.ToString();
                if (_respawnBar != null)
                {
                    float total = Mathf.Max(0.5f, _cachedOwner != null && _cachedOwner.Stats != null ? _cachedOwner.Stats.RespawnDelaySeconds : 3f);
                    _respawnBar.SetProgress(1f - Mathf.Clamp01(_cachedHealth.RespawnRemainingSeconds / total), Crimson);
                }
                if (_respawnDeckStrip != null && _cachedLoadout != null)
                {
                    string id0 = ResolveNextRespawnAbilityId(0);
                    string id1 = ResolveNextRespawnAbilityId(1);
                    string id2 = ResolveNextRespawnAbilityId(2);
                    string id3 = ResolveNextRespawnAbilityId(3);
                    string rHash = $"{id0}|{id1}|{id2}|{id3}";
                    if (rHash != _lastRespawnDeckHash)
                    {
                        _lastRespawnDeckHash = rHash;
                        PopulateDeckStrip(_respawnDeckStrip, id0, id1, id2, id3);
                    }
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
            AirCroftGamepadHaptics.PulseKillConfirm();
            AirCroftCameraFeel.TriggerKillConfirm();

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

                AbilitySlotType slotType = (AbilitySlotType)i;
                bool isUltSlot = slotType == AbilitySlotType.Ultimate;
                Color slotAccent = SlotColor(slotType);

                AbilityDefinitionSO def = _cachedLoadout.GetSlotDefinition(i);
                AbilitySlotNetState netState = _cachedLoadout.GetSlotNetState(i);
                AbilityRuntimeBase runtime = _cachedLoadout.GetSlotRuntime(i);
                slotUi.NameLabel.text = def != null ? def.DisplayName : "Empty";
                if (slotUi.KeyLabel != null)
                    slotUi.KeyLabel.text = SlotKey(slotType);

                string statusText = isUltSlot ? "0%" : "READY";
                float barFill = 1f;
                Color barColor = slotAccent;
                Color statusColor = ReadyGreen;
                bool isUltReady = false;
                bool isCooldownState = false;
                bool isJammedState = false;
                float sweepPct = 0f;

                string footerText = "STANDBY";
                string footerStateClass = "hud-slot-footer-v2--idle";
                Color footerColor = Muted;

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
                                statusColor = Crimson;
                                isJammedState = true;
                            }
                            else
                            {
                                statusText = $"HEAT {Mathf.RoundToInt(barFill * 100f)}%";
                                barColor = barFill > 0.72f ? Yellow : White;
                                statusColor = barFill > 0.72f ? Yellow : White;
                            }
                            break;

                        case AbilityResourceMode.Charges:
                            float regen = _cachedLoadout.GetChargeRegenRemainingSeconds(i);
                            statusText = (netState.Charges < p.MaxCharges && regen > 0.05f)
                                ? $"{netState.Charges}/{p.MaxCharges} (+{regen:F1}s)"
                                : $"{netState.Charges} / {p.MaxCharges} CHG";
                            barFill = p.MaxCharges > 0 ? netState.Charges / (float)p.MaxCharges : 0f;
                            barColor = netState.Charges > 0 ? slotAccent : Muted;
                            statusColor = netState.Charges > 0 ? slotAccent : Muted;
                            isCooldownState = netState.Charges == 0;
                            if (netState.Charges < p.MaxCharges) sweepPct = barFill * 100f;
                            break;

                        case AbilityResourceMode.UltimateCharge:
                            float ultPct = p.UltCost > 0f ? Mathf.Clamp01(netState.ResourceValue / p.UltCost) : 1f;
                            barFill = ultPct;
                            statusText = $"{Mathf.RoundToInt(ultPct * 100f)}%";
                            barColor = Crimson;
                            statusColor = Crimson;
                            isUltReady = ultPct >= 0.999f && cd <= 0.05f;
                            break;

                        default:
                            if (cd > 0.05f)
                            {
                                statusText = $"{cd:F1}s";
                                barFill = p.CooldownSeconds > 0f ? 1f - Mathf.Clamp01(cd / p.CooldownSeconds) : 0f;
                                barColor = Muted;
                                statusColor = Muted;
                                isCooldownState = true;
                                sweepPct = barFill * 100f;
                            }
                            else
                            {
                                statusText = "READY";
                                statusColor = ReadyGreen;
                            }
                            break;
                    }

                    if (def is TemporalAnchorAbilitySO && _cachedLoadout.HasActiveTemporalAnchor)
                    {
                        statusText = $"REWIND {_cachedLoadout.TemporalAnchorRemainingSeconds:F1}s";
                        barFill = 1f;
                        barColor = Yellow;
                        statusColor = Yellow;
                    }
                    if (def is InvisibilityAbilitySO && _cachedLoadout.IsStealthed)
                    {
                        statusText = $"CLOAK {_cachedLoadout.StealthRemainingSeconds:F1}s";
                        barFill = 1f;
                        barColor = Teal;
                        statusColor = Teal;
                    }
                    if (_cachedLoadout.IsKamikazeActive)
                    {
                        if (isUltSlot)
                        {
                            statusText = $"DET {_cachedLoadout.KamikazeRemainingSeconds:F1}s";
                            barFill = 1f;
                            barColor = Crimson;
                            statusColor = Crimson;
                            isJammedState = true;
                        }
                        else
                        {
                            statusText = "LOCKED";
                            barFill = 1f;
                            barColor = Muted;
                            statusColor = Muted;
                            isCooldownState = true;
                        }
                    }
                    if (def.RequiresRadarLock && radarJammed)
                    {
                        statusText = "JAMMED";
                        barFill = 1f;
                        barColor = Crimson;
                        statusColor = Crimson;
                        isJammedState = true;
                    }

                    // Per-slot target-lock range & next-life telemetry footer
                    string pendingId = _cachedLoadout.GetPendingRespawnAbilityId(i);
                    bool hasPending = !string.IsNullOrEmpty(pendingId) && pendingId != def.AbilityId;
                    bool usesRange = def.UsesTargetRange && p.Range > 0f;

                    if (hasPending)
                    {
                        footerText = $"NEXT LIFE: {ConnectionUI.GetShortAbilityLabel(ResolveAbilityName(pendingId, pendingId)).ToUpperInvariant()}";
                        footerStateClass = "hud-slot-footer-v2--pending";
                        footerColor = Cyan;
                    }
                    else if (def.RequiresRadarLock && radarJammed)
                    {
                        footerText = "RADAR JAMMED";
                        footerStateClass = "hud-slot-footer-v2--out";
                        footerColor = Crimson;
                    }
                    else if (hasLocked && usesRange)
                    {
                        bool distOk = lockedDist <= p.Range;
                        bool coneOk = IsTargetInWeaponCone(local, lockedTransform.position, def);
                        if (distOk && coneOk)
                        {
                            footerText = $"IN RANGE  •  {Mathf.RoundToInt(lockedDist)}M";
                            footerStateClass = "hud-slot-footer-v2--ready";
                            footerColor = ReadyGreen;
                        }
                        else if (distOk && !coneOk)
                        {
                            footerText = $"ALIGN NOSE  •  {Mathf.RoundToInt(lockedDist)}M";
                            footerStateClass = "hud-slot-footer-v2--warn";
                            footerColor = Yellow;
                        }
                        else
                        {
                            footerText = $"OUT > {Mathf.RoundToInt(p.Range)}M";
                            footerStateClass = "hud-slot-footer-v2--out";
                            footerColor = Crimson;
                        }
                    }
                    else if (def.RequiresRadarLock)
                    {
                        footerText = "NO LOCK  [MMB]";
                        footerStateClass = "hud-slot-footer-v2--idle";
                        footerColor = Muted;
                    }
                    else if (usesRange)
                    {
                        footerText = $"MAX RNG {Mathf.RoundToInt(p.Range)}M";
                        footerStateClass = "hud-slot-footer-v2--idle";
                        footerColor = Muted;
                    }
                    else
                    {
                        footerText = "SELF / UTILITY";
                        footerStateClass = "hud-slot-footer-v2--idle";
                        footerColor = Muted;
                    }
                }

                slotUi.StatusLabel.text = statusText;
                slotUi.StatusLabel.style.color = statusColor;
                slotUi.UltReadyPill?.EnableInClassList("hidden", !isUltReady);
                slotUi.Glyph?.SetGlyph(def != null ? def.AbilityId : string.Empty, isJammedState ? Crimson : slotAccent);
                slotUi.Bar.SetProgress(barFill, barColor);
                if (slotUi.CooldownSweep != null)
                    slotUi.CooldownSweep.style.width = Length.Percent(sweepPct);

                if (slotUi.FooterContainer != null)
                {
                    slotUi.FooterContainer.EnableInClassList("hud-slot-footer-v2--ready", footerStateClass == "hud-slot-footer-v2--ready");
                    slotUi.FooterContainer.EnableInClassList("hud-slot-footer-v2--warn", footerStateClass == "hud-slot-footer-v2--warn");
                    slotUi.FooterContainer.EnableInClassList("hud-slot-footer-v2--out", footerStateClass == "hud-slot-footer-v2--out");
                    slotUi.FooterContainer.EnableInClassList("hud-slot-footer-v2--pending", footerStateClass == "hud-slot-footer-v2--pending");
                    slotUi.FooterContainer.EnableInClassList("hud-slot-footer-v2--idle", footerStateClass == "hud-slot-footer-v2--idle");
                }
                if (slotUi.FooterLabel != null)
                {
                    slotUi.FooterLabel.text = footerText;
                    slotUi.FooterLabel.style.color = footerColor;
                }

                slotUi.Root.EnableInClassList("hud-slot-v2--ult-ready", isUltSlot && isUltReady);
                slotUi.Root.EnableInClassList("hud-slot-v2--jammed", isJammedState);
                slotUi.Root.EnableInClassList("hud-slot-v2--cooldown", !isJammedState && isCooldownState);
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
                    ? $"360° RAIL AIM — RELEASE {AirCroftInput.GetSecondaryPrompt()}"
                    : $"360° FREE LOOK [HOLD {AirCroftInput.GetFreeLookPrompt()}] — {AirCroftInput.GetLockPrompt()} LOCK";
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
                _inspectorChipsRow,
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
                _pauseInspectorChipsRow,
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
            VisualElement chipsRow,
            VisualElement statsRow,
            Label descLabel)
        {
            if (def == null)
                return;

            Color slotCol = SlotColor(slot);
            glyph?.SetGlyph(def.AbilityId, slotCol);

            if (slotTag != null)
            {
                slotTag.text = $"{SlotKey(slot)} // {SlotName(slot)}";
                slotTag.style.color = slotCol;
            }

            if (nameLabel != null)
                nameLabel.text = def.DisplayName.ToUpperInvariant();

            if (chipsRow != null)
            {
                chipsRow.Clear();
                _telemetryChipBuffer.Clear();
                def.FillTelemetryChips(_telemetryChipBuffer);
                int count = Mathf.Min(2, _telemetryChipBuffer.Count);
                for (int i = 0; i < count; i++)
                {
                    Label chip = new Label(_telemetryChipBuffer[i]);
                    chip.pickingMode = PickingMode.Ignore;
                    chip.AddToClassList("inspector-chip");
                    if (i == 0)
                        chip.AddToClassList("inspector-chip--primary");
                    else
                        chip.style.borderLeftColor = slotCol;
                    chipsRow.Add(chip);
                }
            }

            if (statsRow != null)
            {
                statsRow.Clear();

                if (slot == AbilitySlotType.Tactical)
                {
                    const float maxCdRef = 15f;
                    const float maxDurRef = 8f;

                    float cdSec = def.TelemetryCooldownSeconds;
                    float cdFrac = cdSec > 0.05f ? Mathf.Clamp(cdSec / maxCdRef, 0.08f, 1f) : 0f;

                    float durSec = def.TelemetryDurationSeconds;
                    float durFrac = durSec > 0.01f ? Mathf.Clamp(durSec / maxDurRef, 0.08f, 1f) : 0f;

                    AddComparisonBar(statsRow, "COOLDOWN", cdFrac, def.TelemetryCooldownLabel, slotCol, false);
                    AddComparisonBar(statsRow, "DURATION", durFrac, def.TelemetryDurationLabel, slotCol, true);
                }
                else
                {
                    const float maxDamageRef = 125f;
                    const float maxRangeRef = 2400f;

                    float dmgScore = def.TelemetryDamageScore;
                    float dmgFrac = dmgScore > 0.1f ? Mathf.Clamp(dmgScore / maxDamageRef, 0.08f, 1f) : 0f;

                    float rngMeters = def.TelemetryRangeMeters;
                    float rngFrac = rngMeters > 1f ? Mathf.Clamp(rngMeters / maxRangeRef, 0.08f, 1f) : 0f;

                    AddComparisonBar(statsRow, "DAMAGE", dmgFrac, def.TelemetryDamageLabel, slotCol, false);
                    AddComparisonBar(statsRow, "RANGE", rngFrac, def.TelemetryRangeLabel, slotCol, true);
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

        private string FormatUniqueChipsSummary(AbilityDefinitionSO def)
        {
            if (def == null)
                return string.Empty;

            _telemetryChipBuffer.Clear();
            def.FillTelemetryChips(_telemetryChipBuffer);
            if (_telemetryChipBuffer.Count == 0)
                return string.Empty;
            if (_telemetryChipBuffer.Count == 1)
                return _telemetryChipBuffer[0];
            return $"{_telemetryChipBuffer[0]}  \u2022  {_telemetryChipBuffer[1]}";
        }

        private void AddComparisonBar(VisualElement parent, string label, float frac, string valText, Color accent, bool isLast)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("stat-bar-row");
            if (isLast) row.AddToClassList("stat-bar-row--last");

            Label lbl = new Label(label);
            lbl.AddToClassList("stat-bar-label");

            SlantedBarElement bar = new SlantedBarElement
            {
                SegmentCount = 12,
                FillFraction = frac <= 0.001f ? 0f : Mathf.Clamp(frac, 0.08f, 1f),
                ActiveColor = accent,
                InactiveColor = BarTrackDark,
                SkewPixels = 3f,
                GapPixels = 2.5f
            };
            bar.AddToClassList("stat-bar-track");

            Label val = new Label(valText);
            val.AddToClassList("stat-bar-val");

            row.Add(lbl);
            row.Add(bar);
            row.Add(val);
            parent.Add(row);
        }

        private void PopulateDeckStrip(VisualElement container, string basicId, string secId, string tacId, string ultId)
        {
            if (container == null) return;
            container.Clear();

            AbilitySlotType[] slots = { AbilitySlotType.BasicFire, AbilitySlotType.SecondaryFire, AbilitySlotType.Tactical, AbilitySlotType.Ultimate };
            string[] ids = { basicId, secId, tacId, ultId };
            string[] deckClasses = { "deck-chip-v2--basic", "deck-chip-v2--secondary", "deck-chip-v2--tactical", "deck-chip-v2--ultimate" };

            for (int i = 0; i < slots.Length; i++)
            {
                AbilitySlotType slot = slots[i];
                Color accent = SlotColor(slot);
                string abilityId = ids[i];
                string displayName = ResolveAbilityName(abilityId, ResolveFallbackSlotName(slot));

                VisualElement chip = new VisualElement();
                chip.pickingMode = PickingMode.Ignore;
                chip.AddToClassList("deck-chip-v2");
                chip.AddToClassList(deckClasses[i]);
                if (i == slots.Length - 1) chip.AddToClassList("deck-chip-v2--last");

                VisualElement gWrap = new VisualElement();
                gWrap.pickingMode = PickingMode.Ignore;
                gWrap.AddToClassList("deck-chip-glyph");
                AbilityGlyphElement glyph = new AbilityGlyphElement();
                glyph.SetGlyph(string.IsNullOrEmpty(abilityId) ? "proto_autocannon" : abilityId, accent);
                glyph.style.width = 20;
                glyph.style.height = 20;
                gWrap.Add(glyph);

                VisualElement txt = new VisualElement();
                txt.pickingMode = PickingMode.Ignore;
                txt.AddToClassList("deck-chip-text");

                Label k = new Label(SlotKey(slot));
                k.pickingMode = PickingMode.Ignore;
                k.AddToClassList("deck-chip-key");
                k.style.color = accent;

                Label n = new Label(displayName);
                n.pickingMode = PickingMode.Ignore;
                n.AddToClassList("deck-chip-name");

                txt.Add(k);
                txt.Add(n);
                chip.Add(gWrap);
                chip.Add(txt);
                container.Add(chip);
            }
        }

        private string ResolveNextRespawnAbilityId(int slotIndex)
        {
            if (_cachedLoadout == null) return string.Empty;
            string pending = _cachedLoadout.GetPendingRespawnAbilityId(slotIndex);
            if (!string.IsNullOrEmpty(pending)) return pending;
            AbilityDefinitionSO def = _cachedLoadout.GetSlotDefinition(slotIndex);
            return def != null ? def.AbilityId : string.Empty;
        }

        private string GetPrimaryKeyStat(AbilityDefinitionSO def)
        {
            if (def == null) return string.Empty;
            _telemetryChipBuffer.Clear();
            def.FillTelemetryChips(_telemetryChipBuffer);
            return _telemetryChipBuffer.Count > 0 ? _telemetryChipBuffer[0] : string.Empty;
        }

        private List<AbilityDefinitionSO> GetChoicesForSlot(AbilitySlotType slot)
        {
            switch (slot)
            {
                case AbilitySlotType.BasicFire: return _basicChoices;
                case AbilitySlotType.SecondaryFire: return _secondaryChoices;
                case AbilitySlotType.Tactical: return _tacticalChoices;
                case AbilitySlotType.Ultimate: return _ultimateChoices;
                default: return _secondaryChoices;
            }
        }

        private static Color SlotColor(AbilitySlotType slot)
        {
            switch (slot)
            {
                case AbilitySlotType.BasicFire: return White;
                case AbilitySlotType.SecondaryFire: return Cyan;
                case AbilitySlotType.Tactical: return Yellow;
                case AbilitySlotType.Ultimate: return Crimson;
                default: return Cyan;
            }
        }

        private static string SlotKey(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? AirCroftInput.GetBasicPrompt()
            : slot == AbilitySlotType.SecondaryFire ? AirCroftInput.GetSecondaryPrompt()
            : slot == AbilitySlotType.Tactical ? AirCroftInput.GetTacticalPrompt()
            : AirCroftInput.GetUltimatePrompt();

        private static string SlotName(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? "BASIC FIRE"
            : slot == AbilitySlotType.SecondaryFire ? "SECONDARY FIRE"
            : slot == AbilitySlotType.Tactical ? "TACTICAL THRUST" : "ULTIMATE SYSTEM";

        private static string SlotShortTitle(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? "BASIC"
            : slot == AbilitySlotType.SecondaryFire ? "SECONDARY"
            : slot == AbilitySlotType.Tactical ? "TACTICAL" : "ULTIMATE";

        private static string ResolveFallbackSlotName(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? "Autocannon"
            : slot == AbilitySlotType.SecondaryFire ? "Secondary"
            : slot == AbilitySlotType.Tactical ? "Tactical" : "Ultimate";

        private static string TrimSentence(string s, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length <= maxLen) return s ?? string.Empty;
            int cut = s.LastIndexOf(' ', maxLen);
            if (cut < 24) cut = maxLen;
            return s.Substring(0, cut).TrimEnd(',', '.', ' ') + ".";
        }

        private void UpdateKiroshiParallaxAndFx(NetworkAircraft local, float hpCur, float hpFrac, bool isDead, bool radarHacked)
        {
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0.001f, 0.05f);

            // Hull damage impact detection -> brief crimson retinal flash + chromatic glitch bars + gamepad haptics + camera feel
            if (_lastHullValue >= 0f && hpCur < _lastHullValue - 0.1f && !isDead)
            {
                float dmg = _lastHullValue - hpCur;
                _damageFlash01 = 1f;
                AirCroftGamepadHaptics.PulseHullHit(dmg);
                AirCroftCameraFeel.TriggerHullHit(dmg);
            }
            if (isDead && !_wasDeadForHaptics)
            {
                AirCroftGamepadHaptics.PulseDeathExplosion();
                AirCroftCameraFeel.TriggerDeathBlast();
            }
            _wasDeadForHaptics = isDead;

            bool isEmpNow = local != null && local.IsEmpShocked && !isDead;
            if (isEmpNow && !_wasEmpForHaptics)
            {
                AirCroftGamepadHaptics.PulseEmpShock();
                AirCroftCameraFeel.TriggerEmpShock();
            }
            _wasEmpForHaptics = isEmpNow;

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

                if (AirCroftInput.IsGamepadActive)
                {
                    Vector2 st = AirCroftInput.GetSteerStick();
                    targetParallax.x -= Mathf.Clamp(st.x * 4.5f, -4.5f, 4.5f);
                    targetParallax.y += Mathf.Clamp(st.y * 3.5f, -3.5f, 3.5f);
                }
                else
                {
                    Mouse mouse = Mouse.current;
                    if (mouse != null && Screen.width > 10 && Screen.height > 10)
                    {
                        Vector2 m = mouse.position.ReadValue();
                        float nx = (m.x / Screen.width) * 2f - 1f;
                        float ny = (m.y / Screen.height) * 2f - 1f;
                        targetParallax.x -= Mathf.Clamp(nx * 4.5f, -4.5f, 4.5f);
                        targetParallax.y += Mathf.Clamp(ny * 3.5f, -3.5f, 3.5f);
                    }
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
