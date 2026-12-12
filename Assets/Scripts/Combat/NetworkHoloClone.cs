using System.Collections.Generic;
using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.Networking;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Utility.Template;
using UnityEngine;

namespace AirCroft.Combat
{
    public struct HoloCloneLaunchConfig
    {
        public Vector3 Velocity;
        public Quaternion Rotation;
        public int OwnerClientId;
        public string DecoyName;
        public float MaxHealth;
        public float LifetimeSeconds;
        public float WeaveFrequency;
        public float WeaveYawAmplitudeDeg;
        public float BankRollAmplitudeDeg;
    }

    /// <summary>
    /// Server-authoritative holographic aircraft decoy: mimics a real pilot's jet visuals, trails,
    /// and enemy HUD nameplate/target-lock behavior to bait shots, missiles, and drones.
    /// </summary>
    public class NetworkHoloClone : TickNetworkBehaviour, IDamageable
    {
        public static readonly List<NetworkHoloClone> ActiveClones = new();

        private readonly SyncVar<Vector3> _velocity = new SyncVar<Vector3>();
        private readonly SyncVar<Quaternion> _rotation = new SyncVar<Quaternion>(Quaternion.identity);
        private readonly SyncVar<int> _ownerClientId = new SyncVar<int>(-1);
        private readonly SyncVar<string> _decoyName = new SyncVar<string>(string.Empty);
        private readonly SyncVar<float> _currentHealth = new SyncVar<float>(25f);
        private readonly SyncVar<float> _maxHealth = new SyncVar<float>(25f);
        private readonly SyncVar<bool> _isAlive = new SyncVar<bool>(true);

        private Vector3 _baseForward = Vector3.forward;
        private float _flightSpeed = 80f;
        private float _weaveFrequency = 0.65f;
        private float _weaveYawAmplitudeDeg = 20f;
        private float _bankRollAmplitudeDeg = 26f;
        private float _elapsed;
        private uint _despawnTick;
        private TrailRenderer[] _trails;

        public int OwnerClientId => _ownerClientId.Value;
        public string DecoyName => string.IsNullOrEmpty(_decoyName.Value) ? $"Pilot-{_ownerClientId.Value}" : _decoyName.Value;
        public float CurrentHealth => _currentHealth.Value;
        public float MaxHealth => _maxHealth.Value;
        public bool IsAlive => _isAlive.Value;
        public Vector3 Velocity => _velocity.Value;
        public float Speed => _velocity.Value.magnitude;

        private void Awake()
        {
            SetTickCallbacks(TickCallback.Tick);
            _trails = GetComponentsInChildren<TrailRenderer>(true);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (!ActiveClones.Contains(this))
                ActiveClones.Add(this);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (!IsClientStarted)
                ActiveClones.Remove(this);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!ActiveClones.Contains(this))
                ActiveClones.Add(this);
            ClearTrails();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (!IsServerStarted)
                ActiveClones.Remove(this);
            ClearTrails();
        }

        private void OnDestroy()
        {
            ActiveClones.Remove(this);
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
        public static NetworkHoloClone SpawnFromAircraftServer(
            NetworkObject prefab,
            NetworkAircraft caster,
            Vector3 spawnPos,
            Quaternion spawnRot,
            in HoloCloneLaunchConfig config)
        {
            if (prefab == null || caster == null || caster.NetworkManager == null)
                return null;

            NetworkObject nob = caster.NetworkManager.GetPooledInstantiated(prefab, spawnPos, spawnRot, true);
            caster.ServerManager.Spawn(nob);

            NetworkHoloClone clone = nob.GetComponent<NetworkHoloClone>();
            if (clone != null)
                clone.InitializeServer(config);
            return clone;
        }

        [Server]
        public void InitializeServer(in HoloCloneLaunchConfig config)
        {
            _velocity.Value = config.Velocity;
            _rotation.Value = Quaternion.Normalize(config.Rotation);
            _ownerClientId.Value = config.OwnerClientId;
            _decoyName.Value = config.DecoyName ?? string.Empty;

            float hp = Mathf.Max(1f, config.MaxHealth);
            _maxHealth.Value = hp;
            _currentHealth.Value = hp;
            _isAlive.Value = true;

            _flightSpeed = Mathf.Max(30f, config.Velocity.magnitude);
            _baseForward = config.Velocity.sqrMagnitude > 0.01f
                ? config.Velocity.normalized
                : (_rotation.Value * Vector3.forward);
            _weaveFrequency = Mathf.Max(0.1f, config.WeaveFrequency);
            _weaveYawAmplitudeDeg = config.WeaveYawAmplitudeDeg;
            _bankRollAmplitudeDeg = config.BankRollAmplitudeDeg;
            _elapsed = 0f;

            float tickDelta = TimeManager != null ? (float)TimeManager.TickDelta : (1f / 60f);
            uint nowTick = TimeManager != null ? TimeManager.Tick : 0;
            uint lifeTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(1f, config.LifetimeSeconds) / tickDelta));
            _despawnTick = nowTick + lifeTicks;
        }

        private void Update()
        {
            if (!_isAlive.Value)
                return;

            transform.rotation = _rotation.Value;
            if (!IsServerStarted && IsClientStarted)
                transform.position += _velocity.Value * Time.deltaTime;
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted || !_isAlive.Value)
                return;

            if (TimeManager.Tick >= _despawnTick)
            {
                DestroyCloneServer(false);
                return;
            }

            float dt = (float)TimeManager.TickDelta;
            _elapsed += dt;

            float phase = _elapsed * _weaveFrequency * Mathf.PI * 2f;
            float yawOffsetDeg = Mathf.Sin(phase) * _weaveYawAmplitudeDeg;
            float bankDeg = -Mathf.Cos(phase) * _bankRollAmplitudeDeg;

            Vector3 dir = Quaternion.AngleAxis(yawOffsetDeg, Vector3.up) * _baseForward;
            if (transform.position.y < 18f && dir.y < 0.08f)
            {
                dir.y = 0.08f;
                dir.Normalize();
            }

            Quaternion rot = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.AngleAxis(bankDeg, Vector3.forward);
            Vector3 vel = dir * _flightSpeed;

            _rotation.Value = Quaternion.Normalize(rot);
            _velocity.Value = vel;

            Vector3 prevPos = transform.position;
            Vector3 nextPos = prevPos + vel * dt;
            if (nextPos.y < 10f)
                nextPos.y = 10f;

            Vector3 stepDelta = nextPos - prevPos;
            float stepDist = stepDelta.magnitude;
            if (stepDist > 0.001f && Physics.SphereCast(prevPos, 2.2f, stepDelta / stepDist, out RaycastHit envHit, stepDist, AirCroftLayers.EnvironmentMask, QueryTriggerInteraction.Ignore))
            {
                transform.position = envHit.distance > 0f ? envHit.point : prevPos;
                DestroyCloneServer(false);
                return;
            }

            transform.SetPositionAndRotation(nextPos, _rotation.Value);
        }

        [Server]
        public void TakeDamageServer(DamageInfo info)
        {
            if (!_isAlive.Value || info.Amount <= 0f)
                return;

            if (info.AttackerClientId == _ownerClientId.Value)
                return;

            float nextHp = Mathf.Max(0f, _currentHealth.Value - info.Amount);
            _currentHealth.Value = nextHp;

            NotifyAttackerAndOwnerHit(info, destroyed: nextHp <= 0f);

            if (nextHp <= 0f)
                DestroyCloneServer(true);
        }

        [Server]
        private void NotifyAttackerAndOwnerHit(DamageInfo info, bool destroyed)
        {
            if (info.AttackerConnection != null && info.AttackerConnection.IsActive && info.AttackerConnection.FirstObject != null)
            {
                NetworkAircraft attackerAc = info.AttackerConnection.FirstObject.GetComponent<NetworkAircraft>();
                NetworkAbilityLoadout attackerLoadout = attackerAc != null
                    ? attackerAc.GetComponent<NetworkAbilityLoadout>()
                    : null;
                if (attackerLoadout != null)
                {
                    attackerLoadout.NotifyHitConfirmTargetRpc(info.AttackerConnection, false);
                    if (destroyed)
                    {
                        attackerLoadout.NotifyCombatBannerTargetRpc(
                            info.AttackerConnection,
                            "DECOY BAITED! (HOLO-CLONE DESTROYED)",
                            new Color(0.45f, 0.92f, 1f, 0.95f),
                            2.2f);
                    }
                }
            }

            if (destroyed)
            {
                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
                {
                    NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                    if (ac == null || ac.OwnerId != _ownerClientId.Value || ac.Owner == null || !ac.Owner.IsActive)
                        continue;

                    NetworkAbilityLoadout ownerLoadout = ac.GetComponent<NetworkAbilityLoadout>();
                    string who = string.IsNullOrEmpty(info.AttackerName) ? "An enemy" : info.AttackerName;
                    ownerLoadout?.NotifyCombatBannerTargetRpc(
                        ac.Owner,
                        $"{who} SHOT YOUR HOLO-CLONE!",
                        new Color(0.45f, 0.95f, 1f, 0.95f),
                        2.0f);
                    break;
                }
            }
        }

        [Server]
        private void DestroyCloneServer(bool baitedExplosion)
        {
            if (!_isAlive.Value)
                return;

            _isAlive.Value = false;
            Color pulseColor = baitedExplosion
                ? new Color(0.35f, 0.95f, 1f)
                : new Color(0.55f, 0.72f, 1f);
            PlayPulseObserversRpc(transform.position, baitedExplosion ? 34f : 18f, pulseColor);

            if (ServerManager != null && NetworkObject != null && NetworkObject.IsSpawned)
                ServerManager.Despawn(NetworkObject);
            else
                Destroy(gameObject);
        }

        [Server]
        public static int ClearEnemyClonesInRadiusServer(Vector3 center, float radius, int casterClientId)
        {
            float rSqr = radius * radius;
            int cleared = 0;
            for (int i = ActiveClones.Count - 1; i >= 0; i--)
            {
                NetworkHoloClone clone = ActiveClones[i];
                if (clone == null || !clone._isAlive.Value || clone._ownerClientId.Value == casterClientId)
                    continue;

                if ((clone.transform.position - center).sqrMagnitude <= rSqr)
                {
                    clone.DestroyCloneServer(false);
                    cleared++;
                }
            }

            return cleared;
        }

        [ObserversRpc]
        private void PlayPulseObserversRpc(Vector3 center, float expandSpeed, Color color)
        {
            LocalVisualEffectRunner.SpawnPulse(center, expandSpeed, 0.36f, color);
        }
    }
}
