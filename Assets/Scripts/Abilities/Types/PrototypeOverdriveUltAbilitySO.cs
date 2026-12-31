using System.Collections.Generic;
using AirCroft.Aircraft;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Modular child ability for the Ultimate slot (grants temporary high-agility & speed overdrive).
    /// </summary>
    [CreateAssetMenu(fileName = "OverdriveUltAbility", menuName = "AirCroft/Abilities/Prototype Overdrive Ult")]
    public class PrototypeOverdriveUltAbilitySO : AbilityDefinitionSO
    {
        public override float TelemetryDamageScore => 0f;
        public override string TelemetryDamageLabel => "0";

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"SPD x{p.SpeedMultiplier:0.##}");
            chips.Add($"DUR {p.DurationSeconds:0.#}S");
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                if (Context.Aircraft == null || Context.Loadout == null || Context.Loadout.TimeManager == null)
                    return;

                uint durationTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(EffectiveParams.DurationSeconds / (float)Context.Loadout.TimeManager.TickDelta));
                FlightModifier overdrive = FlightModifier.Create(
                    "ultimate_overdrive",
                    EffectiveParams.SpeedMultiplier,
                    EffectiveParams.TurnMultiplier,
                    EffectiveParams.RollMultiplier,
                    currentTick + durationTicks);

                Context.Aircraft.AddOrRefreshFlightModifier(overdrive);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                LocalVisualEffectRunner.SpawnOverdriveSurge(origin, direction, new Color(0.72f, 0.38f, 1f));
            }
        }
    }
}
