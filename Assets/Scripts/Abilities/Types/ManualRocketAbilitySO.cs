using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Secondary Manual-Aim Guided Missile: requires keeping both the target and the missile
    /// inside a modifiable HUD guidance circle while limited fuel burns.
    /// </summary>
    [CreateAssetMenu(fileName = "ManualRocketAbility", menuName = "AirCroft/Abilities/Manual Guided Missile")]
    public class ManualRocketAbilitySO : AbilityDefinitionSO
    {
        [Header("Projectile & Manual Guidance Tuning")]
        [SerializeField] private NetworkObject _rocketPrefab;
        [Tooltip("Modifiable HUD guidance circle radius as a fraction of screen height (e.g. 0.073 = ~15% diameter).")]
        [Range(0.03f, 0.45f)]
        [SerializeField] private float _hudCircleSizeRatio = 0.073f;
        [Tooltip("Maximum angular steering rate (deg/s) while guiding toward the aimed target.")]
        [SerializeField] private float _guidanceTurnRateDeg = 135f;
        [Tooltip("Proximity detonation radius around the missile.")]
        [SerializeField] private float _proximityRadius = 4.2f;

        public override bool UsesTargetRange => true;
        public override bool RequiresRadarLock => true;
        public float HudCircleSizeRatio => _hudCircleSizeRatio;
        public float GuidanceTurnRateDeg => _guidanceTurnRateDeg;

        public void SetRocketPrefab(NetworkObject prefab) => _rocketPrefab = prefab;

        public override float TelemetryRangeMeters
        {
            get
            {
                AbilityRuntimeParams p = BaseParams;
                if (p.Range > 1f) return p.Range;
                return Mathf.Max(0f, p.ProjectileSpeed * p.DurationSeconds);
            }
        }

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"FUEL {p.DurationSeconds:0.#}S");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                ManualRocketAbilitySO def = Definition as ManualRocketAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._rocketPrefab == null || shooter == null)
                    return;

                Vector3 baseDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;
                float missileSpeed = Mathf.Max(80f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, shooter.CurrentState.Speed);
                float range = Mathf.Max(200f, EffectiveParams.Range);
                float lifetime = range / missileSpeed;
                float fuelSeconds = EffectiveParams.DurationSeconds > 0.2f ? EffectiveParams.DurationSeconds : 4.5f;

                RocketLaunchConfig config = new RocketLaunchConfig
                {
                    Velocity = baseDir * missileSpeed,
                    AttackerConnection = shooter.Owner,
                    AttackerClientId = shooter.OwnerId,
                    AttackerName = shooter.PlayerName,
                    SourceAbilityId = def.AbilityId,
                    Damage = EffectiveParams.Damage,
                    BlastRadius = EffectiveParams.BlastRadius,
                    MaxLifetimeSeconds = lifetime,
                    ProximityRadiusOverride = def._proximityRadius,
                    HomingTarget = Context.Loadout != null ? Context.Loadout.CurrentManualGuidedTarget : null,
                    HomingTurnRateDeg = def._guidanceTurnRateDeg,
                    HomingDurationSeconds = fuelSeconds,
                    IsManualGuided = true,
                    ShooterLoadout = Context.Loadout,
                    HudCircleSizeRatio = def._hudCircleSizeRatio
                };

                NetworkRocketProjectile.SpawnFromAircraftServer(def._rocketPrefab, shooter, origin, baseDir, 4.8f, config);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                LocalVisualEffectRunner.SpawnMissileLaunch(origin, direction, new Color(0.26f, 0.96f, 0.46f), isHeavy: true);
            }
        }
    }
}
