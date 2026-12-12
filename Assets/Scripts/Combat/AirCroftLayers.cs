using UnityEngine;

namespace AirCroft.Combat
{
    /// <summary>
    /// Shared physics layer indices and masks for AirCroft.
    /// Keeps environment collision queries cleanly decoupled from aircraft hitboxes, drones, and UI.
    /// </summary>
    public static class AirCroftLayers
    {
        public const string EnvironmentLayerName = "Environment";
        public const int FallbackEnvironmentLayer = 6;

        private static int s_cachedEnvLayer = -1;

        /// <summary>
        /// Layer index for solid map geometry (buildings, islands, ocean, bridges, highways, skybridges).
        /// </summary>
        public static int EnvironmentLayer
        {
            get
            {
                if (s_cachedEnvLayer < 0)
                {
                    int idx = LayerMask.NameToLayer(EnvironmentLayerName);
                    s_cachedEnvLayer = idx >= 0 ? idx : FallbackEnvironmentLayer;
                }
                return s_cachedEnvLayer;
            }
        }

        /// <summary>
        /// LayerMask matching only solid map geometry.
        /// </summary>
        public static int EnvironmentMask => 1 << EnvironmentLayer;

        /// <summary>
        /// Returns true if the given collider belongs to solid map environment geometry.
        /// </summary>
        public static bool IsEnvironmentCollider(Collider col)
        {
            return col != null && col.gameObject.layer == EnvironmentLayer;
        }
    }
}
