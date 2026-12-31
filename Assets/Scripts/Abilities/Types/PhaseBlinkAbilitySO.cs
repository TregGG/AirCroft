using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Tactical Phase Blink: instantaneously warps the aircraft forward along its aim/nose vector
    /// (stopping safely clear of terrain), grants brief phase invulnerability, and breaks missile locks.
    /// Uses BaseParams.Range for warp distance and BaseParams.DurationSeconds for phase invulnerability.
    /// </summary>
    [CreateAssetMenu(fileName = "PhaseBlinkAbility", menuName = "AirCroft/Abilities/Phase Blink")]
    public class PhaseBlinkAbilitySO : AbilityDefinitionSO
    {
        [Header("Phase Blink Tuning")]
        [SerializeField] private bool _breakIncomingMissileLocks = true;
        [Tooltip("Seconds active homing missiles fly ballistic after Blink before re-acquiring lock (0 = permanent break).")]
        [SerializeField] private float _missileRelockDelaySeconds = 0.5f;
        [SerializeField] private Color _departurePulseColor = new Color(0.25f, 0.82f, 1f);
        [SerializeField] private Color _arrivalPulseColor = new Color(0.75f, 0.98f, 1f);

        public float MissileRelockDelaySeconds => _missileRelockDelaySeconds;

        public override float TelemetryDamageScore => 0f;
        public override string TelemetryDamageLabel => "0";
        public override float TelemetryRangeMeters => BaseParams.Range > 10f ? BaseParams.Range : 280f;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            chips.Add($"WARP {Mathf.RoundToInt(TelemetryRangeMeters)}M");
            if (_breakIncomingMissileLocks)
                chips.Add(_missileRelockDelaySeconds > 0.001f ? $"RELOCK {_missileRelockDelaySeconds:0.#}S" : "BREAKS LOCK");
            else
                chips.Add($"PHASE {BaseParams.DurationSeconds:0.##}S");
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            public override bool CanActivateServer(uint currentTick, in AbilitySlotNetState netState)
            {
                // Disable Phase Blink while under EMP / Shock stun so stun cannot be bypassed or glitch speed recovery.
                if (Context.Aircraft != null && Context.Aircraft.IsEmpShocked)
                    return false;
                return true;
            }

            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                PhaseBlinkAbilitySO def = Definition as PhaseBlinkAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || shooter == null)
                    return;

                Vector3 startPos = shooter.CurrentState.Position;
                Vector3 warpDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;
                float requestedDist = EffectiveParams.Range > 10f ? EffectiveParams.Range : 280f;

                float allowedDist = FindSafeBlinkDistance(startPos, warpDir, requestedDist);
                Vector3 targetPos = startPos + warpDir * allowedDist;

                float minAlt = shooter.Stats != null ? shooter.Stats.MinAltitude + 4f : 12f;
                if (targetPos.y < minAlt)
                    targetPos.y = minAlt;

                Quaternion targetRot = Quaternion.LookRotation(warpDir, shooter.transform.up);
                shooter.ServerTeleport(targetPos, targetRot, clearAngularVelocity: true);

                NetworkAircraftHealth health = shooter.GetComponent<NetworkAircraftHealth>();
                if (health != null && EffectiveParams.DurationSeconds > 0f)
                    health.GrantTemporaryProtectionServer(EffectiveParams.DurationSeconds);

                if (def._breakIncomingMissileLocks)
                {
                    if (def._missileRelockDelaySeconds > 0.001f)
                        NetworkRocketProjectile.SuspendHomingLocksOnServer(shooter.NetworkObject, def._missileRelockDelaySeconds);
                    else
                        NetworkRocketProjectile.BreakHomingLocksOnServer(shooter.NetworkObject);
                }

                if (Context.Loadout != null)
                {
                    Context.Loadout.PlayPhaseBlinkObserversRpc(startPos, targetPos, def._departurePulseColor, def._arrivalPulseColor);
                }
            }

            private static float FindSafeBlinkDistance(Vector3 origin, Vector3 dir, float maxDist)
            {
                // Query only solid Environment colliders so Phase Blink passes cleanly past aircraft/drones
                // and always stops safely clear of buildings, bridges, islands, and ocean water.
                if (Physics.SphereCast(origin, 2.8f, dir, out RaycastHit hit, maxDist, AirCroftLayers.EnvironmentMask, QueryTriggerInteraction.Ignore))
                    return Mathf.Max(0f, hit.distance - 10f);

                return maxDist;
            }
        }
    }
}
