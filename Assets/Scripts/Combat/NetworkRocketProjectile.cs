using System.Collections.Generic;
using AirCroft.Abilities;
using AirCroft.Aircraft;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Utility.Template;
using UnityEngine;

namespace AirCroft.Combat
{
    public struct RocketLaunchConfig
    {
        public Vector3 Velocity;
        public NetworkConnection AttackerConnection;
        public int AttackerClientId;
        public string AttackerName;
        public string SourceAbilityId;
        public float Damage;
        public float BlastRadius;
        public float MaxLifetimeSeconds;
        public float ProximityRadiusOverride;

        public NetworkObject HomingTarget;
        public float HomingTurnRateDeg;
        public float HomingDurationSeconds;

        public bool IsManualGuided;
        public NetworkAbilityLoadout ShooterLoadout;
        public float HudCircleSizeRatio;

        public float EmpDurationSeconds;
        public float EmpSpeedMultiplier;
        public float EmpTurnMultiplier;
        public float EmpRollMultiplier;
    }

    /// <summary>
    /// Server-authoritative networked rocket/missile projectile with swept collision,
    /// optional capped homing guidance, EMP stasis payload, splash damage, and client extrapolation.
    /// </summary>
    public class NetworkRocketProjectile : TickNetworkBehaviour
    {
        public static readonly List<NetworkRocketProjectile> ActiveProjectiles = new();

        private readonly SyncVar<Vector3> _velocity = new SyncVar<Vector3>();
        private readonly SyncVar<NetworkObject> _homingTarget = new SyncVar<NetworkObject>();
        private readonly SyncVar<int> _syncedAttackerClientId = new SyncVar<int>(-1);
        private readonly SyncVar<bool> _isManualGuided = new SyncVar<bool>();
        private readonly SyncVar<uint> _fuelEndTickSync = new SyncVar<uint>();
        private readonly SyncVar<float> _hudCircleRatioSync = new SyncVar<float>(0.18f);

        [Header("Prefab Defaults")]
        [SerializeField] private float _proximityRadius = 3.5f;
        [Tooltip("Tight hull radius used against Environment (buildings/bridges/ground) so missiles can thread narrow alleys without premature mid-air blasts.")]
        [SerializeField] private float _environmentCollisionRadius = 0.75f;
        [Tooltip("When enabled, actively homing missiles probe ahead and steer around Victoria Bay skyscrapers/terrain.")]
        [SerializeField] private bool _enableObstacleAvoidance = true;
        [SerializeField] private Color _explosionColor = new Color(1f, 0.45f, 0.1f);

        private NetworkConnection _attackerConnection;
        private int _attackerClientId;
        private string _attackerName;
        private string _sourceAbilityId;
        private float _damage;
        private float _blastRadius;
        private float _activeProximityRadius;
        private uint _despawnTick;
        private bool _detonated;
        private TrailRenderer[] _trails;
        private readonly HashSet<NetworkAircraft> _hitTargetsThisDetonation = new();
        private readonly HashSet<IDamageable> _hitOtherDamageables = new();

        private float _homingTurnRateDeg;
        private uint _homingEndTick;
        private NetworkAbilityLoadout _shooterLoadout;
        private NetworkObject _pendingRelockTarget;
        private uint _pendingRelockTick;

        private float _empDurationSeconds;
        private float _empSpeedMult;
        private float _empTurnMult;
        private float _empRollMult;

        public NetworkObject HomingTargetObject => _homingTarget.Value;
        public bool IsManualGuided => _isManualGuided.Value;
        public int AttackerClientId => _syncedAttackerClientId.Value;
        public float HudCircleRatio => _hudCircleRatioSync.Value;
        public bool IsDetonated => _detonated;
        public bool HasFuelRemaining => !_detonated && TimeManager != null && TimeManager.Tick <= _fuelEndTickSync.Value;
        public float FuelRemainingSeconds
        {
            get
            {
                if (_detonated || TimeManager == null || TimeManager.Tick >= _fuelEndTickSync.Value)
                    return 0f;
                return (float)((_fuelEndTickSync.Value - TimeManager.Tick) * TimeManager.TickDelta);
            }
        }

        private void Awake()
        {
            SetTickCallbacks(TickCallback.Tick);
            _trails = GetComponentsInChildren<TrailRenderer>(true);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (!ActiveProjectiles.Contains(this))
                ActiveProjectiles.Add(this);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            _pendingRelockTarget = null;
            _pendingRelockTick = 0;
            if (!IsClientStarted)
                ActiveProjectiles.Remove(this);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!ActiveProjectiles.Contains(this))
                ActiveProjectiles.Add(this);
            ClearTrails();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (!IsServerStarted)
                ActiveProjectiles.Remove(this);
            ClearTrails();
        }

        private void ClearTrails()
        {
            if (_trails == null) return;
            for (int i = 0; i < _trails.Length; i++)
            {
                if (_trails[i] != null)
                    _trails[i].Clear();
            }
        }

        private void OnDestroy()
        {
            ActiveProjectiles.Remove(this);
        }

        public static bool IsThreateningAircraft(NetworkAircraft target, out float nearestDistance)
        {
            nearestDistance = float.MaxValue;
            if (target == null || target.NetworkObject == null)
                return false;

            bool threatened = false;
            Vector3 targetPos = target.transform.position;
            for (int i = 0; i < ActiveProjectiles.Count; i++)
            {
                NetworkRocketProjectile proj = ActiveProjectiles[i];
                if (proj == null || proj._detonated || proj._homingTarget.Value != target.NetworkObject)
                    continue;

                float d = Vector3.Distance(proj.transform.position, targetPos);
                if (d < nearestDistance)
                {
                    nearestDistance = d;
                    threatened = true;
                }
            }

            return threatened;
        }

        /// <summary>
        /// Permanently breaks any active or pending homing missile lock tracking the given aircraft.
        /// </summary>
        [Server]
        public static int BreakHomingLocksOnServer(NetworkObject targetNob)
        {
            if (targetNob == null)
                return 0;

            int broken = 0;
            for (int i = 0; i < ActiveProjectiles.Count; i++)
            {
                NetworkRocketProjectile proj = ActiveProjectiles[i];
                if (proj == null || proj._detonated)
                    continue;

                if (proj._homingTarget.Value != targetNob && proj._pendingRelockTarget != targetNob)
                    continue;

                proj._homingTarget.Value = null;
                proj._pendingRelockTarget = null;
                proj._pendingRelockTick = 0;
                broken++;
            }

            return broken;
        }

        /// <summary>
        /// Temporarily breaks active homing missile locks on the given aircraft (e.g., Phase Blink),
        /// allowing missiles with remaining fuel to re-acquire their lock after <paramref name="relockDelaySeconds"/>.
        /// </summary>
        [Server]
        public static int SuspendHomingLocksOnServer(NetworkObject targetNob, float relockDelaySeconds)
        {
            if (targetNob == null)
                return 0;

            if (relockDelaySeconds <= 0.001f)
                return BreakHomingLocksOnServer(targetNob);

            int suspended = 0;
            for (int i = 0; i < ActiveProjectiles.Count; i++)
            {
                NetworkRocketProjectile proj = ActiveProjectiles[i];
                if (proj == null || proj._detonated || proj._homingTurnRateDeg <= 0.01f)
                    continue;

                if (proj._homingTarget.Value != targetNob && proj._pendingRelockTarget != targetNob)
                    continue;

                float tickDelta = proj.TimeManager != null ? (float)proj.TimeManager.TickDelta : (1f / 60f);
                uint nowTick = proj.TimeManager != null ? proj.TimeManager.Tick : 0;
                uint delayTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(relockDelaySeconds / tickDelta));

                proj._homingTarget.Value = null;
                proj._pendingRelockTarget = targetNob;
                proj._pendingRelockTick = nowTick + delayTicks;
                suspended++;
            }

            return suspended;
        }

        [Server]
        public static int ClearEnemyProjectilesInRadiusServer(Vector3 center, float radius, int casterClientId)
        {
            float rSqr = radius * radius;
            int cleared = 0;
            for (int i = ActiveProjectiles.Count - 1; i >= 0; i--)
            {
                NetworkRocketProjectile proj = ActiveProjectiles[i];
                if (proj == null || proj._detonated || proj._attackerClientId == casterClientId)
                    continue;

                if ((proj.transform.position - center).sqrMagnitude > rSqr)
                    continue;

                proj._detonated = true;
                proj._homingTarget.Value = null;
                proj._pendingRelockTarget = null;
                proj._pendingRelockTick = 0;
                proj._isManualGuided.Value = false;
                proj.PlayExplosionObserversRpc(proj.transform.position, 4.5f, new Color(0.32f, 0.92f, 1f), isEmp: true);

                if (proj.ServerManager != null && proj.NetworkObject != null && proj.NetworkObject.IsSpawned)
                    proj.ServerManager.Despawn(proj.NetworkObject);
                else
                    Destroy(proj.gameObject);
                cleared++;
            }

            return cleared;
        }

        /// <summary>
        /// Spawns and initializes a pooled NetworkRocketProjectile ahead of the firing aircraft.
        /// </summary>
        [Server]
        public static NetworkRocketProjectile SpawnFromAircraftServer(
            NetworkObject prefab,
            NetworkAircraft shooter,
            Vector3 origin,
            Vector3 shotDirection,
            float leadOffset,
            in RocketLaunchConfig config)
        {
            if (prefab == null || shooter == null || shooter.NetworkManager == null)
                return null;

            Vector3 dir = shotDirection.sqrMagnitude > 0.0001f ? shotDirection.normalized : shooter.transform.forward;
            Vector3 spawnPos = origin + dir * Mathf.Max(0f, leadOffset);
            Quaternion spawnRot = Quaternion.LookRotation(dir, shooter.transform.up);

            NetworkObject nob = shooter.NetworkManager.GetPooledInstantiated(prefab, spawnPos, spawnRot, true);
            shooter.ServerManager.Spawn(nob);

            NetworkRocketProjectile proj = nob.GetComponent<NetworkRocketProjectile>();
            if (proj != null)
                proj.InitializeServer(config);
            return proj;
        }

        [Server]
        public void InitializeServer(
            Vector3 velocity,
            NetworkConnection attackerConnection,
            int attackerClientId,
            string attackerName,
            string sourceAbilityId,
            float damage,
            float blastRadius,
            float maxLifetimeSeconds)
        {
            InitializeServer(new RocketLaunchConfig
            {
                Velocity = velocity,
                AttackerConnection = attackerConnection,
                AttackerClientId = attackerClientId,
                AttackerName = attackerName,
                SourceAbilityId = sourceAbilityId,
                Damage = damage,
                BlastRadius = blastRadius,
                MaxLifetimeSeconds = maxLifetimeSeconds
            });
        }

        [Server]
        public void InitializeServer(in RocketLaunchConfig config)
        {
            _velocity.Value = config.Velocity;
            _homingTarget.Value = config.HomingTarget;
            _syncedAttackerClientId.Value = config.AttackerClientId;
            _isManualGuided.Value = config.IsManualGuided;
            _hudCircleRatioSync.Value = config.HudCircleSizeRatio > 0.01f ? config.HudCircleSizeRatio : 0.18f;

            _attackerConnection = config.AttackerConnection;
            _attackerClientId = config.AttackerClientId;
            _attackerName = config.AttackerName;
            _sourceAbilityId = config.SourceAbilityId;
            _damage = config.Damage;
            _blastRadius = Mathf.Max(2f, config.BlastRadius);
            _activeProximityRadius = config.ProximityRadiusOverride > 0.1f ? config.ProximityRadiusOverride : _proximityRadius;
            _shooterLoadout = config.ShooterLoadout;
            _pendingRelockTarget = null;
            _pendingRelockTick = 0;
            _detonated = false;

            float tickDelta = TimeManager != null ? (float)TimeManager.TickDelta : (1f / 60f);
            uint nowTick = TimeManager != null ? TimeManager.Tick : 0;

            uint lifeTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(config.MaxLifetimeSeconds / tickDelta));
            _despawnTick = nowTick + lifeTicks;

            _homingTurnRateDeg = Mathf.Max(0f, config.HomingTurnRateDeg);
            uint homingTicks = config.HomingDurationSeconds > 0f
                ? (uint)Mathf.Max(1, Mathf.CeilToInt(config.HomingDurationSeconds / tickDelta))
                : 0;
            _homingEndTick = homingTicks > 0 ? nowTick + homingTicks : _despawnTick;
            _fuelEndTickSync.Value = _homingEndTick;

            _empDurationSeconds = Mathf.Max(0f, config.EmpDurationSeconds);
            _empSpeedMult = config.EmpSpeedMultiplier > 0f ? config.EmpSpeedMultiplier : 0.1f;
            _empTurnMult = config.EmpTurnMultiplier > 0f ? config.EmpTurnMultiplier : 0.08f;
            _empRollMult = config.EmpRollMultiplier > 0f ? config.EmpRollMultiplier : 0.08f;
        }

        private void Update()
        {
            if (!_detonated && _velocity.Value.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(_velocity.Value.normalized, Vector3.up);

            // Smooth visual flight on pure clients between server ticks.
            if (!IsServerStarted && IsClientStarted && !_detonated)
                transform.position += _velocity.Value * Time.deltaTime;
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted || _detonated)
                return;

            uint tick = TimeManager.Tick;
            if (tick >= _despawnTick)
            {
                DetonateServer(transform.position);
                return;
            }

            float dt = (float)TimeManager.TickDelta;
            SteerHomingServer(tick, dt);

            Vector3 step = _velocity.Value * dt;
            float dist = step.magnitude;
            if (dist > 0.0001f)
            {
                Vector3 dir = step / dist;
                int envMask = AirCroftLayers.EnvironmentMask;
                float envRadius = Mathf.Clamp(_environmentCollisionRadius, 0.25f, 2.0f);

                float nearest = float.MaxValue;
                bool hitSomething = false;
                Vector3 hitPoint = transform.position + step;
                NetworkAircraft directHitAc = null;

                // 1. Tight hull swept check against solid map geometry (buildings, bridges, islands, ocean).
                if (Physics.SphereCast(transform.position, envRadius, dir, out RaycastHit envHit, dist, envMask, QueryTriggerInteraction.Ignore))
                {
                    nearest = envHit.distance;
                    hitPoint = envHit.distance > 0f ? envHit.point : transform.position;
                    hitSomething = true;
                }
                else if (Physics.CheckSphere(transform.position, envRadius * 0.85f, envMask, QueryTriggerInteraction.Ignore))
                {
                    nearest = 0f;
                    hitPoint = transform.position;
                    hitSomething = true;
                }

                // 2. Proximity fuse swept check against enemy aircraft, drones, and holo-clones (non-environment layers).
                RaycastHit[] hits = Physics.SphereCastAll(transform.position, _activeProximityRadius, dir, dist, ~envMask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits.Length; i++)
                {
                    RaycastHit h = hits[i];
                    if (h.collider == null) continue;

                    NetworkAircraft hitAc = h.collider.GetComponentInParent<NetworkAircraft>();
                    if (hitAc != null)
                    {
                        if (hitAc.OwnerId == _attackerClientId)
                            continue;
                        NetworkAircraftHealth hp = hitAc.GetComponent<NetworkAircraftHealth>();
                        if (hp != null && !hp.IsAlive)
                            continue;
                    }

                    if (h.distance < nearest)
                    {
                        nearest = h.distance;
                        hitPoint = h.distance > 0f ? h.point : transform.position;
                        directHitAc = hitAc;
                        hitSomething = true;
                    }
                }

                if (hitSomething)
                {
                    DetonateServer(hitPoint, directHitAc);
                    return;
                }

                transform.position += step;
                if (_velocity.Value.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(_velocity.Value.normalized, Vector3.up);
            }
        }

        [Server]
        private void SteerHomingServer(uint tick, float dt)
        {
            if (_homingTurnRateDeg <= 0.01f)
                return;

            if (tick > _homingEndTick)
            {
                if (_homingTarget.Value != null)
                    _homingTarget.Value = null;
                _pendingRelockTarget = null;
                _pendingRelockTick = 0;
                return;
            }

            if (IsShooterRadarJammedServer())
            {
                if (_homingTarget.Value != null)
                    _homingTarget.Value = null;
                _pendingRelockTarget = null;
                _pendingRelockTick = 0;
                return;
            }

            // Temporary lock disruption (e.g., Phase Blink): fly ballistic during the window,
            // then re-acquire the target automatically once the delay elapses.
            if (_pendingRelockTarget != null)
            {
                if (tick < _pendingRelockTick)
                {
                    if (_homingTarget.Value != null)
                        _homingTarget.Value = null;
                    return;
                }

                NetworkObject relock = _pendingRelockTarget;
                _pendingRelockTarget = null;
                _pendingRelockTick = 0;

                if (!_isManualGuided.Value && IsValidHomingTargetServer(relock))
                    _homingTarget.Value = relock;
            }

            if (_isManualGuided.Value && _shooterLoadout != null)
            {
                NetworkObject desired = _shooterLoadout.CurrentManualGuidedTarget;
                if (_homingTarget.Value != desired)
                    _homingTarget.Value = desired;
            }

            NetworkObject targetNob = _homingTarget.Value;
            if (!IsValidHomingTargetServer(targetNob))
            {
                if (_homingTarget.Value != null)
                    _homingTarget.Value = null;
                return;
            }

            NetworkHoloClone targetClone = targetNob.GetComponent<NetworkHoloClone>();

            Vector3 vel = _velocity.Value;
            float speed = vel.magnitude;
            if (speed <= 0.1f)
                return;

            Vector3 toTarget = targetNob.transform.position - transform.position;
            float distToTarget = toTarget.magnitude;
            if (distToTarget <= 1f)
                return;

            // For manual-guided missiles, steer toward a short lead intercept point so re-acquired shots track accurately.
            Vector3 aimPoint = targetNob.transform.position;
            if (_isManualGuided.Value)
            {
                Vector3 targetVel = Vector3.zero;
                NetworkAircraft targetAc = targetNob.GetComponent<NetworkAircraft>();
                if (targetAc != null)
                    targetVel = targetAc.transform.forward * Mathf.Max(0f, targetAc.CurrentState.Speed);
                else if (targetClone != null)
                    targetVel = targetClone.Velocity;

                if (targetVel.sqrMagnitude > 0.01f)
                {
                    float leadTime = Mathf.Clamp(distToTarget / Mathf.Max(80f, speed), 0f, 1.25f);
                    aimPoint += targetVel * leadTime;
                }
            }

            Vector3 currentDir = vel / speed;
            Vector3 desiredDir = (aimPoint - transform.position).normalized;
            float effectiveTurnRateDeg = _homingTurnRateDeg;

            if (_enableObstacleAvoidance)
            {
                desiredDir = ComputeBuildingAvoidanceDirectionServer(
                    transform.position,
                    currentDir,
                    desiredDir,
                    speed,
                    distToTarget,
                    ref effectiveTurnRateDeg);
            }

            float maxRad = effectiveTurnRateDeg * Mathf.Deg2Rad * dt;
            Vector3 nextDir = Vector3.RotateTowards(currentDir, desiredDir, maxRad, 0f);
            _velocity.Value = nextDir * speed;
        }

        /// <summary>
        /// Probes ahead for Victoria Bay skyscrapers, bridges, islands, and water so homing missiles
        /// actively curve around buildings while remaining physically dodgeable around sharp corners.
        /// </summary>
        [Server]
        private static Vector3 ComputeBuildingAvoidanceDirectionServer(
            Vector3 pos,
            Vector3 currentDir,
            Vector3 desiredDir,
            float speed,
            float distToTarget,
            ref float effectiveTurnRateDeg)
        {
            int envMask = AirCroftLayers.EnvironmentMask;
            float lookahead = Mathf.Clamp(speed * 0.45f, 34f, 108f);
            float checkDist = Mathf.Min(lookahead, Mathf.Max(8f, distToTarget - 6f));
            if (checkDist <= 8f)
                return desiredDir;

            const float probeRadius = 2.1f;
            bool blockedAhead = Physics.SphereCast(pos, probeRadius, currentDir, out RaycastHit fwdHit, checkDist, envMask, QueryTriggerInteraction.Ignore);
            bool blockedDesired = false;
            RaycastHit desHit = default;

            if (!blockedAhead)
            {
                float desiredCheckDist = Mathf.Min(checkDist * 0.85f, distToTarget - 6f);
                if (desiredCheckDist > 8f)
                    blockedDesired = Physics.SphereCast(pos, probeRadius * 0.9f, desiredDir, out desHit, desiredCheckDist, envMask, QueryTriggerInteraction.Ignore);
            }

            if (!blockedAhead && !blockedDesired)
                return desiredDir;

            RaycastHit activeHit = blockedAhead ? fwdHit : desHit;
            Vector3 right = Vector3.Cross(Vector3.up, currentDir);
            if (right.sqrMagnitude < 0.001f)
                right = Vector3.Cross(Vector3.right, currentDir);
            right.Normalize();
            Vector3 up = Vector3.Cross(currentDir, right).normalized;

            // Tangent slide along the struck facade + 10 radial escape rays (climbing over roofs & banking around towers).
            Vector3 tangentSlide = Vector3.ProjectOnPlane(desiredDir, activeHit.normal);
            if (tangentSlide.sqrMagnitude < 0.01f)
                tangentSlide = Vector3.ProjectOnPlane(up, activeHit.normal);
            tangentSlide = tangentSlide.sqrMagnitude > 0.001f ? tangentSlide.normalized : up;

            Vector3[] candidates =
            {
                tangentSlide,
                (currentDir + right * 0.65f).normalized,
                (currentDir - right * 0.65f).normalized,
                (currentDir + up * 0.60f).normalized,
                (currentDir + up * 1.15f).normalized,
                (currentDir + right * 1.30f).normalized,
                (currentDir - right * 1.30f).normalized,
                (currentDir + (up + right) * 0.72f).normalized,
                (currentDir + (up - right) * 0.72f).normalized,
                (currentDir + (-up * 0.45f + right * 0.85f)).normalized,
                (currentDir + (-up * 0.45f - right * 0.85f)).normalized,
            };

            float probeDist = Mathf.Max(22f, checkDist * 0.92f);
            Vector3 bestDir = tangentSlide;
            float bestScore = float.NegativeInfinity;
            bool lowAltitude = pos.y < 48f;

            for (int i = 0; i < candidates.Length; i++)
            {
                Vector3 cand = candidates[i];
                bool candBlocked = Physics.SphereCast(pos, probeRadius * 0.85f, cand, out RaycastHit cHit, probeDist, envMask, QueryTriggerInteraction.Ignore);
                float clearanceScore = candBlocked ? cHit.distance : (probeDist * 2.3f);
                float targetAlignScore = Vector3.Dot(cand, desiredDir) * 34f;
                float altitudeScore = lowAltitude ? (cand.y * 32f) : (cand.y * 5f);
                float total = clearanceScore + targetAlignScore + altitudeScore;

                if (total > bestScore)
                {
                    bestScore = total;
                    bestDir = cand;
                }
            }

            if (blockedAhead)
            {
                float urgency = Mathf.Clamp01(1.15f - (fwdHit.distance / Mathf.Max(1f, checkDist)));
                effectiveTurnRateDeg *= Mathf.Lerp(1.05f, 1.48f, urgency);
                return Vector3.Slerp(desiredDir, bestDir, Mathf.Lerp(0.55f, 1.0f, urgency)).normalized;
            }
            else
            {
                float urgency = Mathf.Clamp01(1.0f - (desHit.distance / Mathf.Max(1f, checkDist)));
                effectiveTurnRateDeg *= Mathf.Lerp(1.0f, 1.25f, urgency);
                return Vector3.Slerp(desiredDir, bestDir, Mathf.Lerp(0.42f, 0.85f, urgency)).normalized;
            }
        }

        [Server]
        private static bool IsValidHomingTargetServer(NetworkObject targetNob)
        {
            if (targetNob == null || !targetNob.IsSpawned)
                return false;

            NetworkAircraftHealth targetHp = targetNob.GetComponent<NetworkAircraftHealth>();
            if (targetHp != null && !targetHp.IsAlive)
                return false;

            NetworkAircraft targetStealthAc = targetNob.GetComponent<NetworkAircraft>();
            if (targetStealthAc != null && targetStealthAc.IsStealthed)
                return false;

            NetworkHoloClone targetClone = targetNob.GetComponent<NetworkHoloClone>();
            if (targetClone != null && !targetClone.IsAlive)
                return false;

            return true;
        }

        [Server]
        private bool IsShooterRadarJammedServer()
        {
            NetworkAircraft shooterAc = _shooterLoadout != null ? _shooterLoadout.Aircraft : null;
            if (shooterAc == null)
            {
                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
                {
                    NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                    if (ac != null && ac.OwnerId == _attackerClientId)
                    {
                        shooterAc = ac;
                        break;
                    }
                }
            }

            return shooterAc != null && NetworkHackingDrone.IsAircraftHacked(shooterAc, out _);
        }

        [Server]
        private void DetonateServer(Vector3 center, NetworkAircraft directHitAircraft = null)
        {
            if (_detonated) return;
            _detonated = true;
            _homingTarget.Value = null;
            _pendingRelockTarget = null;
            _pendingRelockTick = 0;
            _isManualGuided.Value = false;

            uint empExpireTick = 0;
            if (_empDurationSeconds > 0f && TimeManager != null)
            {
                uint empTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(_empDurationSeconds / (float)TimeManager.TickDelta));
                empExpireTick = TimeManager.Tick + empTicks;
            }

            _hitTargetsThisDetonation.Clear();
            _hitOtherDamageables.Clear();
            Collider[] overlaps = Physics.OverlapSphere(center, _blastRadius, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlaps.Length; i++)
            {
                NetworkAircraft targetAc = overlaps[i].GetComponentInParent<NetworkAircraft>();
                if (targetAc == null)
                {
                    IDamageable otherDmg = overlaps[i].GetComponentInParent<IDamageable>();
                    if (otherDmg != null && otherDmg.IsAlive && _hitOtherDamageables.Add(otherDmg) && _damage > 0f)
                    {
                        otherDmg.TakeDamageServer(new DamageInfo
                        {
                            Amount = _damage,
                            AttackerConnection = _attackerConnection,
                            AttackerClientId = _attackerClientId,
                            AttackerName = _attackerName,
                            SourceAbilityId = _sourceAbilityId,
                            HitPoint = center,
                            IsSplash = true
                        });
                    }
                    continue;
                }

                if (targetAc.OwnerId == _attackerClientId || !_hitTargetsThisDetonation.Add(targetAc))
                    continue;

                IDamageable damageable = targetAc.GetComponent<IDamageable>();
                if (damageable == null || !damageable.IsAlive)
                    continue;

                bool isDirect = targetAc == directHitAircraft;
                float dist = Vector3.Distance(center, targetAc.transform.position);
                float falloff = isDirect ? 1f : Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(dist / _blastRadius));

                if (_damage > 0f)
                {
                    damageable.TakeDamageServer(new DamageInfo
                    {
                        Amount = _damage * falloff,
                        AttackerConnection = _attackerConnection,
                        AttackerClientId = _attackerClientId,
                        AttackerName = _attackerName,
                        SourceAbilityId = _sourceAbilityId,
                        HitPoint = center,
                        IsSplash = !isDirect && dist > 3f
                    });
                }

                if (empExpireTick > 0 && !targetAc.IsKamikazeActive)
                {
                    targetAc.AddOrRefreshFlightModifier(FlightModifier.Create(
                        "emp_shock",
                        _empSpeedMult,
                        _empTurnMult,
                        _empRollMult,
                        empExpireTick));

                    if (_damage <= 0f && _attackerConnection != null)
                    {
                        NetworkAircraft attackerAc = _attackerConnection.FirstObject != null
                            ? _attackerConnection.FirstObject.GetComponent<NetworkAircraft>()
                            : null;
                        NetworkAbilityLoadout attackerLoadout = attackerAc != null
                            ? attackerAc.GetComponent<NetworkAbilityLoadout>()
                            : null;
                        attackerLoadout?.NotifyHitConfirmTargetRpc(_attackerConnection, false);
                    }
                }
            }

            PlayExplosionObserversRpc(center, _blastRadius, _explosionColor, _empDurationSeconds > 0.01f);

            if (ServerManager != null && NetworkObject != null && NetworkObject.IsSpawned)
                ServerManager.Despawn(NetworkObject);
            else
                Destroy(gameObject);
        }

        [ObserversRpc]
        private void PlayExplosionObserversRpc(Vector3 center, float blastRadius, Color color, bool isEmp)
        {
            if (isEmp)
                LocalVisualEffectRunner.SpawnShockImpact(center, Mathf.Max(16f, blastRadius * 1.15f), color);
            else
                LocalVisualEffectRunner.SpawnExplosion(center, Mathf.Max(10f, blastRadius * 0.85f), color, withSmoke: true);
        }
    }
}
