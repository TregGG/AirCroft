using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Secondary Hacking Drone ability: deploys a homing 1-HP drone that jams enemy radar
    /// inside 100u while circling wide at slow speed so the victim can spot and shoot it down.
    /// </summary>
    [CreateAssetMenu(fileName = "HackingDroneAbility", menuName = "AirCroft/Abilities/Hacking Drone")]
    public class HackingDroneAbilitySO : AbilityDefinitionSO
    {
        [Header("Drone Prefab & Hacking Tuning")]
        [SerializeField] private NetworkObject _dronePrefab;
        [Tooltip("Distance (units) at which the drone begins jamming the victim's radar.")]
        [SerializeField] private float _hackRange = 100f;
        [Tooltip("Wide circling radius (units) around the victim while hacking.")]
        [SerializeField] private float _orbitRadius = 72f;
        [Tooltip("Slow circling angular speed (deg/s) around the victim so it can be shot down easily.")]
        [SerializeField] private float _orbitAngularSpeedDeg = 32f;
        [Tooltip("Homing turn rate (deg/s) while closing distance to the locked aircraft.")]
        [SerializeField] private float _approachTurnRateDeg = 135f;

        [Header("Marked Prey & Expiry Electro-Shock Tuning")]
        [Tooltip("Incoming damage multiplier applied to the victim while actively hacked (e.g. 1.3 = +30% damage).")]
        [Range(1f, 2.5f)]
        [SerializeField] private float _markedDamageMultiplier = 1.3f;
        [Tooltip("EMP stasis duration (seconds) triggered if the hack timer expires without the drone being destroyed.")]
        [Range(0f, 6f)]
        [SerializeField] private float _expiryEmpDurationSeconds = 1.4f;
        [Tooltip("Target airspeed multiplier during expiry electro-shock.")]
        [Range(0.005f, 1f)]
        [SerializeField] private float _expiryEmpSpeedMultiplier = 0.03f;
        [Tooltip("Target turn multiplier during expiry electro-shock.")]
        [Range(0.005f, 1f)]
        [SerializeField] private float _expiryEmpTurnMultiplier = 0.005f;
        [Tooltip("Target roll multiplier during expiry electro-shock.")]
        [Range(0.005f, 1f)]
        [SerializeField] private float _expiryEmpRollMultiplier = 0.005f;

        public override bool UsesTargetRange => true;
        public override bool RequiresRadarLock => true;
        public float HackRange => _hackRange;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"JAM {p.DurationSeconds:0.#}S");
            chips.Add($"RNG {Mathf.RoundToInt(p.Range)}M");
            int bonusPct = Mathf.RoundToInt(Mathf.Max(0f, (_markedDamageMultiplier - 1f) * 100f));
            if (bonusPct > 0)
                chips.Add($"+{bonusPct}% DMG");
            if (_expiryEmpDurationSeconds > 0.05f)
                chips.Add($"END EMP {_expiryEmpDurationSeconds:0.#}S");
            chips.Add(FormatResourceChip());
        }
        public float OrbitRadius => _orbitRadius;
        public float OrbitAngularSpeedDeg => _orbitAngularSpeedDeg;
        public float MarkedDamageMultiplier => _markedDamageMultiplier;
        public float ExpiryEmpDurationSeconds => _expiryEmpDurationSeconds;

        public void SetDronePrefab(NetworkObject prefab) => _dronePrefab = prefab;

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                HackingDroneAbilitySO def = Definition as HackingDroneAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._dronePrefab == null || shooter == null)
                    return;

                Vector3 baseDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;
                float approachSpeed = Mathf.Max(120f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, shooter.CurrentState.Speed);
                float maxApproachTime = Mathf.Max(3f, EffectiveParams.Range / approachSpeed);

                NetworkObject targetNob = null;
                if (Context.TargetLock != null && Context.TargetLock.HasLock)
                    targetNob = Context.TargetLock.LockedTargetObject;

                HackingDroneLaunchConfig config = new HackingDroneLaunchConfig
                {
                    InitialVelocity = baseDir * approachSpeed,
                    AttackerConnection = shooter.Owner,
                    AttackerClientId = shooter.OwnerId,
                    AttackerName = shooter.PlayerName,
                    SourceAbilityId = def.AbilityId,
                    ShooterAircraft = shooter.NetworkObject,
                    TargetAircraft = targetNob,
                    ApproachSpeed = approachSpeed,
                    ApproachTurnRateDeg = def._approachTurnRateDeg,
                    HackRange = def._hackRange,
                    OrbitRadius = def._orbitRadius,
                    OrbitAngularSpeedDeg = def._orbitAngularSpeedDeg,
                    MaxApproachSeconds = maxApproachTime,
                    MaxHackDurationSeconds = EffectiveParams.DurationSeconds,
                    MarkedDamageMultiplier = def._markedDamageMultiplier,
                    ExpiryShockDamage = EffectiveParams.Damage,
                    ExpiryEmpDurationSeconds = def._expiryEmpDurationSeconds,
                    ExpiryEmpSpeedMultiplier = def._expiryEmpSpeedMultiplier,
                    ExpiryEmpTurnMultiplier = def._expiryEmpTurnMultiplier,
                    ExpiryEmpRollMultiplier = def._expiryEmpRollMultiplier
                };

                NetworkHackingDrone.SpawnFromAircraftServer(def._dronePrefab, shooter, origin, baseDir, config);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                LocalVisualEffectRunner.SpawnCyberHack(origin, 14f, new Color(0.88f, 0.28f, 1f));
            }
        }
    }
}
