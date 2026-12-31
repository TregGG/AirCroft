using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Ultimate Phantom Squadron: summons 2 spectral AI wingman jets flanking your left and right
    /// wings that fly in formation and automatically fire lead-aimed tracer bursts at enemies.
    /// </summary>
    [CreateAssetMenu(fileName = "PhantomSquadronAbility", menuName = "AirCroft/Abilities/Phantom Squadron Ult")]
    public class PhantomSquadronAbilitySO : AbilityDefinitionSO
    {
        [Header("Phantom Squadron Tuning")]
        [SerializeField] private NetworkObject _wingmanPrefab;
        [SerializeField] private Vector3 _formationOffsetLeft = new Vector3(-18f, 2.5f, -9f);
        [SerializeField] private Vector3 _formationOffsetRight = new Vector3(18f, 2.5f, -9f);
        [SerializeField] private float _fireConeHalfAngleDeg = 65f;

        public void SetWingmanPrefab(NetworkObject prefab) => _wingmanPrefab = prefab;

        public override float TelemetryDamageScore => Mathf.Max(BaseParams.Damage * 8f, 28f);
        public override string TelemetryDamageLabel => $"{Mathf.RoundToInt(BaseParams.Damage)}/SHT";
        public override float TelemetryRangeMeters => BaseParams.Range > 100f ? BaseParams.Range : 800f;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add("2 WINGMEN");
            chips.Add($"DUR {p.DurationSeconds:0.#}S");
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                PhantomSquadronAbilitySO def = Definition as PhantomSquadronAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._wingmanPrefab == null || shooter == null)
                    return;

                float duration = EffectiveParams.DurationSeconds > 1f ? EffectiveParams.DurationSeconds : 8.5f;
                float range = EffectiveParams.Range > 100f ? EffectiveParams.Range : 800f;
                float fireRate = EffectiveParams.FireRatePerSecond > 0.5f ? EffectiveParams.FireRatePerSecond : 4.5f;
                float dmg = EffectiveParams.Damage > 0.5f ? EffectiveParams.Damage : 7f;
                float speed = EffectiveParams.ProjectileSpeed > 100f ? EffectiveParams.ProjectileSpeed : 780f;
                float hitRadius = EffectiveParams.HitRadius > 0.5f ? EffectiveParams.HitRadius : 3.2f;

                SpawnWingman(def, shooter, def._formationOffsetLeft, duration, range, fireRate, dmg, speed, hitRadius);
                SpawnWingman(def, shooter, def._formationOffsetRight, duration, range, fireRate, dmg, speed, hitRadius);
            }

            private static void SpawnWingman(
                PhantomSquadronAbilitySO def,
                NetworkAircraft shooter,
                Vector3 offset,
                float duration,
                float range,
                float fireRate,
                float dmg,
                float speed,
                float hitRadius)
            {
                WingmanLaunchConfig config = new WingmanLaunchConfig
                {
                    LeaderAircraft = shooter.NetworkObject,
                    FormationOffset = offset,
                    LifetimeSeconds = duration,
                    EngageRange = range,
                    FireConeHalfAngleDeg = def._fireConeHalfAngleDeg,
                    FireRatePerSecond = fireRate,
                    RoundDamage = dmg,
                    RoundSpeed = speed,
                    HitRadius = hitRadius,
                    SourceAbilityId = def.AbilityId
                };

                NetworkPhantomWingman.SpawnWingmanServer(def._wingmanPrefab, shooter, config);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                LocalVisualEffectRunner.SpawnHoloDeploy(origin, direction, new Color(1f, 0.22f, 0.56f), fanCount: 2);
            }
        }
    }
}
