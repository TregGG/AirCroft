using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.Audio;
using AirCroft.Networking;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Utility.Template;
using UnityEngine;

namespace AirCroft.Combat
{
    public struct WingmanLaunchConfig
    {
        public NetworkObject LeaderAircraft;
        public Vector3 FormationOffset;
        public float LifetimeSeconds;
        public float EngageRange;
        public float FireConeHalfAngleDeg;
        public float FireRatePerSecond;
        public float RoundDamage;
        public float RoundSpeed;
        public float HitRadius;
        public string SourceAbilityId;
    }

    /// <summary>
    /// Server-authoritative spectral escort wingman spawned by Phantom Squadron Ultimate.
    /// Mirrors the leader's flight formation and fires lead-predicted ballistic tracer bursts at enemies.
    /// </summary>
    public class NetworkPhantomWingman : TickNetworkBehaviour
    {
        private readonly SyncVar<NetworkObject> _leaderAircraft = new SyncVar<NetworkObject>();
        private readonly SyncVar<Vector3> _formationOffset = new SyncVar<Vector3>();

        private float _engageRange = 800f;
        private float _fireConeHalfAngleDeg = 65f;
        private float _fireInterval = 0.22f;
        private float _roundDamage = 7f;
        private float _roundSpeed = 780f;
        private float _hitRadius = 3.2f;
        private string _sourceAbilityId = "ult_phantom_squadron";
        private uint _despawnTick;
        private uint _nextFireTick;
        private bool _alive;
        private TrailRenderer[] _trails;

        private void Awake()
        {
            SetTickCallbacks(TickCallback.Tick);
            _trails = GetComponentsInChildren<TrailRenderer>(true);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ClearTrails();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            ClearTrails();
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
        public static NetworkPhantomWingman SpawnWingmanServer(
            NetworkObject prefab,
            NetworkAircraft leader,
            in WingmanLaunchConfig config)
        {
            if (prefab == null || leader == null || leader.NetworkManager == null)
                return null;

            Vector3 spawnPos = leader.CurrentState.Position + leader.CurrentState.Rotation * config.FormationOffset;
            Quaternion spawnRot = leader.CurrentState.Rotation;
            NetworkObject nob = leader.NetworkManager.GetPooledInstantiated(prefab, spawnPos, spawnRot, true);
            leader.ServerManager.Spawn(nob);

            NetworkPhantomWingman wingman = nob.GetComponent<NetworkPhantomWingman>();
            if (wingman != null)
                wingman.InitializeServer(config);
            return wingman;
        }

        [Server]
        public void InitializeServer(in WingmanLaunchConfig config)
        {
            _leaderAircraft.Value = config.LeaderAircraft;
            _formationOffset.Value = config.FormationOffset;
            _engageRange = Mathf.Max(150f, config.EngageRange);
            _fireConeHalfAngleDeg = Mathf.Clamp(config.FireConeHalfAngleDeg, 15f, 180f);
            _fireInterval = 1f / Mathf.Max(0.5f, config.FireRatePerSecond);
            _roundDamage = Mathf.Max(1f, config.RoundDamage);
            _roundSpeed = Mathf.Max(150f, config.RoundSpeed);
            _hitRadius = Mathf.Max(0.5f, config.HitRadius);
            _sourceAbilityId = config.SourceAbilityId ?? "ult_phantom_squadron";
            _alive = true;

            float tickDelta = TimeManager != null ? (float)TimeManager.TickDelta : (1f / 60f);
            uint nowTick = TimeManager != null ? TimeManager.Tick : 0;
            uint lifeTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(1f, config.LifetimeSeconds) / tickDelta));
            _despawnTick = nowTick + lifeTicks;
            _nextFireTick = nowTick + (uint)Mathf.Max(1, Mathf.RoundToInt(0.35f / tickDelta));
        }

        private void Update()
        {
            if (!IsServerStarted && IsClientStarted)
            {
                NetworkObject leaderNob = _leaderAircraft.Value;
                if (leaderNob != null)
                {
                    Vector3 targetPos = leaderNob.transform.position + leaderNob.transform.rotation * _formationOffset.Value;
                    transform.position = Vector3.Lerp(transform.position, targetPos, 1f - Mathf.Exp(-14f * Time.deltaTime));
                    transform.rotation = Quaternion.Slerp(transform.rotation, leaderNob.transform.rotation, 1f - Mathf.Exp(-12f * Time.deltaTime));
                }
            }
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted || !_alive)
                return;

            uint tick = TimeManager.Tick;
            NetworkObject leaderNob = _leaderAircraft.Value;
            if (tick >= _despawnTick || leaderNob == null || !leaderNob.IsSpawned)
            {
                DespawnWingmanServer();
                return;
            }

            NetworkAircraft leader = leaderNob.GetComponent<NetworkAircraft>();
            NetworkAircraftHealth leaderHp = leaderNob.GetComponent<NetworkAircraftHealth>();
            if (leader == null || (leaderHp != null && !leaderHp.IsAlive) || leader.IsStealthed || leader.IsKamikazeActive)
            {
                DespawnWingmanServer();
                return;
            }

            float dt = (float)TimeManager.TickDelta;
            Vector3 desiredPos = leader.CurrentState.Position + leader.CurrentState.Rotation * _formationOffset.Value;
            if (desiredPos.y < 10f)
                desiredPos.y = 10f;

            Vector3 newPos = Vector3.Lerp(transform.position, desiredPos, 1f - Mathf.Exp(-14f * dt));
            Quaternion newRot = Quaternion.Slerp(transform.rotation, leader.CurrentState.Rotation, 1f - Mathf.Exp(-12f * dt));
            transform.SetPositionAndRotation(newPos, newRot);

            if (tick >= _nextFireTick)
            {
                TryFireAtTargetServer(leader, tick);
            }
        }

        [Server]
        private void TryFireAtTargetServer(NetworkAircraft leader, uint tick)
        {
            Transform targetTransform;
            Vector3 targetVel;
            if (!FindBestTarget(leader, out targetTransform, out targetVel))
                return;

            Vector3 muzzle = transform.position + transform.forward * 3.5f;
            float effectiveRoundSpeed = _roundSpeed + Mathf.Max(0f, leader.CurrentState.Speed);

            if (!ConnectionUI.TryComputeInterceptPoint(
                    muzzle,
                    effectiveRoundSpeed,
                    targetTransform.position,
                    targetVel,
                    _engageRange + 250f,
                    out Vector3 aimPoint))
            {
                float dist = Vector3.Distance(muzzle, targetTransform.position);
                float fallbackTime = Mathf.Clamp(dist / Mathf.Max(120f, effectiveRoundSpeed), 0f, 1.4f);
                aimPoint = targetTransform.position + targetVel * fallbackTime;
            }

            Vector3 shotDir = (aimPoint - muzzle).normalized;
            ServerBallisticManager.SpawnRoundServer(
                muzzle,
                shotDir * effectiveRoundSpeed,
                _hitRadius,
                _engageRange + 250f,
                _roundDamage,
                leader,
                _sourceAbilityId);

            PlayWingmanShotObserversRpc(muzzle, shotDir, effectiveRoundSpeed, Mathf.Min(0.95f, (_engageRange + 250f) / effectiveRoundSpeed));

            uint intervalTicks = (uint)Mathf.Max(1, Mathf.RoundToInt(_fireInterval / (float)TimeManager.TickDelta));
            _nextFireTick = tick + intervalTicks;
        }

        [Server]
        private bool FindBestTarget(NetworkAircraft leader, out Transform targetTransform, out Vector3 targetVel)
        {
            targetTransform = null;
            targetVel = Vector3.zero;

            Vector3 pos = transform.position;
            Vector3 fwd = leader.transform.forward;

            NetworkTargetLock lockComp = leader.GetComponent<NetworkTargetLock>();
            if (lockComp != null && lockComp.HasLock && lockComp.LockedVisualTransform != null)
            {
                NetworkAircraft lockedAc = lockComp.LockedAircraft;
                if (lockedAc == null || !lockedAc.IsStealthed)
                {
                    Vector3 delta = lockComp.LockedVisualTransform.position - pos;
                    if (delta.magnitude <= _engageRange + 150f && Vector3.Angle(fwd, delta) <= _fireConeHalfAngleDeg + 45f)
                    {
                        targetTransform = lockComp.LockedVisualTransform;
                        targetVel = lockComp.LockedVelocity;
                        return true;
                    }
                }
            }

            float bestDist = _engageRange;
            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft other = NetworkAircraft.ActiveAircraft[i];
                if (other == null || other == leader || other.IsStealthed)
                    continue;

                NetworkAircraftHealth hp = other.GetComponent<NetworkAircraftHealth>();
                if (hp != null && !hp.IsAlive)
                    continue;

                Vector3 delta = other.CurrentState.Position - pos;
                float dist = delta.magnitude;
                if (dist <= bestDist && Vector3.Angle(fwd, delta) <= _fireConeHalfAngleDeg)
                {
                    bestDist = dist;
                    targetTransform = other.VisualTarget;
                    targetVel = other.VisualTarget.forward * Mathf.Max(0f, other.CurrentState.Speed);
                }
            }

            return targetTransform != null;
        }

        [Server]
        private void DespawnWingmanServer()
        {
            if (!_alive)
                return;

            _alive = false;
            PlayDisappearObserversRpc(transform.position);
            if (ServerManager != null && NetworkObject != null && NetworkObject.IsSpawned)
                ServerManager.Despawn(NetworkObject);
            else
                Destroy(gameObject);
        }

        [ObserversRpc]
        private void PlayWingmanShotObserversRpc(Vector3 origin, Vector3 direction, float speed, float lifetime)
        {
            AirCroftAudioManager.PlayWorld(AirCroftSfxId.PhantomWingmanShot, origin, 0.52f, 24f, 480f);
            LocalVisualEffectRunner.SpawnTracerBolt(
                origin,
                direction,
                speed,
                lifetime,
                new Vector3(0.32f, 0.32f, 2.2f),
                new Color(0.45f, 0.96f, 1f),
                new Color(0.25f, 0.65f, 1f, 0.6f),
                0.42f,
                0.08f);
        }

        [ObserversRpc]
        private void PlayDisappearObserversRpc(Vector3 pos)
        {
            LocalVisualEffectRunner.SpawnPulse(pos, 22f, 0.32f, new Color(0.42f, 0.85f, 1f));
        }
    }
}
