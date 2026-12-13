using System.Collections.Generic;
using AirCroft.Aircraft;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Modular child ability for tactical flight boost (adds a temporary FlightModifier via NetworkAircraft).
    /// </summary>
    [CreateAssetMenu(fileName = "AfterburnerAbility", menuName = "AirCroft/Abilities/Prototype Flight Boost")]
    public class PrototypeFlightBoostAbilitySO : AbilityDefinitionSO
    {
        [Header("Visual Feedback")]
        [SerializeField] private Color _pulseColor = new Color(0.25f, 0.78f, 1f);

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            bool isCobra = (AbilityId != null && AbilityId.ToLowerInvariant().Contains("cobra")) || p.SpeedMultiplier < 0.98f;
            if (isCobra)
            {
                chips.Add($"TURN x{p.TurnMultiplier:0.##}");
                chips.Add($"DUR {p.DurationSeconds:0.#}S");
                chips.Add("SPEED RESTORE");
            }
            else
            {
                chips.Add($"SPD x{p.SpeedMultiplier:0.##}");
                chips.Add($"DUR {p.DurationSeconds:0.#}S");
                chips.Add($"ROLL x{p.RollMultiplier:0.##}");
            }
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                if (Context.Aircraft == null || Context.Loadout == null || Context.Loadout.TimeManager == null)
                    return;

                uint durationTicks = (uint)Mathf.Max(1, Mathf.CeilToInt(EffectiveParams.DurationSeconds / (float)Context.Loadout.TimeManager.TickDelta));
                FlightModifier boost = FlightModifier.Create(
                    "tactical_boost",
                    EffectiveParams.SpeedMultiplier,
                    EffectiveParams.TurnMultiplier,
                    EffectiveParams.RollMultiplier,
                    currentTick + durationTicks);

                bool isCobra = (Definition != null && Definition.AbilityId != null && Definition.AbilityId.ToLowerInvariant().Contains("cobra"))
                               || EffectiveParams.SpeedMultiplier < 0.98f;
                if (isCobra)
                    Context.Aircraft.BeginCobraTurnServer(boost);
                else
                    Context.Aircraft.AddOrRefreshFlightModifier(boost);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                PrototypeFlightBoostAbilitySO def = Definition as PrototypeFlightBoostAbilitySO;
                Color col = def != null ? def._pulseColor : new Color(0.25f, 0.78f, 1f);
                bool isCobra = (Definition != null && Definition.AbilityId != null && Definition.AbilityId.ToLowerInvariant().Contains("cobra"))
                               || EffectiveParams.SpeedMultiplier < 0.98f;
                Vector3 up = Context.Aircraft != null ? Context.Aircraft.transform.up : Vector3.up;
                if (isCobra)
                    LocalVisualEffectRunner.SpawnCobraVortex(origin, direction, up, col);
                else
                    LocalVisualEffectRunner.SpawnOverdriveSurge(origin, direction, col);
            }
        }
    }
}
