using FishNet.Connection;
using UnityEngine;

namespace AirCroft.Combat
{
    public struct DamageInfo
    {
        public float Amount;
        public NetworkConnection AttackerConnection;
        public int AttackerClientId;
        public string AttackerName;
        public string SourceAbilityId;
        public Vector3 HitPoint;
        public bool IsSplash;
    }

    public interface IDamageable
    {
        bool IsAlive { get; }
        void TakeDamageServer(DamageInfo info);
    }
}
