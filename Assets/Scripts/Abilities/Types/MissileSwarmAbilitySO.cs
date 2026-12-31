using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Audio;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Ultimate Missile Swarm: fires a fanning salvo of micro homing missiles from both wing pylons
    /// that curve onto the locked target or split across all enemies inside a wide forward cone.
    /// </summary>
    [CreateAssetMenu(fileName = "MissileSwarmAbility", menuName = "AirCroft/Abilities/Missile Swarm Ult")]
    public class MissileSwarmAbilitySO : AbilityDefinitionSO
    {
        [Header("Missile Swarm Tuning")]
        [SerializeField] private NetworkObject _swarmMissilePrefab;
        [Range(3, 16)]
        [SerializeField] private int _missileCount = 8;
        [SerializeField] private float _homingTurnRateDeg = 88f;
        [SerializeField] private float _coneHalfAngleDeg = 60f;
        [SerializeField] private float _fanOutSpreadDeg = 38f;
        [SerializeField] private float _proximityRadius = 4.5f;

        public override bool UsesTargetRange => true;
        public float ConeHalfAngleDeg => _coneHalfAngleDeg;

        public void SetMissilePrefab(NetworkObject prefab) => _swarmMissilePrefab = prefab;

        public override float TelemetryDamageScore => BaseParams.Damage * Mathf.Max(1, _missileCount);
        public override string TelemetryDamageLabel => $"{Mathf.RoundToInt(BaseParams.Damage)}x{_missileCount}";
        public override float TelemetryRangeMeters => BaseParams.Range > 1f ? BaseParams.Range : 2400f;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            chips.Add($"{_missileCount} MISSILES");
            chips.Add($"CONE {Mathf.RoundToInt(_coneHalfAngleDeg)}\u00B0");
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            private readonly List<NetworkObject> _candidates = new();

            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                MissileSwarmAbilitySO def = Definition as MissileSwarmAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._swarmMissilePrefab == null || shooter == null)
                    return;

                Vector3 baseFwd = shooter.transform.forward;
                Vector3 up = shooter.transform.up;
                Vector3 right = shooter.transform.right;

                float missileSpeed = Mathf.Max(120f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, shooter.CurrentState.Speed);
                float range = Mathf.Max(300f, EffectiveParams.Range);
                float lifetime = range / missileSpeed;
                float burnSeconds = EffectiveParams.DurationSeconds > 0.3f ? EffectiveParams.DurationSeconds : 3.2f;

                CollectTargets(shooter, Context.TargetLock, baseFwd, range, def._coneHalfAngleDeg, _candidates);

                int count = Mathf.Max(1, def._missileCount);
                for (int i = 0; i < count; i++)
                {
                    float sideT = count > 1 ? ((i / (float)(count - 1)) * 2f - 1f) : 0f;
                    float yawOffset = sideT * def._fanOutSpreadDeg;
                    float pitchOffset = ((i % 2 == 0) ? 1f : -1f) * 10f;

                    Vector3 shotDir = (Quaternion.AngleAxis(yawOffset, up) * Quaternion.AngleAxis(pitchOffset, right) * baseFwd).normalized;
                    Transform pylon = Context.Hardpoints != null
                        ? Context.Hardpoints.GetSocket(AbilityHardpointType.WingPylon, (uint)i)
                        : shooter.transform;

                    NetworkObject assignedTarget = _candidates.Count > 0
                        ? _candidates[i % _candidates.Count]
                        : null;

                    RocketLaunchConfig config = new RocketLaunchConfig
                    {
                        Velocity = shotDir * missileSpeed,
                        AttackerConnection = shooter.Owner,
                        AttackerClientId = shooter.OwnerId,
                        AttackerName = shooter.PlayerName,
                        SourceAbilityId = def.AbilityId,
                        Damage = EffectiveParams.Damage,
                        BlastRadius = EffectiveParams.BlastRadius,
                        MaxLifetimeSeconds = lifetime,
                        ProximityRadiusOverride = def._proximityRadius,
                        HomingTarget = assignedTarget,
                        HomingTurnRateDeg = assignedTarget != null ? def._homingTurnRateDeg : 0f,
                        HomingDurationSeconds = burnSeconds,
                        ShooterLoadout = Context.Loadout
                    };

                    NetworkRocketProjectile.SpawnFromAircraftServer(def._swarmMissilePrefab, shooter, pylon.position, shotDir, 5.2f, config);
                }
            }

            private static void CollectTargets(
                NetworkAircraft shooter,
                NetworkTargetLock targetLock,
                Vector3 fwd,
                float maxRange,
                float coneHalfAngleDeg,
                List<NetworkObject> results)
            {
                results.Clear();

                NetworkObject lockedNob = null;
                if (targetLock != null && targetLock.HasLock && targetLock.LockedVisualTransform != null)
                {
                    NetworkAircraft lockedAc = targetLock.LockedAircraft;
                    if (lockedAc == null || !lockedAc.IsStealthed)
                    {
                        Vector3 toLocked = targetLock.LockedVisualTransform.position - shooter.CurrentState.Position;
                        if (toLocked.magnitude <= maxRange && Vector3.Angle(fwd, toLocked) <= coneHalfAngleDeg + 15f)
                        {
                            lockedNob = targetLock.LockedTargetObject;
                            if (lockedNob != null)
                                results.Add(lockedNob);
                        }
                    }
                }

                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
                {
                    NetworkAircraft other = NetworkAircraft.ActiveAircraft[i];
                    if (other == null || other == shooter || other.NetworkObject == null || other.NetworkObject == lockedNob)
                        continue;
                    if (other.IsStealthed)
                        continue;

                    NetworkAircraftHealth hp = other.GetComponent<NetworkAircraftHealth>();
                    if (hp != null && !hp.IsAlive)
                        continue;

                    Vector3 delta = other.CurrentState.Position - shooter.CurrentState.Position;
                    if (delta.magnitude <= maxRange && Vector3.Angle(fwd, delta) <= coneHalfAngleDeg)
                        results.Add(other.NetworkObject);
                }

                for (int i = 0; i < NetworkHoloClone.ActiveClones.Count; i++)
                {
                    NetworkHoloClone clone = NetworkHoloClone.ActiveClones[i];
                    if (clone == null || !clone.IsAlive || clone.OwnerClientId == shooter.OwnerId || clone.NetworkObject == null || clone.NetworkObject == lockedNob)
                        continue;

                    Vector3 delta = clone.transform.position - shooter.CurrentState.Position;
                    if (delta.magnitude <= maxRange && Vector3.Angle(fwd, delta) <= coneHalfAngleDeg)
                        results.Add(clone.NetworkObject);
                }

                // Prioritize the locked target on half the missiles when multiple enemies are present.
                if (lockedNob != null && results.Count > 1)
                    results.Insert(1, lockedNob);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                Vector3 right = Context.Aircraft != null ? Context.Aircraft.transform.right : Vector3.right;
                Color swarmCol = new Color(1f, 0.24f, 0.78f);
                AirCroftAudioManager.PlayWorld(AirCroftSfxId.MissileSwarmSalvo, origin, 0.94f, 38f, 900f);
                LocalVisualEffectRunner.SpawnMissileLaunch(origin - right * 1.9f, direction, swarmCol, isHeavy: true);
                LocalVisualEffectRunner.SpawnMissileLaunch(origin + right * 1.9f, direction, swarmCol, isHeavy: true);
            }
        }
    }
}
