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
        [SerializeField] private Color _departurePulseColor = new Color(0.25f, 0.82f, 1f);
        [SerializeField] private Color _arrivalPulseColor = new Color(0.75f, 0.98f, 1f);

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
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
                    NetworkRocketProjectile.BreakHomingLocksOnServer(shooter.NetworkObject);

                if (Context.Loadout != null)
                {
                    Context.Loadout.PlayWorldPulseObserversRpc(startPos, 28f, 0.28f, def._departurePulseColor);
                    Context.Loadout.PlayWorldPulseObserversRpc(targetPos, 36f, 0.34f, def._arrivalPulseColor);
                }
            }

            private static float FindSafeBlinkDistance(Vector3 origin, Vector3 dir, float maxDist)
            {
                RaycastHit[] hits = Physics.SphereCastAll(origin, 2.5f, dir, maxDist, ~0, QueryTriggerInteraction.Ignore);
                float safeDist = maxDist;

                for (int i = 0; i < hits.Length; i++)
                {
                    RaycastHit h = hits[i];
                    if (h.collider == null || h.distance <= 0.1f)
                        continue;

                    // Allow blinking cleanly past aircraft, missiles, and drones; stop only for static terrain/world walls.
                    if (h.collider.GetComponentInParent<NetworkAircraft>() != null
                        || h.collider.GetComponentInParent<IDamageable>() != null)
                        continue;

                    if (h.distance < safeDist)
                        safeDist = Mathf.Max(0f, h.distance - 10f);
                }

                return safeDist;
            }
        }
    }
}
