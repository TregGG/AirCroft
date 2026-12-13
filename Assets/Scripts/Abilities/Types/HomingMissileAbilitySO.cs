using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Balanced Secondary homing missile: tracks the pilot's MMB-locked target with a capped turn rate,
    /// finite motor burn, forward launch cone, and target HUD missile-incoming warning.
    /// </summary>
    [CreateAssetMenu(fileName = "HomingMissileAbility", menuName = "AirCroft/Abilities/Homing Missile")]
    public class HomingMissileAbilitySO : AbilityDefinitionSO
    {
        [Header("Missile Prefab & Guidance Balance")]
        [SerializeField] private NetworkObject _missilePrefab;
        [Tooltip("Maximum angular turn speed (deg/s) so nimble planes can break lock with sharp maneuvers.")]
        [SerializeField] private float _homingTurnRateDeg = 62f;
        [Tooltip("Half-angle cone (deg) in front of the nose within which a locked target can be tracked on launch.")]
        [SerializeField] private float _lockConeHalfAngleDeg = 48f;
        [Tooltip("Max time (seconds) the missile guides before running out of fuel.")]
        [SerializeField] private float _homingBurnSeconds = 2.6f;

        public override bool UsesTargetRange => true;
        public override bool RequiresRadarLock => true;
        public float HomingTurnRateDeg => _homingTurnRateDeg;
        public float LockConeHalfAngleDeg => _lockConeHalfAngleDeg;
        public float HomingBurnSeconds => _homingBurnSeconds;

        public void SetMissilePrefab(NetworkObject prefab) => _missilePrefab = prefab;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"DMG {Mathf.RoundToInt(p.Damage)}");
            chips.Add($"BLAST {Mathf.RoundToInt(p.BlastRadius)}M");
            chips.Add($"RNG {Mathf.RoundToInt(p.Range)}M");
            chips.Add($"LOCK {Mathf.RoundToInt(_lockConeHalfAngleDeg)}\u00B0");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                HomingMissileAbilitySO def = Definition as HomingMissileAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._missilePrefab == null || shooter == null)
                    return;

                Vector3 baseDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;
                float missileSpeed = Mathf.Max(80f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, shooter.CurrentState.Speed);
                float range = Mathf.Max(200f, EffectiveParams.Range);
                float lifetime = range / missileSpeed;

                NetworkObject lockedNob = null;
                if (Context.TargetLock != null && Context.TargetLock.HasLock)
                {
                    Transform candidateTarget = Context.TargetLock.LockedVisualTransform;
                    NetworkObject candidateNob = Context.TargetLock.LockedTargetObject;
                    if (candidateTarget != null && candidateNob != null)
                    {
                        Vector3 toTarget = (candidateTarget.position - origin).normalized;
                        if (Vector3.Angle(baseDir, toTarget) <= def._lockConeHalfAngleDeg)
                            lockedNob = candidateNob;
                    }
                }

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
                    ProximityRadiusOverride = 4.2f,
                    HomingTarget = lockedNob,
                    HomingTurnRateDeg = lockedNob != null ? def._homingTurnRateDeg : 0f,
                    HomingDurationSeconds = def._homingBurnSeconds
                };

                NetworkRocketProjectile.SpawnFromAircraftServer(def._missilePrefab, shooter, origin, baseDir, 4.8f, config);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                LocalVisualEffectRunner.SpawnMissileLaunch(origin, direction, new Color(1f, 0.36f, 0.14f), isHeavy: true);
            }
        }
    }
}
