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
                float spread = Mathf.Max(1f, EffectiveParams.SpreadDeg);
                float range = Mathf.Max(150f, EffectiveParams.Range);
                float lifetime = range / rocketSpeed;

                Vector3 baseDir = direction.sqrMagnitude > 0.001f ? direction.normalized : shooter.transform.forward;

                for (int i = 0; i < count; i++)
                {
                    float yawOffset = count == 1 ? 0f : Mathf.Lerp(-spread, spread, i / (float)(count - 1));
                    Vector3 shotDir = (Quaternion.AngleAxis(yawOffset, shooter.transform.up) * baseDir).normalized;

                    // Lead spawn slightly ahead of the predicted aircraft position so fast jets don't clip their own rockets.
                    Vector3 spawnPos = origin + shotDir * 4.5f;
                    Quaternion spawnRot = Quaternion.LookRotation(shotDir, shooter.transform.up);

                    NetworkObject nob = shooter.NetworkManager.GetPooledInstantiated(def._rocketPrefab, spawnPos, spawnRot, true);
                    shooter.ServerManager.Spawn(nob);

                    NetworkRocketProjectile rocket = nob.GetComponent<NetworkRocketProjectile>();
                    if (rocket != null)
                    {
                        rocket.InitializeServer(
                            shotDir * rocketSpeed,
                            shooter.Owner,
                            shooter.OwnerId,
                            shooter.PlayerName,
                            def.AbilityId,
                            EffectiveParams.Damage,
                            EffectiveParams.BlastRadius,
                            lifetime);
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
