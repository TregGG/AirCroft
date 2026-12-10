using UnityEngine;

namespace AirCroft.Abilities
{
    /// <summary>
    /// Standardized socket references on every aircraft so any dragged-in ability
    /// spawns projectiles and VFX from the aircraft's nose, wings, or exhaust automatically.
    /// </summary>
    public class AircraftHardpoints : MonoBehaviour
    {
        [SerializeField] private Transform[] _muzzlePoints;
        [SerializeField] private Transform[] _wingPylons;
        [SerializeField] private Transform[] _exhaustPoints;
        [SerializeField] private Transform _centerOrigin;

        public Transform[] MuzzlePoints => _muzzlePoints;
        public Transform[] WingPylons => _wingPylons;
        public Transform[] ExhaustPoints => _exhaustPoints;
        public Transform CenterOrigin => _centerOrigin != null ? _centerOrigin : transform;

        public void SetSockets(Transform[] muzzles, Transform[] wingPylons, Transform[] exhausts, Transform centerOrigin)
        {
            _muzzlePoints = muzzles;
            _wingPylons = wingPylons;
            _exhaustPoints = exhausts;
            _centerOrigin = centerOrigin;
        }

        public Transform[] GetSockets(AbilityHardpointType type)
        {
            switch (type)
            {
                case AbilityHardpointType.Muzzle:
                    return (_muzzlePoints != null && _muzzlePoints.Length > 0) ? _muzzlePoints : FallbackArray();
                case AbilityHardpointType.WingPylon:
                    return (_wingPylons != null && _wingPylons.Length > 0) ? _wingPylons : FallbackArray();
                case AbilityHardpointType.Exhaust:
                    return (_exhaustPoints != null && _exhaustPoints.Length > 0) ? _exhaustPoints : FallbackArray();
                default:
                    return FallbackArray();
            }
        }

        public Transform GetSocket(AbilityHardpointType type, uint sequenceIndex)
        {
            Transform[] sockets = GetSockets(type);
            if (sockets.Length == 0)
                return CenterOrigin;
            Transform chosen = sockets[sequenceIndex % (uint)sockets.Length];
            return chosen != null ? chosen : CenterOrigin;
        }

        private Transform[] FallbackArray() => new[] { CenterOrigin };
    }
}
