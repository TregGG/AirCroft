using AirCroft.Aircraft;
using AirCroft.Audio;
using AirCroft.Combat;
using AirCroft.Networking;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Utility.Template;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.Abilities
{
    [System.Serializable]
    public struct TemporalAnchorNetState
    {
        public bool IsActive;
        public Vector3 Position;
        public Quaternion Rotation;
        public float SavedSpeed;
        public float SavedHealth;
        public uint ExpireTick;
        public byte SlotIndex;
        public float ExpiryCooldownSeconds;
    }

    /// <summary>
    /// Modular 4-slot aircraft ability loadout (Basic Fire, Secondary Fire, Tactical, Ultimate).
    /// Supports drag-and-drop AbilityDefinitionSO assignment in the Inspector, runtime card slot-swaps,
    /// server-authoritative cooldown/charge/heat/ult validation, and local client VFX playback.
    /// </summary>
    [RequireComponent(typeof(NetworkAircraft))]
    [RequireComponent(typeof(AircraftHardpoints))]
    public class NetworkAbilityLoadout : TickNetworkBehaviour
    {
        public const int SlotCount = 4;

        [Header("Registry & 4 Drag-and-Drop Ability Slots")]
        [SerializeField] private AbilityRegistrySO _abilityRegistry;
        [SerializeField] private AbilityDefinitionSO _basicFireSlot;
        [SerializeField] private AbilityDefinitionSO _secondaryFireSlot;
        [SerializeField] private AbilityDefinitionSO _tacticalSlot;
        [SerializeField] private AbilityDefinitionSO _ultimateSlot;

        public AbilityRegistrySO Registry => _abilityRegistry;
        public NetworkAircraft Aircraft => _aircraft;
        public NetworkObject CurrentManualGuidedTarget { get; private set; }
        public bool HasActiveTemporalAnchor =>
            _temporalAnchor.Value.IsActive && TimeManager != null && TimeManager.Tick < _temporalAnchor.Value.ExpireTick;
        public Vector3 TemporalAnchorPosition => _temporalAnchor.Value.Position;
        public float TemporalAnchorRemainingSeconds
        {
            get
            {
                if (!HasActiveTemporalAnchor)
                    return 0f;
                return (float)((_temporalAnchor.Value.ExpireTick - TimeManager.Tick) * TimeManager.TickDelta);
            }
        }

        public bool IsStealthed => _stealthEndTick.Value != 0 && TimeManager != null && TimeManager.Tick < _stealthEndTick.Value;
        public bool IsAttackFirePausedByStealthRetrigger =>
            _stealthRetriggerFirePauseEndTick.Value != 0 && TimeManager != null && TimeManager.Tick < _stealthRetriggerFirePauseEndTick.Value;
        public bool IsKamikazeActive => _kamikazeEndTick.Value != 0 && TimeManager != null && TimeManager.Tick < _kamikazeEndTick.Value;
        public float StealthRemainingSeconds
        {
            get
            {
                if (!IsStealthed) return 0f;
                return (float)((_stealthEndTick.Value - TimeManager.Tick) * TimeManager.TickDelta);
            }
        }
        public float KamikazeRemainingSeconds
        {
            get
            {
                if (!IsKamikazeActive) return 0f;
                return (float)((_kamikazeEndTick.Value - TimeManager.Tick) * TimeManager.TickDelta);
            }
        }

        private readonly SyncList<AbilitySlotNetState> _slotStates = new SyncList<AbilitySlotNetState>();
        private readonly SyncList<string> _pendingRespawnAbilityIds = new SyncList<string>();
        private readonly SyncVar<TemporalAnchorNetState> _temporalAnchor = new SyncVar<TemporalAnchorNetState>();
        private readonly SyncVar<uint> _stealthEndTick = new SyncVar<uint>();
        private readonly SyncVar<uint> _stealthRetriggerWindowEndTick = new SyncVar<uint>();
        private readonly SyncVar<uint> _stealthRetriggerFirePauseEndTick = new SyncVar<uint>();
        private readonly SyncVar<bool> _stealthCanRetrigger = new SyncVar<bool>();
        private readonly SyncVar<uint> _kamikazeEndTick = new SyncVar<uint>();

        private float _stealthDurationSeconds = 7f;
        private float _stealthRetriggerWindowSeconds = 3f;
        private float _stealthRetriggerFirePauseSeconds = 0.75f;
        private float _kamikazeCollisionRadius = 14f;
        private float _kamikazeImpactDamage = 125f;
        private float _kamikazeBlastDamageMax = 100f;
        private float _kamikazeBlastDamageMin = 30f;
        private float _kamikazeBlastRadius = 175f;
        private uint _initialSpawnSyncEndTick;

        private NetworkAircraft _aircraft;
        private AircraftHardpoints _hardpoints;
        private NetworkAircraftHealth _health;
        private NetworkTargetLock _targetLock;

        private readonly AbilityDefinitionSO[] _activeDefinitions = new AbilityDefinitionSO[SlotCount];
        private readonly AbilityRuntimeBase[] _runtimes = new AbilityRuntimeBase[SlotCount];

        // Server-side input state for held/pressed slots
        private readonly bool[] _serverSlotHeld = new bool[SlotCount];
        private readonly bool[] _serverSlotPressQueued = new bool[SlotCount];
        private readonly Vector3[] _serverAimDirections = new Vector3[SlotCount];
        private readonly uint[] _serverAimTicks = new uint[SlotCount];
        private readonly float[] _serverLastResourceSyncTime = new float[SlotCount];

        // Client-side tracked hold / free-aim state
        private readonly bool[] _clientSlotHeld = new bool[SlotCount];
        private float _lastHeldAimSyncTime;
        private int _freeAimSlotIndex = -1;
        private bool _manualFreeLookHeld;
        private AircraftChaseCamera _chaseCamera;

        public bool IsManualFreeLookActive => _manualFreeLookHeld;
        public bool IsWeaponFreeAimActive => _freeAimSlotIndex >= 0;

        private void Awake()
        {
            _aircraft = GetComponent<NetworkAircraft>();
            _hardpoints = GetComponent<AircraftHardpoints>();
            _health = GetComponent<NetworkAircraftHealth>();
            _targetLock = GetComponent<NetworkTargetLock>();
            SetTickCallbacks(TickCallback.Tick);
            _slotStates.OnChange += OnSlotStatesChanged;
            _stealthEndTick.OnChange += OnStealthChanged;
        }

        private void OnDisable()
        {
            CancelFreeAim();
        }

        private void OnDestroy()
        {
            CancelFreeAim();
            _slotStates.OnChange -= OnSlotStatesChanged;
            _stealthEndTick.OnChange -= OnStealthChanged;
        }

        private void OnStealthChanged(uint prev, uint next, bool asServer)
        {
            _aircraft?.ApplyStealthVisuals();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _initialSpawnSyncEndTick = TimeManager != null ? TimeManager.Tick + SecondsToTicks(2.5f) : 0;
            _slotStates.Clear();
            _pendingRespawnAbilityIds.Clear();

            AbilityDefinitionSO[] initialDefs =
            {
                _basicFireSlot,
                _secondaryFireSlot,
                _tacticalSlot,
                _ultimateSlot
            };

            for (int i = 0; i < SlotCount; i++)
            {
                AbilitySlotType slot = (AbilitySlotType)i;
                AbilityDefinitionSO def = initialDefs[i];
                if (def != null && !def.IsCompatibleWith(slot))
                {
                    Debug.LogWarning($"[NetworkAbilityLoadout] '{def.DisplayName}' is restricted to {def.PreferredSlot} and cannot be placed in {slot}.");
                    def = null;
                }

                BuildSlotRuntime(i, def);
                _slotStates.Add(CreateInitialNetState(def));
                _pendingRespawnAbilityIds.Add(string.Empty);
                _serverAimDirections[i] = transform.forward;
            }
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            for (int i = 0; i < _slotStates.Count && i < SlotCount; i++)
                SyncClientRuntimeFromNetState(i, _slotStates[i]);

            _aircraft?.ApplyStealthVisuals();

            if (IsOwner)
            {
                SyncPreSelectedSlot(AbilitySlotType.SecondaryFire, ConnectionUI.SelectedSecondaryAbilityId);
                SyncPreSelectedSlot(AbilitySlotType.Tactical, ConnectionUI.SelectedTacticalAbilityId);
                SyncPreSelectedSlot(AbilitySlotType.Ultimate, ConnectionUI.SelectedUltimateAbilityId);
            }
        }

        private void SyncPreSelectedSlot(AbilitySlotType slot, string selectedAbilityId)
        {
            if (string.IsNullOrEmpty(selectedAbilityId))
                return;

            AbilitySlotNetState current = GetSlotNetState((int)slot);
            if (current.AbilityId != selectedAbilityId)
                RequestSwapSlotAbilityServerRpc((byte)slot, selectedAbilityId);
        }

        private void Update()
        {
            if (!IsOwner || !IsClientStarted || !Application.isFocused)
                return;

            if ((_health != null && !_health.IsAlive) || ConnectionUI.IsTypingChat || ConnectionUI.IsPauseMenuOpen)
            {
                ReleaseAllHeldSlots();
                return;
            }

            SampleSlotInputs();
        }

        private void ReleaseAllHeldSlots()
        {
            CancelFreeAim();
            Vector3 fallbackAim = _aircraft != null ? _aircraft.CurrentAimDirection : transform.forward;
            uint tick = TimeManager != null ? TimeManager.Tick : 0;
            for (int i = 0; i < SlotCount; i++)
            {
                if (_clientSlotHeld[i])
                {
                    _clientSlotHeld[i] = false;
                    SetSlotHeldServerRpc((byte)i, false, fallbackAim, tick);
                }
            }
        }

        private void SetFreeAimState(bool active)
        {
            if (_aircraft != null)
                _aircraft.SetFreeAimActive(active);

            if (_chaseCamera == null)
                _chaseCamera = FindFirstObjectByType<AircraftChaseCamera>();

            if (_chaseCamera != null)
                _chaseCamera.SetFreeAim(active);
        }

        private void RefreshFreeAimState()
        {
            SetFreeAimState(_manualFreeLookHeld || _freeAimSlotIndex >= 0);
        }

        private void CancelFreeAim()
        {
            if (_freeAimSlotIndex >= 0 || _manualFreeLookHeld)
            {
                _freeAimSlotIndex = -1;
                _manualFreeLookHeld = false;
                SetFreeAimState(false);
            }
        }

        private bool IsSlotReadyLocal(int slotIndex, AbilityDefinitionSO def)
        {
            if (def == null || slotIndex >= _slotStates.Count)
                return false;

            if (IsSlotLockedByForm(slotIndex) || IsSlotRadarJammed(def))
                return false;

            if (def is PhaseBlinkAbilitySO && _aircraft != null && _aircraft.IsEmpShocked)
                return false;

            if (GetCooldownRemainingSeconds(slotIndex) > 0.02f)
                return false;

            if (IsKamikazeActive && slotIndex == (int)AbilitySlotType.Ultimate)
                return true;

            AbilitySlotNetState state = _slotStates[slotIndex];
            switch (def.ResourceMode)
            {
                case AbilityResourceMode.Charges:
                    return state.Charges > 0;
                case AbilityResourceMode.Heat:
                    return !state.IsOverheated;
                case AbilityResourceMode.UltimateCharge:
                    AbilityRuntimeBase rt = _runtimes[slotIndex];
                    float ultCost = rt != null ? rt.EffectiveParams.UltCost : def.BaseParams.UltCost;
                    return state.ResourceValue >= ultCost;
                default:
                    return true;
            }
        }

        private bool IsSlotLockedByForm(int slotIndex)
        {
            if (IsKamikazeActive && slotIndex != (int)AbilitySlotType.Ultimate)
                return true;

            if (IsAttackFirePausedByStealthRetrigger
                && (slotIndex == (int)AbilitySlotType.BasicFire || slotIndex == (int)AbilitySlotType.SecondaryFire))
                return true;

            return false;
        }

        private void SampleSlotInputs()
        {
            AirCroftInput.Poll();
            Mouse mouse = Mouse.current;
            Keyboard kb = Keyboard.current;
            bool pointerOverHud = ConnectionUI.IsPointerOverConnectionPanel;

            // War Thunder-style Hold [C] / Gamepad [B or R3] 360-degree Free-Look camera orbit (aircraft flies straight, MMB/Y locks in any direction).
            bool freeLookHeld = !ConnectionUI.IsTypingChat && !ConnectionUI.IsPauseMenuOpen
                && ((kb != null && kb.cKey.isPressed) || AirCroftInput.IsGamepadFreeLookHeld());
            if (freeLookHeld != _manualFreeLookHeld)
            {
                _manualFreeLookHeld = freeLookHeld;
                RefreshFreeAimState();
            }

            Vector3 aimDir = _aircraft != null && _aircraft.CurrentAimDirection.sqrMagnitude > 0.001f
                ? _aircraft.CurrentAimDirection
                : transform.forward;
            uint clientTick = TimeManager != null ? TimeManager.Tick : 0;

            for (int i = 0; i < SlotCount; i++)
            {
                AbilityDefinitionSO def = _activeDefinitions[i];
                if (def == null)
                    continue;

                if (IsSlotLockedByForm(i))
                {
                    if (_clientSlotHeld[i])
                    {
                        _clientSlotHeld[i] = false;
                        SetSlotHeldServerRpc((byte)i, false, aimDir, clientTick);
                    }
                    continue;
                }

                bool isDown = false;
                bool wasPressed = false;
                GetSlotKeyState((AbilitySlotType)i, mouse, kb, pointerOverHud, out isDown, out wasPressed);

                if (def.InputMode == AbilityInputMode.Hold)
                {
                    if (isDown != _clientSlotHeld[i])
                    {
                        _clientSlotHeld[i] = isDown;
                        SetSlotHeldServerRpc((byte)i, isDown, aimDir, clientTick);
                        _lastHeldAimSyncTime = Time.unscaledTime;
                    }
                    else if (isDown && Time.unscaledTime - _lastHeldAimSyncTime >= 0.05f)
                    {
                        SetSlotHeldServerRpc((byte)i, true, aimDir, clientTick);
                        _lastHeldAimSyncTime = Time.unscaledTime;
                    }
                }
                else if (def.InputMode == AbilityInputMode.HoldAndRelease)
                {
                    if (_freeAimSlotIndex < 0 && wasPressed && IsSlotReadyLocal(i, def))
                    {
                        _freeAimSlotIndex = i;
                        RefreshFreeAimState();
                    }
                    else if (_freeAimSlotIndex == i && !isDown)
                    {
                        Vector3 freeShotDir = _chaseCamera != null ? _chaseCamera.FreeAimDirection : aimDir;
                        _freeAimSlotIndex = -1;
                        RefreshFreeAimState();
                        TriggerSlotPressServerRpc((byte)i, freeShotDir, clientTick);
                    }
                }
                else if (wasPressed)
                {
                    if (!IsSlotRadarJammed(def))
                        TriggerSlotPressServerRpc((byte)i, aimDir, clientTick);
                }
            }

            if (_freeAimSlotIndex >= 0)
            {
                AbilityDefinitionSO freeDef = _activeDefinitions[_freeAimSlotIndex];
                if (freeDef == null
                    || freeDef.InputMode != AbilityInputMode.HoldAndRelease
                    || IsSlotLockedByForm(_freeAimSlotIndex)
                    || IsSlotRadarJammed(freeDef))
                {
                    _freeAimSlotIndex = -1;
                    RefreshFreeAimState();
                }
            }
        }

        private bool IsSlotRadarJammed(AbilityDefinitionSO def)
        {
            return def != null && def.RequiresRadarLock && NetworkHackingDrone.IsAircraftHacked(_aircraft, out _);
        }

        private static void GetSlotKeyState(
            AbilitySlotType slot,
            Mouse mouse,
            Keyboard kb,
            bool pointerOverHud,
            out bool isDown,
            out bool wasPressed)
        {
            isDown = false;
            wasPressed = false;

            switch (slot)
            {
                case AbilitySlotType.BasicFire:
                    if (!pointerOverHud && mouse != null)
                    {
                        isDown = mouse.leftButton.isPressed;
                        wasPressed = mouse.leftButton.wasPressedThisFrame;
                    }
                    isDown |= AirCroftInput.IsGamepadBasicFireHeld();
                    wasPressed |= AirCroftInput.WasGamepadBasicFirePressed();
                    break;
                case AbilitySlotType.SecondaryFire:
                    if (!pointerOverHud && mouse != null)
                    {
                        isDown = mouse.rightButton.isPressed;
                        wasPressed = mouse.rightButton.wasPressedThisFrame;
                    }
                    isDown |= AirCroftInput.IsGamepadSecondaryFireHeld();
                    wasPressed |= AirCroftInput.WasGamepadSecondaryFirePressed();
                    break;
                case AbilitySlotType.Tactical:
                    if (kb != null)
                    {
                        isDown = kb.spaceKey.isPressed;
                        wasPressed = kb.spaceKey.wasPressedThisFrame;
                    }
                    isDown |= AirCroftInput.IsGamepadTacticalHeld();
                    wasPressed |= AirCroftInput.WasGamepadTacticalPressed();
                    break;
                case AbilitySlotType.Ultimate:
                    if (kb != null)
                    {
                        isDown = kb.eKey.isPressed;
                        wasPressed = kb.eKey.wasPressedThisFrame;
                    }
                    isDown |= AirCroftInput.IsGamepadUltimateHeld();
                    wasPressed |= AirCroftInput.WasGamepadUltimatePressed();
                    break;
            }
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted)
                return;

            uint tick = TimeManager.Tick;
            float dt = (float)TimeManager.TickDelta;

            if (CurrentManualGuidedTarget != null && NetworkHackingDrone.IsAircraftHacked(_aircraft, out _))
                CurrentManualGuidedTarget = null;

            bool isAlive = _health == null || _health.IsAlive;
            if (!isAlive)
            {
                if (_temporalAnchor.Value.IsActive)
                    _temporalAnchor.Value = default;
                ClearStealthServer();
                if (_kamikazeEndTick.Value != 0)
                    _kamikazeEndTick.Value = 0;
            }
            else
            {
                if (_stealthEndTick.Value != 0 && tick >= _stealthEndTick.Value)
                {
                    _stealthEndTick.Value = 0;
                    _stealthCanRetrigger.Value = false;
                    _stealthRetriggerWindowEndTick.Value = 0;
                }
                else if (_stealthRetriggerWindowEndTick.Value != 0 && tick > _stealthRetriggerWindowEndTick.Value)
                {
                    _stealthRetriggerWindowEndTick.Value = 0;
                    _stealthCanRetrigger.Value = false;
                }

                if (_kamikazeEndTick.Value != 0)
                {
                    if (tick >= _kamikazeEndTick.Value)
                    {
                        DetonateKamikazeServer(null);
                    }
                    else if (_aircraft != null)
                    {
                        Vector3 pos = _aircraft.CurrentState.Position;
                        for (int k = 0; k < NetworkAircraft.ActiveAircraft.Count; k++)
                        {
                            NetworkAircraft other = NetworkAircraft.ActiveAircraft[k];
                            if (other == null || other == _aircraft)
                                continue;

                            NetworkAircraftHealth otherHp = other.GetComponent<NetworkAircraftHealth>();
                            if (otherHp == null || !otherHp.IsAlive)
                                continue;

                            if (Vector3.Distance(pos, other.CurrentState.Position) <= _kamikazeCollisionRadius)
                            {
                                DetonateKamikazeServer(other);
                                break;
                            }
                        }
                    }
                }
            }

            if (_temporalAnchor.Value.IsActive && tick >= _temporalAnchor.Value.ExpireTick)
            {
                TemporalAnchorNetState expired = _temporalAnchor.Value;
                _temporalAnchor.Value = default;
                int slotIdx = expired.SlotIndex;
                if (slotIdx >= 0 && slotIdx < _slotStates.Count && expired.ExpiryCooldownSeconds > 0f)
                {
                    AbilitySlotNetState s = _slotStates[slotIdx];
                    uint cdEnd = tick + SecondsToTicks(expired.ExpiryCooldownSeconds);
                    if (cdEnd > s.CooldownEndTick)
                    {
                        s.CooldownEndTick = cdEnd;
                        _slotStates[slotIdx] = s;
                    }
                }
            }

            for (int i = 0; i < SlotCount && i < _slotStates.Count; i++)
            {
                AbilityDefinitionSO def = _activeDefinitions[i];
                AbilityRuntimeBase runtime = _runtimes[i];
                if (def == null || runtime == null)
                    continue;

                AbilitySlotNetState state = _slotStates[i];
                bool stateChanged = UpdateSlotResourcesServer(def, runtime, ref state, tick, dt, i);

                bool wantsFire = isAlive && (def.InputMode == AbilityInputMode.Hold
                    ? _serverSlotHeld[i]
                    : _serverSlotPressQueued[i]);

                _serverSlotPressQueued[i] = false;
                if (!isAlive)
                    _serverSlotHeld[i] = false;

                if (wantsFire && TryActivateSlotServer(i, def, runtime, ref state, tick))
                    stateChanged = true;

                if (stateChanged)
                    _slotStates[i] = state;
            }
        }

        private bool UpdateSlotResourcesServer(
            AbilityDefinitionSO def,
            AbilityRuntimeBase runtime,
            ref AbilitySlotNetState state,
            uint tick,
            float dt,
            int slotIndex)
        {
            bool changed = false;
            AbilityRuntimeParams p = runtime.EffectiveParams;

            switch (def.ResourceMode)
            {
                case AbilityResourceMode.Charges:
                    if (state.Charges < p.MaxCharges && state.ChargeRegenEndTick != 0 && tick >= state.ChargeRegenEndTick)
                    {
                        state.Charges++;
                        if (state.Charges < p.MaxCharges)
                            state.ChargeRegenEndTick = tick + SecondsToTicks(p.ChargeRegenSeconds);
                        else
                            state.ChargeRegenEndTick = 0;
                        changed = true;
                    }
                    break;

                case AbilityResourceMode.Heat:
                    if (state.IsOverheated && tick >= state.CooldownEndTick)
                    {
                        state.IsOverheated = false;
                        state.ResourceValue = 0f;
                        changed = true;
                    }
                    else if (!state.IsOverheated && state.ResourceValue > 0f && !_serverSlotHeld[slotIndex])
                    {
                        state.ResourceValue = Mathf.Max(0f, state.ResourceValue - p.HeatCoolRate * dt);
                        if (state.ResourceValue <= 0.001f || Time.unscaledTime - _serverLastResourceSyncTime[slotIndex] >= 0.2f)
                        {
                            _serverLastResourceSyncTime[slotIndex] = Time.unscaledTime;
                            changed = true;
                        }
                    }
                    break;

                case AbilityResourceMode.UltimateCharge:
                    if (!IsKamikazeActive && state.ResourceValue < p.UltCost && p.UltPassivePerSecond > 0f)
                    {
                        state.ResourceValue = Mathf.Min(p.UltCost, state.ResourceValue + p.UltPassivePerSecond * dt);
                        if (state.ResourceValue >= p.UltCost || Time.unscaledTime - _serverLastResourceSyncTime[slotIndex] >= 0.25f)
                        {
                            _serverLastResourceSyncTime[slotIndex] = Time.unscaledTime;
                            changed = true;
                        }
                    }
                    break;
            }

            return changed;
        }

        private bool TryActivateSlotServer(
            int slotIndex,
            AbilityDefinitionSO def,
            AbilityRuntimeBase runtime,
            ref AbilitySlotNetState state,
            uint tick)
        {
            if (IsSlotLockedByForm(slotIndex) || IsSlotRadarJammed(def))
                return false;

            if (def is PhaseBlinkAbilitySO && _aircraft != null && _aircraft.IsEmpShocked)
                return false;

            if (tick < state.CooldownEndTick)
                return false;

            if (!runtime.CanActivateServer(tick, state))
                return false;

            AbilityRuntimeParams p = runtime.EffectiveParams;
            float cooldownOverride = runtime.GetCooldownOverrideOnActivateServer(tick, state);
            float effectiveCooldown = cooldownOverride >= 0f ? cooldownOverride : p.CooldownSeconds;

            switch (def.ResourceMode)
            {
                case AbilityResourceMode.Cooldown:
                    state.CooldownEndTick = effectiveCooldown > 0f ? tick + SecondsToTicks(effectiveCooldown) : 0;
                    break;

                case AbilityResourceMode.Charges:
                    if (state.Charges == 0)
                        return false;
                    state.Charges--;
                    state.CooldownEndTick = tick + SecondsToTicks(Mathf.Max(0.12f, effectiveCooldown));
                    if (state.ChargeRegenEndTick == 0)
                        state.ChargeRegenEndTick = tick + SecondsToTicks(p.ChargeRegenSeconds);
                    break;

                case AbilityResourceMode.Heat:
                    if (state.IsOverheated)
                        return false;
                    float fireInterval = 1f / Mathf.Max(0.5f, p.FireRatePerSecond);
                    state.CooldownEndTick = tick + SecondsToTicks(fireInterval);
                    state.ResourceValue = Mathf.Min(1f, state.ResourceValue + p.HeatPerUse);
                    if (state.ResourceValue >= 1f)
                    {
                        state.IsOverheated = true;
                        state.CooldownEndTick = tick + SecondsToTicks(p.OverheatPenaltySeconds);
                    }
                    break;

                case AbilityResourceMode.UltimateCharge:
                    bool consumeUlt = runtime.ConsumesUltimateChargeOnActivateServer(tick, state);
                    if (consumeUlt && state.ResourceValue < p.UltCost)
                        return false;
                    if (consumeUlt)
                        state.ResourceValue = 0f;
                    state.CooldownEndTick = tick + SecondsToTicks(Mathf.Max(0.2f, effectiveCooldown));
                    break;
            }

            if (IsStealthed && (slotIndex == (int)AbilitySlotType.BasicFire
                || slotIndex == (int)AbilitySlotType.SecondaryFire
                || def is SpatialSwitchAbilitySO))
            {
                BreakStealthFromAttackServer(tick);
            }

            state.FireSequence++;
            Transform socket = _hardpoints.GetSocket(def.HardpointType, state.FireSequence);
            Vector3 origin = socket.position;
            Vector3 aimDir = def.AimMode == AbilityAimMode.CursorAim && _serverAimDirections[slotIndex].sqrMagnitude >= 0.001f
                ? _serverAimDirections[slotIndex].normalized
                : transform.forward;

            runtime.Context.LastClientAimTick = _serverAimTicks[slotIndex] != 0 ? _serverAimTicks[slotIndex] : tick;
            runtime.ExecuteServerActivate(tick, origin, aimDir);
            PlaySlotEffectsObserversRpc((byte)slotIndex, origin, aimDir);
            return true;
        }

        [ServerRpc]
        private void SetSlotHeldServerRpc(byte slotIndex, bool held, Vector3 aimDirection, uint clientAimTick)
        {
            if (slotIndex >= SlotCount) return;
            _serverSlotHeld[slotIndex] = held;
            _serverAimTicks[slotIndex] = clientAimTick;
            if (aimDirection.sqrMagnitude > 0.001f)
                _serverAimDirections[slotIndex] = aimDirection.normalized;
        }

        [ServerRpc]
        private void TriggerSlotPressServerRpc(byte slotIndex, Vector3 aimDirection, uint clientAimTick)
        {
            if (slotIndex >= SlotCount) return;
            _serverSlotPressQueued[slotIndex] = true;
            _serverAimTicks[slotIndex] = clientAimTick;
            if (aimDirection.sqrMagnitude > 0.001f)
                _serverAimDirections[slotIndex] = aimDirection.normalized;
        }

        [ObserversRpc]
        private void PlaySlotEffectsObserversRpc(byte slotIndex, Vector3 origin, Vector3 direction)
        {
            if (slotIndex >= SlotCount) return;
            _runtimes[slotIndex]?.ExecuteClientEffects(origin, direction);
            if (IsOwner)
            {
                string abilityId = _activeDefinitions[slotIndex]?.AbilityId;
                AirCroftGamepadHaptics.PulseForSlot(slotIndex, abilityId);
                AirCroftCameraFeel.TriggerSlotFire(slotIndex, abilityId);
            }
        }

        [ObserversRpc]
        public void PlayWorldPulseObserversRpc(Vector3 worldPos, float expandSpeed, float duration, Color color)
        {
            LocalVisualEffectRunner.SpawnPulse(worldPos, expandSpeed, duration, color);
        }

        [ObserversRpc]
        public void PlayWorldExplosionObserversRpc(Vector3 worldPos, float blastRadius, Color color)
        {
            LocalVisualEffectRunner.SpawnExplosion(worldPos, blastRadius, color, withSmoke: true);
        }

        [ObserversRpc]
        public void PlayWarpRiftObserversRpc(Vector3 worldPos, float radius, Color color)
        {
            LocalVisualEffectRunner.SpawnWarpRift(worldPos, color, radius);
        }

        [ObserversRpc]
        public void PlayPhaseBlinkObserversRpc(Vector3 startPos, Vector3 endPos, Color startColor, Color endColor)
        {
            LocalVisualEffectRunner.SpawnPhaseBlink(startPos, endPos, startColor, endColor);
        }

        [ObserversRpc]
        public void PlaySpatialSwitchObserversRpc(Vector3 posA, Vector3 posB, Color colorA, Color colorB)
        {
            LocalVisualEffectRunner.SpawnSpatialSwitch(posA, posB, colorA, colorB);
        }

        [ObserversRpc]
        public void PlayTemporalRewindObserversRpc(Vector3 fromPos, Vector3 anchorPos, Color colorA, Color colorB)
        {
            LocalVisualEffectRunner.SpawnTemporalRewind(fromPos, anchorPos, colorA, colorB);
        }

        [ObserversRpc]
        public void PlayCloakWaveObserversRpc(Vector3 worldPos, Color color)
        {
            LocalVisualEffectRunner.SpawnCloakWave(worldPos, color);
        }

        [ObserversRpc]
        public void PlayWorldSfxObserversRpc(Vector3 worldPos, byte sfxId, float volume, float minDist, float maxDist)
        {
            AirCroftAudioManager.PlayWorld((AirCroftSfxId)sfxId, worldPos, volume, minDist, maxDist);
        }

        [Server]
        public void SetTemporalAnchorServer(
            Vector3 position,
            Quaternion rotation,
            float speed,
            float health,
            float durationSeconds,
            AbilitySlotType slot,
            float expiryCooldownSeconds)
        {
            if (TimeManager == null)
                return;

            uint ticks = SecondsToTicks(Mathf.Max(0.5f, durationSeconds));
            _temporalAnchor.Value = new TemporalAnchorNetState
            {
                IsActive = true,
                Position = position,
                Rotation = rotation,
                SavedSpeed = speed,
                SavedHealth = health,
                ExpireTick = TimeManager.Tick + ticks,
                SlotIndex = (byte)slot,
                ExpiryCooldownSeconds = Mathf.Max(0f, expiryCooldownSeconds)
            };
        }

        [Server]
        public bool TryConsumeTemporalAnchorServer(out TemporalAnchorNetState anchor)
        {
            anchor = _temporalAnchor.Value;
            if (!anchor.IsActive || TimeManager == null || TimeManager.Tick >= anchor.ExpireTick)
            {
                _temporalAnchor.Value = default;
                anchor = default;
                return false;
            }

            _temporalAnchor.Value = default;
            return true;
        }

        [ServerRpc]
        public void SetManualGuidedTargetServerRpc(NetworkObject targetNob)
        {
            if (NetworkHackingDrone.IsAircraftHacked(_aircraft, out _))
                targetNob = null;

            if (targetNob != null && !targetNob.IsSpawned)
                targetNob = null;

            if (targetNob != null)
            {
                NetworkAircraft targetAc = targetNob.GetComponent<NetworkAircraft>();
                if (targetAc != null && targetAc.OwnerId == OwnerId)
                    targetNob = null;
            }

            CurrentManualGuidedTarget = targetNob;
        }

        [TargetRpc]
        public void NotifyHitConfirmTargetRpc(NetworkConnection conn, bool isKill)
        {
            ConnectionUI.RegisterHitmarker(isKill);
        }

        [TargetRpc]
        public void NotifyKillConfirmTargetRpc(NetworkConnection conn, string victimName, string sourceAbilityId)
        {
            ConnectionUI.RegisterKillConfirm(victimName, sourceAbilityId);
        }

        [TargetRpc]
        public void NotifyCombatBannerTargetRpc(NetworkConnection conn, string message, Color color, float durationSeconds)
        {
            ConnectionUI.ShowCombatBanner(message, color, durationSeconds);
        }

        [Server]
        public void AddUltChargeServer(float amount)
        {
            if (amount <= 0f || IsKamikazeActive || IsStealthed) return;

            for (int i = 0; i < SlotCount && i < _slotStates.Count; i++)
            {
                AbilityDefinitionSO def = _activeDefinitions[i];
                AbilityRuntimeBase runtime = _runtimes[i];
                if (def == null || runtime == null || def.ResourceMode != AbilityResourceMode.UltimateCharge)
                    continue;

                AbilitySlotNetState state = _slotStates[i];
                state.ResourceValue = Mathf.Min(runtime.EffectiveParams.UltCost, state.ResourceValue + amount);
                _slotStates[i] = state;
            }
        }

        [Server]
        public void ResetBasicHeatAndRefreshSecondaryServer()
        {
            int basicIdx = (int)AbilitySlotType.BasicFire;
            if (basicIdx < _slotStates.Count)
            {
                AbilitySlotNetState basic = _slotStates[basicIdx];
                basic.IsOverheated = false;
                basic.ResourceValue = 0f;
                basic.CooldownEndTick = 0;
                _slotStates[basicIdx] = basic;
            }

            int secIdx = (int)AbilitySlotType.SecondaryFire;
            if (secIdx < _slotStates.Count && _activeDefinitions[secIdx] != null && _runtimes[secIdx] != null)
            {
                AbilityDefinitionSO secDef = _activeDefinitions[secIdx];
                AbilitySlotNetState sec = _slotStates[secIdx];
                sec.CooldownEndTick = 0;
                sec.ChargeRegenEndTick = 0;
                sec.IsOverheated = false;
                if (secDef.ResourceMode == AbilityResourceMode.Charges)
                    sec.Charges = (byte)Mathf.Clamp(_runtimes[secIdx].EffectiveParams.MaxCharges, 0, 255);
                else if (secDef.ResourceMode == AbilityResourceMode.Heat)
                    sec.ResourceValue = 0f;
                _slotStates[secIdx] = sec;
            }
        }

        [Server]
        public void ActivateStealthServer(float durationSeconds, float retriggerWindowSeconds, float retriggerFirePauseSeconds = 0.75f)
        {
            if (TimeManager == null)
                return;

            _stealthDurationSeconds = Mathf.Max(1f, durationSeconds);
            _stealthRetriggerWindowSeconds = Mathf.Max(0.5f, retriggerWindowSeconds);
            _stealthRetriggerFirePauseSeconds = Mathf.Clamp(retriggerFirePauseSeconds, 0.2f, 2f);
            _stealthEndTick.Value = TimeManager.Tick + SecondsToTicks(_stealthDurationSeconds);
            _stealthCanRetrigger.Value = true;
            _stealthRetriggerWindowEndTick.Value = 0;
            _stealthRetriggerFirePauseEndTick.Value = 0;
        }

        [Server]
        public void BreakStealthFromAttackServer(uint tick)
        {
            if (!IsStealthed)
                return;

            _stealthEndTick.Value = 0;
            if (_stealthCanRetrigger.Value && TimeManager != null)
                _stealthRetriggerWindowEndTick.Value = tick + SecondsToTicks(_stealthRetriggerWindowSeconds);
            else
                _stealthRetriggerWindowEndTick.Value = 0;
        }

        [Server]
        public void TryRetriggerStealthOnKillServer(uint tick)
        {
            if (!_stealthCanRetrigger.Value || IsStealthed || tick > _stealthRetriggerWindowEndTick.Value)
                return;

            _stealthCanRetrigger.Value = false;
            _stealthRetriggerWindowEndTick.Value = 0;
            _stealthEndTick.Value = tick + SecondsToTicks(_stealthDurationSeconds);
            _stealthRetriggerFirePauseEndTick.Value = tick + SecondsToTicks(_stealthRetriggerFirePauseSeconds);

            // Force-stop current firing briefly so held fire does not immediately break the newly retriggered cloak.
            _serverSlotHeld[(int)AbilitySlotType.BasicFire] = false;
            _serverSlotHeld[(int)AbilitySlotType.SecondaryFire] = false;
            _serverSlotPressQueued[(int)AbilitySlotType.BasicFire] = false;
            _serverSlotPressQueued[(int)AbilitySlotType.SecondaryFire] = false;

            if (_aircraft != null)
            {
                NetworkRocketProjectile.BreakHomingLocksOnServer(_aircraft.NetworkObject);
                PlayWorldPulseObserversRpc(_aircraft.CurrentState.Position, 26f, 0.35f, new Color(0.55f, 0.72f, 1f));
                if (_aircraft.Owner != null && _aircraft.Owner.IsActive)
                {
                    NotifyCombatBannerTargetRpc(
                        _aircraft.Owner,
                        "KILL RETRIGGERED INVISIBILITY!",
                        new Color(0.55f, 0.85f, 1f, 0.95f),
                        1.8f);
                }
            }
        }

        [Server]
        private void ClearStealthServer()
        {
            _stealthEndTick.Value = 0;
            _stealthRetriggerWindowEndTick.Value = 0;
            _stealthRetriggerFirePauseEndTick.Value = 0;
            _stealthCanRetrigger.Value = false;
        }

        [Server]
        public void ActivateKamikazeServer(
            float durationSeconds,
            float impactDamage,
            float blastDamageMax,
            float blastDamageMin,
            float blastRadius,
            float collisionRadius,
            float speedMult,
            float turnMult,
            float rollMult)
        {
            if (_aircraft == null || TimeManager == null)
                return;

            uint endTick = TimeManager.Tick + SecondsToTicks(Mathf.Max(0.5f, durationSeconds));
            _kamikazeEndTick.Value = endTick;
            _kamikazeImpactDamage = Mathf.Max(1f, impactDamage);
            _kamikazeBlastDamageMax = Mathf.Max(1f, blastDamageMax);
            _kamikazeBlastDamageMin = Mathf.Max(0f, blastDamageMin);
            _kamikazeBlastRadius = Mathf.Max(10f, blastRadius);
            _kamikazeCollisionRadius = Mathf.Max(4f, collisionRadius);

            _aircraft.AddOrRefreshFlightModifier(FlightModifier.Create(
                "ultimate_kamikaze",
                speedMult,
                turnMult,
                rollMult,
                endTick));
            NetworkRocketProjectile.BreakHomingLocksOnServer(_aircraft.NetworkObject);
            PlayWorldPulseObserversRpc(_aircraft.CurrentState.Position, 48f, 0.42f, new Color(1f, 0.45f, 0.12f));
            PlayWorldSfxObserversRpc(_aircraft.CurrentState.Position, (byte)AirCroftSfxId.KamikazeIgnite, 0.96f, 45f, 1100f);
        }

        [Server]
        public void DetonateKamikazeServer(NetworkAircraft directHitTarget)
        {
            if (_aircraft == null)
                return;

            Vector3 center = _aircraft.CurrentState.Position;
            _aircraft.RemoveFlightModifier("ultimate_kamikaze");
            _health?.GrantTemporaryProtectionServer(0.4f);

            string sourceId = _activeDefinitions[(int)AbilitySlotType.Ultimate] != null
                ? _activeDefinitions[(int)AbilitySlotType.Ultimate].AbilityId
                : "ult_kamikaze";

            if (directHitTarget != null)
            {
                NetworkAircraftHealth directHp = directHitTarget.GetComponent<NetworkAircraftHealth>();
                directHp?.TakeDamageServer(new DamageInfo
                {
                    Amount = _kamikazeImpactDamage,
                    AttackerConnection = _aircraft.Owner,
                    AttackerClientId = _aircraft.OwnerId,
                    AttackerName = _aircraft.PlayerName,
                    SourceAbilityId = sourceId,
                    HitPoint = center,
                    IsSplash = false
                });
            }

            float radius = _kamikazeBlastRadius;
            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft other = NetworkAircraft.ActiveAircraft[i];
                if (other == null || other == _aircraft || other == directHitTarget)
                    continue;

                NetworkAircraftHealth otherHp = other.GetComponent<NetworkAircraftHealth>();
                if (otherHp == null || !otherHp.IsAlive)
                    continue;

                float dist = Vector3.Distance(center, other.CurrentState.Position);
                if (dist > radius)
                    continue;

                float t = Mathf.Clamp01(dist / radius);
                float scaledDmg = Mathf.Lerp(_kamikazeBlastDamageMax, _kamikazeBlastDamageMin, t);
                otherHp.TakeDamageServer(new DamageInfo
                {
                    Amount = scaledDmg,
                    AttackerConnection = _aircraft.Owner,
                    AttackerClientId = _aircraft.OwnerId,
                    AttackerName = _aircraft.PlayerName,
                    SourceAbilityId = sourceId,
                    HitPoint = center,
                    IsSplash = true
                });
            }

            NetworkRocketProjectile.ClearEnemyProjectilesInRadiusServer(center, radius * 0.55f, _aircraft.OwnerId);
            NetworkHoloClone.ClearEnemyClonesInRadiusServer(center, radius * 0.65f, _aircraft.OwnerId);
            PlayWorldExplosionObserversRpc(center, Mathf.Clamp(radius * 0.42f, 28f, 72f), new Color(1f, 0.38f, 0.08f));

            // Clear Kamikaze flag AFTER resolving damage so direct/blast kills do not feed Ult charge mid-form.
            _kamikazeEndTick.Value = 0;

            int ultIdx = (int)AbilitySlotType.Ultimate;
            if (ultIdx < _slotStates.Count && TimeManager != null)
            {
                AbilitySlotNetState s = _slotStates[ultIdx];
                s.CooldownEndTick = TimeManager.Tick + SecondsToTicks(0.8f);
                _slotStates[ultIdx] = s;
            }
        }

        [Server]
        public void ResetSlotsOnRespawnServer()
        {
            CurrentManualGuidedTarget = null;
            _temporalAnchor.Value = default;
            ClearStealthServer();
            _kamikazeEndTick.Value = 0;
            _aircraft?.RemoveFlightModifier("ultimate_kamikaze");

            bool swappedAny = false;
            for (int i = 0; i < SlotCount && i < _pendingRespawnAbilityIds.Count; i++)
            {
                string queuedId = _pendingRespawnAbilityIds[i];
                if (string.IsNullOrEmpty(queuedId))
                    continue;

                _pendingRespawnAbilityIds[i] = string.Empty;
                AbilityDefinitionSO def = ResolveDefinitionById(i, queuedId);
                if (def != null && ServerSwapSlotAbility((AbilitySlotType)i, def))
                    swappedAny = true;
            }

            if (swappedAny && _aircraft != null && _aircraft.Owner != null && _aircraft.Owner.IsActive)
            {
                NotifyCombatBannerTargetRpc(
                    _aircraft.Owner,
                    "RESPAWN LOADOUT APPLIED!",
                    new Color(0.38f, 0.94f, 0.55f, 0.95f),
                    2.0f);
            }

            for (int i = 0; i < SlotCount && i < _slotStates.Count; i++)
            {
                AbilityDefinitionSO def = _activeDefinitions[i];
                if (def == null) continue;

                AbilitySlotNetState state = _slotStates[i];
                state.CooldownEndTick = 0;
                state.ChargeRegenEndTick = 0;
                state.IsOverheated = false;
                if (def.ResourceMode == AbilityResourceMode.Heat)
                    state.ResourceValue = 0f;
                if (def.ResourceMode == AbilityResourceMode.Charges)
                    state.Charges = (byte)Mathf.Clamp(def.BaseParams.MaxCharges, 0, 255);

                _serverSlotHeld[i] = false;
                _serverSlotPressQueued[i] = false;
                _slotStates[i] = state;
            }
        }

        [ServerRpc]
        public void QueueNextRespawnAbilityServerRpc(byte slotIndex, string abilityId)
        {
            if (slotIndex >= SlotCount || slotIndex >= _pendingRespawnAbilityIds.Count)
                return;

            if (string.IsNullOrEmpty(abilityId))
            {
                _pendingRespawnAbilityIds[slotIndex] = string.Empty;
                return;
            }

            AbilitySlotType slot = (AbilitySlotType)slotIndex;
            AbilityDefinitionSO def = ResolveDefinitionById(slotIndex, abilityId);
            if (def == null || !def.IsCompatibleWith(slot))
                return;

            AbilityDefinitionSO currentDef = _activeDefinitions[slotIndex];
            _pendingRespawnAbilityIds[slotIndex] = (currentDef != null && currentDef.AbilityId == def.AbilityId)
                ? string.Empty
                : def.AbilityId;
        }

        [ServerRpc]
        public void ClearPendingRespawnAbilitiesServerRpc()
        {
            for (int i = 0; i < _pendingRespawnAbilityIds.Count; i++)
                _pendingRespawnAbilityIds[i] = string.Empty;
        }

        public string GetPendingRespawnAbilityId(int index)
        {
            return (index >= 0 && index < _pendingRespawnAbilityIds.Count) ? _pendingRespawnAbilityIds[index] : string.Empty;
        }

        public bool HasAnyPendingRespawnSwaps()
        {
            for (int i = 0; i < _pendingRespawnAbilityIds.Count; i++)
            {
                if (!string.IsNullOrEmpty(_pendingRespawnAbilityIds[i]))
                    return true;
            }
            return false;
        }

        [ServerRpc]
        public void RequestSwapSlotAbilityServerRpc(byte slotIndex, string abilityId)
        {
            if (slotIndex >= SlotCount || string.IsNullOrEmpty(abilityId))
                return;

            // Allow instant sync only during initial spawn from Hangar Lobby (never mid-flight without dying).
            // Mid-match changes must be queued via QueueRespawnAbilityServerRpc (ESC Pause Menu) for next respawn.
            if (TimeManager != null && _initialSpawnSyncEndTick > 0 && TimeManager.Tick > _initialSpawnSyncEndTick)
                return;

            AbilitySlotType slot = (AbilitySlotType)slotIndex;
            AbilityDefinitionSO def = ResolveDefinitionById(slotIndex, abilityId);
            if (def != null)
                ServerSwapSlotAbility(slot, def);
        }

        /// <summary>
        /// Server-authoritative runtime ability swap (used by evolution/override cards or loadout pickups).
        /// </summary>
        [Server]
        public bool ServerSwapSlotAbility(AbilitySlotType slot, AbilityDefinitionSO newAbility)
        {
            int index = (int)slot;
            if (index < 0 || index >= SlotCount || newAbility == null)
                return false;

            if (!newAbility.IsCompatibleWith(slot))
                return false;

            if (slot == AbilitySlotType.Tactical)
                _temporalAnchor.Value = default;
            if (slot == AbilitySlotType.Ultimate)
            {
                ClearStealthServer();
                if (IsKamikazeActive)
                {
                    _kamikazeEndTick.Value = 0;
                    _aircraft?.RemoveFlightModifier("ultimate_kamikaze");
                }
            }

            BuildSlotRuntime(index, newAbility);
            if (index < _slotStates.Count)
                _slotStates[index] = CreateInitialNetState(newAbility);

            return true;
        }

        public AbilityDefinitionSO GetSlotDefinition(int index)
        {
            return (index >= 0 && index < SlotCount) ? _activeDefinitions[index] : null;
        }

        public AbilityRuntimeBase GetSlotRuntime(int index)
        {
            return (index >= 0 && index < SlotCount) ? _runtimes[index] : null;
        }

        public AbilitySlotNetState GetSlotNetState(int index)
        {
            return (index >= 0 && index < _slotStates.Count) ? _slotStates[index] : default;
        }

        public float GetCooldownRemainingSeconds(int index)
        {
            if (index < 0 || index >= _slotStates.Count)
                return 0f;

            return RemainingSecondsForTick(_slotStates[index].CooldownEndTick);
        }

        public float GetChargeRegenRemainingSeconds(int index)
        {
            if (index < 0 || index >= _slotStates.Count)
                return 0f;

            return RemainingSecondsForTick(_slotStates[index].ChargeRegenEndTick);
        }

        private float RemainingSecondsForTick(uint endTick)
        {
            if (TimeManager == null || endTick == 0)
                return 0f;

            uint nowTick = TimeManager.Tick;
            if (endTick <= nowTick)
                return 0f;

            return (float)((endTick - nowTick) * TimeManager.TickDelta);
        }

        private void OnSlotStatesChanged(SyncListOperation op, int index, AbilitySlotNetState oldItem, AbilitySlotNetState newItem, bool asServer)
        {
            if (asServer || index < 0 || index >= SlotCount)
                return;

            if (op == SyncListOperation.Add || op == SyncListOperation.Set || op == SyncListOperation.Insert)
                SyncClientRuntimeFromNetState(index, newItem);
        }

        private void SyncClientRuntimeFromNetState(int index, AbilitySlotNetState netState)
        {
            if (string.IsNullOrEmpty(netState.AbilityId))
            {
                BuildSlotRuntime(index, null);
                return;
            }

            if (_activeDefinitions[index] != null && _activeDefinitions[index].AbilityId == netState.AbilityId && _runtimes[index] != null)
                return;

            AbilityDefinitionSO resolved = ResolveDefinitionById(index, netState.AbilityId);
            BuildSlotRuntime(index, resolved);
        }

        private AbilityDefinitionSO ResolveDefinitionById(int slotIndex, string abilityId)
        {
            if (_abilityRegistry != null && _abilityRegistry.TryGetAbility(abilityId, out AbilityDefinitionSO fromRegistry))
                return fromRegistry;

            AbilityDefinitionSO[] localDefaults = { _basicFireSlot, _secondaryFireSlot, _tacticalSlot, _ultimateSlot };
            for (int i = 0; i < localDefaults.Length; i++)
            {
                if (localDefaults[i] != null && localDefaults[i].AbilityId == abilityId)
                    return localDefaults[i];
            }

            return slotIndex >= 0 && slotIndex < localDefaults.Length ? localDefaults[slotIndex] : null;
        }

        private void BuildSlotRuntime(int slotIndex, AbilityDefinitionSO def)
        {
            _activeDefinitions[slotIndex] = def;
            if (def == null)
            {
                _runtimes[slotIndex] = null;
                return;
            }

            AbilityRuntimeBase runtime = def.CreateRuntime();
            AbilityContext ctx = new AbilityContext(_aircraft, _hardpoints, this, _targetLock, (AbilitySlotType)slotIndex);
            runtime.Initialize(def, ctx);
            _runtimes[slotIndex] = runtime;
        }

        private static AbilitySlotNetState CreateInitialNetState(AbilityDefinitionSO def)
        {
            if (def == null)
                return default;

            return new AbilitySlotNetState
            {
                AbilityId = def.AbilityId,
                CooldownEndTick = 0,
                ChargeRegenEndTick = 0,
                Charges = (byte)Mathf.Clamp(def.BaseParams.MaxCharges, 0, 255),
                ResourceValue = 0f,
                IsOverheated = false,
                FireSequence = 0
            };
        }

        private uint SecondsToTicks(float seconds)
        {
            if (seconds <= 0f || TimeManager == null)
                return 0;
            return (uint)Mathf.Max(1, Mathf.CeilToInt(seconds / (float)TimeManager.TickDelta));
        }
    }
}
