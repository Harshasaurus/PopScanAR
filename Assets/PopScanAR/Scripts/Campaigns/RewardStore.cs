using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace PopScanAR.Campaigns
{
    [Serializable]
    public class SavedReward
    {
        public string CampaignId;
        public string Brand;
        public string Label;
        public string Code;
        public DateTime? ExpiresAt;
        public DateTime EarnedAt;
        public int BestScore;
    }

    /// <summary>
    /// Keeps the rewards a player has earned on this device (the "Your rewards" wallet).
    /// One entry per campaign; replaying keeps the best score.
    /// </summary>
    public static class RewardStore
    {
        static List<SavedReward> cache;
        static string overridePath;
        static string FilePath => overridePath ?? Path.Combine(Application.persistentDataPath, "rewards.json");

        /// <summary>Tests only: point the store at another file (null restores the real one) and drop the cache.</summary>
        public static void UseFileForTests(string path)
        {
            overridePath = path;
            cache = null;
        }

        public static IReadOnlyList<SavedReward> All => Load();

        public static event Action Changed;

        /// <summary>Saves the reward and returns true if this score is a new best for the campaign.</summary>
        public static bool Record(Campaign campaign, int score)
        {
            var list = Load();
            var existing = list.Find(r => r.CampaignId == campaign.Id);
            var isBest = existing == null || score > existing.BestScore;

            if (existing == null)
            {
                list.Add(new SavedReward
                {
                    CampaignId = campaign.Id,
                    Brand = campaign.Brand,
                    Label = campaign.Reward?.Label,
                    Code = campaign.Reward?.Code,
                    ExpiresAt = campaign.Reward?.ExpiresAt,
                    EarnedAt = DateTime.UtcNow,
                    BestScore = score
                });
            }
            else if (isBest)
            {
                existing.BestScore = score;
            }

            Save(list);
            Changed?.Invoke();
            return isBest;
        }

        static List<SavedReward> Load()
        {
            if (cache != null) return cache;
            try
            {
                cache = File.Exists(FilePath)
                    ? JsonConvert.DeserializeObject<List<SavedReward>>(File.ReadAllText(FilePath)) ?? new List<SavedReward>()
                    : new List<SavedReward>();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[PopScanAR] Couldn't read rewards: {e.Message}");
                cache = new List<SavedReward>();
            }
            return cache;
        }

        static void Save(List<SavedReward> list)
        {
            try { File.WriteAllText(FilePath, JsonConvert.SerializeObject(list, Formatting.Indented)); }
            catch (Exception e) { Debug.LogWarning($"[PopScanAR] Couldn't save rewards: {e.Message}"); }
        }
    }
}
