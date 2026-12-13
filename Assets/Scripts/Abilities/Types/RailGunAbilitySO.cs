using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Modular 360-degree Rail Gun (HoldAndRelease): hold RMB to free-orbit the camera 360°
    /// without turning the aircraft, release RMB to fire a 2x bullet-speed high-damage rail shot.
    /// </summary>
    [CreateAssetMenu(fileName = "RailGunAbility", menuName = "AirCroft/Abilities/360 Rail Gun")]
    public class RailGunAbilitySO : AbilityDefinitionSO
    {
        public override bool UsesTargetRange => true;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"DMG {Mathf.RoundToInt(p.Damage)}");
            chips.Add($"RNG {Mathf.RoundToInt(p.Range)}M");
            chips.Add($"SPD {Mathf.RoundToInt(p.ProjectileSpeed)}M/S");
            chips.Add("360\u00B0 AIM");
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

                Vector3 shotDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;
                float forwardAlongShot = Mathf.Max(0f, Vector3.Dot(shooter.transform.forward * shooter.CurrentState.Speed, shotDir));
                float effectiveSpeed = Mathf.Max(200f, EffectiveParams.ProjectileSpeed) + forwardAlongShot;
                Vector3 spawnOrigin = origin + shotDir * 4.5f;

                ServerBallisticManager.SpawnRoundServer(
                    spawnOrigin,
                    shotDir * effectiveSpeed,
                    Mathf.Max(0.8f, EffectiveParams.HitRadius),
                    Mathf.Max(200f, EffectiveParams.Range),
                    EffectiveParams.Damage,
                    shooter,
                    Definition != null ? Definition.AbilityId : "sec_rail_gun");
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                Vector3 shotDir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.forward;
                float forwardAlongShot = Context.Aircraft != null
                    ? Mathf.Max(0f, Vector3.Dot(Context.Aircraft.transform.forward * Context.Aircraft.CurrentState.Speed, shotDir))
                    : 0f;
                float effectiveSpeed = Mathf.Max(200f, EffectiveParams.ProjectileSpeed) + forwardAlongShot;
                float range = Mathf.Max(200f, EffectiveParams.Range);
                float lifetime = Mathf.Clamp(range / effectiveSpeed, 0.15f, 2.2f);
                Vector3 spawnOrigin = origin + shotDir * 4.5f;

                LocalVisualEffectRunner.SpawnRailgunBeam(spawnOrigin, shotDir, range, new Color(0.28f, 0.96f, 1f));
                LocalVisualEffectRunner.SpawnTracerBolt(
                    spawnOrigin,
                    shotDir,
                    effectiveSpeed,
                    lifetime,
                    new Vector3(0.42f, 0.42f, 18f),
                    new Color(0.88f, 1f, 1f),
                    new Color(0.12f, 0.78f, 1f),
                    trailWidth: 0.85f,
                    trailTime: 0.2f);
            }
        }
    }
}
