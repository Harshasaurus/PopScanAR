using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Networking;

namespace PopScanAR.Campaigns
{
    /// <summary>Where the active campaign feed came from.</summary>
    public enum FeedSource { None, Remote, Cache, Bundled }

    /// <summary>
    /// Downloads the campaign feed from the REST endpoint, caches it on device, and falls back to
    /// the last cached copy (offline) or the copy shipped in StreamingAssets (first launch, offline).
    /// </summary>
    public class CampaignService : MonoBehaviour
    {
        [Tooltip("REST endpoint returning the campaign feed JSON. Leave empty to use only the bundled feed.")]
        [SerializeField] string feedUrl = "";

        [Tooltip("File in StreamingAssets used when the network and cache are unavailable.")]
        [SerializeField] string bundledFeedFile = "campaigns.json";

        [SerializeField] int timeoutSeconds = 8;
        [SerializeField] bool loadOnStart = true;

        public CampaignFeed Feed { get; private set; }
        public FeedSource Source { get; private set; }
        public bool IsLoaded => Feed != null;

        /// <summary>Raised once a feed is available (from any source).</summary>
        public event Action<CampaignFeed, FeedSource> FeedLoaded;

        readonly Dictionary<string, Campaign> byImageName = new(StringComparer.OrdinalIgnoreCase);

        string CachePath => Path.Combine(Application.persistentDataPath, "campaign-feed.json");

        async void Start()
        {
            if (loadOnStart)
                await LoadAsync();
        }

        /// <summary>
        /// Returns the live campaign attached to a reference image, or null.
        /// Extra photos of the same pack can be named "imageName@anything" (e.g. "smoodh_toffee_caramel@photo").
        /// </summary>
        public Campaign FindByImage(string imageName)
        {
            if (string.IsNullOrEmpty(imageName)) return null;
            var at = imageName.IndexOf('@');
            if (at > 0) imageName = imageName.Substring(0, at);
            return byImageName.TryGetValue(imageName, out var c) && c.IsLive(DateTime.UtcNow) ? c : null;
        }

        public IEnumerable<Campaign> LiveCampaigns =>
            Feed?.Campaigns.Where(c => c.IsLive(DateTime.UtcNow)) ?? Enumerable.Empty<Campaign>();

        public async Awaitable LoadAsync()
        {
            string json = null;
            var source = FeedSource.None;

            if (!string.IsNullOrWhiteSpace(feedUrl))
            {
                json = await GetTextAsync(feedUrl);
                if (TryParse(json, out _))
                {
                    source = FeedSource.Remote;
                    TryWriteCache(json);
                }
                else json = null;
            }

            if (json == null && File.Exists(CachePath))
            {
                json = File.ReadAllText(CachePath);
                source = FeedSource.Cache;
            }

            if (json == null || !TryParse(json, out _))
            {
                json = await GetTextAsync(StreamingAssetsUrl(bundledFeedFile));
                source = FeedSource.Bundled;
            }

            if (!TryParse(json, out var feed))
            {
                Debug.LogError("[PopScanAR] No usable campaign feed (remote, cache and bundled all failed).");
                return;
            }

            Apply(feed, source);
        }

        void Apply(CampaignFeed feed, FeedSource source)
        {
            Feed = feed;
            Source = source;
            byImageName.Clear();
            foreach (var c in feed.Campaigns)
            {
                if (string.IsNullOrEmpty(c.ImageName)) continue;
                if (!byImageName.TryAdd(c.ImageName, c))
                    Debug.LogWarning($"[PopScanAR] Two campaigns use image '{c.ImageName}'. Keeping '{byImageName[c.ImageName].Id}'.");
            }

            Debug.Log($"[PopScanAR] Loaded {feed.Campaigns.Count} campaigns from {source}.");
            FeedLoaded?.Invoke(feed, source);
        }

        async Awaitable<string> GetTextAsync(string url)
        {
            using var req = UnityWebRequest.Get(url);
            req.timeout = timeoutSeconds;
            await req.SendWebRequest();
            if (req.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[PopScanAR] Couldn't load {url}: {req.error}");
                return null;
            }
            return req.downloadHandler.text;
        }

        static bool TryParse(string json, out CampaignFeed feed)
        {
            feed = null;
            if (string.IsNullOrWhiteSpace(json)) return false;
            try
            {
                feed = JsonConvert.DeserializeObject<CampaignFeed>(json);
                return feed?.Campaigns != null;
            }
            catch (JsonException e)
            {
                Debug.LogWarning($"[PopScanAR] Campaign feed JSON is invalid: {e.Message}");
                return false;
            }
        }

        void TryWriteCache(string json)
        {
            try { File.WriteAllText(CachePath, json); }
            catch (Exception e) { Debug.LogWarning($"[PopScanAR] Couldn't cache feed: {e.Message}"); }
        }

        static string StreamingAssetsUrl(string file)
        {
            var path = Path.Combine(Application.streamingAssetsPath, file);
            // Android paths are already jar: URLs; everything else needs file://
            return path.Contains("://") ? path : "file://" + path;
        }
    }
}
