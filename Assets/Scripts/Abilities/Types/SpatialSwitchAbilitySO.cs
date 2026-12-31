using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Tactical Spatial Switch: swaps sky positions and aircraft orientations with your MMB-locked enemy
    /// (or closest enemy in your forward cone within BaseParams.Range).
    /// </summary>
    [CreateAssetMenu(fileName = "SpatialSwitchAbility", menuName = "AirCroft/Abilities/Spatial Switch")]
    public class SpatialSwitchAbilitySO : AbilityDefinitionSO
    {
        [Header("Spatial Switch Tuning")]
        [Tooltip("Forward half-angle cone (degrees) when picking an unlocked target.")]
        [Range(8f, 75f)]
        [SerializeField] private float _forwardConeHalfAngleDeg = 32f;
        [Tooltip("Brief post-swap protection (seconds) on both swapped planes to prevent mid-air collision cheese.")]
        [Range(0f, 1f)]
        [SerializeField] private float _swapGraceSeconds = 0.25f;
        [SerializeField] private Color _casterPulseColor = new Color(0.35f, 0.95f, 1f);
        [SerializeField] private Color _targetPulseColor = new Color(1f, 0.72f, 0.25f);

        public override bool UsesTargetRange => true;

        public override float TelemetryDamageScore => 0f;
        public override string TelemetryDamageLabel => "0";
        public override float TelemetryRangeMeters => BaseParams.Range > 50f ? BaseParams.Range : 850f;
        public override float TelemetryDurationSeconds => _swapGraceSeconds > 0.01f ? _swapGraceSeconds : BaseParams.DurationSeconds;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            chips.Add($"RNG {Mathf.RoundToInt(TelemetryRangeMeters)}M");
            chips.Add($"CONE {Mathf.RoundToInt(_forwardConeHalfAngleDeg)}\u00B0");
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            public override bool CanActivateServer(uint currentTick, in AbilitySlotNetState netState)
            {
                SpatialSwitchAbilitySO def = Definition as SpatialSwitchAbilitySO;
                if (def == null || Context.Aircraft == null)
                    return false;

                float maxRange = EffectiveParams.Range > 50f ? EffectiveParams.Range : 850f;
                return FindSwitchTarget(Context.Aircraft, Context.TargetLock, Context.Aircraft.transform.forward, maxRange, def._forwardConeHalfAngleDeg) != null;
            }

            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                SpatialSwitchAbilitySO def = Definition as SpatialSwitchAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || shooter == null)
                    return;

                float maxRange = EffectiveParams.Range > 50f ? EffectiveParams.Range : 850f;
                NetworkAircraft target = FindSwitchTarget(shooter, Context.TargetLock, shooter.transform.forward, maxRange, def._forwardConeHalfAngleDeg);
                if (target == null)
                    return;

                Vector3 posA = shooter.CurrentState.Position;
                Quaternion rotA = shooter.CurrentState.Rotation;
                float spdA = shooter.CurrentState.Speed;

                Vector3 posB = target.CurrentState.Position;
                Quaternion rotB = target.CurrentState.Rotation;
                float spdB = target.CurrentState.Speed;

                float minAltA = shooter.Stats != null ? shooter.Stats.MinAltitude + 4f : 12f;
                float minAltB = target.Stats != null ? target.Stats.MinAltitude + 4f : 12f;
                if (posB.y < minAltA) posB.y = minAltA;
                if (posA.y < minAltB) posA.y = minAltB;

                // Swap both positions and orientations cleanly while preserving each pilot's airspeed.
                shooter.ServerTeleport(posB, rotB, spdA, clearAngularVelocity: true);
                target.ServerTeleport(posA, rotA, spdB, clearAngularVelocity: true);

                NetworkRocketProjectile.BreakHomingLocksOnServer(shooter.NetworkObject);

                if (def._swapGraceSeconds > 0f)
                {
                    shooter.GetComponent<NetworkAircraftHealth>()?.GrantTemporaryProtectionServer(def._swapGraceSeconds);
                    target.GetComponent<NetworkAircraftHealth>()?.GrantTemporaryProtectionServer(def._swapGraceSeconds);
                }

                if (Context.Loadout != null)
                {
                    Context.Loadout.PlaySpatialSwitchObserversRpc(posA, posB, def._casterPulseColor, def._targetPulseColor);

                    if (shooter.Owner != null && shooter.Owner.IsActive)
                    {
                        Context.Loadout.NotifyCombatBannerTargetRpc(
                            shooter.Owner,
                            $"SPATIAL SWITCHED WITH {target.PlayerName}!",
                            def._casterPulseColor,
                            1.8f);
                    }

                    if (target.Owner != null && target.Owner.IsActive)
                    {
                        Context.Loadout.NotifyCombatBannerTargetRpc(
                            target.Owner,
                            $"SPATIAL SWITCHED BY {shooter.PlayerName}!",
                            def._targetPulseColor,
                            1.8f);
                    }
                }
            }

            private static NetworkAircraft FindSwitchTarget(
                NetworkAircraft shooter,
                NetworkTargetLock targetLock,
                Vector3 fwd,
                float maxRange,
                float coneHalfAngleDeg)
            {
                if (targetLock != null && targetLock.HasLock && targetLock.LockedAircraft != null)
                {
                    NetworkAircraft locked = targetLock.LockedAircraft;
                    if (locked != shooter)
                    {
                        NetworkAircraftHealth hp = locked.GetComponent<NetworkAircraftHealth>();
                        if ((hp == null || hp.IsAlive)
                            && Vector3.Distance(shooter.CurrentState.Position, locked.CurrentState.Position) <= maxRange)
                            return locked;
                    }
                }

                NetworkAircraft best = null;
                float bestDist = maxRange;
                Vector3 origin = shooter.CurrentState.Position;
                Vector3 dir = fwd.sqrMagnitude > 0.001f ? fwd.normalized : Vector3.forward;

                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
                {
                    NetworkAircraft candidate = NetworkAircraft.ActiveAircraft[i];
                    if (candidate == null || candidate == shooter)
                        continue;

                    NetworkAircraftHealth hp = candidate.GetComponent<NetworkAircraftHealth>();
                    if (hp != null && !hp.IsAlive)
                        continue;

                    Vector3 delta = candidate.CurrentState.Position - origin;
                    float dist = delta.magnitude;
                    if (dist <= bestDist && Vector3.Angle(dir, delta) <= coneHalfAngleDeg)
                    {
                        bestDist = dist;
                        best = candidate;
                    }
                }

                return best;
            }
        }
    }
}
