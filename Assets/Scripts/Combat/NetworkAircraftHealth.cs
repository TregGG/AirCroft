using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.Networking;
using FishNet.Component.Spawning;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Utility.Template;
using UnityEngine;

namespace AirCroft.Combat
{
    /// <summary>
    /// Server-authoritative aircraft health, kill/death tracking, explosion, and farthest-spawn respawn loop.
    /// </summary>
    [RequireComponent(typeof(NetworkAircraft))]
    public class NetworkAircraftHealth : TickNetworkBehaviour, IDamageable
    {
        private readonly SyncVar<float> _currentHealth = new SyncVar<float>();
        private readonly SyncVar<bool> _isAlive = new SyncVar<bool>(true);
        private readonly SyncVar<uint> _spawnProtectionEndTick = new SyncVar<uint>();
        private readonly SyncVar<uint> _respawnEndTick = new SyncVar<uint>();
        private readonly SyncVar<int> _kills = new SyncVar<int>();
        private readonly SyncVar<int> _deaths = new SyncVar<int>();
        private readonly SyncVar<string> _lastAttackerName = new SyncVar<string>();

        private NetworkAircraft _aircraft;
        private Collider _hitbox;

        public float CurrentHealth => _currentHealth.Value;
        public float MaxHealth => _aircraft != null && _aircraft.Stats != null ? _aircraft.Stats.MaxHealth : 100f;
        public bool IsAlive => _isAlive.Value;
        public int Kills => _kills.Value;
        public int Deaths => _deaths.Value;
        public string LastAttackerName => _lastAttackerName.Value;

        public bool IsSpawnProtected
        {
            get
            {
                if (TimeManager == null) return false;
                return TimeManager.Tick < _spawnProtectionEndTick.Value;
            }
        }

        public float RespawnRemainingSeconds
        {
            get
            {
                if (_isAlive.Value || TimeManager == null)
                    return 0f;
                uint tick = TimeManager.Tick;
                if (_respawnEndTick.Value <= tick)
                    return 0f;
                return (float)((_respawnEndTick.Value - tick) * TimeManager.TickDelta);
            }
        }

        private void Awake()
        {
            _aircraft = GetComponent<NetworkAircraft>();
            _hitbox = GetComponent<Collider>();
            SetTickCallbacks(TickCallback.Tick);
            _isAlive.OnChange += OnAliveChanged;
        }

        private void OnDestroy()
        {
            _isAlive.OnChange -= OnAliveChanged;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _currentHealth.Value = MaxHealth;
            _isAlive.Value = true;
            _lastAttackerName.Value = string.Empty;
            GrantSpawnProtectionServer();
            ApplyAliveVisuals(true);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyAliveVisuals(_isAlive.Value);
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted || _isAlive.Value)
                return;

            if (TimeManager.Tick >= _respawnEndTick.Value)
                RespawnServer();
        }

        [Server]
        public void TakeDamageServer(DamageInfo info)
        {
            if (!_isAlive.Value || info.Amount <= 0f)
                return;

            // Free-for-all: ignore self-damage, allow damaging any other player.
            if (info.AttackerClientId == OwnerId)
                return;

            if (_aircraft != null && _aircraft.IsKamikazeActive)
                return;

            if (TimeManager != null && TimeManager.Tick < _spawnProtectionEndTick.Value)
                return;

            float dmgMultiplier = NetworkHackingDrone.GetIncomingDamageMultiplier(_aircraft);
            float effectiveAmount = info.Amount * dmgMultiplier;
            float newHealth = Mathf.Max(0f, _currentHealth.Value - effectiveAmount);
            _currentHealth.Value = newHealth;

            bool isKill = newHealth <= 0f;
            NotifyAttackerHit(info, isKill);

            if (isKill)
                HandleDeathServer(info);
        }

        [Server]
        public void AddKillServer()
        {
            _kills.Value++;
        }

        [Server]
        public float HealServer(float amount)
        {
            if (!_isAlive.Value || amount <= 0f)
                return 0f;

            float prev = _currentHealth.Value;
            float next = Mathf.Min(MaxHealth, prev + amount);
            _currentHealth.Value = next;
            return next - prev;
        }

        [Server]
        public void GrantTemporaryProtectionServer(float seconds)
        {
            if (!_isAlive.Value || seconds <= 0f || TimeManager == null)
                return;

            uint ticks = (uint)Mathf.Max(1, Mathf.CeilToInt(seconds / (float)TimeManager.TickDelta));
            uint targetTick = TimeManager.Tick + ticks;
            if (targetTick > _spawnProtectionEndTick.Value)
                _spawnProtectionEndTick.Value = targetTick;
        }

        private void NotifyAttackerHit(DamageInfo info, bool isKill)
        {
            if (info.AttackerConnection == null)
                return;

            for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
            {
                NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                if (ac == null || ac.Owner != info.AttackerConnection)
                    continue;

                NetworkAbilityLoadout loadout = ac.GetComponent<NetworkAbilityLoadout>();
                if (loadout != null)
                {
                    loadout.AddUltChargeServer(isKill ? 28f : 8f);
                    loadout.NotifyHitConfirmTargetRpc(info.AttackerConnection, isKill);
                    if (isKill)
                    {
                        string victimName = _aircraft != null && !string.IsNullOrWhiteSpace(_aircraft.PlayerName)
                            ? _aircraft.PlayerName
                            : "HOSTILE";
                        loadout.NotifyKillConfirmTargetRpc(info.AttackerConnection, victimName, info.SourceAbilityId ?? string.Empty);
                        loadout.TryRetriggerStealthOnKillServer(TimeManager != null ? TimeManager.Tick : 0);
                    }
                }

                if (isKill)
                {
                    NetworkAircraftHealth attackerHealth = ac.GetComponent<NetworkAircraftHealth>();
                    attackerHealth?.AddKillServer();
                }
                break;
            }
        }

        private void HandleDeathServer(DamageInfo info)
        {
            _isAlive.Value = false;
            _deaths.Value++;

            string killer = string.IsNullOrWhiteSpace(info.AttackerName) ? $"Pilot-{info.AttackerClientId}" : info.AttackerName;
            _lastAttackerName.Value = killer;

            float delay = _aircraft != null && _aircraft.Stats != null ? _aircraft.Stats.RespawnDelaySeconds : 3.5f;
            _respawnEndTick.Value = TimeManager.Tick + (uint)Mathf.Max(1, Mathf.CeilToInt(delay / (float)TimeManager.TickDelta));

            NetworkMatchFeed feed = FindFirstObjectByType<NetworkMatchFeed>();
            if (feed != null)
                feed.BroadcastSystemMessageServer($"{killer} shot down {_aircraft.PlayerName}", NetworkMatchFeed.FeedCategory.Kill);
        }

        private void RespawnServer()
        {
            SelectBestSpawnPoint(out Vector3 spawnPos, out Quaternion spawnRot);

            _aircraft.ServerRespawnAt(spawnPos, spawnRot);

            NetworkAbilityLoadout loadout = GetComponent<NetworkAbilityLoadout>();
            loadout?.ResetSlotsOnRespawnServer();

            _currentHealth.Value = MaxHealth;
            _lastAttackerName.Value = string.Empty;
            _isAlive.Value = true;
            GrantSpawnProtectionServer();
        }

        private void GrantSpawnProtectionServer()
        {
            if (TimeManager == null) return;
            float prot = _aircraft != null && _aircraft.Stats != null ? _aircraft.Stats.SpawnProtectionSeconds : 2f;
            _spawnProtectionEndTick.Value = TimeManager.Tick + (uint)Mathf.CeilToInt(prot / (float)TimeManager.TickDelta);
        }

        private void SelectBestSpawnPoint(out Vector3 pos, out Quaternion rot)
        {
            PlayerSpawner spawner = FindFirstObjectByType<PlayerSpawner>();
            Transform[] spawns = spawner != null ? spawner.Spawns : null;
            if (spawns == null || spawns.Length == 0)
            {
                pos = new Vector3(Random.Range(-60f, 60f), 85f, -60f);
                rot = Quaternion.identity;
                return;
            }

            Transform best = spawns[0];
            float bestMinEnemyDist = -1f;

            for (int i = 0; i < spawns.Length; i++)
            {
                Transform candidate = spawns[i];
                if (candidate == null) continue;

                float nearestEnemyDist = float.MaxValue;
                for (int j = 0; j < NetworkAircraft.ActiveAircraft.Count; j++)
                {
                    NetworkAircraft other = NetworkAircraft.ActiveAircraft[j];
                    if (other == null || other == _aircraft) continue;
                    NetworkAircraftHealth otherHp = other.GetComponent<NetworkAircraftHealth>();
                    if (otherHp != null && !otherHp.IsAlive) continue;

                    float d = Vector3.Distance(candidate.position, other.transform.position);
                    if (d < nearestEnemyDist)
                        nearestEnemyDist = d;
                }

                if (nearestEnemyDist > bestMinEnemyDist)
                {
                    bestMinEnemyDist = nearestEnemyDist;
                    best = candidate;
                }
            }

            pos = best.position;
            rot = best.rotation;
        }

        private void OnAliveChanged(bool prev, bool next, bool asServer)
        {
            ApplyAliveVisuals(next);

            if (prev && !next && !asServer)
                LocalVisualEffectRunner.SpawnExplosion(transform.position, 24f, new Color(1f, 0.42f, 0.1f), withSmoke: true);
            else if (prev && !next && IsServerOnlyStarted())
                LocalVisualEffectRunner.SpawnExplosion(transform.position, 24f, new Color(1f, 0.42f, 0.1f), withSmoke: true);
        }

        private bool IsServerOnlyStarted() => IsServerStarted && !IsClientStarted;

        private void ApplyAliveVisuals(bool alive)
        {
            if (_aircraft != null && _aircraft.VisualTarget != null && _aircraft.VisualTarget != transform)
                _aircraft.VisualTarget.gameObject.SetActive(alive);

            if (alive)
                _aircraft?.ApplyStealthVisuals();

            if (_hitbox != null)
                _hitbox.enabled = alive;
        }
    }
}
