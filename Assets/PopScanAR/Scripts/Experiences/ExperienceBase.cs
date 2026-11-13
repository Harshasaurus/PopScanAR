using System;
using Newtonsoft.Json.Linq;
using PopScanAR.Campaigns;
using UnityEngine;

namespace PopScanAR.Experiences
{
    /// <summary>What an experience reports back when it finishes.</summary>
    public struct ExperienceResult
    {
        public string CampaignId;
        public int Score;
        public bool EarnedReward;
        public CampaignReward Reward;
    }

    /// <summary>
    /// Base class for every mini-game or brand experience. The app only talks to experiences through
    /// this contract, so new ones can ship in an AssetBundle without changing the app.
    /// The prefab root is parented to the tracked image: local (0,0,0) is the image centre,
    /// +Y points out of the printed surface, and 1 unit = 1 metre.
    /// </summary>
    public abstract class ExperienceBase : MonoBehaviour
    {
        public Campaign Campaign { get; private set; }
        public JObject Config => Campaign?.Config ?? new JObject();

        /// <summary>Physical size of the tracked image in metres (width, height).</summary>
        public Vector2 ImageSize { get; private set; }

        public bool IsPaused { get; private set; }
        public bool IsFinished { get; private set; }

        /// <summary>False until the player taps "Let's play". Experiences should idle until then.</summary>
        public bool HasBegun { get; private set; }

        /// <summary>True while the experience should be advancing (begun, not paused, not finished).</summary>
        public bool IsRunning => HasBegun && !IsPaused && !IsFinished;

        /// <summary>Current score shown in the HUD. Override in games.</summary>
        public virtual int Score => 0;

        /// <summary>Seconds left, or a negative value if the experience isn't timed.</summary>
        public virtual float TimeRemaining => -1f;

        /// <summary>Total length in seconds, or a negative value if not timed. Used for the HUD bar.</summary>
        public virtual float Duration => -1f;

        public event Action<ExperienceBase, ExperienceResult> Finished;
        public event Action<ExperienceBase, bool> PausedChanged;

        /// <summary>Called by the router right after spawning.</summary>
        public void Initialise(Campaign campaign, Vector2 imageSize)
        {
            Campaign = campaign;
            ImageSize = imageSize;
            OnInitialise();
        }

        /// <summary>Called by the UI when the player starts the experience.</summary>
        public void Begin()
        {
            if (HasBegun || IsFinished) return;
            HasBegun = true;
            OnBegin();
        }

        /// <summary>The printed image left the camera view.</summary>
        public void NotifyTrackingLost()
        {
            if (IsPaused || IsFinished) return;
            IsPaused = true;
            OnPause();
            PausedChanged?.Invoke(this, true);
        }

        /// <summary>The printed image is back in view.</summary>
        public void NotifyTrackingFound()
        {
            if (!IsPaused || IsFinished) return;
            IsPaused = false;
            OnResume();
            PausedChanged?.Invoke(this, false);
        }

        /// <summary>Experiences call this when they're done.</summary>
        protected void Finish(int score, bool earnedReward)
        {
            if (IsFinished) return;
            IsFinished = true;
            Finished?.Invoke(this, new ExperienceResult
            {
                CampaignId = Campaign?.Id,
                Score = score,
                EarnedReward = earnedReward,
                Reward = earnedReward ? Campaign?.Reward : null
            });
        }

        protected T GetConfig<T>(string key, T fallback)
        {
            var token = Config[key];
            if (token == null || token.Type == JTokenType.Null) return fallback;
            try { return token.ToObject<T>(); }
            catch { return fallback; }
        }

        protected Color GetConfigColor(string key, Color fallback) =>
            ColorUtility.TryParseHtmlString(GetConfig<string>(key, null), out var c) ? c : fallback;

        protected abstract void OnInitialise();
        protected virtual void OnBegin() { }
        protected virtual void OnPause() { }
        protected virtual void OnResume() { }
    }
}
