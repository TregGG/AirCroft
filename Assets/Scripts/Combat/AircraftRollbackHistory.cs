using System.Collections.Generic;
using AirCroft.Aircraft;
using UnityEngine;

namespace AirCroft.Combat
{
    /// <summary>
    /// Lightweight per-aircraft server tick snapshot history for lag-compensated hit detection.
    /// Temporarily rewinds enemy aircraft transforms to the shooter's aim tick during ray/spherecasts.
    /// </summary>
    public class AircraftRollbackHistory : MonoBehaviour
    {
        private struct Snapshot
        {
            public uint Tick;
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private const int BufferSize = 64;
        private const uint MaxRollbackTicks = 36;

        private readonly Snapshot[] _buffer = new Snapshot[BufferSize];
        private int _writeIndex;
        private int _count;

        public void RecordSnapshot(uint tick, Vector3 position, Quaternion rotation)
        {
            _buffer[_writeIndex] = new Snapshot
            {
                Tick = tick,
                Position = position,
                Rotation = rotation
            };
            _writeIndex = (_writeIndex + 1) % BufferSize;
            if (_count < BufferSize)
                _count++;
        }

        public bool TrySampleAtTick(uint targetTick, out Vector3 position, out Quaternion rotation)
        {
            if (_count == 0)
            {
                position = transform.position;
                rotation = transform.rotation;
                return false;
            }

            int bestIdx = -1;
            uint bestDiff = uint.MaxValue;

            for (int i = 0; i < _count; i++)
            {
                int idx = (_writeIndex - 1 - i + BufferSize) % BufferSize;
                uint snapTick = _buffer[idx].Tick;
                uint diff = snapTick >= targetTick ? snapTick - targetTick : targetTick - snapTick;
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    bestIdx = idx;
                }
                if (diff == 0)
                    break;
            }

            if (bestIdx >= 0)
            {
                position = _buffer[bestIdx].Position;
                rotation = _buffer[bestIdx].Rotation;
                return true;
            }

            position = transform.position;
            rotation = transform.rotation;
            return false;
        }

        private static readonly List<(Transform tf, Vector3 pos, Quaternion rot)> _savedTransforms = new();

        /// <summary>
        /// Temporarily rewinds all other alive aircraft to targetTick, performs a SphereCast, and restores transforms.
        /// </summary>
        public static bool SphereCastEnemy(
            NetworkAircraft shooter,
            uint currentServerTick,
            uint clientAimTick,
            Vector3 origin,
            Vector3 direction,
            float radius,
            float maxDistance,
            out RaycastHit hit,
            out NetworkAircraft hitAircraft)
        {
            hit = default;
            hitAircraft = null;

            if (direction.sqrMagnitude < 0.0001f)
                return false;
            direction.Normalize();

            uint clampedTick = clientAimTick;
            if (currentServerTick > MaxRollbackTicks && clampedTick < currentServerTick - MaxRollbackTicks)
                clampedTick = currentServerTick - MaxRollbackTicks;
            if (clampedTick > currentServerTick)
                clampedTick = currentServerTick;

            _savedTransforms.Clear();

            try
            {
                for (int i = 0; i < NetworkAircraft.ActiveAircraft.Count; i++)
                {
                    NetworkAircraft ac = NetworkAircraft.ActiveAircraft[i];
                    if (ac == null || ac == shooter)
                        continue;

                    NetworkAircraftHealth health = ac.GetComponent<NetworkAircraftHealth>();
                    if (health != null && !health.IsAlive)
                        continue;

                    AircraftRollbackHistory hist = ac.GetComponent<AircraftRollbackHistory>();
                    if (hist != null && hist.TrySampleAtTick(clampedTick, out Vector3 oldPos, out Quaternion oldRot))
                    {
                        Transform tf = ac.transform;
                        _savedTransforms.Add((tf, tf.position, tf.rotation));
                        tf.SetPositionAndRotation(oldPos, oldRot);
                    }
                }

                if (_savedTransforms.Count > 0)
                    Physics.SyncTransforms();

                RaycastHit[] hits = Physics.SphereCastAll(origin, Mathf.Max(0.1f, radius), direction, maxDistance, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = float.MaxValue;

                for (int i = 0; i < hits.Length; i++)
                {
                    RaycastHit candidate = hits[i];
                    if (candidate.collider == null)
                        continue;

                    NetworkAircraft targetAc = candidate.collider.GetComponentInParent<NetworkAircraft>();
                    if (targetAc == shooter)
                        continue;

                    // If we hit arena geometry closer than any enemy, stop there.
                    if (targetAc == null)
                    {
                        if (candidate.distance < bestDist)
                        {
                            bestDist = candidate.distance;
                            hit = candidate;
                            hitAircraft = null;
                        }
                        continue;
                    }

                    NetworkAircraftHealth targetHealth = targetAc.GetComponent<NetworkAircraftHealth>();
                    if (targetHealth != null && !targetHealth.IsAlive)
                        continue;

                    if (candidate.distance < bestDist)
                    {
                        bestDist = candidate.distance;
                        hit = candidate;
                        hitAircraft = targetAc;
                    }
                }

                return hitAircraft != null;
            }
            finally
            {
                for (int i = 0; i < _savedTransforms.Count; i++)
                {
                    var saved = _savedTransforms[i];
                    if (saved.tf != null)
                        saved.tf.SetPositionAndRotation(saved.pos, saved.rot);
                }

                if (_savedTransforms.Count > 0)
                    Physics.SyncTransforms();

                _savedTransforms.Clear();
            }
        }
    }
}
