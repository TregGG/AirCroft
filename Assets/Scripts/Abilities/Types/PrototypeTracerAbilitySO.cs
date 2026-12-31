using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Modular child ability for continuous rapid-fire basic guns.
    /// Fires real ballistic rounds via ServerBallisticManager that inherit aircraft speed,
    /// matching the War Thunder lead indicator and allowing enemies to dodge by breaking direction.
    /// </summary>
    [CreateAssetMenu(fileName = "BasicCannonAbility", menuName = "AirCroft/Abilities/Prototype Tracer Gun")]
    public class PrototypeTracerAbilitySO : AbilityDefinitionSO
    {
        public override bool UsesTargetRange => true;

        public override float TelemetryDamageScore => BaseParams.Damage * 3f;
        public override string TelemetryDamageLabel => $"{Mathf.RoundToInt(BaseParams.Damage)}/SHT";
        public override float TelemetryRangeMeters => BaseParams.Range > 1f ? BaseParams.Range : 900f;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"{p.FireRatePerSecond:0.#} RDS/S");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                NetworkAircraft shooter = Context.Aircraft;
                if (shooter == null)
                    return;

                Vector3 shotDir = ApplyDeterministicSpread(origin, direction, EffectiveParams.SpreadDeg);
                float effectiveSpeed = Mathf.Max(80f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, shooter.CurrentState.Speed);
                Vector3 spawnOrigin = origin + shotDir * 3.5f;

                ServerBallisticManager.SpawnRoundServer(
                    spawnOrigin,
                    shotDir * effectiveSpeed,
                    Mathf.Max(0.5f, EffectiveParams.HitRadius),
                    Mathf.Max(50f, EffectiveParams.Range),
                    EffectiveParams.Damage,
                    shooter,
                    Definition != null ? Definition.AbilityId : "basic_cannon");
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                Vector3 shotDir = ApplyDeterministicSpread(origin, direction, EffectiveParams.SpreadDeg);
                float jetSpeed = Context.Aircraft != null ? Context.Aircraft.CurrentState.Speed : 0f;
                float effectiveSpeed = Mathf.Max(80f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, jetSpeed);
                float range = Mathf.Max(50f, EffectiveParams.Range);
                float lifetime = Mathf.Clamp(range / effectiveSpeed, 0.1f, 2.5f);

                LocalVisualEffectRunner.SpawnMuzzleFlash(origin + shotDir * 2.2f, shotDir, new Color(1f, 0.82f, 0.28f), 1.35f);
                LocalVisualEffectRunner.SpawnTracerBolt(
                    origin + shotDir * 3.5f,
                    shotDir,
                    effectiveSpeed,
                    lifetime,
                    new Vector3(0.24f, 0.24f, 6.0f),
                    new Color(1f, 0.96f, 0.58f),
                    new Color(1f, 0.45f, 0.08f),
                    trailWidth: 0.42f,
                    trailTime: 0.042f);
            }

            private static Vector3 ApplyDeterministicSpread(Vector3 origin, Vector3 direction, float spreadDeg)
            {
                Vector3 baseDir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
                if (spreadDeg <= 0.01f)
                    return baseDir;

                float pitch = Mathf.Sin(origin.x * 17.3f + origin.y * 31.7f + origin.z * 11.1f) * spreadDeg;
                float yaw = Mathf.Cos(origin.x * 23.1f + origin.y * 13.9f + origin.z * 29.3f) * spreadDeg;
                return (Quaternion.Euler(pitch, yaw, 0f) * baseDir).normalized;
            }
        }
    }
}
