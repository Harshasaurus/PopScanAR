using System;
using System.Collections.Generic;
using UnityEngine;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// Maps experience type keys from the campaign JSON ("tapgame", "reveal3d", ...) to prefabs
    /// built into the app. Remote AssetBundles override this per campaign.
    /// </summary>
    [CreateAssetMenu(menuName = "PopScanAR/Experience Registry", fileName = "ExperienceRegistry")]
    public class ExperienceRegistry : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string key;
            public ExperienceBase prefab;
        }

        [SerializeField] List<Entry> entries = new();

        [Tooltip("Spawned when a campaign names an experience the app doesn't know.")]
        [SerializeField] ExperienceBase fallback;

        public ExperienceBase Get(string key)
        {
            foreach (var e in entries)
                if (string.Equals(e.key, key, StringComparison.OrdinalIgnoreCase) && e.prefab != null)
                    return e.prefab;
            return fallback;
        }
    }
}
