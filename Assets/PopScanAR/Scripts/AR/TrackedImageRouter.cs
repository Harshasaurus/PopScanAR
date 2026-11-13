using System;
using System.Collections.Generic;
using PopScanAR.Campaigns;
using PopScanAR.Experiences;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace PopScanAR.AR
{
    /// <summary>
    /// Listens to AR Foundation image tracking and turns "the camera sees image X" into
    /// "spawn the campaign experience for X on top of it".
    ///
    /// Several packs can be tracked at once (a shelf, a screen full of thumbnails) and ARCore keeps
    /// reporting packs it saw earlier at their last pose. So the router keeps one entry per pack but
    /// only FOCUSES one: the fully tracked pack nearest the centre of the camera view. Only the focused
    /// pack's experience is active; focus locks once the player starts its game.
    /// </summary>
    [RequireComponent(typeof(ARTrackedImageManager))]
    public class TrackedImageRouter : MonoBehaviour
    {
        [SerializeField] CampaignService campaigns;
        [SerializeField] ExperienceLoader loader;

        [Tooltip("Treat Limited tracking as lost. Keeps content from drifting when the pack is half out of view.")]
        [SerializeField] bool pauseOnLimitedTracking = true;

        [Tooltip("How far from the screen edge (0..0.5 of the view) a pack's centre must be to count as in view.")]
        [SerializeField] float viewMargin = 0.05f;

        ARTrackedImageManager manager;
        readonly Dictionary<TrackableId, Spawned> active = new();
        readonly HashSet<TrackableId> unknown = new();
        Spawned focused;

        class Spawned
        {
            public TrackableId Id;
            public ARTrackedImage Image;
            public Campaign Campaign;
            public ExperienceBase Experience;
            public ScanHighlight Highlight;
            public bool Loading;
            public bool Removed;
            public TrackingState LastState = TrackingState.None;
        }

        // UI hooks
        /// <summary>The pack the scanner is focused on changed (experience is null while it's still loading).</summary>
        public event Action<Campaign, ExperienceBase> FocusChanged;
        /// <summary>The focused pack's experience finished loading.</summary>
        public event Action<Campaign, ExperienceBase> ExperienceStarted;
        public event Action<Campaign, bool> ExperiencePausedChanged;
        public event Action<ExperienceResult> ExperienceFinished;
        public event Action<string> UnknownImageDetected;

        public float LoadProgress => loader != null ? loader.Progress : 0f;
        public Campaign FocusedCampaign => focused?.Campaign;

        void Awake() => manager = GetComponent<ARTrackedImageManager>();
        void OnEnable() => manager.trackablesChanged.AddListener(OnTrackablesChanged);
        void OnDisable() => manager.trackablesChanged.RemoveListener(OnTrackablesChanged);

        void OnTrackablesChanged(ARTrackablesChangedEventArgs<ARTrackedImage> args)
        {
            foreach (var image in args.added) HandleAdded(image);
            foreach (var image in args.updated) HandleUpdated(image);
            foreach (var pair in args.removed) HandleRemoved(pair.Key);
        }

        async void HandleAdded(ARTrackedImage image)
        {
            if (campaigns == null || !campaigns.IsLoaded) return; // retried from HandleUpdated
            if (active.ContainsKey(image.trackableId)) return;

            var imageName = image.referenceImage.name;
            var campaign = campaigns.FindByImage(imageName);
            Debug.Log($"[PopScanAR] Detected image '{imageName}' ({image.trackingState}, {image.size.x:F3}x{image.size.y:F3} m) → {(campaign != null ? campaign.Id : "no live campaign")}");
            if (campaign == null)
            {
                if (unknown.Add(image.trackableId)) UnknownImageDetected?.Invoke(imageName);
                return;
            }

            var entry = new Spawned { Id = image.trackableId, Image = image, Campaign = campaign, Loading = true };
            active[image.trackableId] = entry;

            // Glowing outline that snaps onto the pack, in the campaign's brand colour (shown while focused, before play).
            var brand = ColorUtility.TryParseHtmlString(campaign.Config?.Value<string>("cardColor") ?? "", out var c) ? c : new Color(1f, 0.42f, 0.24f);
            entry.Highlight = ScanHighlight.Create(image.transform, image.size, brand);
            entry.Highlight.gameObject.SetActive(false);

            var prefab = await loader.GetPrefabAsync(campaign);
            entry.Loading = false;
            if (entry.Removed || image == null) return;
            if (prefab == null)
            {
                Debug.LogError($"[PopScanAR] No experience prefab for '{campaign.Experience}'.");
                return;
            }

            var experience = Instantiate(prefab, image.transform);
            experience.transform.localPosition = Vector3.zero;
            experience.transform.localRotation = Quaternion.identity;
            experience.Initialise(campaign, image.size);
            experience.PausedChanged += (_, paused) => { if (entry == focused) ExperiencePausedChanged?.Invoke(campaign, paused); };
            experience.Finished += (_, result) => ExperienceFinished?.Invoke(result);
            entry.Experience = experience;

            // Only the focused pack's experience is visible and running.
            experience.gameObject.SetActive(entry == focused);
            if (!IsTracked(image.trackingState)) experience.NotifyTrackingLost();
            if (entry == focused) ExperienceStarted?.Invoke(campaign, experience);
        }

        void HandleUpdated(ARTrackedImage image)
        {
            if (!active.TryGetValue(image.trackableId, out var entry))
            {
                // Seen again after ClearAll() ("Scan another pack") or before the feed loaded: start fresh.
                if (IsTracked(image.trackingState) && !unknown.Contains(image.trackableId))
                    HandleAdded(image);
                return;
            }

            if (entry.LastState != image.trackingState)
            {
                if (entry == focused)
                    Debug.Log($"[PopScanAR] Tracking '{image.referenceImage.name}': {entry.LastState} → {image.trackingState}");
                entry.LastState = image.trackingState;
            }

            if (entry.Experience == null) return;
            if (IsTracked(image.trackingState)) entry.Experience.NotifyTrackingFound();
            else entry.Experience.NotifyTrackingLost();
        }

        void HandleRemoved(TrackableId id)
        {
            unknown.Remove(id);
            if (!active.TryGetValue(id, out var entry)) return;
            entry.Removed = true;
            if (entry.Experience != null) Destroy(entry.Experience.gameObject);
            if (entry.Highlight != null) Destroy(entry.Highlight.gameObject);
            active.Remove(id);
            if (entry == focused) SetFocus(null);
        }

        void Update()
        {
            // Highlight only the focused pack, while it's tracked and the game hasn't started yet.
            foreach (var e in active.Values)
                if (e.Highlight != null)
                    e.Highlight.SetVisible(e == focused && e.Image != null && e.Image.trackingState == TrackingState.Tracking
                                           && (e.Experience == null || !e.Experience.HasBegun));

            // Once the player has started the focused game, stay on it until it's cleared.
            if (focused?.Experience != null && focused.Experience.HasBegun) return;

            var cam = Camera.main;
            if (cam == null) return;

            Spawned best = null;
            var bestDist = float.MaxValue;
            foreach (var e in active.Values)
            {
                if (e.Removed || e.Image == null || e.Image.trackingState != TrackingState.Tracking) continue;
                var vp = cam.WorldToViewportPoint(e.Image.transform.position);
                if (vp.z <= 0f || vp.x < viewMargin || vp.x > 1f - viewMargin || vp.y < viewMargin || vp.y > 1f - viewMargin) continue;
                var d = new Vector2(vp.x - 0.5f, vp.y - 0.5f).sqrMagnitude;
                if (d < bestDist) { best = e; bestDist = d; }
            }

            // Keep the current focus if nothing better is in view (avoids flicker while the pack wobbles).
            if (best != null && best != focused) SetFocus(best);
        }

        void SetFocus(Spawned next)
        {
            if (focused?.Experience != null) focused.Experience.gameObject.SetActive(false);
            focused = next;
            if (focused?.Experience != null) focused.Experience.gameObject.SetActive(true);
            if (focused != null)
                Debug.Log($"[PopScanAR] Focus → {focused.Campaign.Id}{(focused.Experience == null ? " (loading)" : "")}");
            FocusChanged?.Invoke(focused?.Campaign, focused?.Experience);
        }

        bool IsTracked(TrackingState state) =>
            state == TrackingState.Tracking || (!pauseOnLimitedTracking && state == TrackingState.Limited);

        /// <summary>Removes every running experience, e.g. when the user closes the scanner.</summary>
        public void ClearAll()
        {
            foreach (var entry in active.Values)
            {
                entry.Removed = true;
                if (entry.Experience != null) Destroy(entry.Experience.gameObject);
                if (entry.Highlight != null) Destroy(entry.Highlight.gameObject);
            }
            active.Clear();
            focused = null;
        }
    }
}
