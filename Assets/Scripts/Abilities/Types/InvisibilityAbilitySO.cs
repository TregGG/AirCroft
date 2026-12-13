using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Ultimate Phantom Cloak (Invisibility): conceals aircraft visuals and radar presence until
    /// BaseParams.DurationSeconds expires or you fire an attack. Scoring a kill within the post-cloak
    /// grace window retriggers invisibility once.
    /// </summary>
    [CreateAssetMenu(fileName = "InvisibilityAbility", menuName = "AirCroft/Abilities/Invisibility Ult")]
    public class InvisibilityAbilitySO : AbilityDefinitionSO
    {
        [Header("Invisibility & Kill-Retrigger Tuning")]
        [Tooltip("Seconds after breaking invisibility by attacking during which scoring a kill retriggers cloak once.")]
        [Range(0.5f, 8f)]
        [SerializeField] private float _killRetriggerWindowSeconds = 3.0f;
        [Tooltip("Seconds after kill-retriggering invisibility during which weapon fire force-pauses so holding LMB does not immediately uncloak.")]
        [Range(0.2f, 2f)]
        [SerializeField] private float _retriggerFirePauseSeconds = 0.75f;
        [SerializeField] private Color _cloakColor = new Color(0.55f, 0.72f, 1f);

        public float KillRetriggerWindowSeconds => _killRetriggerWindowSeconds;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"CLOAK {p.DurationSeconds:0.#}S");
            chips.Add("BREAKS LOCK");
            chips.Add($"KILL RESET {_killRetriggerWindowSeconds:0.#}S");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                InvisibilityAbilitySO def = Definition as InvisibilityAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || shooter == null || Context.Loadout == null)
                    return;

                float duration = EffectiveParams.DurationSeconds > 1f ? EffectiveParams.DurationSeconds : 7f;
                Context.Loadout.ActivateStealthServer(duration, def._killRetriggerWindowSeconds, def._retriggerFirePauseSeconds);
                NetworkRocketProjectile.BreakHomingLocksOnServer(shooter.NetworkObject);
                Context.Loadout.PlayCloakWaveObserversRpc(shooter.CurrentState.Position, def._cloakColor);
            }
        }
    }
}
