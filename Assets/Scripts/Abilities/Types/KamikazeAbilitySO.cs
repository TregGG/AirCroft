using System.Collections.Generic;
using AirCroft.Aircraft;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Ultimate Kamikaze: transforms into an invulnerable high-speed living missile (3x speed,
    /// boosted agility, other weapons locked). Colliding with an enemy plane triggers an instant
    /// one-shot explosion; pressing E again or letting the timer expire triggers a massive
    /// distance-scaled AoE blast around your aircraft.
    /// </summary>
    [CreateAssetMenu(fileName = "KamikazeAbility", menuName = "AirCroft/Abilities/Kamikaze Ult")]
    public class KamikazeAbilitySO : AbilityDefinitionSO
    {
        [Header("Kamikaze Living Missile Tuning")]
        [SerializeField] private float _directCollisionRadius = 14f;
        [SerializeField] private float _directCollisionDamage = 125f;
        [SerializeField] private float _explosionMinDamageEdge = 30f;
        [Range(0.15f, 1.5f)]
        [SerializeField] private float _recastArmDelaySeconds = 0.35f;
        [SerializeField] private float _postBlastCooldownSeconds = 0.8f;

        public override float TelemetryDamageScore => Mathf.Max(_directCollisionDamage, BaseParams.Damage);
        public override string TelemetryDamageLabel => Mathf.RoundToInt(Mathf.Max(_directCollisionDamage, BaseParams.Damage)).ToString();
        public override float TelemetryRangeMeters => BaseParams.BlastRadius > 10f ? BaseParams.BlastRadius : 175f;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add("DR 60%");
            chips.Add($"DUR {p.DurationSeconds:0.#}S");
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            public override bool ConsumesUltimateChargeOnActivateServer(uint currentTick, in AbilitySlotNetState netState)
            {
                return Context.Loadout == null || !Context.Loadout.IsKamikazeActive;
            }

            public override float GetCooldownOverrideOnActivateServer(uint currentTick, in AbilitySlotNetState netState)
            {
                KamikazeAbilitySO def = Definition as KamikazeAbilitySO;
                if (Context.Loadout == null || def == null)
                    return -1f;

                return Context.Loadout.IsKamikazeActive ? def._postBlastCooldownSeconds : def._recastArmDelaySeconds;
            }

            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                KamikazeAbilitySO def = Definition as KamikazeAbilitySO;
                if (def == null || Context.Loadout == null)
                    return;

                if (Context.Loadout.IsKamikazeActive)
                {
                    Context.Loadout.DetonateKamikazeServer(null);
                    return;
                }

                float duration = EffectiveParams.DurationSeconds > 0.5f ? EffectiveParams.DurationSeconds : 4.5f;
                float speedMult = EffectiveParams.SpeedMultiplier > 0.5f ? EffectiveParams.SpeedMultiplier : 3.0f;
                float turnMult = EffectiveParams.TurnMultiplier > 0.2f ? EffectiveParams.TurnMultiplier : 1.75f;
                float rollMult = EffectiveParams.RollMultiplier > 0.2f ? EffectiveParams.RollMultiplier : 1.5f;
                float blastMax = EffectiveParams.Damage > 1f ? EffectiveParams.Damage : 100f;
                float blastRadius = EffectiveParams.BlastRadius > 10f ? EffectiveParams.BlastRadius : 175f;

                Context.Loadout.ActivateKamikazeServer(
                    duration,
                    def._directCollisionDamage,
                    blastMax,
                    def._explosionMinDamageEdge,
                    blastRadius,
                    def._directCollisionRadius,
                    speedMult,
                    turnMult,
                    rollMult);
            }
        }
    }
}
