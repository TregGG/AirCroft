using System;
using System.Collections.Generic;
using AirCroft.Abilities;
using AirCroft.Aircraft;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace AirCroft.UI
{
    /// <summary>
    /// Standalone interactive preview controller for Assets/Scenes/UISandbox_v2.unity.
    /// Drives AirCroftRoot_v2.uxml with real AbilityRegistrySO + AircraftCatalogSO assets
    /// and Blender-rendered jet previews without requiring FishNet networking.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class UISandboxPreviewController : MonoBehaviour
    {
        public enum SandboxScreen
        {
            MainMenu = 0,
            Connect = 1,
            Hangar = 2,
            Hud = 3,
            KillRespawn = 4,
            Leaderboard = 5,
            Pause = 6
        }

        [Header("Real Game Data")]
        [SerializeField] private AbilityRegistrySO _abilityRegistry;
        [SerializeField] private Texture2D _jetCyberJetTex;
        [SerializeField] private Texture2D _jetCyberJetMk2Tex;
        [SerializeField] private Texture2D _jetStealthWingTex;

        [Header("Initial Screen")]
        [SerializeField] private SandboxScreen _initialScreen = SandboxScreen.Hangar;

        // Unified Slot Colors (1:1 with DESIGN.md)
        private static readonly Color ColBasic     = new Color(0.949f, 0.980f, 1.000f, 1f); // #F2FAFF
        private static readonly Color ColSecondary = new Color(0.369f, 0.965f, 1.000f, 1f); // #5EF6FF
        private static readonly Color ColTactical  = new Color(0.988f, 0.933f, 0.035f, 1f); // #FCEE09
        private static readonly Color ColUltimate  = new Color(1.000f, 0.231f, 0.361f, 1f); // #FF3B5C
        private static readonly Color ColReady     = new Color(0.180f, 0.898f, 0.616f, 1f); // #2EE59D
        private static readonly Color ColMuted     = new Color(0.604f, 0.690f, 0.745f, 1f); // #9AB0BE
        private static readonly Color ColBarTrack  = new Color(0.165f, 0.078f, 0.118f, 0.92f);

        private UIDocument _doc;
        private VisualElement _root;

        // Screens
        private VisualElement _mainMenuScreen;
        private VisualElement _lobbyScreen;
        private VisualElement _hudLayer;
        private VisualElement _killPopup;
        private VisualElement _respawnModal;
        private VisualElement _leaderboardOverlay;
        private VisualElement _pauseBackdrop;
        private VisualElement _sandboxBar;

        // Main menu / Connect state
        private VisualElement _mmPrimary;
        private VisualElement _mmConnectPanel;
        private Label _mmConnectTitle;
        private Button _mmSimStateBtn;
        private Button _mmConfirmBtn;
        private TextField _ipField;
        private TextField _portField;
        private Label _portErrorLabel;
        private VisualElement _connectErrorBanner;
        private VisualElement _connectProgress;
        private int _connectSimState; // 0=Idle, 1=Connecting, 2=Error, 3=PortInUse
        private bool _connectHostMode = true;

        // Hangar state
        private VisualElement _hangarRosterList;
        private Label _hangarPlayerCount;
        private Label _lobbyStatusPill;
        private Button _hangarSimRoleBtn;
        private Button _hangarPrimaryCta;
        private VisualElement _hangarJetRow;
        private VisualElement _lobbyMatrix;
        private VisualElement _hangarDeckStrip;
        private AbilityGlyphElement _inspGlyph;
        private Label _inspName;
        private Label _inspSlotTag;
        private Label _inspDesc;
        private VisualElement _inspBarsCol;

        private string _selectedJetId = AircraftCatalogSO.JetIdStealthWing;
        private string _selectedArena = "NEON NIGHT";
        private int _hangarRoleMode; // 0=Host Pre-Match, 1=Host Match Live, 2=Client Waiting

        // Loadout choices & equipped
        private readonly List<AbilityDefinitionSO> _basicChoices = new();
        private readonly List<AbilityDefinitionSO> _secondaryChoices = new();
        private readonly List<AbilityDefinitionSO> _tacticalChoices = new();
        private readonly List<AbilityDefinitionSO> _ultimateChoices = new();
        private readonly List<string> _chipBuf = new();

        private string _eqBasicId;
        private string _eqSecondaryId;
        private string _eqTacticalId;
        private string _eqUltimateId;

        private readonly Dictionary<AbilitySlotType, List<(AbilityDefinitionSO def, VisualElement card, Label tag)>> _hangarCardMap = new();
        private readonly Dictionary<string, (VisualElement card, Label pill)> _jetCardMap = new();

        // HUD / Respawn / Board
        private VisualElement _hudSlotsRow;
        private VisualElement _respawnDeckStrip;
        private VisualElement _leaderboardRows;
        private Label _hudLockLine;
        private Button _sbLockCycleBtn;
        private bool _hudUltReady = true;
        // 0 = In Range (420m), 1 = Out of Range (1150m), 2 = Align Nose (420m off-bore), 3 = No Lock, 4 = Queued Swap
        private int _hudLockSimMode = 0;

        // Pause menu state
        private Button _pauseTabLoadout;
        private Button _pauseTabAudio;
        private VisualElement _pausePaneLoadout;
        private VisualElement _pausePaneAudio;
        private VisualElement _pauseSlotSelectorRow;
        private Label _pauseOptionsTitle;
        private VisualElement _pauseOptionsGrid;
        private VisualElement _pauseQueuedDeckCol;
        private AbilityGlyphElement _pauseInspGlyph;
        private Label _pauseInspName;
        private Label _pauseInspSlotTag;
        private Label _pauseInspDesc;
        private VisualElement _pauseInspBars;
        private AbilitySlotType _pauseActiveSlot = AbilitySlotType.SecondaryFire;
        private bool _audioMuted;

        // Sandbox switcher buttons
        private readonly Dictionary<SandboxScreen, Button> _sbButtons = new();
        private SandboxScreen _currentScreen;
        private bool _sandboxBarHidden;

        public SandboxScreen CurrentScreen => _currentScreen;

        private void OnEnable()
        {
            _doc = GetComponent<UIDocument>();
            if (_doc == null || _doc.rootVisualElement == null)
                return;

            _root = _doc.rootVisualElement;
            LoadAbilityChoices();
            BindAll();
            BuildHangarJets();
            BuildHangarLoadoutMatrix();
            BuildHangarRoster();
            RefreshArenaUI();
            RefreshHangarRoleUI();
            RefreshDeckStrips();
            BuildHudDock();
            BuildLeaderboardRows();
            BuildPauseLoadoutUI();
            BindPauseAudioSliders();
            SetScreen(_initialScreen);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.digit1Key.wasPressedThisFrame) SetScreen(SandboxScreen.MainMenu);
            else if (kb.digit2Key.wasPressedThisFrame) SetScreen(SandboxScreen.Connect);
            else if (kb.digit3Key.wasPressedThisFrame) SetScreen(SandboxScreen.Hangar);
            else if (kb.digit4Key.wasPressedThisFrame) SetScreen(SandboxScreen.Hud);
            else if (kb.digit5Key.wasPressedThisFrame) SetScreen(SandboxScreen.KillRespawn);
            else if (kb.digit6Key.wasPressedThisFrame) SetScreen(SandboxScreen.Leaderboard);
            else if (kb.digit7Key.wasPressedThisFrame) SetScreen(SandboxScreen.Pause);
            else if (kb.rKey.wasPressedThisFrame) SetHudLockSimMode(_hudLockSimMode + 1);
            else if (kb.hKey.wasPressedThisFrame) ToggleSandboxBar();
        }

        public void SetScreen(SandboxScreen screen)
        {
            _currentScreen = screen;

            _mainMenuScreen?.AddToClassList("hidden");
            _lobbyScreen?.AddToClassList("hidden");
            _hudLayer?.AddToClassList("hidden");
            _killPopup?.AddToClassList("hidden");
            _respawnModal?.AddToClassList("hidden");
            _leaderboardOverlay?.AddToClassList("hidden");
            _pauseBackdrop?.AddToClassList("hidden");

            switch (screen)
            {
                case SandboxScreen.MainMenu:
                    _mainMenuScreen?.RemoveFromClassList("hidden");
                    _mmPrimary?.RemoveFromClassList("hidden");
                    _mmConnectPanel?.AddToClassList("hidden");
                    break;

                case SandboxScreen.Connect:
                    _mainMenuScreen?.RemoveFromClassList("hidden");
                    _mmPrimary?.AddToClassList("hidden");
                    _mmConnectPanel?.RemoveFromClassList("hidden");
                    ApplyConnectSimState();
                    break;

                case SandboxScreen.Hangar:
                    _lobbyScreen?.RemoveFromClassList("hidden");
                    break;

                case SandboxScreen.Hud:
                    _hudLayer?.RemoveFromClassList("hidden");
                    BuildHudDock();
                    break;

                case SandboxScreen.KillRespawn:
                    _hudLayer?.RemoveFromClassList("hidden");
                    _killPopup?.RemoveFromClassList("hidden");
                    _respawnModal?.RemoveFromClassList("hidden");
                    RefreshDeckStrips();
                    break;

                case SandboxScreen.Leaderboard:
                    _hudLayer?.RemoveFromClassList("hidden");
                    _leaderboardOverlay?.RemoveFromClassList("hidden");
                    break;

                case SandboxScreen.Pause:
                    _hudLayer?.RemoveFromClassList("hidden");
                    _pauseBackdrop?.RemoveFromClassList("hidden");
                    BuildPauseLoadoutUI();
                    break;
            }

            foreach (var kv in _sbButtons)
            {
                kv.Value.EnableInClassList("sandbox-chip--active", kv.Key == screen);
            }
        }

        public void SetPauseTab(bool showAudio)
        {
            _pauseTabLoadout?.EnableInClassList("pause-tab-btn--active", !showAudio);
            _pauseTabAudio?.EnableInClassList("pause-tab-btn--active", showAudio);
            _pausePaneLoadout?.EnableInClassList("hidden", showAudio);
            _pausePaneAudio?.EnableInClassList("hidden", !showAudio);
        }

        public void SetConnectSimState(int state)
        {
            _connectSimState = ((state % 4) + 4) % 4;
            ApplyConnectSimState();
        }

        public void SetHangarRoleMode(int mode)
        {
            _hangarRoleMode = ((mode % 3) + 3) % 3;
            RefreshHangarRoleUI();
        }

        public void SetHudLockSimMode(int mode)
        {
            _hudLockSimMode = ((mode % 5) + 5) % 5;
            RefreshHudLockSimUI();
            BuildHudDock();
        }

        public void SetSandboxBarVisible(bool visible)
        {
            _sandboxBarHidden = !visible;
            _sandboxBar?.EnableInClassList("hidden", _sandboxBarHidden);
        }

        private void ToggleSandboxBar() => SetSandboxBarVisible(_sandboxBarHidden);

        private void LoadAbilityChoices()
        {
            if (_abilityRegistry == null)
                return;

            _abilityRegistry.FillAbilitiesForSlot(AbilitySlotType.BasicFire, _basicChoices);
            _abilityRegistry.FillAbilitiesForSlot(AbilitySlotType.SecondaryFire, _secondaryChoices);
            _abilityRegistry.FillAbilitiesForSlot(AbilitySlotType.Tactical, _tacticalChoices);
            _abilityRegistry.FillAbilitiesForSlot(AbilitySlotType.Ultimate, _ultimateChoices);

            _eqBasicId     = _basicChoices.Count > 0 ? _basicChoices[0].AbilityId : "proto_autocannon";
            _eqSecondaryId = _secondaryChoices.Count > 1 ? _secondaryChoices[1].AbilityId : (_secondaryChoices.Count > 0 ? _secondaryChoices[0].AbilityId : "");
            _eqTacticalId  = _tacticalChoices.Count > 2 ? _tacticalChoices[2].AbilityId : (_tacticalChoices.Count > 0 ? _tacticalChoices[0].AbilityId : "");
            _eqUltimateId  = _ultimateChoices.Count > 1 ? _ultimateChoices[1].AbilityId : (_ultimateChoices.Count > 0 ? _ultimateChoices[0].AbilityId : "");
        }

        private void BindAll()
        {
            _mainMenuScreen     = _root.Q("main-menu-screen");
            _lobbyScreen        = _root.Q("lobby-screen");
            _hudLayer           = _root.Q("hud-layer");
            _killPopup          = _root.Q("kill-popup");
            _respawnModal       = _root.Q("respawn-modal");
            _leaderboardOverlay = _root.Q("leaderboard-overlay");
            _pauseBackdrop      = _root.Q("pause-backdrop");
            _sandboxBar         = _root.Q("sandbox-bar");

            // Main Menu & Connect
            _mmPrimary          = _root.Q("main-menu-primary");
            _mmConnectPanel     = _root.Q("main-menu-connect-panel");
            _mmConnectTitle     = _root.Q<Label>("mm-connect-title");
            _mmSimStateBtn      = _root.Q<Button>("mm-sim-state-btn");
            _mmConfirmBtn       = _root.Q<Button>("mm-confirm-connect-btn");
            _ipField            = _root.Q<TextField>("lobby-ip-input");
            _portField          = _root.Q<TextField>("lobby-port-input");
            _portErrorLabel     = _root.Q<Label>("mm-port-error");
            _connectErrorBanner = _root.Q("mm-connect-error");
            _connectProgress    = _root.Q("mm-connect-progress");

            _root.Q<Button>("mm-host-btn").clicked += () => { _connectHostMode = true; SetScreen(SandboxScreen.Connect); };
            _root.Q<Button>("mm-join-btn").clicked += () => { _connectHostMode = false; SetScreen(SandboxScreen.Connect); };
            _root.Q<Button>("mm-back-btn").clicked += () => SetScreen(SandboxScreen.MainMenu);
            _mmConfirmBtn.clicked += () => SetScreen(SandboxScreen.Hangar);
            _mmSimStateBtn.clicked += () => SetConnectSimState(_connectSimState + 1);

            // Hangar
            _hangarRosterList   = _root.Q("hangar-roster-list");
            _hangarPlayerCount  = _root.Q<Label>("hangar-player-count");
            _lobbyStatusPill    = _root.Q<Label>("lobby-status-pill");
            _hangarSimRoleBtn   = _root.Q<Button>("hangar-sim-role-btn");
            _hangarPrimaryCta   = _root.Q<Button>("hangar-primary-cta");
            _hangarJetRow       = _root.Q("hangar-jet-row");
            _lobbyMatrix        = _root.Q("lobby-loadout-matrix");
            _hangarDeckStrip    = _root.Q("hangar-deck-strip");
            _inspGlyph          = _root.Q<AbilityGlyphElement>("inspector-glyph");
            _inspName           = _root.Q<Label>("inspector-name");
            _inspSlotTag        = _root.Q<Label>("inspector-slot-tag");
            _inspDesc           = _root.Q<Label>("inspector-desc");
            _inspBarsCol        = _root.Q("inspector-bars-col");

            _hangarSimRoleBtn.clicked += () => SetHangarRoleMode(_hangarRoleMode + 1);
            _hangarPrimaryCta.clicked += () =>
            {
                if (_hangarRoleMode == 0) SetHangarRoleMode(1);
                else if (_hangarRoleMode == 1) SetScreen(SandboxScreen.Hud);
            };
            _root.Q<Button>("hangar-disconnect-btn").clicked += () => SetScreen(SandboxScreen.MainMenu);

            BindArenaChip("lobby-arena-night",  "NEON NIGHT");
            BindArenaChip("lobby-arena-day",    "COASTAL NOON");
            BindArenaChip("lobby-arena-sunset", "GOLDEN HOUR");

            // HUD / Respawn / Leaderboard
            _hudSlotsRow       = _root.Q("hud-slots-row");
            _respawnDeckStrip  = _root.Q("respawn-deck-strip");
            _leaderboardRows   = _root.Q("leaderboard-rows");
            _hudLockLine       = _root.Q<Label>("hud-lock-line");
            _sbLockCycleBtn    = _root.Q<Button>("sb-lock-cycle");
            if (_sbLockCycleBtn != null)
                _sbLockCycleBtn.clicked += () => SetHudLockSimMode(_hudLockSimMode + 1);
            RefreshHudLockSimUI();

            // Pause
            _pauseTabLoadout      = _root.Q<Button>("pause-tab-loadout");
            _pauseTabAudio        = _root.Q<Button>("pause-tab-audio");
            _pausePaneLoadout     = _root.Q("pause-pane-loadout");
            _pausePaneAudio       = _root.Q("pause-pane-audio");
            _pauseSlotSelectorRow = _root.Q("pause-slot-selector-row");
            _pauseOptionsTitle    = _root.Q<Label>("pause-slot-options-title");
            _pauseOptionsGrid     = _root.Q("pause-options-grid");
            _pauseQueuedDeckCol   = _root.Q("pause-queued-deck-col");
            _pauseInspGlyph       = _root.Q<AbilityGlyphElement>("pause-inspector-glyph");
            _pauseInspName        = _root.Q<Label>("pause-inspector-name");
            _pauseInspSlotTag     = _root.Q<Label>("pause-inspector-slot-tag");
            _pauseInspDesc        = _root.Q<Label>("pause-inspector-desc");
            _pauseInspBars        = _root.Q("pause-inspector-bars");

            _pauseTabLoadout.clicked += () => SetPauseTab(false);
            _pauseTabAudio.clicked   += () => SetPauseTab(true);
            _root.Q<Button>("pause-resume-btn").clicked += () => SetScreen(SandboxScreen.Hud);
            _root.Q<Button>("pause-hangar-btn").clicked += () => SetScreen(SandboxScreen.Hangar);
            _root.Q<Button>("pause-disconnect-btn").clicked += () => SetScreen(SandboxScreen.MainMenu);

            // Sandbox Switcher
            BindSandboxChip("sb-menu",    SandboxScreen.MainMenu);
            BindSandboxChip("sb-connect", SandboxScreen.Connect);
            BindSandboxChip("sb-hangar",  SandboxScreen.Hangar);
            BindSandboxChip("sb-hud",     SandboxScreen.Hud);
            BindSandboxChip("sb-kill",    SandboxScreen.KillRespawn);
            BindSandboxChip("sb-board",   SandboxScreen.Leaderboard);
            BindSandboxChip("sb-pause",   SandboxScreen.Pause);
            _root.Q<Button>("sb-hide").clicked += ToggleSandboxBar;
        }

        private void BindSandboxChip(string name, SandboxScreen screen)
        {
            Button btn = _root.Q<Button>(name);
            if (btn == null) return;
            _sbButtons[screen] = btn;
            btn.clicked += () => SetScreen(screen);
        }

        private void ApplyConnectSimState()
        {
            if (_mmConnectTitle != null)
                _mmConnectTitle.text = _connectHostMode ? "HOST NEW SERVER" : "JOIN SERVER BY IP";

            _ipField?.EnableInClassList("hidden", _connectHostMode && _connectSimState != 2);
            _portField?.RemoveFromClassList("field-v2--error");
            _portErrorLabel?.AddToClassList("hidden");
            _connectErrorBanner?.AddToClassList("hidden");
            _connectProgress?.AddToClassList("hidden");
            _mmConfirmBtn?.RemoveFromClassList("btn-v2--pending");
            _mmConfirmBtn?.AddToClassList("btn-v2--primary");

            switch (_connectSimState)
            {
                case 0:
                    _mmSimStateBtn.text = "STATE: IDLE";
                    _mmConfirmBtn.text = _connectHostMode ? "LAUNCH SERVER" : "CONNECT TO SERVER";
                    break;
                case 1:
                    _mmSimStateBtn.text = "STATE: CONNECTING";
                    _mmConfirmBtn.text = "CONNECTING… 62%";
                    _mmConfirmBtn.RemoveFromClassList("btn-v2--primary");
                    _mmConfirmBtn.AddToClassList("btn-v2--pending");
                    _connectProgress?.RemoveFromClassList("hidden");
                    break;
                case 2:
                    _mmSimStateBtn.text = "STATE: FAILED";
                    _mmConfirmBtn.text = "RETRY CONNECTION";
                    _connectErrorBanner?.RemoveFromClassList("hidden");
                    break;
                case 3:
                    _mmSimStateBtn.text = "STATE: PORT BUSY";
                    _mmConfirmBtn.text = "RETRY LAUNCH";
                    _portField?.AddToClassList("field-v2--error");
                    _portErrorLabel?.RemoveFromClassList("hidden");
                    break;
            }
        }

        private void BindArenaChip(string id, string arenaName)
        {
            VisualElement el = _root.Q(id);
            if (el == null) return;
            el.RegisterCallback<ClickEvent>(_ =>
            {
                _selectedArena = arenaName;
                RefreshArenaUI();
            });
        }

        private void RefreshArenaUI()
        {
            SetArenaChipState("lobby-arena-night",  "arena-tag-night",  _selectedArena == "NEON NIGHT");
            SetArenaChipState("lobby-arena-day",    "arena-tag-day",    _selectedArena == "COASTAL NOON");
            SetArenaChipState("lobby-arena-sunset", "arena-tag-sunset", _selectedArena == "GOLDEN HOUR");
            RefreshHangarRoleUI();
        }

        private void SetArenaChipState(string chipId, string tagId, bool selected)
        {
            VisualElement chip = _root.Q(chipId);
            Label tag = _root.Q<Label>(tagId);
            chip?.EnableInClassList("arena-chip-v2--selected", selected);
            if (tag != null)
            {
                tag.text = selected ? "ACTIVE" : "";
                tag.style.color = selected ? ColTactical : ColMuted;
            }
        }

        private void RefreshHangarRoleUI()
        {
            if (_hangarPrimaryCta == null || _lobbyStatusPill == null) return;

            _hangarPrimaryCta.RemoveFromClassList("btn-v2--primary");
            _hangarPrimaryCta.RemoveFromClassList("btn-v2--disabled");
            _lobbyStatusPill.RemoveFromClassList("lobby-status-pill--live");

            if (_hangarRoleMode == 0)
            {
                _hangarSimRoleBtn.text = "MODE: HOST (PRE-MATCH)";
                _lobbyStatusPill.text = $"{_selectedArena}  •  PORT 7770  •  PRE-MATCH";
                _hangarPrimaryCta.text = "START MATCH & DEPLOY";
                _hangarPrimaryCta.AddToClassList("btn-v2--primary");
            }
            else if (_hangarRoleMode == 1)
            {
                _hangarSimRoleBtn.text = "MODE: MATCH LIVE";
                _lobbyStatusPill.text = $"{_selectedArena}  •  PORT 7770  •  MATCH LIVE";
                _lobbyStatusPill.AddToClassList("lobby-status-pill--live");
                _hangarPrimaryCta.text = "DEPLOY TO VICTORIA BAY";
                _hangarPrimaryCta.AddToClassList("btn-v2--primary");
            }
            else
            {
                _hangarSimRoleBtn.text = "MODE: CLIENT (WAITING)";
                _lobbyStatusPill.text = $"{_selectedArena}  •  PORT 7770  •  WAITING";
                _hangarPrimaryCta.text = "WAITING FOR HOST TO START…";
                _hangarPrimaryCta.AddToClassList("btn-v2--disabled");
            }
        }

        private void BuildHangarRoster()
        {
            if (_hangarRosterList == null) return;
            _hangarRosterList.Clear();

            AddRosterPilot("VIPER-01 (YOU)", "STEALTH WING", isHost: true, isLocal: true, status: "IN HANGAR", live: false);
            AddRosterPilot("NEON-X", "CYBERJET MK-II", isHost: false, isLocal: false, status: "READY", live: true);
            AddOpenSlot("SLOT 03 — OPEN UPLINK");
            AddOpenSlot("SLOT 04 — OPEN UPLINK");

            if (_hangarPlayerCount != null)
                _hangarPlayerCount.text = "2 / 4 ONLINE";
        }

        private void AddRosterPilot(string name, string jet, bool isHost, bool isLocal, string status, bool live)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("roster-row");
            if (isLocal) row.AddToClassList("roster-row--local");

            VisualElement left = new VisualElement();
            left.AddToClassList("roster-pilot-col");

            VisualElement nameRow = new VisualElement();
            nameRow.AddToClassList("roster-name-row");
            Label n = new Label(name);
            n.AddToClassList("type-body");
            nameRow.Add(n);
            if (isHost)
            {
                Label h = new Label("HOST");
                h.AddToClassList("roster-badge-host");
                nameRow.Add(h);
            }

            Label j = new Label(jet);
            j.AddToClassList("type-micro");
            left.Add(nameRow);
            left.Add(j);

            Label st = new Label(status);
            st.AddToClassList("roster-status-chip");
            st.AddToClassList(live ? "roster-status-chip--ready" : "roster-status-chip--hangar");

            row.Add(left);
            row.Add(st);
            _hangarRosterList.Add(row);
        }

        private void AddOpenSlot(string label)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("roster-row");
            row.AddToClassList("roster-row--open");
            Label l = new Label(label);
            l.AddToClassList("type-micro");
            l.style.color = new Color(0.49f, 0.56f, 0.61f, 0.72f);
            row.Add(l);
            _hangarRosterList.Add(row);
        }

        private void BuildHangarJets()
        {
            if (_hangarJetRow == null) return;
            _hangarJetRow.Clear();
            _jetCardMap.Clear();

            AircraftCatalogSO cat = AircraftCatalogSO.LoadDefault();
            var entries = new List<(string id, string name, string desig, string desc, Color accent, Texture2D tex)>();

            if (cat != null && cat.Jets != null && cat.Jets.Length > 0)
            {
                for (int i = 0; i < cat.Jets.Length; i++)
                {
                    var j = cat.Jets[i];
                    entries.Add((j.JetId, j.DisplayName, j.Designation, j.Description, j.AccentColor, ResolveJetTex(j.JetId)));
                }
            }
            else
            {
                entries.Add((AircraftCatalogSO.JetIdCyberJet,    "CYBERJET MK.I",  "ARASAKA // CRIMSON-GOLD", "Delta-wing interceptor with twin amber thrusters.", ColUltimate, _jetCyberJetTex));
                entries.Add((AircraftCatalogSO.JetIdCyberJetMk2, "CYBERJET MK-II", "MILITECH // CERAMIC-TEAL", "Pearl-ceramic air superiority frame with cyan optics.", ColSecondary, _jetCyberJetMk2Tex));
                entries.Add((AircraftCatalogSO.JetIdStealthWing, "STEALTH WING",   "NETWATCH // OBSIDIAN-BLUE", "Faceted flying-wing stealth silhouette in matte carbon.", new Color(0.38f, 0.74f, 1f, 1f), _jetStealthWingTex));
            }

            for (int i = 0; i < entries.Count; i++)
            {
                var item = entries[i];
                VisualElement card = new VisualElement();
                card.pickingMode = PickingMode.Position;
                card.AddToClassList("jet-card-v2");
                if (i == entries.Count - 1) card.AddToClassList("jet-card-v2--last");
                card.style.borderLeftColor = item.accent;

                VisualElement info = new VisualElement();
                info.pickingMode = PickingMode.Ignore;
                info.AddToClassList("jet-card-info");

                VisualElement top = new VisualElement();
                top.pickingMode = PickingMode.Ignore;
                top.AddToClassList("jet-card-top");

                Label nameLbl = new Label(item.name);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("type-h3");

                Label activePill = new Label("ACTIVE");
                activePill.pickingMode = PickingMode.Ignore;
                activePill.AddToClassList("jet-active-pill");
                activePill.AddToClassList("hidden");

                top.Add(nameLbl);
                top.Add(activePill);

                Label desigLbl = new Label(item.desig);
                desigLbl.pickingMode = PickingMode.Ignore;
                desigLbl.AddToClassList("type-micro-bold");
                desigLbl.style.color = item.accent;

                Label descLbl = new Label(TrimSentence(item.desc, 68));
                descLbl.pickingMode = PickingMode.Ignore;
                descLbl.AddToClassList("jet-card-desc");

                info.Add(top);
                info.Add(desigLbl);
                info.Add(descLbl);

                VisualElement stage = new VisualElement();
                stage.pickingMode = PickingMode.Ignore;
                stage.AddToClassList("jet-preview-stage");

                VisualElement img = new VisualElement();
                img.pickingMode = PickingMode.Ignore;
                img.AddToClassList("jet-preview-img");
                if (item.tex != null)
                    img.style.backgroundImage = new StyleBackground(item.tex);
                stage.Add(img);

                card.Add(info);
                card.Add(stage);

                string capturedId = item.id;
                card.RegisterCallback<ClickEvent>(_ =>
                {
                    _selectedJetId = capturedId;
                    RefreshJetSelection();
                });

                _hangarJetRow.Add(card);
                _jetCardMap[item.id] = (card, activePill);
            }

            RefreshJetSelection();
        }

        private Texture2D ResolveJetTex(string jetId)
        {
            if (string.Equals(jetId, AircraftCatalogSO.JetIdCyberJetMk2, StringComparison.OrdinalIgnoreCase)) return _jetCyberJetMk2Tex;
            if (string.Equals(jetId, AircraftCatalogSO.JetIdStealthWing, StringComparison.OrdinalIgnoreCase)) return _jetStealthWingTex;
            return _jetCyberJetTex;
        }

        private void RefreshJetSelection()
        {
            foreach (var kv in _jetCardMap)
            {
                bool sel = string.Equals(kv.Key, _selectedJetId, StringComparison.OrdinalIgnoreCase);
                kv.Value.card.EnableInClassList("jet-card-v2--selected", sel);
                kv.Value.pill.EnableInClassList("hidden", !sel);
            }
        }

        private void BuildHangarLoadoutMatrix()
        {
            if (_lobbyMatrix == null) return;
            _lobbyMatrix.Clear();
            _hangarCardMap.Clear();

            AddHangarSlotRow("RMB", "SECONDARY FIRE",  AbilitySlotType.SecondaryFire, _secondaryChoices, ColSecondary, "slot-key-pill--secondary");
            AddHangarSlotRow("SPC", "TACTICAL THRUST", AbilitySlotType.Tactical,      _tacticalChoices,  ColTactical,  "slot-key-pill--tactical");
            AddHangarSlotRow("E",   "ULTIMATE SYSTEM", AbilitySlotType.Ultimate,      _ultimateChoices,  ColUltimate,  "slot-key-pill--ultimate");

            RefreshHangarCards();
            if (_secondaryChoices.Count > 1)
                PopulateInspector(AbilitySlotType.SecondaryFire, _secondaryChoices[1], _inspGlyph, _inspName, _inspSlotTag, _inspDesc, _inspBarsCol);
            else if (_secondaryChoices.Count > 0)
                PopulateInspector(AbilitySlotType.SecondaryFire, _secondaryChoices[0], _inspGlyph, _inspName, _inspSlotTag, _inspDesc, _inspBarsCol);
        }

        private void AddHangarSlotRow(string keyLabel, string title, AbilitySlotType slot, List<AbilityDefinitionSO> choices, Color accent, string pillClass)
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

            VisualElement row = new VisualElement();
            row.AddToClassList("slot-cards-row-v2");
            group.Add(row);

            var list = new List<(AbilityDefinitionSO, VisualElement, Label)>();
            _hangarCardMap[slot] = list;

            for (int i = 0; i < choices.Count; i++)
            {
                AbilityDefinitionSO def = choices[i];
                VisualElement card = new VisualElement();
                card.pickingMode = PickingMode.Position;
                card.AddToClassList("ability-card-v2");
                if (i == choices.Count - 1) card.AddToClassList("ability-card-v2--last");

                VisualElement top = new VisualElement();
                top.pickingMode = PickingMode.Ignore;
                top.AddToClassList("ability-card-top");

                Label eqTag = new Label("EQUIPPED");
                eqTag.pickingMode = PickingMode.Ignore;
                eqTag.AddToClassList("ability-equipped-tag");
                eqTag.style.backgroundColor = accent;
                eqTag.AddToClassList("hidden");

                Label statLbl = new Label(GetPrimaryKeyStat(def));
                statLbl.pickingMode = PickingMode.Ignore;
                statLbl.AddToClassList("type-micro-bold");
                statLbl.style.color = ColMuted;

                top.Add(eqTag);
                top.Add(statLbl);

                VisualElement body = new VisualElement();
                body.pickingMode = PickingMode.Ignore;
                body.AddToClassList("ability-card-body");

                VisualElement gWrap = new VisualElement();
                gWrap.pickingMode = PickingMode.Ignore;
                gWrap.AddToClassList("ability-glyph-wrap");
                AbilityGlyphElement glyph = new AbilityGlyphElement();
                glyph.SetGlyph(def.AbilityId, accent);
                glyph.style.width = 24;
                glyph.style.height = 24;
                gWrap.Add(glyph);

                Label nameLbl = new Label(def.DisplayName);
                nameLbl.pickingMode = PickingMode.Ignore;
                nameLbl.AddToClassList("type-body");
                nameLbl.style.flexShrink = 1;

                body.Add(gWrap);
                body.Add(nameLbl);

                card.Add(top);
                card.Add(body);

                AbilityDefinitionSO capDef = def;
                card.RegisterCallback<PointerEnterEvent>(_ =>
                    PopulateInspector(slot, capDef, _inspGlyph, _inspName, _inspSlotTag, _inspDesc, _inspBarsCol));
                card.RegisterCallback<ClickEvent>(_ =>
                {
                    SetEquipped(slot, capDef.AbilityId);
                    PopulateInspector(slot, capDef, _inspGlyph, _inspName, _inspSlotTag, _inspDesc, _inspBarsCol);
                });

                row.Add(card);
                list.Add((def, card, eqTag));
            }

            _lobbyMatrix.Add(group);
        }

        private void SetEquipped(AbilitySlotType slot, string abilityId)
        {
            switch (slot)
            {
                case AbilitySlotType.BasicFire:     _eqBasicId = abilityId; break;
                case AbilitySlotType.SecondaryFire: _eqSecondaryId = abilityId; break;
                case AbilitySlotType.Tactical:      _eqTacticalId = abilityId; break;
                case AbilitySlotType.Ultimate:      _eqUltimateId = abilityId; break;
            }
            RefreshHangarCards();
            RefreshDeckStrips();
            BuildHudDock();
            BuildPauseLoadoutUI();
        }

        private string GetEquippedId(AbilitySlotType slot)
        {
            switch (slot)
            {
                case AbilitySlotType.BasicFire:     return _eqBasicId;
                case AbilitySlotType.SecondaryFire: return _eqSecondaryId;
                case AbilitySlotType.Tactical:      return _eqTacticalId;
                case AbilitySlotType.Ultimate:      return _eqUltimateId;
                default: return _eqBasicId;
            }
        }

        private void RefreshHangarCards()
        {
            foreach (var kv in _hangarCardMap)
            {
                AbilitySlotType slot = kv.Key;
                string eq = GetEquippedId(slot);
                string selClass = slot == AbilitySlotType.SecondaryFire ? "ability-card-v2--selected-secondary"
                    : slot == AbilitySlotType.Tactical ? "ability-card-v2--selected-tactical"
                    : "ability-card-v2--selected-ultimate";

                foreach (var item in kv.Value)
                {
                    bool isSel = string.Equals(item.def.AbilityId, eq, StringComparison.OrdinalIgnoreCase);
                    item.card.EnableInClassList(selClass, isSel);
                    item.tag.EnableInClassList("hidden", !isSel);
                }
            }
        }

        private void PopulateInspector(
            AbilitySlotType slot,
            AbilityDefinitionSO def,
            AbilityGlyphElement glyph,
            Label nameLbl,
            Label slotLbl,
            Label descLbl,
            VisualElement barsCol)
        {
            if (def == null) return;
            Color accent = SlotColor(slot);
            glyph?.SetGlyph(def.AbilityId, accent);

            if (nameLbl != null) nameLbl.text = def.DisplayName.ToUpperInvariant();
            if (slotLbl != null)
            {
                slotLbl.text = $"{SlotKey(slot)} // {SlotName(slot)}";
                slotLbl.style.color = accent;
            }
            if (descLbl != null)
                descLbl.text = !string.IsNullOrWhiteSpace(def.Description)
                    ? def.Description
                    : "Modular Cyberdeck system synchronized across 60Hz server tick.";

            if (barsCol != null)
            {
                barsCol.Clear();
                AbilityRuntimeParams p = def.BaseParams;
                List<AbilityDefinitionSO> peers = GetChoicesForSlot(slot);

                float maxDmg = 1f, maxRng = 1f, maxCd = 1f;
                for (int i = 0; i < peers.Count; i++)
                {
                    maxDmg = Mathf.Max(maxDmg, peers[i].BaseParams.Damage);
                    maxRng = Mathf.Max(maxRng, peers[i].BaseParams.Range);
                    float cd = peers[i].ResourceMode == AbilityResourceMode.Charges
                        ? peers[i].BaseParams.ChargeRegenSeconds
                        : Mathf.Max(peers[i].BaseParams.CooldownSeconds, peers[i].BaseParams.DurationSeconds);
                    maxCd = Mathf.Max(maxCd, cd);
                }

                float dmgFrac = p.Damage > 0.1f ? Mathf.Clamp01(p.Damage / maxDmg) : (p.DurationSeconds > 0.1f ? Mathf.Clamp01(p.DurationSeconds / 10f) : 0.45f);
                string dmgLabel = p.Damage > 0.1f ? "POWER" : "EFFECT";
                string dmgVal   = p.Damage > 0.1f ? $"{Mathf.RoundToInt(p.Damage)} DMG" : (p.DurationSeconds > 0.1f ? $"{p.DurationSeconds:0.#}S DUR" : "UTILITY");

                float rngFrac = p.Range > 1f ? Mathf.Clamp01(p.Range / Mathf.Max(maxRng, 500f)) : 0.35f;
                string rngVal = p.Range > 1f ? $"{Mathf.RoundToInt(p.Range)}M" : "SELF";

                float cdSec = def.ResourceMode == AbilityResourceMode.Charges ? p.ChargeRegenSeconds : p.CooldownSeconds;
                float cdFrac = def.ResourceMode == AbilityResourceMode.UltimateCharge ? 1f : Mathf.Clamp01(1f - (cdSec / Mathf.Max(maxCd + 2f, 12f)));
                string cdVal = def.ResourceMode == AbilityResourceMode.UltimateCharge ? "100% ULT"
                    : def.ResourceMode == AbilityResourceMode.Charges ? $"{p.MaxCharges}X / {p.ChargeRegenSeconds:0.#}S"
                    : $"{cdSec:0.#}S CD";

                AddComparisonBar(barsCol, dmgLabel, dmgFrac, dmgVal, accent, false);
                AddComparisonBar(barsCol, "RANGE",  rngFrac, rngVal, accent, false);
                AddComparisonBar(barsCol, "CYCLE",  cdFrac,  cdVal,  accent, true);
            }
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
                FillFraction = Mathf.Clamp(frac, 0.12f, 1f),
                ActiveColor = accent,
                InactiveColor = ColBarTrack,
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

        private void RefreshDeckStrips()
        {
            PopulateDeckStrip(_hangarDeckStrip);
            PopulateDeckStrip(_respawnDeckStrip);
        }

        private void PopulateDeckStrip(VisualElement container)
        {
            if (container == null) return;
            container.Clear();

            AbilitySlotType[] slots = { AbilitySlotType.BasicFire, AbilitySlotType.SecondaryFire, AbilitySlotType.Tactical, AbilitySlotType.Ultimate };
            for (int i = 0; i < slots.Length; i++)
            {
                AbilitySlotType slot = slots[i];
                AbilityDefinitionSO def = ResolveAbility(slot, GetEquippedId(slot));
                Color accent = SlotColor(slot);

                VisualElement chip = new VisualElement();
                chip.AddToClassList("deck-chip-v2");
                chip.AddToClassList(SlotDeckClass(slot));
                if (i == slots.Length - 1) chip.AddToClassList("deck-chip-v2--last");

                VisualElement gWrap = new VisualElement();
                gWrap.AddToClassList("deck-chip-glyph");
                AbilityGlyphElement glyph = new AbilityGlyphElement();
                glyph.SetGlyph(def != null ? def.AbilityId : "proto_autocannon", accent);
                glyph.style.width = 20;
                glyph.style.height = 20;
                gWrap.Add(glyph);

                VisualElement txt = new VisualElement();
                txt.AddToClassList("deck-chip-text");

                Label k = new Label(SlotKey(slot));
                k.AddToClassList("deck-chip-key");
                k.style.color = accent;

                Label n = new Label(def != null ? def.DisplayName : "Autocannon");
                n.AddToClassList("deck-chip-name");

                txt.Add(k);
                txt.Add(n);
                chip.Add(gWrap);
                chip.Add(txt);
                container.Add(chip);
            }
        }

        private void RefreshHudLockSimUI()
        {
            string chipTxt;
            string lockTxt;
            Color lockCol;

            switch (_hudLockSimMode)
            {
                case 0:
                    chipTxt = "LOCK: IN RANGE";
                    lockTxt = "RADAR LOCK: VIPER-02  •  420M (IN RANGE)";
                    lockCol = ColReady;
                    break;
                case 1:
                    chipTxt = "LOCK: OUT OF RANGE";
                    lockTxt = "RADAR LOCK: VIPER-02  •  1150M (OUT)";
                    lockCol = ColUltimate;
                    break;
                case 2:
                    chipTxt = "LOCK: ALIGN NOSE";
                    lockTxt = "RADAR LOCK: VIPER-02  •  420M (OFF-BORE)";
                    lockCol = ColTactical;
                    break;
                case 3:
                    chipTxt = "LOCK: NONE";
                    lockTxt = "RADAR LOCK: NONE  •  PRESS [MMB]";
                    lockCol = ColMuted;
                    break;
                default:
                    chipTxt = "LOCK: QUEUED SWAP";
                    lockTxt = "RADAR LOCK: VIPER-02  •  420M (IN RANGE)";
                    lockCol = ColSecondary;
                    break;
            }

            if (_sbLockCycleBtn != null) _sbLockCycleBtn.text = chipTxt;
            if (_hudLockLine != null)
            {
                _hudLockLine.text = lockTxt;
                _hudLockLine.style.color = lockCol;
            }
        }

        private void BuildHudDock()
        {
            if (_hudSlotsRow == null) return;
            _hudSlotsRow.Clear();

            AddHudSlotCard(AbilitySlotType.BasicFire,     "HEAT 18%",  0.18f, false);
            AddHudSlotCard(AbilitySlotType.SecondaryFire, "3 / 4 CHG", 0.75f, false);
            AddHudSlotCard(AbilitySlotType.Tactical,      "READY",     1.00f, false);
            AddHudSlotCard(AbilitySlotType.Ultimate,      _hudUltReady ? "READY [E]" : "74% ULT", _hudUltReady ? 1f : 0.74f, _hudUltReady);
        }

        private (string text, string stateClass, Color color) ResolveHudSlotFooter(AbilitySlotType slot, AbilityDefinitionSO def)
        {
            if (def == null)
                return ("STANDBY", "hud-slot-footer-v2--idle", ColMuted);

            // Preview queued respawn swap on Secondary slot
            if (_hudLockSimMode == 4 && slot == AbilitySlotType.SecondaryFire)
                return ("NEXT LIFE: 360 RAIL GUN", "hud-slot-footer-v2--pending", ColSecondary);

            float range = def.BaseParams.Range;
            bool usesRange = def.UsesTargetRange && range > 1f;
            bool needsCone = def is HomingMissileAbilitySO || def is MissileSwarmAbilitySO;

            if (!usesRange)
            {
                return (def.RequiresRadarLock ? "LOCK REQ [MMB]" : "SELF / UTILITY", "hud-slot-footer-v2--idle", ColMuted);
            }

            if (_hudLockSimMode == 3)
            {
                return (def.RequiresRadarLock ? "NO LOCK  [MMB]" : $"MAX RNG {Mathf.RoundToInt(range)}M", "hud-slot-footer-v2--idle", ColMuted);
            }

            float simDist = _hudLockSimMode == 1 ? 1150f : 420f;
            bool distOk = simDist <= range;
            bool coneOk = !(_hudLockSimMode == 2 && needsCone);

            if (distOk && coneOk)
                return ($"IN RANGE  •  {Mathf.RoundToInt(simDist)}M", "hud-slot-footer-v2--ready", ColReady);

            if (distOk && !coneOk)
                return ($"ALIGN NOSE  •  {Mathf.RoundToInt(simDist)}M", "hud-slot-footer-v2--warn", ColTactical);

            return ($"OUT > {Mathf.RoundToInt(range)}M", "hud-slot-footer-v2--out", ColUltimate);
        }

        private void AddHudSlotCard(AbilitySlotType slot, string statusText, float frac, bool ultReady)
        {
            AbilityDefinitionSO def = ResolveAbility(slot, GetEquippedId(slot));
            Color accent = SlotColor(slot);
            bool isUlt = slot == AbilitySlotType.Ultimate;

            VisualElement card = new VisualElement();
            card.AddToClassList("hud-slot-v2");
            card.AddToClassList(slot == AbilitySlotType.BasicFire ? "hud-slot-v2--basic"
                : slot == AbilitySlotType.SecondaryFire ? "hud-slot-v2--secondary"
                : slot == AbilitySlotType.Tactical ? "hud-slot-v2--tactical"
                : "hud-slot-v2--ultimate");
            if (isUlt && ultReady) card.AddToClassList("hud-slot-v2--ult-ready");

            // Subtle cooldown / charge sweep fill
            if (!ultReady && frac < 0.99f && slot == AbilitySlotType.SecondaryFire)
            {
                VisualElement sweep = new VisualElement();
                sweep.AddToClassList("hud-cooldown-sweep");
                sweep.style.width = Length.Percent(frac * 100f);
                card.Add(sweep);
            }

            VisualElement top = new VisualElement();
            top.AddToClassList("hud-slot-top");

            Label keyPill = new Label(SlotKey(slot));
            keyPill.AddToClassList("slot-key-pill");
            keyPill.AddToClassList(slot == AbilitySlotType.BasicFire ? "slot-key-pill--basic"
                : slot == AbilitySlotType.SecondaryFire ? "slot-key-pill--secondary"
                : slot == AbilitySlotType.Tactical ? "slot-key-pill--tactical"
                : "slot-key-pill--ultimate");
            top.Add(keyPill);

            if (isUlt)
            {
                VisualElement rightGrp = new VisualElement();
                rightGrp.style.flexDirection = FlexDirection.Row;
                rightGrp.style.alignItems = Align.Center;

                if (ultReady)
                {
                    Label armed = new Label("READY");
                    armed.AddToClassList("slot-key-pill");
                    armed.style.backgroundColor = ColTactical;
                    armed.style.color = new Color(0.035f, 0.024f, 0.039f, 1f);
                    armed.style.marginRight = 8;
                    rightGrp.Add(armed);
                }

                Label pct = new Label(ultReady ? "100%" : $"{Mathf.RoundToInt(frac * 100f)}%");
                pct.AddToClassList("hud-ult-pct");
                rightGrp.Add(pct);
                top.Add(rightGrp);
            }
            else
            {
                Label st = new Label(statusText);
                st.AddToClassList("type-label");
                st.style.color = frac >= 0.99f ? ColReady : accent;
                top.Add(st);
            }

            VisualElement main = new VisualElement();
            main.AddToClassList("hud-slot-main");

            AbilityGlyphElement glyph = new AbilityGlyphElement();
            glyph.SetGlyph(def != null ? def.AbilityId : "proto_autocannon", accent);
            glyph.style.width = 26;
            glyph.style.height = 26;

            VisualElement ncol = new VisualElement();
            ncol.AddToClassList("hud-slot-name-col");

            Label nameLbl = new Label(def != null ? def.DisplayName : "System");
            nameLbl.AddToClassList("type-body");
            ncol.Add(nameLbl);

            main.Add(glyph);
            main.Add(ncol);

            SlantedBarElement bar = new SlantedBarElement
            {
                SegmentCount = isUlt ? 14 : 10,
                FillFraction = frac,
                ActiveColor = accent,
                InactiveColor = ColBarTrack,
                SkewPixels = 4f,
                GapPixels = 2.5f
            };
            bar.style.height = isUlt ? 9 : 7;

            var footerInfo = ResolveHudSlotFooter(slot, def);
            VisualElement footerStrip = new VisualElement();
            footerStrip.AddToClassList("hud-slot-footer-v2");
            footerStrip.AddToClassList(footerInfo.stateClass);

            Label footerLbl = new Label(footerInfo.text);
            footerLbl.AddToClassList("hud-slot-footer-label");
            footerLbl.style.color = footerInfo.color;
            footerStrip.Add(footerLbl);

            card.Add(top);
            card.Add(main);
            card.Add(bar);
            card.Add(footerStrip);
            _hudSlotsRow.Add(card);
        }

        private void BuildLeaderboardRows()
        {
            if (_leaderboardRows == null) return;
            _leaderboardRows.Clear();

            AddLbRow(1, "VIPER-02",  7, 2, "3.50", "FLYING",  isYou: false);
            AddLbRow(2, "VIPER-01",  4, 1, "4.00", "FLYING",  isYou: true);
            AddLbRow(3, "NEON-X",    3, 4, "0.75", "FLYING",  isYou: false);
            AddLbRow(4, "PHANTOM-7", 1, 6, "0.17", "RESPAWN", isYou: false);
        }

        private void AddLbRow(int rank, string pilot, int kills, int deaths, string kd, string status, bool isYou)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("lb-row-v2");
            if (rank == 1) row.AddToClassList("lb-row-v2--rank1");
            if (isYou) row.AddToClassList("lb-row-v2--you");

            Label r = new Label($"#{rank:00}");
            r.AddToClassList("type-label");
            r.AddToClassList("lb-col-rank");
            r.style.color = rank == 1 ? ColTactical : ColMuted;

            VisualElement pCol = new VisualElement();
            pCol.AddToClassList("lb-col-pilot");
            Label p = new Label(pilot);
            p.AddToClassList("type-body");
            pCol.Add(p);
            if (isYou)
            {
                Label you = new Label("YOU");
                you.AddToClassList("lb-you-badge");
                pCol.Add(you);
            }

            Label k = new Label(kills.ToString());
            k.AddToClassList("type-body");
            k.AddToClassList("lb-col-num");

            Label d = new Label(deaths.ToString());
            d.AddToClassList("type-body");
            d.AddToClassList("lb-col-num");
            d.style.color = ColMuted;

            Label kdLbl = new Label(kd);
            kdLbl.AddToClassList("type-label");
            kdLbl.AddToClassList("lb-col-num");
            kdLbl.style.color = isYou ? ColSecondary : ColBasic;

            Label st = new Label(status);
            st.AddToClassList("type-micro-bold");
            st.AddToClassList("lb-col-status");
            st.style.color = status == "FLYING" ? ColReady : ColUltimate;

            row.Add(r);
            row.Add(pCol);
            row.Add(k);
            row.Add(d);
            row.Add(kdLbl);
            row.Add(st);
            _leaderboardRows.Add(row);
        }

        private void BuildPauseLoadoutUI()
        {
            if (_pauseSlotSelectorRow == null || _pauseOptionsGrid == null) return;
            _pauseSlotSelectorRow.Clear();

            AbilitySlotType[] slots = { AbilitySlotType.BasicFire, AbilitySlotType.SecondaryFire, AbilitySlotType.Tactical, AbilitySlotType.Ultimate };
            for (int i = 0; i < slots.Length; i++)
            {
                AbilitySlotType slot = slots[i];
                Color accent = SlotColor(slot);
                AbilityDefinitionSO eqDef = ResolveAbility(slot, GetEquippedId(slot));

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

                Label n = new Label(eqDef != null ? eqDef.DisplayName : "Autocannon");
                n.pickingMode = PickingMode.Ignore;
                n.AddToClassList("type-body");

                btn.Add(k);
                btn.Add(n);

                AbilitySlotType capSlot = slot;
                btn.RegisterCallback<ClickEvent>(_ =>
                {
                    _pauseActiveSlot = capSlot;
                    BuildPauseLoadoutUI();
                });

                _pauseSlotSelectorRow.Add(btn);
            }

            // Populate options for active slot (zero clipping, clean 3x2 grid!)
            _pauseOptionsGrid.Clear();
            List<AbilityDefinitionSO> choices = GetChoicesForSlot(_pauseActiveSlot);
            Color activeAccent = SlotColor(_pauseActiveSlot);
            if (_pauseOptionsTitle != null)
            {
                _pauseOptionsTitle.text = $"{SlotName(_pauseActiveSlot)} OPTIONS [{SlotKey(_pauseActiveSlot)}]";
                _pauseOptionsTitle.style.color = activeAccent;
            }

            string currentEq = GetEquippedId(_pauseActiveSlot);
            int totalRows = Mathf.CeilToInt(choices.Count / 3f);
            for (int rIdx = 0; rIdx < totalRows; rIdx++)
            {
                VisualElement rowEl = new VisualElement();
                rowEl.AddToClassList("pause-options-row");
                if (rIdx == totalRows - 1) rowEl.AddToClassList("pause-options-row--last");

                for (int cIdx = 0; cIdx < 3; cIdx++)
                {
                    int i = rIdx * 3 + cIdx;
                    if (i >= choices.Count)
                    {
                        VisualElement spacer = new VisualElement();
                        spacer.AddToClassList("pause-option-card");
                        spacer.AddToClassList("pause-option-card--spacer");
                        if (cIdx == 2) spacer.AddToClassList("pause-option-card--rowend");
                        rowEl.Add(spacer);
                        continue;
                    }

                    AbilityDefinitionSO def = choices[i];
                    bool isSel = string.Equals(def.AbilityId, currentEq, StringComparison.OrdinalIgnoreCase);

                    VisualElement card = new VisualElement();
                    card.pickingMode = PickingMode.Position;
                    card.AddToClassList("pause-option-card");
                    if (cIdx == 2) card.AddToClassList("pause-option-card--rowend");
                    if (isSel)
                    {
                        card.style.backgroundColor = new Color(0.110f, 0.086f, 0.102f, 0.98f);
                        card.style.borderTopWidth = 2;
                        card.style.borderRightWidth = 2;
                        card.style.borderBottomWidth = 2;
                        card.style.borderLeftWidth = 5;
                        card.style.borderTopColor = activeAccent;
                        card.style.borderRightColor = activeAccent;
                        card.style.borderBottomColor = activeAccent;
                        card.style.borderLeftColor = activeAccent;
                    }

                    VisualElement top = new VisualElement();
                    top.pickingMode = PickingMode.Ignore;
                    top.AddToClassList("ability-card-top");

                    Label badge = new Label(isSel ? "QUEUED" : GetPrimaryKeyStat(def));
                    badge.pickingMode = PickingMode.Ignore;
                    if (isSel)
                    {
                        badge.AddToClassList("ability-equipped-tag");
                        badge.style.backgroundColor = activeAccent;
                    }
                    else
                    {
                        badge.AddToClassList("type-micro-bold");
                        badge.style.color = ColMuted;
                    }
                    top.Add(badge);

                    VisualElement body = new VisualElement();
                    body.pickingMode = PickingMode.Ignore;
                    body.AddToClassList("ability-card-body");

                    AbilityGlyphElement glyph = new AbilityGlyphElement();
                    glyph.SetGlyph(def.AbilityId, activeAccent);
                    glyph.style.width = 24;
                    glyph.style.height = 24;
                    glyph.style.marginRight = 8;

                    Label n = new Label(def.DisplayName);
                    n.pickingMode = PickingMode.Ignore;
                    n.AddToClassList("type-body");

                    body.Add(glyph);
                    body.Add(n);
                    card.Add(top);
                    card.Add(body);

                    AbilityDefinitionSO capDef = def;
                    card.RegisterCallback<PointerEnterEvent>(_ =>
                        PopulateInspector(_pauseActiveSlot, capDef, _pauseInspGlyph, _pauseInspName, _pauseInspSlotTag, _pauseInspDesc, _pauseInspBars));
                    card.RegisterCallback<ClickEvent>(_ =>
                    {
                        SetEquipped(_pauseActiveSlot, capDef.AbilityId);
                        PopulateInspector(_pauseActiveSlot, capDef, _pauseInspGlyph, _pauseInspName, _pauseInspSlotTag, _pauseInspDesc, _pauseInspBars);
                    });

                    rowEl.Add(card);
                }

                _pauseOptionsGrid.Add(rowEl);
            }

            // Right-column queued deck summary
            if (_pauseQueuedDeckCol != null)
            {
                _pauseQueuedDeckCol.Clear();
                for (int i = 0; i < slots.Length; i++)
                {
                    AbilitySlotType slot = slots[i];
                    AbilityDefinitionSO def = ResolveAbility(slot, GetEquippedId(slot));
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

                    Label nl = new Label(def != null ? def.DisplayName : "Autocannon");
                    nl.AddToClassList("type-body-sm");
                    nl.style.color = ColBasic;

                    r.Add(kl);
                    r.Add(nl);
                    _pauseQueuedDeckCol.Add(r);
                }
            }

            AbilityDefinitionSO inspDef = ResolveAbility(_pauseActiveSlot, currentEq);
            if (inspDef != null)
                PopulateInspector(_pauseActiveSlot, inspDef, _pauseInspGlyph, _pauseInspName, _pauseInspSlotTag, _pauseInspDesc, _pauseInspBars);
        }

        private void BindPauseAudioSliders()
        {
            BindSlider("pause-vol-master",   "pause-vol-master-pct");
            BindSlider("pause-vol-sfx",      "pause-vol-sfx-pct");
            BindSlider("pause-vol-engines",  "pause-vol-engines-pct");
            BindSlider("pause-vol-ui",       "pause-vol-ui-pct");
            BindSlider("pause-vol-ambience", "pause-vol-ambience-pct");

            Button muteBtn = _root.Q<Button>("pause-audio-mute-btn");
            if (muteBtn != null)
            {
                muteBtn.clicked += () =>
                {
                    _audioMuted = !_audioMuted;
                    muteBtn.text = _audioMuted ? "AUDIO: MUTED" : "AUDIO: ACTIVE";
                    muteBtn.EnableInClassList("btn-v2--danger", _audioMuted);
                    muteBtn.EnableInClassList("btn-v2--secondary", !_audioMuted);
                };
            }
        }

        private void BindSlider(string sliderName, string pctName)
        {
            Slider s = _root.Q<Slider>(sliderName);
            Label l = _root.Q<Label>(pctName);
            if (s == null || l == null) return;
            s.RegisterValueChangedCallback(evt => l.text = $"{Mathf.RoundToInt(evt.newValue)}%");
        }

        private string GetPrimaryKeyStat(AbilityDefinitionSO def)
        {
            if (def == null) return "";
            _chipBuf.Clear();
            def.FillTelemetryChips(_chipBuf);
            return _chipBuf.Count > 0 ? _chipBuf[0] : "";
        }

        private AbilityDefinitionSO ResolveAbility(AbilitySlotType slot, string id)
        {
            if (_abilityRegistry != null && _abilityRegistry.TryGetAbility(id, out AbilityDefinitionSO def))
                return def;
            List<AbilityDefinitionSO> list = GetChoicesForSlot(slot);
            return list.Count > 0 ? list[0] : null;
        }

        private List<AbilityDefinitionSO> GetChoicesForSlot(AbilitySlotType slot)
        {
            switch (slot)
            {
                case AbilitySlotType.BasicFire:     return _basicChoices;
                case AbilitySlotType.SecondaryFire: return _secondaryChoices;
                case AbilitySlotType.Tactical:      return _tacticalChoices;
                case AbilitySlotType.Ultimate:      return _ultimateChoices;
                default: return _secondaryChoices;
            }
        }

        private static Color SlotColor(AbilitySlotType slot)
        {
            switch (slot)
            {
                case AbilitySlotType.BasicFire:     return ColBasic;
                case AbilitySlotType.SecondaryFire: return ColSecondary;
                case AbilitySlotType.Tactical:      return ColTactical;
                case AbilitySlotType.Ultimate:      return ColUltimate;
                default: return ColSecondary;
            }
        }

        private static string SlotKey(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? "LMB"
            : slot == AbilitySlotType.SecondaryFire ? "RMB"
            : slot == AbilitySlotType.Tactical ? "SPC" : "E";

        private static string SlotName(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? "BASIC FIRE"
            : slot == AbilitySlotType.SecondaryFire ? "SECONDARY FIRE"
            : slot == AbilitySlotType.Tactical ? "TACTICAL THRUST" : "ULTIMATE SYSTEM";

        private static string SlotShortTitle(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? "BASIC"
            : slot == AbilitySlotType.SecondaryFire ? "SECONDARY"
            : slot == AbilitySlotType.Tactical ? "TACTICAL" : "ULTIMATE";

        private static string SlotDeckClass(AbilitySlotType slot) =>
            slot == AbilitySlotType.BasicFire ? "deck-chip-v2--basic"
            : slot == AbilitySlotType.SecondaryFire ? "deck-chip-v2--secondary"
            : slot == AbilitySlotType.Tactical ? "deck-chip-v2--tactical" : "deck-chip-v2--ultimate";

        private static string TrimSentence(string s, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length <= maxLen) return s ?? "";
            int cut = s.LastIndexOf(' ', maxLen);
            if (cut < 24) cut = maxLen;
            return s.Substring(0, cut).TrimEnd(',', '.', ' ') + ".";
        }
    }
}
