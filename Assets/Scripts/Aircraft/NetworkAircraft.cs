using System.Collections.Generic;
using AirCroft.Abilities;
using AirCroft.Audio;
using AirCroft.Combat;
using AirCroft.Networking;
using FishNet.Object;
using FishNet.Object.Prediction;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using FishNet.Utility.Template;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Networked aircraft controller using FishNet prediction ([Replicate] + [Reconcile]).
    /// Exposes live mouse-aim deadzone and turn smoothing values in the Inspector for playtesting.
    /// </summary>
    public class NetworkAircraft : TickNetworkBehaviour
    {
        public struct ReplicateData : IReplicateData
        {
            public Vector3 AimDirection;
            public float ThrottleInput;
            public float RollInput;
            private uint _tick;

            public ReplicateData(Vector3 aimDirection, float throttleInput, float rollInput)
            {
                AimDirection = aimDirection;
                ThrottleInput = throttleInput;
                RollInput = rollInput;
                _tick = 0;
            }

            public void Dispose() { }
            public uint GetTick() => _tick;
            public void SetTick(uint value) => _tick = value;
        }

        public struct ReconcileData : IReconcileData
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 AngularVelocity;
            public float Speed;
            public float Throttle;
            public float ManualRollCooldown;
            private uint _tick;

            public ReconcileData(AircraftFlightState state)
            {
                Position = state.Position;
                Rotation = state.Rotation;
                AngularVelocity = state.AngularVelocity;
                Speed = state.Speed;
                Throttle = state.Throttle;
                ManualRollCooldown = state.ManualRollCooldown;
                _tick = 0;
            }

            public void Dispose() { }
            public uint GetTick() => _tick;
            public void SetTick(uint value) => _tick = value;
        }

        public static NetworkAircraft LocalPlayer { get; private set; }
        public static readonly List<NetworkAircraft> ActiveAircraft = new();

        private readonly SyncVar<string> _playerName = new SyncVar<string>();
        private readonly SyncList<FlightModifier> _flightModifiers = new SyncList<FlightModifier>();

        [Header("Configuration")]
        [SerializeField] private AircraftStatsSO _stats;
        [SerializeField] private Transform _visualRoot;

        [Header("Mouse Aim & Turn Tuning (Live Playtest)")]
        [Tooltip("Center screen radius (fraction of screen height) where the aircraft stops turning.")]
        [Range(0f, 0.25f)]
        [SerializeField] private float _aimDeadzone = 0.06f;

        [Tooltip("How smoothly the aircraft eases into and out of turns (lower = smoother/heavier, higher = snappier).")]
        [Range(1f, 25f)]
        [SerializeField] private float _turnSmoothness = 6f;

        [Tooltip("Maximum pitch/yaw turn speed (degrees/sec) when steering far from the nose.")]
        [Range(15f, 180f)]
        [SerializeField] private float _maxTurnSpeedDeg = 75f;

        [Tooltip("Aim angle (degrees) at which full turn speed is reached; smaller angles ease proportionally.")]
        [Range(5f, 60f)]
        [SerializeField] private float _turnRampAngleDeg = 22f;

        public AircraftStatsSO Stats => _stats;
        public Transform VisualTarget => _visualRoot != null ? _visualRoot : transform;
        public AircraftFlightState CurrentState => _state;
        public string PlayerName => string.IsNullOrEmpty(_playerName.Value) ? $"Pilot-{OwnerId}" : _playerName.Value;
        public float AimDeadzone => _aimDeadzone;
        public Vector2 CursorScreenPos { get; private set; }
        public Vector3 AimWorldPoint { get; private set; }
        public Vector3 CurrentAimDirection { get; private set; } = Vector3.forward;
        public bool HasValidCursorAim { get; private set; }
        public bool IsInsideDeadzone { get; private set; }
        public bool IsFreeAiming { get; private set; }

        public bool IsStealthed => _loadout != null && _loadout.IsStealthed;
        public bool IsKamikazeActive => _loadout != null && _loadout.IsKamikazeActive;
        public bool IsEmpShocked => HasFlightModifier("emp_shock");
        public float StealthRemainingSeconds => _loadout != null ? _loadout.StealthRemainingSeconds : 0f;
        public float KamikazeRemainingSeconds => _loadout != null ? _loadout.KamikazeRemainingSeconds : 0f;

        public void SetFreeAimActive(bool active) => IsFreeAiming = active;

        private AircraftFlightState _state;
        private ReplicateData _lastTickedReplicateData;
        private Camera _localCamera;
        private NetworkAircraftHealth _health;
        private AircraftRollbackHistory _rollbackHistory;
        private NetworkAbilityLoadout _loadout;
        private Renderer[] _visualRenderers;
        private Material[][] _originalSharedMaterials;
        private Material[][] _stealthOverrideArrays;
        private Material[][] _kamikazeOverrideArrays;
        private TrailRenderer[] _trails;
        private bool _announcedJoin;
        private int _appliedVisualMode = -1;
        private bool _appliedHiddenState;
        private float _cobraSavedSpeed = -1f;

        private static Material s_cachedStealthMat;
        private static Material s_cachedKamikazeMat;
        private static bool s_abilityMatsLoaded;

        private void Awake()
        {
            _health = GetComponent<NetworkAircraftHealth>();
            _rollbackHistory = GetComponent<AircraftRollbackHistory>();
            _loadout = GetComponent<NetworkAbilityLoadout>();
            _visualRenderers = VisualTarget != null ? VisualTarget.GetComponentsInChildren<Renderer>(true) : null;
            _trails = GetComponentsInChildren<TrailRenderer>(true);
            CacheOriginalMaterials();
            if (GetComponent<AircraftThrusterVfx>() == null)
                gameObject.AddComponent<AircraftThrusterVfx>();
            if (GetComponent<AircraftEngineAudio>() == null)
                gameObject.AddComponent<AircraftEngineAudio>();
            SetTickCallbacks(TickCallback.Tick | TickCallback.PostTick);
            _playerName.OnChange += OnPlayerNameChanged;
            InitializeStateFromTransform();
        }

        private void Update()
        {
            if (!IsSpawned)
                return;

            bool hideFromViewer = IsStealthed && !IsOwner;
            int desiredMode = IsKamikazeActive ? 2 : ((IsStealthed && IsOwner) ? 1 : 0);
            if (desiredMode != _appliedVisualMode || hideFromViewer != _appliedHiddenState)
                ApplyStealthVisuals();
        }

        private void OnDestroy()
        {
            _playerName.OnChange -= OnPlayerNameChanged;
            ActiveAircraft.Remove(this);
        }

        [ContextMenu("Load Tuning From Stats Asset")]
        public void LoadTuningFromStats()
        {
            if (_stats == null) return;
            _aimDeadzone = _stats.AimDeadzone;
            _turnSmoothness = _stats.TurnSmoothness;
            _maxTurnSpeedDeg = _stats.MaxTurnSpeedDeg;
            _turnRampAngleDeg = _stats.TurnRampAngleDeg;
        }

        [ContextMenu("Save Tuning To Stats Asset")]
        public void SaveTuningToStats()
        {
            if (_stats == null) return;
            _stats.AimDeadzone = _aimDeadzone;
            _stats.TurnSmoothness = _turnSmoothness;
            _stats.MaxTurnSpeedDeg = _maxTurnSpeedDeg;
            _stats.TurnRampAngleDeg = _turnRampAngleDeg;
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(_stats);
#endif
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            if (!ActiveAircraft.Contains(this))
                ActiveAircraft.Add(this);
            InitializeStateFromTransform();
            UpdateObjectDisplayName();
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            ActiveAircraft.Remove(this);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (string.IsNullOrEmpty(_playerName.Value))
                _playerName.Value = $"Pilot-{OwnerId}";
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            UpdateObjectDisplayName();
            if (IsOwner)
            {
                RegisterAsLocalPlayer();
                RequestSetPlayerNameServerRpc(ConnectionUI.LocalPlayerName);
            }
        }

        public override void OnOwnershipClient(FishNet.Connection.NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            if (IsOwner)
            {
                RegisterAsLocalPlayer();
                RequestSetPlayerNameServerRpc(ConnectionUI.LocalPlayerName);
            }
            else if (LocalPlayer == this)
            {
                LocalPlayer = null;
            }
        }

        [ServerRpc]
        private void RequestSetPlayerNameServerRpc(string requestedName)
        {
            _playerName.Value = SanitizePlayerName(requestedName);
            if (!_announcedJoin)
            {
                _announcedJoin = true;
                NetworkMatchFeed feed = FindFirstObjectByType<NetworkMatchFeed>();
                feed?.BroadcastSystemMessageServer($"{_playerName.Value} joined the airspace", NetworkMatchFeed.FeedCategory.System);
            }
        }

        private void OnPlayerNameChanged(string prev, string next, bool asServer)
        {
            UpdateObjectDisplayName();
        }

        private void UpdateObjectDisplayName()
        {
            gameObject.name = $"Aircraft_{PlayerName}";
        }

        private string SanitizePlayerName(string rawName)
        {
            if (string.IsNullOrWhiteSpace(rawName))
                return $"Pilot-{OwnerId}";

            string trimmed = rawName.Trim();
            if (trimmed.Length > 18)
                trimmed = trimmed.Substring(0, 18).Trim();

            return string.IsNullOrEmpty(trimmed) ? $"Pilot-{OwnerId}" : trimmed;
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (LocalPlayer == this)
                LocalPlayer = null;
        }

        private void RegisterAsLocalPlayer()
        {
            LocalPlayer = this;
            CursorScreenPos = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            CurrentAimDirection = transform.forward;

            AircraftChaseCamera chaseCam = FindFirstObjectByType<AircraftChaseCamera>();
            if (chaseCam != null)
            {
                chaseCam.SetTarget(this);
                _localCamera = chaseCam.CameraComponent;
            }
            else
            {
                _localCamera = Camera.main;
            }
        }

        private void InitializeStateFromTransform()
        {
            float startThrottle = _stats != null ? _stats.DefaultThrottle : 0.55f;
            float startSpeed = _stats != null
                ? Mathf.Lerp(_stats.MinSpeed, _stats.MaxSpeed, startThrottle)
                : 55f;

            _state = new AircraftFlightState
            {
                Position = transform.position,
                Rotation = transform.rotation,
                AngularVelocity = Vector3.zero,
                Speed = startSpeed,
                Throttle = startThrottle,
                ManualRollCooldown = 0f
            };
        }

        protected override void TimeManager_OnTick()
        {
            PerformReplicate(BuildMoveData());
        }

        protected override void TimeManager_OnPostTick()
        {
            if (IsServerStarted && _rollbackHistory != null)
                _rollbackHistory.RecordSnapshot(TimeManager.Tick, _state.Position, _state.Rotation);
            CreateReconcile();
        }

        private ReplicateData BuildMoveData()
        {
            if (!IsOwner)
                return default;

            Vector3 fallbackForward = _state.Rotation * Vector3.forward;

            if (!Application.isFocused || _stats == null || (_health != null && !_health.IsAlive) || ConnectionUI.IsTypingChat || ConnectionUI.IsPauseMenuOpen)
            {
                IsInsideDeadzone = true;
                CurrentAimDirection = fallbackForward;
                return new ReplicateData(fallbackForward, 0f, 0f);
            }

            AirCroftInput.Poll();

            float throttleInput = 0f;
            float rollInput = 0f;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed) throttleInput += 1f;
                if (kb.sKey.isPressed) throttleInput -= 1f;

                if (kb.aKey.isPressed) rollInput -= 1f;
                if (kb.dKey.isPressed) rollInput += 1f;
            }

            throttleInput = Mathf.Clamp(throttleInput + AirCroftInput.GetGamepadThrottleInput(), -1f, 1f);
            rollInput = Mathf.Clamp(rollInput + AirCroftInput.GetGamepadRollInput(IsFreeAiming), -1f, 1f);

            Vector3 aimDirection;
            if (IsFreeAiming)
            {
                HasValidCursorAim = false;
                IsInsideDeadzone = true;
                CurrentAimDirection = fallbackForward;
                aimDirection = fallbackForward;
            }
            else if (AirCroftInput.IsGamepadActive)
            {
                aimDirection = ComputeGamepadAimDirection(fallbackForward);
            }
            else
            {
                aimDirection = ComputeMouseAimDirection(fallbackForward);
            }
            return new ReplicateData(aimDirection, throttleInput, rollInput);
        }

        private Vector3 ComputeGamepadAimDirection(Vector3 fallbackForward)
        {
            if (_localCamera == null)
                _localCamera = Camera.main;

            Vector2 stick = AirCroftInput.GetSteerStick();
            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

            if (stick.sqrMagnitude < 0.0001f)
            {
                IsInsideDeadzone = true;
                AimWorldPoint = _state.Position + fallbackForward * _stats.AimProjectionDistance;
                CurrentAimDirection = fallbackForward;
                CursorScreenPos = screenCenter;
                HasValidCursorAim = Screen.width > 0 && Screen.height > 0;
                return fallbackForward;
            }

            IsInsideDeadzone = false;

            float maxConeDeg = Mathf.Max(_stats.TurnRampAngleDeg * 1.15f, 38f);
            float yawDeg = stick.x * maxConeDeg;
            float pitchSign = AirCroftInput.InvertPitchY ? 1f : -1f;
            float pitchDeg = stick.y * pitchSign * maxConeDeg;

            Vector3 refUp = _localCamera != null ? _localCamera.transform.up : (_state.Rotation * Vector3.up);
            Vector3 refRight = _localCamera != null ? _localCamera.transform.right : (_state.Rotation * Vector3.right);
            if (refUp.sqrMagnitude < 0.001f) refUp = Vector3.up;
            if (refRight.sqrMagnitude < 0.001f) refRight = Vector3.right;

            Quaternion steerRot = Quaternion.AngleAxis(yawDeg, refUp.normalized) * Quaternion.AngleAxis(pitchDeg, refRight.normalized);
            Vector3 aimDir = (steerRot * fallbackForward).normalized;

            AimWorldPoint = _state.Position + aimDir * _stats.AimProjectionDistance;
            CurrentAimDirection = aimDir;

            if (_localCamera != null && Screen.width > 0 && Screen.height > 0)
            {
                Vector3 sp = _localCamera.WorldToScreenPoint(AimWorldPoint);
                if (sp.z > 0f)
                {
                    CursorScreenPos = new Vector2(Mathf.Clamp(sp.x, 0f, Screen.width), Mathf.Clamp(sp.y, 0f, Screen.height));
                    HasValidCursorAim = true;
                }
                else
                {
                    CursorScreenPos = screenCenter;
                    HasValidCursorAim = true;
                }
            }
            else
            {
                CursorScreenPos = screenCenter;
                HasValidCursorAim = false;
            }

            return aimDir;
        }

        private Vector3 ComputeMouseAimDirection(Vector3 fallbackForward)
        {
            if (_localCamera == null)
                _localCamera = Camera.main;

            Mouse mouse = Mouse.current;
            if (mouse == null || _localCamera == null || Screen.width <= 0 || Screen.height <= 0)
            {
                HasValidCursorAim = false;
                IsInsideDeadzone = true;
                return fallbackForward;
            }

            Vector2 mousePos = mouse.position.ReadValue();
            mousePos.x = Mathf.Clamp(mousePos.x, 0f, Screen.width);
            mousePos.y = Mathf.Clamp(mousePos.y, 0f, Screen.height);
            CursorScreenPos = mousePos;
            HasValidCursorAim = true;

            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float minDim = Mathf.Max(1f, Mathf.Min(Screen.width, Screen.height));
            Vector2 deltaFromCenter = mousePos - screenCenter;
            float normalizedOffset = deltaFromCenter.magnitude / minDim;

            if (normalizedOffset <= _aimDeadzone)
            {
                IsInsideDeadzone = true;
                AimWorldPoint = _state.Position + fallbackForward * _stats.AimProjectionDistance;
                CurrentAimDirection = fallbackForward;
                return fallbackForward;
            }

            IsInsideDeadzone = false;

            // Remap past the deadzone edge so turning starts smoothly from zero instead of jumping.
            float remappedOffset = (normalizedOffset - _aimDeadzone) / Mathf.Max(0.0001f, 1f - _aimDeadzone);
            float curvedOffset = Mathf.Lerp(remappedOffset * remappedOffset, remappedOffset, 0.55f);
            Vector2 effectiveScreenPos = screenCenter + deltaFromCenter.normalized * (curvedOffset * minDim);

            // Cancel camera-to-nose vertical parallax so screen center aligns with straight flight.
            Ray centerRay = _localCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Ray effectiveRay = _localCamera.ScreenPointToRay(effectiveScreenPos);
            Quaternion parallaxCorrection = Quaternion.FromToRotation(centerRay.direction, fallbackForward);
            Vector3 aimDir = (parallaxCorrection * effectiveRay.direction).normalized;

            AimWorldPoint = _state.Position + aimDir * _stats.AimProjectionDistance;
            CurrentAimDirection = aimDir;
            return aimDir;
        }

        public override void CreateReconcile()
        {
            PerformReconcile(new ReconcileData(_state));
        }

        [Replicate]
        private void PerformReplicate(ReplicateData rd, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
        {
            if (_stats == null || (_health != null && !_health.IsAlive))
                return;

            float dt = (float)TimeManager.TickDelta;

            if (!IsServerStarted && !IsOwner)
            {
                if (state.ContainsTicked())
                {
                    _lastTickedReplicateData = rd;
                }
                else if (state.IsFuture())
                {
                    if (rd.GetTick() - _lastTickedReplicateData.GetTick() <= 2)
                        rd = _lastTickedReplicateData;
                    else
                        rd = new ReplicateData(_state.Rotation * Vector3.forward, 0f, 0f);
                }
            }

            if (IsServerStarted)
                PruneExpiredModifiers(rd.GetTick());

            Vector3 prevPosition = _state.Position;
            FlightModifier activeModifiers = GetCombinedModifier(rd.GetTick());

            _state = AircraftFlightMath.Step(
                _state,
                _stats,
                rd.AimDirection,
                rd.ThrottleInput,
                rd.RollInput,
                dt,
                _maxTurnSpeedDeg,
                _turnSmoothness,
                _turnRampAngleDeg,
                activeModifiers);

            ApplyStateToTransform();

            if (IsServerStarted && !state.ContainsReplayed())
                CheckEnvironmentCollisionServer(prevPosition, _state.Position);
        }

        [Server]
        private void CheckEnvironmentCollisionServer(Vector3 prevPos, Vector3 nextPos)
        {
            if (_stats == null || !_stats.EnableEnvironmentCollision || _health == null || !_health.IsAlive)
                return;

            float radius = Mathf.Clamp(_stats.EnvironmentCollisionRadius, 0.8f, 6f);
            int envMask = AirCroftLayers.EnvironmentMask;
            Vector3 delta = nextPos - prevPos;
            float dist = delta.magnitude;

            bool crashed = false;
            Vector3 impactPoint = nextPos;

            if (dist > 0.0001f)
            {
                if (Physics.SphereCast(prevPos, radius, delta / dist, out RaycastHit hit, dist, envMask, QueryTriggerInteraction.Ignore))
                {
                    crashed = true;
                    impactPoint = hit.distance > 0.0001f ? hit.point : prevPos;
                }
            }

            if (!crashed && Physics.CheckSphere(nextPos, radius * 0.85f, envMask, QueryTriggerInteraction.Ignore))
            {
                crashed = true;
                impactPoint = nextPos;
            }

            if (!crashed)
                return;

            _state.Position = impactPoint;
            ApplyStateToTransform();

            if (IsKamikazeActive && _loadout != null)
            {
                // Slamming into a building/ground during Kamikaze detonates the massive Kamikaze AoE blast AND kills/respawns the pilot.
                _loadout.DetonateKamikazeServer(null);
                _health.KillByEnvironmentServer(impactPoint, "KAMIKAZE IMPACT", spawnDefaultExplosion: false);
            }
            else
            {
                _health.KillByEnvironmentServer(impactPoint, "TERRAIN IMPACT", spawnDefaultExplosion: true);
            }
        }

        [Server]
        public void ServerTeleport(Vector3 position, Quaternion rotation, float speedOverride = -1f, bool clearAngularVelocity = false)
        {
            _state.Position = position;
            _state.Rotation = Quaternion.Normalize(rotation);
            bool hasSpeedOverride = speedOverride > 0f;
            if (hasSpeedOverride)
                _state.Speed = speedOverride;
            if (clearAngularVelocity)
                _state.AngularVelocity = Vector3.zero;

            CurrentAimDirection = _state.Rotation * Vector3.forward;
            ApplyStateToTransform();
            ClearTrails();
            TeleportObserversRpc(_state.Position, _state.Rotation, _state.Speed, hasSpeedOverride, clearAngularVelocity);
        }

        [ObserversRpc]
        private void TeleportObserversRpc(Vector3 position, Quaternion rotation, float speed, bool hasSpeedOverride, bool clearAngularVelocity)
        {
            if (!IsServerStarted)
            {
                _state.Position = position;
                _state.Rotation = Quaternion.Normalize(rotation);
                if (hasSpeedOverride)
                    _state.Speed = speed;
                if (clearAngularVelocity)
                    _state.AngularVelocity = Vector3.zero;
                CurrentAimDirection = _state.Rotation * Vector3.forward;
                ApplyStateToTransform();
            }
            ClearTrails();
        }

        private void CacheOriginalMaterials()
        {
            if (_visualRenderers == null || _visualRenderers.Length == 0)
                return;

            EnsureAbilityShaderMaterials();
            int len = _visualRenderers.Length;
            _originalSharedMaterials = new Material[len][];
            _stealthOverrideArrays = new Material[len][];
            _kamikazeOverrideArrays = new Material[len][];

            for (int i = 0; i < len; i++)
            {
                Renderer r = _visualRenderers[i];
                if (r == null || r is TrailRenderer)
                    continue;

                Material[] orig = r.sharedMaterials;
                _originalSharedMaterials[i] = orig;

                if (orig != null && orig.Length > 0)
                {
                    if (s_cachedStealthMat != null)
                    {
                        Material[] sArr = new Material[orig.Length];
                        for (int m = 0; m < orig.Length; m++) sArr[m] = s_cachedStealthMat;
                        _stealthOverrideArrays[i] = sArr;
                    }
                    if (s_cachedKamikazeMat != null)
                    {
                        Material[] kArr = new Material[orig.Length];
                        for (int m = 0; m < orig.Length; m++) kArr[m] = s_cachedKamikazeMat;
                        _kamikazeOverrideArrays[i] = kArr;
                    }
                }
            }
        }

        private static void EnsureAbilityShaderMaterials()
        {
            if (s_abilityMatsLoaded)
                return;

            s_abilityMatsLoaded = true;
            s_cachedStealthMat = Resources.Load<Material>("VFX/AirCroft_StealthCloak");
            if (s_cachedStealthMat == null)
            {
                Shader sh = Shader.Find("AirCroft/StealthCloak");
                if (sh != null) s_cachedStealthMat = new Material(sh);
            }

            s_cachedKamikazeMat = Resources.Load<Material>("VFX/AirCroft_Kamikaze");
            if (s_cachedKamikazeMat == null)
            {
                Shader sh = Shader.Find("AirCroft/Kamikaze");
                if (sh != null) s_cachedKamikazeMat = new Material(sh);
            }
        }

        public void ApplyStealthVisuals()
        {
            bool hideFromViewer = IsStealthed && !IsOwner;
            int desiredMode = IsKamikazeActive ? 2 : ((IsStealthed && IsOwner) ? 1 : 0);
            _appliedHiddenState = hideFromViewer;
            _appliedVisualMode = desiredMode;

            if (_visualRenderers != null)
            {
                for (int i = 0; i < _visualRenderers.Length; i++)
                {
                    Renderer r = _visualRenderers[i];
                    if (r == null || r is TrailRenderer)
                        continue;

                    r.enabled = !hideFromViewer;
                    if (!hideFromViewer && _originalSharedMaterials != null && i < _originalSharedMaterials.Length)
                    {
                        Material[] targetMats = desiredMode == 2 && _kamikazeOverrideArrays != null && _kamikazeOverrideArrays[i] != null
                            ? _kamikazeOverrideArrays[i]
                            : (desiredMode == 1 && _stealthOverrideArrays != null && _stealthOverrideArrays[i] != null
                                ? _stealthOverrideArrays[i]
                                : _originalSharedMaterials[i]);
                        if (targetMats != null)
                            r.sharedMaterials = targetMats;
                    }
                }
            }

            if (_trails != null)
            {
                for (int i = 0; i < _trails.Length; i++)
                {
                    if (_trails[i] != null)
                    {
                        _trails[i].emitting = !hideFromViewer;
                        if (hideFromViewer)
                            _trails[i].Clear();
                    }
                }
            }
        }

        private void ClearTrails()
        {
            if (_trails == null)
                return;
            for (int i = 0; i < _trails.Length; i++)
            {
                if (_trails[i] != null)
                    _trails[i].Clear();
            }
        }

        [Server]
        public void ServerRespawnAt(Vector3 position, Quaternion rotation)
        {
            _flightModifiers.Clear();
            _cobraSavedSpeed = -1f;
            ApplyRespawnFlightState(position, rotation);
            ResetFlightStateObserversRpc(position, rotation);
        }

        /// <summary>
        /// Activates Cobra Snap-Turn while remembering the pilot's pre-turn airspeed so original
        /// speed is cleanly restored the instant the snap-turn completes.
        /// </summary>
        [Server]
        public void BeginCobraTurnServer(FlightModifier modifier)
        {
            if (!IsEmpShocked && _cobraSavedSpeed < 0f)
            {
                float minSpd = _stats != null ? _stats.MinSpeed : 28f;
                _cobraSavedSpeed = Mathf.Max(_state.Speed, minSpd);
            }
            AddOrRefreshFlightModifier(modifier);
        }

        [ObserversRpc]
        private void ResetFlightStateObserversRpc(Vector3 position, Quaternion rotation)
        {
            if (!IsServerStarted)
                ApplyRespawnFlightState(position, rotation);
        }

        private void ApplyRespawnFlightState(Vector3 position, Quaternion rotation)
        {
            float startThrottle = _stats != null ? _stats.DefaultThrottle : 0.55f;
            float startSpeed = _stats != null
                ? Mathf.Lerp(_stats.MinSpeed, _stats.MaxSpeed, startThrottle)
                : 55f;

            _state = new AircraftFlightState
            {
                Position = position,
                Rotation = rotation,
                AngularVelocity = Vector3.zero,
                Speed = startSpeed,
                Throttle = startThrottle,
                ManualRollCooldown = 0f
            };
            CurrentAimDirection = rotation * Vector3.forward;
            ApplyStateToTransform();
        }

        [Server]
        public void AddOrRefreshFlightModifier(FlightModifier modifier)
        {
            if (string.IsNullOrEmpty(modifier.Id))
                return;

            for (int i = 0; i < _flightModifiers.Count; i++)
            {
                if (_flightModifiers[i].Id == modifier.Id)
                {
                    _flightModifiers[i] = modifier;
                    return;
                }
            }

            _flightModifiers.Add(modifier);
        }

        [Server]
        public void RemoveFlightModifier(string id)
        {
            if (string.IsNullOrEmpty(id))
                return;

            for (int i = _flightModifiers.Count - 1; i >= 0; i--)
            {
                if (_flightModifiers[i].Id == id)
                    _flightModifiers.RemoveAt(i);
            }
        }

        public bool HasFlightModifier(string id)
        {
            uint tick = TimeManager != null ? TimeManager.Tick : 0;
            for (int i = 0; i < _flightModifiers.Count; i++)
            {
                FlightModifier mod = _flightModifiers[i];
                if (mod.Id == id && (mod.ExpireTick == 0 || tick < mod.ExpireTick))
                    return true;
            }
            return false;
        }

        private void PruneExpiredModifiers(uint currentTick)
        {
            uint checkTick = currentTick > 0 ? currentTick : (TimeManager != null ? TimeManager.Tick : 0);
            bool cobraExpired = false;
            for (int i = _flightModifiers.Count - 1; i >= 0; i--)
            {
                FlightModifier mod = _flightModifiers[i];
                if (mod.ExpireTick != 0 && checkTick >= mod.ExpireTick)
                {
                    if (mod.Id == "tactical_boost" && _cobraSavedSpeed > 0f)
                        cobraExpired = true;
                    _flightModifiers.RemoveAt(i);
                }
            }

            if (cobraExpired)
            {
                if (!IsEmpShocked)
                    _state.Speed = Mathf.Max(_state.Speed, _cobraSavedSpeed);
                _cobraSavedSpeed = -1f;
            }
        }

        private FlightModifier GetCombinedModifier(uint currentTick)
        {
            uint checkTick = currentTick > 0 ? currentTick : (TimeManager != null ? TimeManager.Tick : 0);
            FlightModifier combined = FlightModifier.Identity;
            for (int i = 0; i < _flightModifiers.Count; i++)
            {
                FlightModifier mod = _flightModifiers[i];
                if (mod.ExpireTick != 0 && checkTick >= mod.ExpireTick)
                    continue;

                combined.SpeedMultiplier *= mod.SpeedMultiplier > 0f ? mod.SpeedMultiplier : 1f;
                combined.TurnMultiplier *= mod.TurnMultiplier > 0f ? mod.TurnMultiplier : 1f;
                combined.RollMultiplier *= mod.RollMultiplier > 0f ? mod.RollMultiplier : 1f;
            }
            return combined;
        }

        [Reconcile]
        private void PerformReconcile(ReconcileData rd, Channel channel = Channel.Unreliable)
        {
            _state = new AircraftFlightState
            {
                Position = rd.Position,
                Rotation = rd.Rotation,
                AngularVelocity = rd.AngularVelocity,
                Speed = rd.Speed,
                Throttle = rd.Throttle,
                ManualRollCooldown = rd.ManualRollCooldown
            };

            ApplyStateToTransform();
        }

        private void ApplyStateToTransform()
        {
            transform.SetPositionAndRotation(_state.Position, _state.Rotation);
        }
    }
}
