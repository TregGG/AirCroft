using System;
using FishNet.Object;
using UnityEngine;

namespace AirCroft.Aircraft
{
    /// <summary>
    /// Modular ScriptableObject catalog of playable fighter jets selectable in the Hangar Lobby.
    /// All jets share balanced flight stats (DefaultAircraftStats) while swapping chassis mesh,
    /// PBR liveries, 4-trail mounts, and twin thruster nozzle positions cleanly across FishNet.
    /// </summary>
    [CreateAssetMenu(fileName = "AircraftCatalog", menuName = "AirCroft/Aircraft Catalog")]
    public class AircraftCatalogSO : ScriptableObject
    {
        public const string DefaultResourcePath = "AircraftCatalog";
        public const string JetIdCyberJet    = "cyberjet";
        public const string JetIdCyberJetMk2 = "cyberjet_mk2";
        public const string JetIdStealthWing = "stealth_wing";

        [Serializable]
        public struct JetEntry
        {
            public string JetId;
            public string DisplayName;
            public string Designation;
            [TextArea(2, 3)]
            public string Description;
            public Color AccentColor;
            public Color SecondaryColor;
            public Texture2D PreviewTexture;
            public NetworkObject Prefab;
        }

        public JetEntry[] Jets = Array.Empty<JetEntry>();

        private static AircraftCatalogSO s_cached;

        public static AircraftCatalogSO LoadDefault()
        {
            if (s_cached == null)
                s_cached = Resources.Load<AircraftCatalogSO>(DefaultResourcePath);
            return s_cached;
        }

        public bool TryGetJet(string jetId, out JetEntry entry)
        {
            if (Jets != null && Jets.Length > 0)
            {
                if (!string.IsNullOrWhiteSpace(jetId))
                {
                    for (int i = 0; i < Jets.Length; i++)
                    {
                        if (string.Equals(Jets[i].JetId, jetId, StringComparison.OrdinalIgnoreCase))
                        {
                            entry = Jets[i];
                            return true;
                        }
                    }
                }

                entry = Jets[0];
                return true;
            }

            entry = default;
            return false;
        }

        public NetworkObject ResolvePrefab(string jetId, NetworkObject fallback = null)
        {
            if (TryGetJet(jetId, out JetEntry entry) && entry.Prefab != null)
                return entry.Prefab;
            return fallback;
        }

        public static string GetDisplayNameStatic(string jetId)
        {
            AircraftCatalogSO cat = LoadDefault();
            if (cat != null && cat.TryGetJet(jetId, out JetEntry entry) && !string.IsNullOrEmpty(entry.DisplayName))
                return entry.DisplayName;

            switch (jetId)
            {
                case JetIdCyberJetMk2: return "CYBERJET MK-II";
                case JetIdStealthWing: return "STEALTH WING";
                default:               return "CYBERJET MK.I";
            }
        }
    }
}
