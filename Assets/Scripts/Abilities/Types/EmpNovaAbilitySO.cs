using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Ultimate EMP Arena Nova: unleashes a wide shockwave that clears enemy rockets/drones/clones,
    /// EMP-stuns and zaps nearby enemy aircraft, vents your Basic heat to 0%, and refreshes Secondary fire.
    /// </summary>
    [CreateAssetMenu(fileName = "EmpNovaAbility", menuName = "AirCroft/Abilities/EMP Arena Nova Ult")]
    public class EmpNovaAbilitySO : AbilityDefinitionSO
    {
        [Header("EMP Arena Nova Tuning")]
        [Range(0.01f, 1f)]
        [SerializeField] private float _empSpeedMultiplier = 0.05f;
        [Range(0.01f, 1f)]
        [SerializeField] private float _empTurnMultiplier = 0.02f;
        [Range(0.01f, 1f)]
        [SerializeField] private float _empRollMultiplier = 0.02f;
        [SerializeField] private Color _novaColor = new Color(0.28f, 0.94f, 1f);

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"DMG {Mathf.RoundToInt(p.Damage)}");
            chips.Add($"RAD {Mathf.RoundToInt(p.BlastRadius)}M");
            chips.Add($"EMP {p.DurationSeconds:0.#}S");
            chips.Add("CLEARS AIR");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                EmpNovaAbilitySO def = Definition as EmpNovaAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || shooter == null || Context.Loadout == null)
                    return;

                Vector3 center = shooter.CurrentState.Position;
                float radius = Mathf.Max(80f, EffectiveParams.BlastRadius);
                float radiusSqr = radius * radius;

                int clearedRockets = NetworkRocketProjectile.ClearEnemyProjectilesInRadiusServer(center, radius, shooter.OwnerId);
                int clearedDrones = NetworkHackingDrone.ClearEnemyDronesInRadiusServer(center, radius, shooter.OwnerId);
                int clearedClones = NetworkHoloClone.ClearEnemyClonesInRadiusServer(center, radius, shooter.OwnerId);

                uint empExpireTick = 0;
                if (EffectiveParams.DurationSeconds > 0f && Context.Loadout.TimeManager != null)
                {
                    uint ticks = (uint)Mathf.Max(1, Mathf.CeilToInt(EffectiveParams.DurationSeconds / (float)Context.Loadout.TimeManager.TickDelta));
                    empExpireTick = currentTick + ticks;
                }

                int hitEnemies = 0;
                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
                {
                    NetworkAircraft target = NetworkAircraft.ActiveAircraft[i];
                    if (target == null || target == shooter || target.IsKamikazeActive)
                        continue;

                    NetworkAircraftHealth hp = target.GetComponent<NetworkAircraftHealth>();
                    if (hp == null || !hp.IsAlive)
                        continue;

                    if ((target.CurrentState.Position - center).sqrMagnitude > radiusSqr)
                        continue;

                    if (empExpireTick > 0)
                    {
                        target.AddOrRefreshFlightModifier(FlightModifier.Create(
                            "emp_shock",
                            def._empSpeedMultiplier,
                            def._empTurnMultiplier,
                            def._empRollMultiplier,
                            empExpireTick));
                    }

                    if (EffectiveParams.Damage > 0f)
                    {
                        hp.TakeDamageServer(new DamageInfo
                        {
                            Amount = EffectiveParams.Damage,
                            AttackerConnection = shooter.Owner,
                            AttackerClientId = shooter.OwnerId,
                            AttackerName = shooter.PlayerName,
                            SourceAbilityId = def.AbilityId,
                            HitPoint = target.CurrentState.Position,
                            IsSplash = true
                        });
                    }

                    hitEnemies++;
                }

                Context.Loadout.ResetBasicHeatAndRefreshSecondaryServer();
                Context.Loadout.PlayWorldPulseObserversRpc(center, 460f, 0.7f, def._novaColor);

                if (shooter.Owner != null && shooter.Owner.IsActive)
                {
                    int totalCleared = clearedRockets + clearedDrones + clearedClones;
                    string summary = totalCleared > 0
                        ? $"EMP NOVA: {hitEnemies} STUNNED | {totalCleared} THREATS CLEARED!"
                        : $"EMP NOVA: {hitEnemies} ENEMIES SHOCKED | WEAPONS COOLED!";
                    Context.Loadout.NotifyCombatBannerTargetRpc(shooter.Owner, summary, def._novaColor, 2.2f);
                }
            }
        }
    }
}
