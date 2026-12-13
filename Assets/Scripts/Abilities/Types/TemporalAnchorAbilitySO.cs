using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Audio;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Tactical Temporal Rewind: Press once to drop a Time Anchor in the sky; press again before
    /// BaseParams.DurationSeconds expires to warp back to the anchor, break missile locks,
    /// and recover a fraction of HP lost since anchoring.
    /// </summary>
    [CreateAssetMenu(fileName = "TemporalAnchorAbility", menuName = "AirCroft/Abilities/Temporal Rewind")]
    public class TemporalAnchorAbilitySO : AbilityDefinitionSO
    {
        [Header("Temporal Rewind Tuning")]
        [Tooltip("Fraction of HP lost since dropping the anchor that is restored when rewinding (e.g. 0.55 = 55%).")]
        [Range(0f, 1f)]
        [SerializeField] private float _healLostHealthFraction = 0.55f;
        [Tooltip("Minimum delay between dropping the anchor and triggering rewind.")]
        [Range(0.15f, 1.5f)]
        [SerializeField] private float _retriggerArmDelaySeconds = 0.35f;
        [Tooltip("Cooldown multiplier if the anchor expires without rewinding.")]
        [Range(0.1f, 1f)]
        [SerializeField] private float _expiryCooldownFraction = 0.5f;
        [SerializeField] private float _rewindInvulnSeconds = 0.25f;
        [SerializeField] private Color _anchorDropColor = new Color(0.35f, 0.92f, 1f);
        [SerializeField] private Color _rewindBurstColor = new Color(1f, 0.76f, 0.28f);

        public float HealLostHealthFraction => _healLostHealthFraction;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"WINDOW {p.DurationSeconds:0.#}S");
            chips.Add($"HEAL {Mathf.RoundToInt(_healLostHealthFraction * 100f)}%");
            chips.Add("BREAKS LOCK");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            public override float GetCooldownOverrideOnActivateServer(uint currentTick, in AbilitySlotNetState netState)
            {
                TemporalAnchorAbilitySO def = Definition as TemporalAnchorAbilitySO;
                if (Context.Loadout == null || def == null)
                    return -1f;

                // First press (no active anchor yet): apply only a short arming delay, full cooldown starts on rewind.
                return Context.Loadout.HasActiveTemporalAnchor ? -1f : def._retriggerArmDelaySeconds;
            }

            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                TemporalAnchorAbilitySO def = Definition as TemporalAnchorAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                NetworkAbilityLoadout loadout = Context.Loadout;
                if (def == null || shooter == null || loadout == null)
                    return;

                NetworkAircraftHealth health = shooter.GetComponent<NetworkAircraftHealth>();

                if (loadout.TryConsumeTemporalAnchorServer(out TemporalAnchorNetState anchor))
                {
                    Vector3 beforePos = shooter.CurrentState.Position;
                    shooter.ServerTeleport(anchor.Position, anchor.Rotation, anchor.SavedSpeed, clearAngularVelocity: true);

                    if (health != null)
                    {
                        float lostHp = Mathf.Max(0f, anchor.SavedHealth - health.CurrentHealth);
                        if (lostHp > 0.01f && def._healLostHealthFraction > 0f)
                            health.HealServer(lostHp * def._healLostHealthFraction);

                        if (def._rewindInvulnSeconds > 0f)
                            health.GrantTemporaryProtectionServer(def._rewindInvulnSeconds);
                    }

                    NetworkRocketProjectile.BreakHomingLocksOnServer(shooter.NetworkObject);
                    loadout.PlayTemporalRewindObserversRpc(beforePos, anchor.Position, def._anchorDropColor, def._rewindBurstColor);
                }
                else
                {
                    float duration = EffectiveParams.DurationSeconds > 1f ? EffectiveParams.DurationSeconds : 7f;
                    float currentHp = health != null ? health.CurrentHealth : 100f;
                    float expiryCd = EffectiveParams.CooldownSeconds * def._expiryCooldownFraction;

                    loadout.SetTemporalAnchorServer(
                        shooter.CurrentState.Position,
                        shooter.CurrentState.Rotation,
                        shooter.CurrentState.Speed,
                        currentHp,
                        duration,
                        Context.Slot,
                        expiryCd);

                    loadout.PlayWorldPulseObserversRpc(shooter.CurrentState.Position, 20f, 0.28f, def._anchorDropColor);
                    loadout.PlayWorldSfxObserversRpc(shooter.CurrentState.Position, (byte)AirCroftSfxId.TemporalAnchorSet, 0.85f, 34f, 680f);
                }
            }
        }
    }
}
