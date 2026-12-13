using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// High-velocity EMP Shock Rocket: travels at bullet speed with a large blast radius
    /// and holds hit aircraft nearly stationary/unable to turn for DurationSeconds.
    /// </summary>
    [CreateAssetMenu(fileName = "ShockRocketAbility", menuName = "AirCroft/Abilities/Shock Rocket")]
    public class ShockRocketAbilitySO : AbilityDefinitionSO
    {
        [Header("Projectile & EMP Stasis Tuning")]
        [SerializeField] private NetworkObject _rocketPrefab;
        [Tooltip("Generous swept proximity trigger radius so fast bullet-speed shots detonate reliably near targets.")]
        [SerializeField] private float _proximityRadius = 9.5f;
        [Tooltip("Target airspeed multiplier while stunned (near 0 holds the plane almost stationary).")]
        [Range(0.005f, 1f)]
        [SerializeField] private float _stunSpeedMultiplier = 0.03f;
        [Tooltip("Target pitch/yaw turn multiplier while stunned (near 0 prevents turning).")]
        [Range(0.005f, 1f)]
        [SerializeField] private float _stunTurnMultiplier = 0.005f;
        [Tooltip("Target roll multiplier while stunned (near 0 prevents rolling).")]
        [Range(0.005f, 1f)]
        [SerializeField] private float _stunRollMultiplier = 0.005f;

        public override bool UsesTargetRange => true;
        public float ProximityRadius => _proximityRadius;
        public float StunSpeedMultiplier => _stunSpeedMultiplier;
        public float StunTurnMultiplier => _stunTurnMultiplier;
        public float StunRollMultiplier => _stunRollMultiplier;

        public void SetRocketPrefab(NetworkObject prefab) => _rocketPrefab = prefab;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"EMP {p.DurationSeconds:0.#}S");
            chips.Add($"BLAST {Mathf.RoundToInt(p.BlastRadius)}M");
            chips.Add($"RNG {Mathf.RoundToInt(p.Range)}M");
            chips.Add($"SPD {Mathf.RoundToInt(p.ProjectileSpeed)}M/S");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                ShockRocketAbilitySO def = Definition as ShockRocketAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._rocketPrefab == null || shooter == null)
                    return;

                Vector3 baseDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;
                float rocketSpeed = Mathf.Max(80f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, shooter.CurrentState.Speed);
                float range = Mathf.Max(150f, EffectiveParams.Range);
                float lifetime = range / rocketSpeed;

                RocketLaunchConfig config = new RocketLaunchConfig
                {
                    Velocity = baseDir * rocketSpeed,
                    AttackerConnection = shooter.Owner,
                    AttackerClientId = shooter.OwnerId,
                    AttackerName = shooter.PlayerName,
                    SourceAbilityId = def.AbilityId,
                    Damage = EffectiveParams.Damage,
                    BlastRadius = EffectiveParams.BlastRadius,
                    MaxLifetimeSeconds = lifetime,
                    ProximityRadiusOverride = def._proximityRadius,
                    EmpDurationSeconds = Mathf.Max(0.2f, EffectiveParams.DurationSeconds),
                    EmpSpeedMultiplier = def._stunSpeedMultiplier,
                    EmpTurnMultiplier = def._stunTurnMultiplier,
                    EmpRollMultiplier = def._stunRollMultiplier
                };

                NetworkRocketProjectile.SpawnFromAircraftServer(def._rocketPrefab, shooter, origin, baseDir, 4.8f, config);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                LocalVisualEffectRunner.SpawnMissileLaunch(origin, direction, new Color(0.22f, 0.94f, 1f), isHeavy: true);
            }
        }
    }
}
