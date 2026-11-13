using System;
using PopScanAR.AR;
using PopScanAR.Audio;
using PopScanAR.Campaigns;
using PopScanAR.Experiences;
using UnityEngine;
using UnityEngine.UIElements;

namespace PopScanAR.UI
{
    /// <summary>
    /// Drives the Soft pop scanner overlay: searching → pack found (loading) → playing →
    /// paused (pack out of view) → reward. Listens to TrackedImageRouter events.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class ScannerScreenController : MonoBehaviour
    {
        enum State { Searching, Found, Playing, Paused, Reward }

        [SerializeField] TrackedImageRouter router;
        [SerializeField] CampaignService campaigns;
        [SerializeField] float toastSeconds = 3f;

        VisualElement reticle;
        IVisualElementScheduledItem reticleHide;
        string savedHint;
        VisualElement safe, scanOverlay, hud, hudFill, foundFill, spinner, offlineNotice, rewardCard;
        VisualElement sheetSearching, sheetFound, sheetPaused, sheetReward;
        Label hudTime, hudScore, toast, hint, foundBrand, foundDuration, foundTitle, foundDesc, foundStatus;

        /// <summary>The player tapped ✕ (the app shell goes back to Home).</summary>
        public event Action CloseRequested;

        /// <summary>The player tapped "Back to home" on the reward screen.</summary>
        public event Action HomeRequested;

        /// <summary>Supplies pack artwork for the reward badge (set by the app shell).</summary>
        public Func<Campaign, Texture2D> PackArtProvider;

        Label rewardScore, rewardSub, rewardLabel, rewardCode, rewardNote;
        Button closeButton, playButton, copyButton, againButton, torchButton, rewardClose, homeButton;
        VisualElement rewardPack, rewardSafe, rewardHeading;
        UnityEngine.XR.ARFoundation.ARCameraManager cameraManager;
        bool torchOn;

        State state;
        Campaign currentCampaign;
        ExperienceBase currentExperience;
        float toastHideAt;
        float spinnerAngle;
        Rect lastSafeArea;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            Query(root);

            foreach (var b in root.Query<Button>().ToList())
                b.RemoveFromClassList(Button.ussClassName); // drop the default theme look

            closeButton.clicked += OnClose;
            playButton.clicked += OnPlay;
            copyButton.clicked += OnCopy;
            againButton.clicked += OnAgain;
            torchButton.clicked += OnTorch;
            rewardClose.clicked += OnClose;
            homeButton.clicked += OnHome;
            cameraManager = FindFirstObjectByType<UnityEngine.XR.ARFoundation.ARCameraManager>();

            if (router != null)
            {
                router.FocusChanged += OnFocusChanged;
                router.ExperienceStarted += OnExperienceStarted;
                router.ExperiencePausedChanged += OnPausedChanged;
                router.ExperienceFinished += OnFinished;
                router.UnknownImageDetected += OnUnknownImage;
            }

            SetState(State.Searching);
        }

        void OnDisable()
        {
            if (closeButton != null) closeButton.clicked -= OnClose;
            if (playButton != null) playButton.clicked -= OnPlay;
            if (copyButton != null) copyButton.clicked -= OnCopy;
            if (againButton != null) againButton.clicked -= OnAgain;
            if (torchButton != null) torchButton.clicked -= OnTorch;
            if (rewardClose != null) rewardClose.clicked -= OnClose;
            if (homeButton != null) homeButton.clicked -= OnHome;
            SetTorch(false);

            if (router != null)
            {
                router.FocusChanged -= OnFocusChanged;
                router.ExperienceStarted -= OnExperienceStarted;
                router.ExperiencePausedChanged -= OnPausedChanged;
                router.ExperienceFinished -= OnFinished;
                router.UnknownImageDetected -= OnUnknownImage;
            }
        }

        void Query(VisualElement root)
        {
            safe = root.Q("safe");
            scanOverlay = root.Q("scan-overlay");
            reticle = root.Q("reticle");
            hud = root.Q("hud");
            hudFill = root.Q("hud-fill");
            hudTime = root.Q<Label>("hud-time");
            hudScore = root.Q<Label>("hud-score");
            toast = root.Q<Label>("toast");
            hint = root.Q<Label>("hint");
            spinner = root.Q("spinner");
            closeButton = root.Q<Button>("close-button");

            sheetSearching = root.Q("sheet-searching");
            sheetFound = root.Q("sheet-found");
            sheetPaused = root.Q("sheet-paused");
            sheetReward = root.Q("sheet-reward");

            foundBrand = root.Q<Label>("found-brand");
            foundDuration = root.Q<Label>("found-duration");
            foundTitle = root.Q<Label>("found-title");
            foundDesc = root.Q<Label>("found-desc");
            foundFill = root.Q("found-fill");
            foundStatus = root.Q<Label>("found-status");
            playButton = root.Q<Button>("play-button");

            offlineNotice = root.Q("offline-notice");

            rewardScore = root.Q<Label>("reward-score");
            rewardSub = root.Q<Label>("reward-sub");
            rewardCard = root.Q("reward-card");
            rewardLabel = root.Q<Label>("reward-label");
            rewardCode = root.Q<Label>("reward-code");
            rewardNote = root.Q<Label>("reward-note");
            copyButton = root.Q<Button>("copy-button");
            againButton = root.Q<Button>("again-button");
            torchButton = root.Q<Button>("torch-button");
            rewardClose = root.Q<Button>("reward-close");
            homeButton = root.Q<Button>("home-button");
            rewardPack = root.Q("reward-pack");
            rewardSafe = root.Q("reward-safe");
            rewardHeading = root.Q("reward-heading");
        }

        // ---------- torch ----------

        void OnTorch()
        {
            Click();
            SetTorch(!torchOn);
        }

        void SetTorch(bool on)
        {
            torchOn = on;
            if (cameraManager != null)
                cameraManager.requestedCameraTorchMode = on
                    ? UnityEngine.XR.ARSubsystems.XRCameraTorchMode.On
                    : UnityEngine.XR.ARSubsystems.XRCameraTorchMode.Off;
            torchButton?.EnableInClassList("round-button--on", on);
            torchButton?.Query<PopIcon>().ForEach(i => i.MarkDirtyRepaint());
        }

        void OnHome()
        {
            Click();
            router?.ClearAll();
            HomeRequested?.Invoke();
        }

        public void SetPackArt(Texture2D art)
        {
            if (rewardPack != null) rewardPack.style.backgroundImage = art != null ? new StyleBackground(art) : new StyleBackground(StyleKeyword.None);
        }

        // ---------- state ----------

        void SetState(State next)
        {
            var previous = state;
            state = next;
            // Pack found while scanning: let the frame lock onto it before the overlay goes away.
            if (next == State.Found && previous == State.Searching) LockReticle();
            else
            {
                if (next == State.Searching) ResetReticle();
                Show(scanOverlay, next == State.Searching);
            }
            Show(sheetSearching, next == State.Searching);
            Show(sheetFound, next == State.Found);
            Show(sheetPaused, next == State.Paused);
            Show(sheetReward, next == State.Reward);
            Show(hud, (next == State.Playing || next == State.Paused) && currentExperience != null && currentExperience.Duration > 0f);
            Show(torchButton, next == State.Searching || next == State.Found);
            if (next == State.Reward) SetTorch(false);
            Debug.Log($"[PopScanAR] UI state → {next}");

            if (next == State.Searching)
            {
                currentCampaign = null;
                currentExperience = null;
            }
        }

        static void Show(VisualElement e, bool visible) => e?.EnableInClassList("hidden", !visible);

        /// <summary>Frame snaps onto the pack in the brand colour, holds a beat, then the overlay fades out.</summary>
        void LockReticle()
        {
            if (reticle == null || scanOverlay == null) { Show(scanOverlay, false); return; }
            var brand = ColorUtility.TryParseHtmlString(currentCampaign?.Config?.Value<string>("cardColor") ?? "", out var c) ? c : new Color(0.24f, 0.35f, 1f);
            reticle.style.borderTopColor = reticle.style.borderBottomColor = reticle.style.borderLeftColor = reticle.style.borderRightColor = brand;
            reticle.style.backgroundColor = new Color(brand.r, brand.g, brand.b, 0.14f);
            reticle.Query(className: "reticle-dot").ForEach(d => d.style.backgroundColor = brand);
            reticle.AddToClassList("reticle--locked");
            if (hint != null && hint.text != "Got it!") savedHint = hint.text;
            SetHint("Got it!");

            reticleHide?.Pause();
            reticleHide = scanOverlay.schedule.Execute(() =>
            {
                if (state == State.Searching) return;
                scanOverlay.AddToClassList("scan-overlay--fading");
                reticleHide = scanOverlay.schedule.Execute(() =>
                {
                    if (state == State.Searching) return;
                    Show(scanOverlay, false);
                    ResetReticle();
                }).StartingIn(320);
            }).StartingIn(550);
        }

        void ResetReticle()
        {
            reticleHide?.Pause();
            scanOverlay?.RemoveFromClassList("scan-overlay--fading");
            if (reticle == null) return;
            reticle.RemoveFromClassList("reticle--locked");
            reticle.style.borderTopColor = reticle.style.borderBottomColor = reticle.style.borderLeftColor = reticle.style.borderRightColor = StyleKeyword.Null;
            reticle.style.backgroundColor = StyleKeyword.Null;
            reticle.Query(className: "reticle-dot").ForEach(d => d.style.backgroundColor = StyleKeyword.Null);
            if (savedHint != null) { SetHint(savedHint); savedHint = null; }
        }

        /// <summary>Back to "Looking for a pack…" without closing.</summary>
        public void ResetToSearching()
        {
            if (copyButton != null) copyButton.text = "Copy";
            router?.ClearAll();
            if (closeButton != null) SetState(State.Searching);
        }

        public void SetHint(string text)
        {
            if (hint != null) hint.text = text;
        }

        static void Click()
        {
            Sfx.Play("tap", 0.6f);
            Haptics.Light();
        }

        // ---------- router events ----------

        /// <summary>The router focused a different pack (the one nearest the centre of the view).</summary>
        void OnFocusChanged(Campaign campaign, ExperienceBase experience)
        {
            if (state != State.Searching && state != State.Found) return; // never swap mid-game
            if (campaign == null) return;
            if (campaign == currentCampaign && state == State.Found)
            {
                if (experience != null && currentExperience == null) OnExperienceStarted(campaign, experience);
                return;
            }
            OnCampaignDetected(campaign);
            if (experience != null) OnExperienceStarted(campaign, experience);
        }

        void OnCampaignDetected(Campaign campaign)
        {
            if (state != State.Searching && state != State.Found) return;
            currentCampaign = campaign;
            currentExperience = null;

            foundBrand.text = campaign.Brand;
            foundTitle.text = campaign.Title;
            foundDesc.text = campaign.Subtitle;

            var seconds = campaign.Config?.Value<float?>("duration");
            Show(foundDuration, seconds.HasValue);
            if (seconds.HasValue) foundDuration.text = $"{Mathf.RoundToInt(seconds.Value)} seconds";

            playButton.SetEnabled(false);
            SetProgress(0f);
            SetState(State.Found);
            Sfx.Play("found");
            Haptics.Medium();
        }

        void OnExperienceStarted(Campaign campaign, ExperienceBase experience)
        {
            if (campaign != currentCampaign) return;
            currentExperience = experience;
            SetProgress(1f);
            foundStatus.text = "Ready when you are";
            playButton.SetEnabled(true);
        }

        void OnPausedChanged(Campaign campaign, bool paused)
        {
            if (campaign != currentCampaign || currentExperience == null || !currentExperience.HasBegun) return;
            if (paused && state == State.Playing)
            {
                Show(offlineNotice, campaigns != null && campaigns.Source == FeedSource.Cache);
                SetState(State.Paused);
            }
            else if (!paused && state == State.Paused)
            {
                SetState(State.Playing);
            }
        }

        void OnFinished(ExperienceResult result)
        {
            Debug.Log($"[PopScanAR] Finished {result.CampaignId}: score {result.Score}, reward {result.EarnedReward}");
            if (currentCampaign == null || result.CampaignId != currentCampaign.Id) return;

            var reward = result.Reward;
            var hasReward = result.EarnedReward && reward != null && !string.IsNullOrEmpty(reward.Label);
            var best = hasReward && RewardStore.Record(currentCampaign, result.Score);

            var noun = currentCampaign.Config?.Value<string>("scoreLabel") ?? "points";
            rewardScore.text = $"{result.Score} {noun}";
            var badge = reward?.Label?.Replace(" (demo)", "");
            var target = currentCampaign.Config?.Value<int?>("targetScore");
            rewardSub.text = hasReward
                ? (best ? $"Your best yet. {badge} unlocked." : $"Nice one. {badge} is in your rewards.")
                : $"So close! Score {target} to earn the badge.";
            SetPackArt(PackArtProvider?.Invoke(currentCampaign));

            Show(rewardHeading, hasReward);
            Show(rewardCard, hasReward);
            Show(rewardNote, hasReward);
            againButton.text = hasReward ? "Scan another pack" : "Try again";
            if (hasReward)
            {
                rewardLabel.text = badge;
                var hasCode = !string.IsNullOrEmpty(reward.Code);
                Show(rewardCode, hasCode);
                Show(copyButton, hasCode);
                rewardCode.text = reward.Code;
                rewardNote.text = reward.ExpiresAt.HasValue
                    ? $"Saved to your rewards · expires {reward.ExpiresAt.Value.ToLocalTime():d MMM}"
                    : "Saved to your rewards";
            }

            SetState(State.Reward);
        }

        void OnUnknownImage(string imageName)
        {
            if (state != State.Searching) return;
            Show(toast, true);
            toastHideAt = Time.unscaledTime + toastSeconds;
        }

        // ---------- buttons ----------

        void OnPlay()
        {
            Debug.Log($"[PopScanAR] Button: Let's play (experience ready: {currentExperience != null})");
            Click();
            if (currentExperience == null) return;
            currentExperience.Begin();

            // The pack may already be out of view when Play is tapped: show the paused card instead of a frozen timer.
            if (currentExperience.IsPaused)
            {
                Show(offlineNotice, campaigns != null && campaigns.Source == FeedSource.Cache);
                SetState(State.Paused);
            }
            else
            {
                SetState(State.Playing);
            }
        }

        void OnCopy()
        {
            Debug.Log("[PopScanAR] Button: Copy");
            Click();
            GUIUtility.systemCopyBuffer = rewardCode.text;
            copyButton.text = "Copied";
        }

        void OnAgain()
        {
            Debug.Log("[PopScanAR] Button: Scan another pack / reset");
            Click();
            copyButton.text = "Copy";
            router?.ClearAll();
            SetState(State.Searching);
        }

        void OnClose()
        {
            Debug.Log("[PopScanAR] Button: Close");
            router?.ClearAll();
            if (CloseRequested != null) CloseRequested.Invoke();
            else OnAgain(); // no app shell in the scene: just reset the scanner
        }

        // ---------- per frame ----------

        void Update()
        {
            ApplySafeArea();

            if (state == State.Searching && spinner != null)
            {
                spinnerAngle = (spinnerAngle + 360f * Time.unscaledDeltaTime) % 360f;
                spinner.style.rotate = new Rotate(spinnerAngle);
            }

            if (state == State.Found && currentExperience == null && router != null)
                SetProgress(router.LoadProgress);

            if ((state == State.Playing || state == State.Paused) && currentExperience != null && currentExperience.Duration > 0f)
            {
                var left = Mathf.Max(0f, currentExperience.TimeRemaining);
                hudTime.text = $"{(int)left / 60}:{(int)left % 60:00}";
                hudScore.text = currentExperience.Score.ToString();
                hudFill.style.width = Length.Percent(100f * left / currentExperience.Duration);
            }

            if (toastHideAt > 0f && Time.unscaledTime >= toastHideAt)
            {
                toastHideAt = 0f;
                Show(toast, false);
            }
        }

        void SetProgress(float t)
        {
            t = Mathf.Clamp01(t);
            foundFill.style.width = Length.Percent(t * 100f);
            if (t < 1f) foundStatus.text = $"Getting it ready · {Mathf.RoundToInt(t * 100f)}%";
        }

        /// <summary>Keeps the top bar and sheets clear of notches and the home indicator.</summary>
        void ApplySafeArea()
        {
            var area = Screen.safeArea;
            if (area == lastSafeArea || safe?.panel == null || Screen.width == 0) return;
            lastSafeArea = area;

            var panelSize = safe.panel.visualTree.layout.size;
            // Layout isn't measured on the first frames (NaN); try again next frame.
            if (float.IsNaN(panelSize.x) || float.IsNaN(panelSize.y) || panelSize.x <= 0f || panelSize.y <= 0f)
            {
                lastSafeArea = default;
                return;
            }
            var sx = panelSize.x / Screen.width;
            var sy = panelSize.y / Screen.height;

            // Clear the status bar / notch at the top; bottom sheets run to the screen edge like the design
            // (their 34 px bottom padding keeps content above the gesture bar).
            foreach (var e in new[] { safe, rewardSafe })
            {
                if (e == null) continue;
                e.style.left = area.xMin * sx;
                e.style.right = (Screen.width - area.xMax) * sx;
                e.style.top = (Screen.height - area.yMax) * sy;
                e.style.bottom = 0f;
            }
        }
    }
}
