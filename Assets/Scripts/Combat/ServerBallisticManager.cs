using System.Collections.Generic;
using AirCroft.Aircraft;
using FishNet.Connection;
using FishNet.Utility.Template;
using UnityEngine;

namespace AirCroft.Combat
{
    /// <summary>
    /// Simulates fast ballistic cannon rounds on the server without spawning NetworkObjects per bullet.
    /// Rounds travel straight along their fired velocity vector so targets can genuinely dodge by changing direction.
    /// </summary>
    public class ServerBallisticManager : TickNetworkBehaviour
    {
        private struct BallisticRound
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Radius;
            public float RemainingDistance;
            public float Damage;
            public NetworkConnection AttackerConnection;
            public int AttackerClientId;
            public string AttackerName;
            public string SourceAbilityId;
        }

        private static ServerBallisticManager s_instance;
        private readonly List<BallisticRound> _rounds = new();

        private void Awake()
        {
            s_instance = this;
            SetTickCallbacks(TickCallback.Tick);
        }

        private void OnDestroy()
        {
            if (s_instance == this)
                s_instance = null;
        }

        public static void SpawnRoundServer(
            Vector3 origin,
            Vector3 velocity,
            float hitRadius,
            float maxRange,
            float damage,
            NetworkAircraft shooter,
            string sourceAbilityId)
        {
            if (s_instance == null || !s_instance.IsServerStarted || shooter == null)
                return;

            s_instance._rounds.Add(new BallisticRound
            {
                Position = origin,
                Velocity = velocity,
                Radius = Mathf.Max(0.25f, hitRadius),
                RemainingDistance = Mathf.Max(10f, maxRange),
                Damage = damage,
                AttackerConnection = shooter.Owner,
                AttackerClientId = shooter.OwnerId,
                AttackerName = shooter.PlayerName,
                SourceAbilityId = sourceAbilityId
            });
        }

        protected override void TimeManager_OnTick()
        {
            if (!IsServerStarted || _rounds.Count == 0)
                return;

            float dt = (float)TimeManager.TickDelta;

            for (int i = _rounds.Count - 1; i >= 0; i--)
            {
                BallisticRound r = _rounds[i];
                Vector3 step = r.Velocity * dt;
                float dist = step.magnitude;

                if (dist <= 0.0001f || r.RemainingDistance <= 0f)
                {
                    _rounds.RemoveAt(i);
                    continue;
                }

                float castDist = Mathf.Min(dist, r.RemainingDistance);
                Vector3 dir = step / dist;

                if (TryFindNearestHit(r, dir, castDist, out RaycastHit hit, out IDamageable targetDamageable))
                {
                    if (targetDamageable != null && targetDamageable.IsAlive)
                    {
                        targetDamageable.TakeDamageServer(new DamageInfo
                        {
                            Amount = r.Damage,
                            AttackerConnection = r.AttackerConnection,
                            AttackerClientId = r.AttackerClientId,
                            AttackerName = r.AttackerName,
                            SourceAbilityId = r.SourceAbilityId,
                            HitPoint = hit.distance > 0f ? hit.point : r.Position,
                            IsSplash = false
                        });
                    }

                    _rounds.RemoveAt(i);
                    continue;
                }

                r.Position += dir * castDist;
                r.RemainingDistance -= castDist;

                if (r.RemainingDistance <= 0f)
                    _rounds.RemoveAt(i);
                else
                    _rounds[i] = r;
            }
        }

        private static bool TryFindNearestHit(
            in BallisticRound round,
            Vector3 direction,
            float castDist,
            out RaycastHit bestHit,
            out IDamageable bestDamageable)
        {
            bestHit = default;
            bestDamageable = null;

            RaycastHit[] hits = Physics.SphereCastAll(round.Position, round.Radius, direction, castDist, ~0, QueryTriggerInteraction.Ignore);
            float nearestDist = float.MaxValue;
            bool hitAny = false;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null)
                    continue;

                NetworkAircraft ac = h.collider.GetComponentInParent<NetworkAircraft>();
                if (ac != null)
                {
                    if (ac.OwnerId == round.AttackerClientId)
                        continue;

                    IDamageable dmg = ac.GetComponent<IDamageable>();
                    if (dmg == null || !dmg.IsAlive)
                        continue;

                    if (h.distance < nearestDist)
                    {
                        nearestDist = h.distance;
                        bestHit = h;
                        bestDamageable = dmg;
                        hitAny = true;
                    }
                }
                else
                {
                    IDamageable dmg = h.collider.GetComponentInParent<IDamageable>();
                    if (dmg != null && !dmg.IsAlive)
                        continue;

                    if (h.distance < nearestDist)
                    {
                        nearestDist = h.distance;
                        bestHit = h;
                        bestDamageable = dmg;
                        hitAny = true;
                    }
                }
            }

            return hitAny;
        }
    }
}
