using System.Collections.Generic;
using PopScanAR.Campaigns;
using UnityEngine;
using UnityEngine.Networking;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// Resolves the prefab for a campaign: a remote AssetBundle when the campaign has a bundleUrl,
    /// otherwise the built-in prefab from the registry. Bundles are cached on device by version.
    /// </summary>
    public class ExperienceLoader : MonoBehaviour
    {
        [SerializeField] ExperienceRegistry registry;
        [SerializeField] int timeoutSeconds = 20;

        readonly Dictionary<string, AssetBundle> loadedBundles = new();

        /// <summary>0..1 download progress of the bundle currently loading.</summary>
        public float Progress { get; private set; }

        public async Awaitable<ExperienceBase> GetPrefabAsync(Campaign campaign)
        {
            Progress = 0f;
            if (campaign.HasRemoteBundle)
            {
                var remote = await LoadFromBundleAsync(campaign);
                if (remote != null)
                {
                    Progress = 1f;
                    return remote;
                }
                Debug.LogWarning($"[PopScanAR] Falling back to built-in '{campaign.Experience}' for {campaign.Id}.");
            }

            Progress = 1f;
            return registry != null ? registry.Get(campaign.Experience) : null;
        }

        async Awaitable<ExperienceBase> LoadFromBundleAsync(Campaign campaign)
        {
            if (!loadedBundles.TryGetValue(campaign.BundleUrl, out var bundle))
            {
                using var req = UnityWebRequestAssetBundle.GetAssetBundle(campaign.BundleUrl, campaign.BundleVersion, 0);
                req.timeout = timeoutSeconds;
                var op = req.SendWebRequest();
                while (!op.isDone)
                {
                    Progress = req.downloadProgress;
                    await Awaitable.NextFrameAsync();
                }

                if (req.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"[PopScanAR] Bundle download failed for {campaign.Id}: {req.error}");
                    return null;
                }

                bundle = DownloadHandlerAssetBundle.GetContent(req);
                if (bundle == null) return null;
                loadedBundles[campaign.BundleUrl] = bundle;
            }

            var assetName = string.IsNullOrEmpty(campaign.BundleAsset) ? campaign.Experience : campaign.BundleAsset;
            var load = bundle.LoadAssetAsync<GameObject>(assetName);
            await load;
            var go = load.asset as GameObject;
            var experience = go != null ? go.GetComponent<ExperienceBase>() : null;
            if (experience == null)
                Debug.LogWarning($"[PopScanAR] Bundle for {campaign.Id} has no ExperienceBase prefab named '{assetName}'.");
            return experience;
        }

        void OnDestroy()
        {
            foreach (var b in loadedBundles.Values)
                if (b != null) b.Unload(true);
            loadedBundles.Clear();
        }
    }
}
