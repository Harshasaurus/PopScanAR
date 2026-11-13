using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PopScanAR.Campaigns
{
    /// <summary>
    /// Root of the campaign feed served by the REST endpoint (or the bundled fallback in StreamingAssets).
    /// </summary>
    [Serializable]
    public class CampaignFeed
    {
        [JsonProperty("version")] public int Version;
        [JsonProperty("updatedAt")] public string UpdatedAt;
        [JsonProperty("campaigns")] public List<Campaign> Campaigns = new();
    }

    /// <summary>
    /// One live campaign: which printed image triggers it and which experience it loads.
    /// </summary>
    [Serializable]
    public class Campaign
    {
        /// <summary>Unique id, e.g. "crunchy-os-fox-dash".</summary>
        [JsonProperty("id")] public string Id;

        /// <summary>Must match the name of an image in the XR Reference Image Library.</summary>
        [JsonProperty("imageName")] public string ImageName;

        [JsonProperty("brand")] public string Brand;
        [JsonProperty("title")] public string Title;
        [JsonProperty("subtitle")] public string Subtitle;

        /// <summary>Experience type key, e.g. "tapgame", "reveal3d", "videoportal".</summary>
        [JsonProperty("experience")] public string Experience;

        /// <summary>Optional remote AssetBundle holding the experience prefab. Empty = use the built-in prefab.</summary>
        [JsonProperty("bundleUrl")] public string BundleUrl;

        /// <summary>Asset name of the prefab inside the bundle.</summary>
        [JsonProperty("bundleAsset")] public string BundleAsset;

        /// <summary>Bumped by marketers to force a re-download of the bundle.</summary>
        [JsonProperty("bundleVersion")] public uint BundleVersion;

        [JsonProperty("startsAt")] public DateTime? StartsAt;
        [JsonProperty("endsAt")] public DateTime? EndsAt;

        [JsonProperty("reward")] public CampaignReward Reward;

        /// <summary>Free-form settings passed to the experience (duration, colours, video URL, ...).</summary>
        [JsonProperty("config")] public JObject Config = new();

        public bool IsLive(DateTime utcNow) =>
            (!StartsAt.HasValue || utcNow >= StartsAt.Value.ToUniversalTime()) &&
            (!EndsAt.HasValue || utcNow <= EndsAt.Value.ToUniversalTime());

        public bool HasRemoteBundle => !string.IsNullOrWhiteSpace(BundleUrl);
    }

    [Serializable]
    public class CampaignReward
    {
        [JsonProperty("label")] public string Label;
        [JsonProperty("code")] public string Code;
        [JsonProperty("expiresAt")] public DateTime? ExpiresAt;
    }
}
