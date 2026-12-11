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
    public struct HackingDroneLaunchConfig
    {
        public Vector3 InitialVelocity;
        public NetworkConnection AttackerConnection;
        public int AttackerClientId;
        public string AttackerName;
        public string SourceAbilityId;
        public NetworkObject ShooterAircraft;
        public NetworkObject TargetAircraft;
        public float ApproachSpeed;
        public float ApproachTurnRateDeg;
        public float HackRange;
        public float OrbitRadius;
        public float OrbitAngularSpeedDeg;
        public float MaxApproachSeconds;
        public float MaxHackDurationSeconds;
        public float MarkedDamageMultiplier;
        public float ExpiryShockDamage;
        public float ExpiryEmpDurationSeconds;
        public float ExpiryEmpSpeedMultiplier;
        public float ExpiryEmpTurnMultiplier;
        public float ExpiryEmpRollMultiplier;
    }

    /// <summary>
    /// Server-authoritative 1-HP Hacking Drone: homes toward the locked enemy aircraft,
    /// jams all enemy radar UI once within 100u while circling wide at slow speed,
    /// and explodes on a single bullet hit.
    /// </summary>
    public class NetworkHackingDrone : TickNetworkBehaviour, IDamageable
    {
        public static readonly List<NetworkHackingDrone> ActiveDrones = new();

        private readonly SyncVar<Vector3> _velocity = new SyncVar<Vector3>();
        private readonly SyncVar<NetworkObject> _targetAircraft = new SyncVar<NetworkObject>();
        private readonly SyncVar<bool> _isHacking = new SyncVar<bool>();
        private readonly SyncVar<bool> _isAlive = new SyncVar<bool>(true);
        private readonly SyncVar<float> _markedDamageMultiplierSync = new SyncVar<float>(1.3f);
        private readonly SyncVar<uint> _hackEndTickSync = new SyncVar<uint>();

        private NetworkConnection _attackerConnection;
        private int _attackerClientId;
        private string _attackerName;
        private string _sourceAbilityId;
        private NetworkObject _shooterAircraft;
        private float _approachSpeed;
        private float _approachTurnRateDeg;
        private float _hackRange;
        private float _orbitRadius;
        private float _orbitAngularSpeedDeg;
        private float _maxHackDurationSeconds;
        private float _expiryShockDamage;
        private float _expiryEmpDurationSeconds;
        private float _expiryEmpSpeedMult;
        private float _expiryEmpTurnMult;
        private float _expiryEmpRollMult;
        private uint _despawnTick;
        private float _orbitAngleDeg;
        private TrailRenderer[] _trails;

        public bool IsAlive => _isAlive.Value;
        public bool IsHacking => _isHacking.Value;
        public NetworkObject TargetAircraftObject => _targetAircraft.Value;
        public float MarkedDamageMultiplier => Mathf.Max(1f, _markedDamageMultiplierSync.Value);
        public float HackRemainingSeconds
        {
            get
            {
                if (!_isAlive.Value || !_isHacking.Value || TimeManager == null || _hackEndTickSync.Value <= TimeManager.Tick)
                    return 0f;
                return (float)((_hackEndTickSync.Value - TimeManager.Tick) * TimeManager.TickDelta);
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
            if (!ActiveDrones.Contains(this))
                ActiveDrones.Add(this);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (!IsClientStarted)
                ActiveDrones.Remove(this);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!ActiveDrones.Contains(this))
                ActiveDrones.Add(this);
            ClearTrails();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (!IsServerStarted)
                ActiveDrones.Remove(this);
            ClearTrails();
        }

        private void OnDestroy()
        {
            ActiveDrones.Remove(this);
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

        public static bool IsAircraftHacked(NetworkAircraft local, out NetworkHackingDrone activeHacker)
        {
            activeHacker = null;
            if (local == null || local.NetworkObject == null)
                return false;

            for (int i = 0; i < ActiveDrones.Count; i++)
            {
                NetworkHackingDrone drone = ActiveDrones[i];
                if (drone == null || !drone._isAlive.Value || !drone._isHacking.Value)
                    continue;
                if (drone._targetAircraft.Value == local.NetworkObject)
                {
                    if (activeHacker == null || drone.MarkedDamageMultiplier > activeHacker.MarkedDamageMultiplier)
                        activeHacker = drone;
                }
            }

            return activeHacker != null;
        }

        public static float GetIncomingDamageMultiplier(NetworkAircraft target)
        {
            if (target == null || target.NetworkObject == null)
                return 1f;

            float maxMult = 1f;
            for (int i = 0; i < ActiveDrones.Count; i++)
            {
                NetworkHackingDrone drone = ActiveDrones[i];
                if (drone == null || !drone._isAlive.Value || !drone._isHacking.Value)
                    continue;
                if (drone._targetAircraft.Value == target.NetworkObject)
                    maxMult = Mathf.Max(maxMult, drone.MarkedDamageMultiplier);
            }

            return maxMult;
        }

        [Server]
        public static int ClearEnemyDronesInRadiusServer(Vector3 center, float radius, int casterClientId)
        {
            float rSqr = radius * radius;
            int cleared = 0;
            for (int i = ActiveDrones.Count - 1; i >= 0; i--)
            {
                NetworkHackingDrone drone = ActiveDrones[i];
                if (drone == null || !drone._isAlive.Value || drone._attackerClientId == casterClientId)
                    continue;

                if ((drone.transform.position - center).sqrMagnitude <= rSqr)
                {
                    drone.DestroyDroneServer(true);
                    cleared++;
                }
            }

            return cleared;
        }

        [Server]
        public static NetworkHackingDrone SpawnFromAircraftServer(
            NetworkObject prefab,
            NetworkAircraft shooter,
            Vector3 origin,
            Vector3 shotDirection,
            in HackingDroneLaunchConfig config)
        {
            if (prefab == null || shooter == null || shooter.NetworkManager == null)
                return null;

            Vector3 dir = shotDirection.sqrMagnitude > 0.0001f ? shotDirection.normalized : shooter.transform.forward;
            Vector3 spawnPos = origin + dir * 5.0f;
            Quaternion spawnRot = Quaternion.LookRotation(dir, shooter.transform.up);

            NetworkObject nob = shooter.NetworkManager.GetPooledInstantiated(prefab, spawnPos, spawnRot, true);
            shooter.ServerManager.Spawn(nob);

            NetworkHackingDrone drone = nob.GetComponent<NetworkHackingDrone>();
            if (drone != null)
                drone.InitializeServer(config);
            return drone;
        }

        [Server]
        public void InitializeServer(in HackingDroneLaunchConfig config)
        {
            _velocity.Value = config.InitialVelocity;
            _targetAircraft.Value = config.TargetAircraft;
            _isHacking.Value = false;
            _isAlive.Value = true;
            _markedDamageMultiplierSync.Value = config.MarkedDamageMultiplier > 1f ? config.MarkedDamageMultiplier : 1f;
            _hackEndTickSync.Value = 0;

            _attackerConnection = config.AttackerConnection;
            _attackerClientId = config.AttackerClientId;
            _attackerName = config.AttackerName;
            _sourceAbilityId = config.SourceAbilityId;
            _shooterAircraft = config.ShooterAircraft;
            _approachSpeed = Mathf.Max(80f, config.ApproachSpeed);
            _approachTurnRateDeg = Mathf.Max(30f, config.ApproachTurnRateDeg);
            _hackRange = Mathf.Max(20f, config.HackRange);
            _orbitRadius = Mathf.Clamp(config.OrbitRadius, 25f, _hackRange * 0.92f);
            _orbitAngularSpeedDeg = Mathf.Max(10f, config.OrbitAngularSpeedDeg);
            _maxHackDurationSeconds = config.MaxHackDurationSeconds;
            _expiryShockDamage = Mathf.Max(0f, config.ExpiryShockDamage);
            _expiryEmpDurationSeconds = Mathf.Max(0f, config.ExpiryEmpDurationSeconds);
            _expiryEmpSpeedMult = config.ExpiryEmpSpeedMultiplier > 0f ? config.ExpiryEmpSpeedMultiplier : 0.03f;
            _expiryEmpTurnMult = config.ExpiryEmpTurnMultiplier > 0f ? config.ExpiryEmpTurnMultiplier : 0.005f;
            _expiryEmpRollMult = config.ExpiryEmpRollMultiplier > 0f ? config.ExpiryEmpRollMultiplier : 0.005f;
            _orbitAngleDeg = 0f;

            float tickDelta = TimeManager != null ? (float)TimeManager.TickDelta : (1f / 60f);
            uint nowTick = TimeManager != null ? TimeManager.Tick : 0;
            uint approachTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(2f, config.MaxApproachSeconds) / tickDelta));
            _despawnTick = nowTick + approachTicks;
        }

        [Server]
        private bool IsAttackerJammed()
        {
            NetworkAircraft attackerAc = _shooterAircraft != null ? _shooterAircraft.GetComponent<NetworkAircraft>() : null;
            if (attackerAc == null)
            {
                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
                {
                    NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                    if (ac != null && ac.OwnerId == _attackerClientId)
                    {
                        attackerAc = ac;
                        break;
                    }
                }
            }

            return attackerAc != null && IsAircraftHacked(attackerAc, out _);
        }

        private void Update()
        {
            if (!_isAlive.Value)
                return;

            if (_velocity.Value.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(_velocity.Value.normalized, Vector3.up);

            if (!IsServerStarted && IsClientStarted)
                transform.position += _velocity.Value * Time.deltaTime;
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted || !_isAlive.Value)
                return;

            uint tick = TimeManager.Tick;
            float dt = (float)TimeManager.TickDelta;

            if (tick >= _despawnTick)
            {
                if (_isHacking.Value)
                    TriggerExpiryElectroShockServer(_targetAircraft.Value);
                DestroyDroneServer(false);
                return;
            }

            bool ownerJammed = !_isHacking.Value && IsAttackerJammed();
            NetworkObject targetNob = _targetAircraft.Value;
            if (ownerJammed)
            {
                if (targetNob != null)
                    _targetAircraft.Value = null;
                targetNob = null;
            }
            else if (targetNob == null || !targetNob.IsSpawned)
            {
                if (_isHacking.Value)
                {
                    DestroyDroneServer(false);
                    return;
                }

                targetNob = TryFindForwardTarget();
                if (targetNob != null)
                    _targetAircraft.Value = targetNob;
            }

            if (targetNob != null)
            {
                NetworkAircraftHealth targetHp = targetNob.GetComponent<NetworkAircraftHealth>();
                NetworkHoloClone targetClone = targetNob.GetComponent<NetworkHoloClone>();
                NetworkAircraft targetStealthAc = targetNob.GetComponent<NetworkAircraft>();
                bool dead = (targetHp != null && !targetHp.IsAlive) || (targetClone != null && !targetClone.IsAlive);
                if (dead || (!_isHacking.Value && targetStealthAc != null && targetStealthAc.IsStealthed))
                {
                    DestroyDroneServer(false);
                    return;
                }
            }

            if (!_isHacking.Value)
            {
                TickApproachServer(tick, dt, targetNob);
            }
            else
            {
                TickHackingOrbitServer(dt, targetNob);
            }
        }

        [Server]
        private void TickApproachServer(uint tick, float dt, NetworkObject targetNob)
        {
            Vector3 dir = _velocity.Value.sqrMagnitude > 0.01f ? _velocity.Value.normalized : transform.forward;
            if (targetNob != null)
            {
                Vector3 toTarget = targetNob.transform.position - transform.position;
                float dist = toTarget.magnitude;
                if (dist <= _hackRange)
                {
                    BeginHackingServer(tick, targetNob);
                    return;
                }

                if (dist > 0.01f)
                {
                    float maxRad = _approachTurnRateDeg * Mathf.Deg2Rad * dt;
                    dir = Vector3.RotateTowards(dir, toTarget / dist, maxRad, 0f);
                }
            }

            Vector3 vel = dir * _approachSpeed;
            _velocity.Value = vel;
            transform.position += vel * dt;
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }

        [Server]
        private void BeginHackingServer(uint tick, NetworkObject targetNob)
        {
            _isHacking.Value = true;
            Vector3 offset = transform.position - targetNob.transform.position;
            _orbitAngleDeg = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;

            if (_maxHackDurationSeconds > 0f && TimeManager != null)
            {
                uint hackTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(_maxHackDurationSeconds / (float)TimeManager.TickDelta));
                _despawnTick = tick + hackTicks;
                _hackEndTickSync.Value = _despawnTick;
            }
            else
            {
                _despawnTick = uint.MaxValue;
                _hackEndTickSync.Value = 0;
            }

            PlayPulseObserversRpc(transform.position, new Color(0.88f, 0.25f, 1f), 14f);
        }

        [Server]
        private void TickHackingOrbitServer(float dt, NetworkObject targetNob)
        {
            if (targetNob == null)
            {
                DestroyDroneServer(false);
                return;
            }

            _orbitAngleDeg = (_orbitAngleDeg + _orbitAngularSpeedDeg * dt) % 360f;
            float rad = _orbitAngleDeg * Mathf.Deg2Rad;

            // Circle wide around the victim at slow angular rate inside <100u so they can turn and shoot it down.
            Vector3 desiredOffset = new Vector3(
                Mathf.Sin(rad) * _orbitRadius,
                Mathf.Sin(rad * 2f) * 12f,
                Mathf.Cos(rad) * _orbitRadius);
            Vector3 desiredPos = targetNob.transform.position + desiredOffset;

            Vector3 toDesired = desiredPos - transform.position;
            NetworkAircraft targetAc = targetNob.GetComponent<NetworkAircraft>();
            NetworkHoloClone targetClone = targetAc == null ? targetNob.GetComponent<NetworkHoloClone>() : null;
            float targetSpeed = targetAc != null ? targetAc.CurrentState.Speed : (targetClone != null ? targetClone.Speed : 80f);
            float maxFollowSpeed = targetSpeed + 95f;

            Vector3 newPos = Vector3.MoveTowards(transform.position, desiredPos, maxFollowSpeed * dt);
            Vector3 actualVel = (newPos - transform.position) / Mathf.Max(0.0001f, dt);

            _velocity.Value = actualVel;
            transform.position = newPos;
            if (toDesired.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(toDesired.normalized, Vector3.up);
        }

        [Server]
        private NetworkObject TryFindForwardTarget()
        {
            NetworkObject best = null;
            float bestDist = 240f;
            Vector3 fwd = transform.forward;
            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                if (ac == null || ac.OwnerId == _attackerClientId || ac.NetworkObject == null || ac.IsStealthed)
                    continue;
                NetworkAircraftHealth hp = ac.GetComponent<NetworkAircraftHealth>();
                if (hp != null && !hp.IsAlive)
                    continue;

                Vector3 delta = ac.transform.position - transform.position;
                float dist = delta.magnitude;
                if (dist <= bestDist && Vector3.Angle(fwd, delta) <= 35f)
                {
                    bestDist = dist;
                    best = ac.NetworkObject;
                }
            }

            for (int i = 0; i < NetworkHoloClone.ActiveClones.Count; i++)
            {
                NetworkHoloClone clone = NetworkHoloClone.ActiveClones[i];
                if (clone == null || !clone.IsAlive || clone.OwnerClientId == _attackerClientId || clone.NetworkObject == null)
                    continue;

                Vector3 delta = clone.transform.position - transform.position;
                float dist = delta.magnitude;
                if (dist <= bestDist && Vector3.Angle(fwd, delta) <= 35f)
                {
                    bestDist = dist;
                    best = clone.NetworkObject;
                }
            }
            return best;
        }

        [Server]
        public void TakeDamageServer(DamageInfo info)
        {
            if (!_isAlive.Value || info.Amount <= 0f)
                return;

            // Prevent attacker's own accidental launch self-hit before the drone engages.
            if (!_isHacking.Value && info.AttackerClientId == _attackerClientId)
                return;

            if (info.AttackerConnection != null && info.AttackerConnection.FirstObject != null)
            {
                NetworkAircraft attackerAc = info.AttackerConnection.FirstObject.GetComponent<NetworkAircraft>();
                NetworkAbilityLoadout attackerLoadout = attackerAc != null
                    ? attackerAc.GetComponent<NetworkAbilityLoadout>()
                    : null;
                attackerLoadout?.NotifyHitConfirmTargetRpc(info.AttackerConnection, true);
            }

            DestroyDroneServer(true);
        }

        [Server]
        private void TriggerExpiryElectroShockServer(NetworkObject targetNob)
        {
            if (targetNob == null || !targetNob.IsSpawned)
                return;

            NetworkAircraft targetAc = targetNob.GetComponent<NetworkAircraft>();
            NetworkAircraftHealth targetHp = targetNob.GetComponent<NetworkAircraftHealth>();
            if (targetAc == null || (targetHp != null && !targetHp.IsAlive))
                return;

            // Clear active hack flag before zap so configured expiry damage isn't doubled by our own mark.
            _isHacking.Value = false;

            if (_expiryEmpDurationSeconds > 0f && TimeManager != null)
            {
                uint empTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(_expiryEmpDurationSeconds / (float)TimeManager.TickDelta));
                targetAc.AddOrRefreshFlightModifier(FlightModifier.Create(
                    "emp_shock",
                    _expiryEmpSpeedMult,
                    _expiryEmpTurnMult,
                    _expiryEmpRollMult,
                    TimeManager.Tick + empTicks));
            }

            if (_expiryShockDamage > 0f && targetHp != null)
            {
                targetHp.TakeDamageServer(new DamageInfo
                {
                    Amount = _expiryShockDamage,
                    AttackerConnection = _attackerConnection,
                    AttackerClientId = _attackerClientId,
                    AttackerName = _attackerName,
                    SourceAbilityId = _sourceAbilityId,
                    HitPoint = targetAc.transform.position,
                    IsSplash = false
                });
            }
            else if (_attackerConnection != null && _attackerConnection.IsActive && _attackerConnection.FirstObject != null)
            {
                NetworkAircraft attackerAc = _attackerConnection.FirstObject.GetComponent<NetworkAircraft>();
                NetworkAbilityLoadout attackerLoadout = attackerAc != null
                    ? attackerAc.GetComponent<NetworkAbilityLoadout>()
                    : null;
                attackerLoadout?.NotifyHitConfirmTargetRpc(_attackerConnection, false);
            }

            PlayPulseObserversRpc(targetAc.transform.position, new Color(0.28f, 0.92f, 1f), 26f);
        }

        [Server]
        private void DestroyDroneServer(bool exploded)
        {
            if (!_isAlive.Value)
                return;

            _isAlive.Value = false;
            _isHacking.Value = false;
            _targetAircraft.Value = null;
            _hackEndTickSync.Value = 0;

            if (exploded)
                PlayPulseObserversRpc(transform.position, new Color(0.92f, 0.35f, 1f), 22f);

            if (ServerManager != null && NetworkObject != null && NetworkObject.IsSpawned)
                ServerManager.Despawn(NetworkObject);
            else
                Destroy(gameObject);
        }

        [ObserversRpc]
        private void PlayPulseObserversRpc(Vector3 center, Color color, float expandSpeed)
        {
            LocalVisualEffectRunner.SpawnCyberHack(center, Mathf.Max(14f, expandSpeed * 0.45f), color);
        }
    }
}
