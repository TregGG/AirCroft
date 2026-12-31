using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Modular child ability for secondary wing-pylon rocket salvos.
    /// Spawns real server-authoritative NetworkObject rockets using aircraft velocity/aim prediction.
    /// </summary>
    [CreateAssetMenu(fileName = "RocketSalvoAbility", menuName = "AirCroft/Abilities/Prototype Rocket Salvo")]
    public class PrototypeSalvoAbilitySO : AbilityDefinitionSO
    {
        [Header("Projectile Prefab")]
        [SerializeField] private NetworkObject _rocketPrefab;

        public override bool UsesTargetRange => true;

        public void SetRocketPrefab(NetworkObject prefab) => _rocketPrefab = prefab;

        public override float TelemetryDamageScore => BaseParams.Damage * Mathf.Max(1, BaseParams.ProjectileCount);
        public override string TelemetryDamageLabel
        {
            get
            {
                int cnt = Mathf.Max(1, BaseParams.ProjectileCount);
                return cnt > 1 ? $"{Mathf.RoundToInt(BaseParams.Damage)}x{cnt}" : Mathf.RoundToInt(BaseParams.Damage).ToString();
            }
        }

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"BLAST {Mathf.RoundToInt(p.BlastRadius)}M");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                PrototypeSalvoAbilitySO def = Definition as PrototypeSalvoAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._rocketPrefab == null || shooter == null || shooter.NetworkManager == null)
                    return;

                int count = Mathf.Max(1, EffectiveParams.ProjectileCount);
                float rocketSpeed = Mathf.Max(60f, EffectiveParams.ProjectileSpeed) + Mathf.Max(0f, shooter.CurrentState.Speed);
                float spread = Mathf.Max(0f, EffectiveParams.SpreadDeg);
                float range = Mathf.Max(150f, EffectiveParams.Range);
                float lifetime = range / rocketSpeed;

                Vector3 baseDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;
                Vector3 right = shooter.transform.right;
                Vector3 convergencePoint = origin + baseDir * Mathf.Min(280f, range * 0.5f);

                for (int i = 0; i < count; i++)
                {
                    float frac = count == 1 ? 0f : Mathf.Lerp(-1f, 1f, i / (float)(count - 1));
                    Vector3 lateralOffset = right * (frac * 1.35f);
                    Vector3 spawnPos = origin + lateralOffset + baseDir * 4.5f;

                    // Converge twin pylon rockets cleanly onto the pilot's crosshair with razor-tight accuracy.
                    Vector3 aimVec = (convergencePoint - spawnPos).normalized;
                    Vector3 shotDir = spread > 0.01f
                        ? (Quaternion.AngleAxis(frac * spread, shooter.transform.up) * aimVec).normalized
                        : aimVec;
                    Quaternion spawnRot = Quaternion.LookRotation(shotDir, shooter.transform.up);

                    NetworkObject nob = shooter.NetworkManager.GetPooledInstantiated(def._rocketPrefab, spawnPos, spawnRot, true);
                    shooter.ServerManager.Spawn(nob);

                    NetworkRocketProjectile rocket = nob.GetComponent<NetworkRocketProjectile>();
                    if (rocket != null)
                    {
                        rocket.InitializeServer(new RocketLaunchConfig
                        {
                            Velocity = shotDir * rocketSpeed,
                            AttackerConnection = shooter.Owner,
                            AttackerClientId = shooter.OwnerId,
                            AttackerName = shooter.PlayerName,
                            SourceAbilityId = def.AbilityId,
                            Damage = EffectiveParams.Damage,
                            BlastRadius = EffectiveParams.BlastRadius,
                            MaxLifetimeSeconds = lifetime,
                            ProximityRadiusOverride = 5.5f
                        });
                    }
                }
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                // Brief wing-pylon launch flash; the rocket itself is a visible NetworkObject.
                LocalVisualEffectRunner.SpawnMissileLaunch(origin, direction, new Color(1f, 0.62f, 0.18f), isHeavy: false);
            }
        }
    }
}
