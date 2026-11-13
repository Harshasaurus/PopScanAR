using System;
using System.Collections.Generic;
using System.Linq;
using PopScanAR.AR;
using PopScanAR.Audio;
using PopScanAR.Campaigns;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UnityEngine.XR.ARFoundation;

namespace PopScanAR.UI
{
    /// <summary>
    /// App shell matching the Soft pop mockups: Home (quest grid with pack art), Rewards (badges / codes,
    /// still to find) and the AR Scanner. The AR session only runs while the scanner is showing.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public class AppNavigator : MonoBehaviour
    {
        public enum Screen { Home, Rewards, Scanner }

        [SerializeField] ScannerScreenController scanner;
        [SerializeField] TrackedImageRouter router;
        [SerializeField] CampaignService campaigns;
        [SerializeField] ARSession session;

        VisualElement app, safe, home, wallet, questGrid, walletList, toFindList;
        Label homeBadges, walletSub, toFindTitle;
        Button rewardsChip, scanCta, navHome, navScan, navRewards, tabBadges, tabCodes;
        bool showCodes;
        Rect lastSafeArea;
        readonly Dictionary<string, Texture2D> packArt = new(StringComparer.OrdinalIgnoreCase);

        public Screen Current { get; private set; } = Screen.Home;

        void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            app = root.Q("app");
            safe = root.Q("app-safe");
            home = root.Q("home");
            wallet = root.Q("wallet");
            questGrid = root.Q("quest-grid");
            walletList = root.Q("wallet-list");
            toFindList = root.Q("tofind-list");
            homeBadges = root.Q<Label>("home-badges");
            walletSub = root.Q<Label>("wallet-sub");
            toFindTitle = root.Q<Label>("tofind-title");
            rewardsChip = root.Q<Button>("home-rewards");
            scanCta = root.Q<Button>("scan-cta");
            navHome = root.Q<Button>("nav-home");
            navScan = root.Q<Button>("nav-scan");
            navRewards = root.Q<Button>("nav-rewards");
            tabBadges = root.Q<Button>("tab-badges");
            tabCodes = root.Q<Button>("tab-codes");

            foreach (var b in root.Query<Button>().ToList()) b.RemoveFromClassList(Button.ussClassName);

            scanCta.clicked += () => Go(Screen.Scanner);
            navScan.clicked += () => Go(Screen.Scanner);
            navHome.clicked += () => Go(Screen.Home);
            navRewards.clicked += () => Go(Screen.Rewards);
            rewardsChip.clicked += () => Go(Screen.Rewards);
            tabBadges.clicked += () => { showCodes = false; Click(); RebuildWallet(); };
            tabCodes.clicked += () => { showCodes = true; Click(); RebuildWallet(); };

            if (scanner != null) scanner.CloseRequested += OnScannerClosed;
            if (scanner != null) scanner.HomeRequested += OnScannerClosed;
            if (campaigns != null) campaigns.FeedLoaded += OnFeedLoaded;
            RewardStore.Changed += Rebuild;
        }

        void OnDisable()
        {
            if (scanner != null) scanner.CloseRequested -= OnScannerClosed;
            if (scanner != null) scanner.HomeRequested -= OnScannerClosed;
            if (campaigns != null) campaigns.FeedLoaded -= OnFeedLoaded;
            RewardStore.Changed -= Rebuild;
        }

        void Start()
        {
            LoadPackArt();
            if (scanner != null) scanner.PackArtProvider = ArtFor;
            Rebuild();
            Show(Screen.Home);
        }

        void OnFeedLoaded(CampaignFeed feed, FeedSource source) => Rebuild();
        void OnScannerClosed() => Go(Screen.Home);

        static void Click()
        {
            Sfx.Play("tap", 0.6f);
            Haptics.Light();
        }

        public void Go(Screen screen, Campaign focus = null)
        {
            Click();
            Show(screen, focus);
        }

        void Show(Screen screen, Campaign focus = null)
        {
            Current = screen;
            var scanning = screen == Screen.Scanner;
            app.EnableInClassList("hidden", scanning);
            home.EnableInClassList("hidden", screen != Screen.Home);
            wallet.EnableInClassList("hidden", screen != Screen.Rewards);
            SetNav(navHome, screen == Screen.Home);
            SetNav(navRewards, screen == Screen.Rewards);
            SetNav(navScan, false);

            if (session != null) session.enabled = scanning;
            if (scanning)
            {
                scanner?.ResetToSearching();
                scanner?.SetHint(focus != null ? $"Point at your {focus.Brand} pack" : "Fit the pack inside the frame");
                scanner?.SetPackArt(focus != null ? ArtFor(focus) : null);
            }
            else
            {
                router?.ClearAll();
                scanner?.ResetToSearching();
                Rebuild();
            }
            Debug.Log($"[PopScanAR] Screen → {screen}");
        }

        static void SetNav(Button b, bool active)
        {
            b.EnableInClassList("nav-item--active", active);
            b.Query<PopIcon>().ForEach(i => i.MarkDirtyRepaint());
        }

        void Update()
        {
            ApplySafeArea();
            // Android back button arrives as Escape.
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (Current != Screen.Home) Go(Screen.Home);
                else Application.Quit();
            }
        }

        // ---------- pack artwork from the AR image library ----------

        void LoadPackArt()
        {
            var manager = FindFirstObjectByType<ARTrackedImageManager>();
            var lib = manager != null ? manager.referenceLibrary : null;
            if (lib == null) return;
            for (int i = 0; i < lib.count; i++)
            {
                var img = lib[i];
                if (img.texture == null) continue;
                var name = img.name;
                var at = name.IndexOf('@');
                var key = at > 0 ? name.Substring(0, at) : name;
                if (at < 0 || !packArt.ContainsKey(key)) packArt[key] = img.texture as Texture2D;
            }
        }

        readonly Dictionary<string, Texture2D> bannerArt = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Display art for a campaign: the illustrated banner in Resources/Banners/{imageName}
        /// (or a "bannerImage" name from the campaign config). Scan images are only a fallback,
        /// because they're cropped for tracking and look odd as artwork.
        /// </summary>
        public Texture2D ArtFor(Campaign c)
        {
            if (c == null) return null;
            var key = c.Config?.Value<string>("bannerImage") ?? c.ImageName ?? "";
            if (!bannerArt.TryGetValue(key, out var banner))
            {
                banner = Resources.Load<Texture2D>("Banners/" + key);
                bannerArt[key] = banner;
            }
            if (banner != null) return banner;
            return packArt.TryGetValue(c.ImageName ?? "", out var t) ? t : null;
        }

        // ---------- content ----------

        void Rebuild()
        {
            if (questGrid == null) return;
            var live = Live();
            var rewards = RewardStore.All;
            homeBadges.text = rewards.Count.ToString();

            questGrid.Clear();
            foreach (var c in live)
            {
                var earned = rewards.FirstOrDefault(r => r.CampaignId == c.Id);
                var tile = new VisualElement();
                tile.AddToClassList("quest-tile");

                var art = new VisualElement();
                art.AddToClassList("quest-art");
                art.style.backgroundColor = Tint(CardColor(c), 0.82f);
                art.Add(PackImage(c));
                tile.Add(art);

                var name = new Label(c.Brand); name.AddToClassList("t-h6"); name.AddToClassList("quest-name");
                var sub = new Label($"{c.Title} · {MechanicName(c.Experience)}"); sub.AddToClassList("t-caption");
                tile.Add(name); tile.Add(sub);

                if (earned != null)
                {
                    var done = new VisualElement();
                    done.AddToClassList("quest-done");
                    done.Add(new PopIcon("check"));
                    tile.Add(done);
                }

                var captured = c;
                tile.RegisterCallback<ClickEvent>(_ => Go(Screen.Scanner, captured));
                questGrid.Add(tile);
            }

            RebuildWallet();
        }

        void RebuildWallet()
        {
            if (walletList == null) return;
            var live = Live();
            var rewards = RewardStore.All;
            var codes = rewards.Where(r => !string.IsNullOrEmpty(r.Code)).ToList();
            var badges = rewards.Where(r => string.IsNullOrEmpty(r.Code)).ToList();
            tabBadges.text = $"Badges · {badges.Count}";
            tabCodes.text = $"Codes · {codes.Count}";
            tabBadges.EnableInClassList("tab--active", !showCodes);
            tabCodes.EnableInClassList("tab--active", showCodes);
            walletSub.text = rewards.Count == 0 ? "Win a round to earn your first badge"
                : $"{rewards.Count} reward{(rewards.Count == 1 ? "" : "s")} collected";

            walletList.Clear();
            var shown = showCodes ? codes : badges;
            if (shown.Count == 0)
            {
                var empty = new Label(showCodes ? "No codes yet. Some quests give discount codes." : "No badges yet. Scan a pack and win a round.");
                empty.AddToClassList("t-small"); empty.AddToClassList("empty");
                walletList.Add(empty);
            }
            foreach (var r in shown.OrderByDescending(r => r.EarnedAt))
            {
                var c = live.FirstOrDefault(x => x.Id == r.CampaignId);
                var item = new VisualElement();
                item.AddToClassList("reward-item");
                var thumb = new VisualElement();
                thumb.AddToClassList("reward-thumb");
                thumb.style.backgroundColor = Tint(c != null ? CardColor(c) : new Color(1f, 0.69f, 0.6f), 0.82f);
                if (c != null) thumb.Add(PackImage(c));
                item.Add(thumb);

                var text = new VisualElement(); text.AddToClassList("grow");
                var t1 = new Label(r.Brand); t1.AddToClassList("t-h6");
                var t2 = new Label(StripDemo(r.Label)); t2.AddToClassList("t-small"); t2.style.color = new Color(0.165f, 0.247f, 0.769f);
                var t3 = new Label($"Best score {r.BestScore} · {r.EarnedAt.ToLocalTime():d MMM}"); t3.AddToClassList("t-caption");
                text.Add(t1); text.Add(t2); text.Add(t3);
                if (!string.IsNullOrEmpty(r.Code)) { var code = new Label(r.Code); code.AddToClassList("reward-code"); text.Add(code); }
                item.Add(text);
                walletList.Add(item);
            }

            toFindList.Clear();
            var todo = live.Where(c => rewards.All(r => r.CampaignId != c.Id)).ToList();
            toFindTitle.EnableInClassList("hidden", todo.Count == 0);
            foreach (var c in todo)
            {
                var item = new VisualElement();
                item.AddToClassList("locked-item");
                var thumb = new VisualElement();
                thumb.AddToClassList("locked-thumb");
                thumb.Add(new PopIcon("lock"));
                item.Add(thumb);
                var text = new VisualElement(); text.AddToClassList("grow");
                var t1 = new Label(StripDemo(c.Reward?.Label) ?? c.Title); t1.AddToClassList("t-h6");
                var t2 = new Label($"Scan {c.Brand} and play {c.Title}"); t2.AddToClassList("t-caption");
                text.Add(t1); text.Add(t2);
                item.Add(text);
                var captured = c;
                item.RegisterCallback<ClickEvent>(_ => Go(Screen.Scanner, captured));
                toFindList.Add(item);
            }
        }

        List<Campaign> Live() => campaigns != null ? campaigns.LiveCampaigns.ToList() : new List<Campaign>();

        VisualElement PackImage(Campaign c)
        {
            var img = new VisualElement();
            img.AddToClassList("quest-pack");
            img.pickingMode = PickingMode.Ignore;
            var tex = ArtFor(c);
            if (tex != null) img.style.backgroundImage = new StyleBackground(tex);
            else
            {
                var initials = new Label(Initials(c.Brand));
                initials.AddToClassList("t-h4");
                initials.style.color = CardColor(c);
                initials.style.unityTextAlign = TextAnchor.MiddleCenter;
                initials.style.flexGrow = 1;
                img.Add(initials);
            }
            return img;
        }

        static string StripDemo(string s) => s?.Replace(" (demo)", "");

        static Color Tint(Color c, float towardsWhite) => Color.Lerp(c, Color.white, towardsWhite);

        static Color CardColor(Campaign c)
        {
            var hex = c.Config?.Value<string>("cardColor") ?? c.Config?.Value<string>("itemColor");
            return ColorUtility.TryParseHtmlString(hex, out var col) ? col : new Color(0.24f, 0.35f, 1f);
        }

        static string Initials(string brand)
        {
            if (string.IsNullOrEmpty(brand)) return "?";
            var words = brand.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
            return words.Length >= 2 ? $"{char.ToUpper(words[0][0])}{char.ToUpper(words[1][0])}" : brand.Substring(0, Math.Min(2, brand.Length));
        }

        static string MechanicName(string experience) => experience switch
        {
            "catch" => "Catch",
            "whack" => "Whack",
            "slice" => "Swipe",
            "shake" => "Shake",
            "caramelswirl" => "Catch",
            _ => "Play"
        };

        void ApplySafeArea()
        {
            var area = UnityEngine.Screen.safeArea;
            if (area == lastSafeArea || safe?.panel == null || UnityEngine.Screen.width == 0) return;
            var size = safe.panel.visualTree.layout.size;
            if (float.IsNaN(size.x) || size.x <= 0f) return;
            lastSafeArea = area;
            var sx = size.x / UnityEngine.Screen.width;
            var sy = size.y / UnityEngine.Screen.height;
            safe.style.left = area.xMin * sx;
            safe.style.right = (UnityEngine.Screen.width - area.xMax) * sx;
            safe.style.top = (UnityEngine.Screen.height - area.yMax) * sy;
            safe.style.bottom = Mathf.Max(0f, area.yMin * sy - 8f);
        }
    }
}
