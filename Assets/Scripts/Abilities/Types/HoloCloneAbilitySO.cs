using System.Collections.Generic;
using AirCroft.Aircraft;
using AirCroft.Combat;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Tactical Holo-Clone: deploys a networked decoy jet that mimics your aircraft's silhouette,
    /// nameplate, and radar signature to bait enemy gunfire, target locks, missiles, and drones.
    /// </summary>
    [CreateAssetMenu(fileName = "HoloCloneAbility", menuName = "AirCroft/Abilities/Holo-Clone")]
    public class HoloCloneAbilitySO : AbilityDefinitionSO
    {
        [Header("Holo-Clone Prefab & Flight Tuning")]
        [SerializeField] private NetworkObject _clonePrefab;
        [Tooltip("HP of the holographic decoy before breaking in a glitch burst.")]
        [Range(5f, 100f)]
        [SerializeField] private float _cloneHealth = 25f;
        [Tooltip("Divergence angle (degrees) relative to nose so shooter and decoy split cleanly apart.")]
        [Range(4f, 45f)]
        [SerializeField] private float _divergeAngleDeg = 16f;
        [SerializeField] private float _weaveFrequency = 0.65f;
        [SerializeField] private float _weaveYawAmplitudeDeg = 20f;
        [SerializeField] private float _bankRollAmplitudeDeg = 26f;

        public void SetClonePrefab(NetworkObject prefab) => _clonePrefab = prefab;

        public override void FillTelemetryChips(List<string> chips)
        {
            chips.Clear();
            AbilityRuntimeParams p = BaseParams;
            chips.Add($"DECOY {Mathf.RoundToInt(_cloneHealth)} HP");
            chips.Add($"DUR {p.DurationSeconds:0.#}S");
            chips.Add("BAITS LOCKS");
            chips.Add(FormatResourceChip());
        }

        public override AbilityRuntimeBase CreateRuntime() => new Runtime();

        private sealed class Runtime : AbilityRuntimeBase
        {
            protected override void OnServerActivate(uint currentTick, Vector3 origin, Vector3 direction)
            {
                HoloCloneAbilitySO def = Definition as HoloCloneAbilitySO;
                NetworkAircraft shooter = Context.Aircraft;
                if (def == null || def._clonePrefab == null || shooter == null)
                    return;

                Vector3 baseFwd = shooter.transform.forward;
                Vector3 right = shooter.transform.right;

                // Spawn offset slightly ahead/right and angle outward so shooter and clone separate naturally.
                Vector3 spawnPos = shooter.CurrentState.Position + right * 11f + baseFwd * 7f;
                float minAlt = shooter.Stats != null ? shooter.Stats.MinAltitude + 8f : 12f;
                if (spawnPos.y < minAlt)
                    spawnPos.y = minAlt;

                Vector3 cloneDir = Quaternion.AngleAxis(def._divergeAngleDeg, Vector3.up) * baseFwd;
                Quaternion cloneRot = Quaternion.LookRotation(cloneDir, Vector3.up);
                float cloneSpeed = Mathf.Max(55f, shooter.CurrentState.Speed);
                float lifetime = EffectiveParams.DurationSeconds > 1f ? EffectiveParams.DurationSeconds : 8f;

                HoloCloneLaunchConfig config = new HoloCloneLaunchConfig
                {
                    Velocity = cloneDir * cloneSpeed,
                    Rotation = cloneRot,
                    OwnerClientId = shooter.OwnerId,
                    DecoyName = shooter.PlayerName,
                    MaxHealth = def._cloneHealth,
                    LifetimeSeconds = lifetime,
                    WeaveFrequency = def._weaveFrequency,
                    WeaveYawAmplitudeDeg = def._weaveYawAmplitudeDeg,
                    BankRollAmplitudeDeg = def._bankRollAmplitudeDeg
                };

                NetworkHoloClone.SpawnFromAircraftServer(def._clonePrefab, shooter, spawnPos, cloneRot, config);
            }

            protected override void OnClientPlayEffects(Vector3 origin, Vector3 direction)
            {
                LocalVisualEffectRunner.SpawnHoloDeploy(origin, direction, new Color(0.35f, 0.92f, 1f), fanCount: 1);
            }
        }
    }
}
