using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using NUnit.Framework;
using PopScanAR.Campaigns;
using PopScanAR.Experiences;
using UnityEditor;
using UnityEngine;

namespace PopScanAR.Tests
{
    /// <summary>EditMode tests for PopScanAR's logic. Run from Window › General › Test Runner › EditMode.</summary>
    public class PopScanARTests
    {
        const string FeedPath = "Assets/StreamingAssets/campaigns.json";

        static CampaignFeed LoadBundledFeed() =>
            JsonConvert.DeserializeObject<CampaignFeed>(File.ReadAllText(FeedPath));

        // ---------- campaign feed ----------

        [Test]
        public void BundledFeed_Parses_WithUniqueIdsAndImages()
        {
            var feed = LoadBundledFeed();
            Assert.That(feed.Campaigns, Is.Not.Empty);
            Assert.That(feed.Campaigns.Select(c => c.Id), Is.Unique);
            Assert.That(feed.Campaigns.Select(c => c.ImageName.ToLowerInvariant()), Is.Unique);
            foreach (var c in feed.Campaigns)
            {
                Assert.That(c.Id, Is.Not.Empty, "campaign without id");
                Assert.That(c.ImageName, Is.Not.Empty, $"{c.Id} has no imageName");
                Assert.That(c.Experience, Is.Not.Empty, $"{c.Id} has no experience");
                Assert.That(c.Title, Is.Not.Empty, $"{c.Id} has no title");
                Assert.That(c.Config, Is.Not.Null, $"{c.Id} config missing");
            }
        }

        [Test]
        public void BundledFeed_SmoodhCampaign_IsWiredUp()
        {
            var smoodh = LoadBundledFeed().Campaigns.Single(c => c.Id == "smoodh-caramel-swirl");
            Assert.AreEqual("smoodh_toffee_caramel", smoodh.ImageName);
            Assert.AreEqual("catch", smoodh.Experience);
            Assert.AreEqual("caramel", smoodh.Config.Value<string>("itemShape"));
            Assert.IsTrue(smoodh.Config.Value<bool>("milkStream"), "Smoodh uses the flowing milk streams");
            Assert.AreEqual(20f, smoodh.Config.Value<float>("duration"));
        }

        [Test]
        public void Campaign_IsLive_RespectsStartAndEnd()
        {
            var c = new Campaign
            {
                StartsAt = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                EndsAt = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc)
            };
            Assert.IsFalse(c.IsLive(new DateTime(2026, 10, 31, 12, 0, 0, DateTimeKind.Utc)), "before start");
            Assert.IsTrue(c.IsLive(new DateTime(2026, 11, 15, 0, 0, 0, DateTimeKind.Utc)), "during");
            Assert.IsFalse(c.IsLive(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)), "after end");
            Assert.IsTrue(new Campaign().IsLive(DateTime.UtcNow), "no dates = always live");
        }

        [Test]
        public void CampaignService_FindByImage_MatchesAliasesAndIgnoresCase()
        {
            var go = new GameObject("svc");
            try
            {
                var svc = go.AddComponent<CampaignService>();
                var feed = new CampaignFeed();
                feed.Campaigns.Add(new Campaign { Id = "a", ImageName = "pack_a" });
                feed.Campaigns.Add(new Campaign { Id = "old", ImageName = "pack_old", EndsAt = DateTime.UtcNow.AddDays(-1) });
                typeof(CampaignService).GetMethod("Apply", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(svc, new object[] { feed, FeedSource.Bundled });

                Assert.AreEqual("a", svc.FindByImage("pack_a")?.Id);
                Assert.AreEqual("a", svc.FindByImage("PACK_A")?.Id, "case-insensitive");
                Assert.AreEqual("a", svc.FindByImage("pack_a@photo")?.Id, "@alias maps to the same campaign");
                Assert.IsNull(svc.FindByImage("pack_old"), "expired campaigns are not returned");
                Assert.IsNull(svc.FindByImage("unknown"));
                Assert.IsNull(svc.FindByImage(""));
                Assert.AreEqual(FeedSource.Bundled, svc.Source);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        // ---------- rewards ----------

        [Test]
        public void RewardStore_KeepsBestScore_AndPersists()
        {
            var path = Path.Combine(Path.GetTempPath(), $"popscanar-rewards-{Guid.NewGuid():N}.json");
            RewardStore.UseFileForTests(path);
            try
            {
                var c = new Campaign { Id = "c1", Brand = "B", Reward = new CampaignReward { Label = "L", Code = "CODE" } };
                Assert.IsTrue(RewardStore.Record(c, 10), "first play is a best");
                Assert.IsFalse(RewardStore.Record(c, 5), "lower score is not a best");
                Assert.IsTrue(RewardStore.Record(c, 12), "higher score is a best");

                RewardStore.UseFileForTests(path); // drop cache, reload from disk
                var saved = RewardStore.All.Single();
                Assert.AreEqual("c1", saved.CampaignId);
                Assert.AreEqual(12, saved.BestScore);
                Assert.AreEqual("CODE", saved.Code);
            }
            finally
            {
                RewardStore.UseFileForTests(null);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        // ---------- experience lifecycle ----------

        class TestExperience : ExperienceBase
        {
            public int Begins, Pauses, Resumes;
            protected override void OnInitialise() { }
            protected override void OnBegin() => Begins++;
            protected override void OnPause() => Pauses++;
            protected override void OnResume() => Resumes++;
            public void End(int score, bool reward) => Finish(score, reward);
            public float ReadDuration() => GetConfig("duration", -1f);
        }

        [Test]
        public void Experience_Lifecycle_BeginPauseResumeFinish()
        {
            var go = new GameObject("exp");
            try
            {
                var exp = go.AddComponent<TestExperience>();
                var campaign = new Campaign { Id = "x", Reward = new CampaignReward { Label = "R" } };
                campaign.Config["duration"] = 7;
                exp.Initialise(campaign, new Vector2(0.05f, 0.07f));

                Assert.AreEqual(7f, exp.ReadDuration());
                Assert.IsFalse(exp.IsRunning, "idle until Begin");

                exp.Begin();
                exp.Begin();
                Assert.AreEqual(1, exp.Begins, "Begin is idempotent");
                Assert.IsTrue(exp.IsRunning);

                exp.NotifyTrackingLost();
                exp.NotifyTrackingLost();
                Assert.AreEqual(1, exp.Pauses);
                Assert.IsFalse(exp.IsRunning);

                exp.NotifyTrackingFound();
                Assert.AreEqual(1, exp.Resumes);
                Assert.IsTrue(exp.IsRunning);

                ExperienceResult? result = null;
                exp.Finished += (_, r) => result = r;
                exp.End(9, true);
                exp.End(1, false);
                Assert.IsTrue(result.HasValue);
                Assert.AreEqual(9, result.Value.Score, "only the first Finish counts");
                Assert.AreEqual("x", result.Value.CampaignId);
                Assert.AreEqual("R", result.Value.Reward.Label);
                Assert.IsFalse(exp.IsRunning);
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        [Test]
        public void Experience_LostBeforePlay_StartsPaused_ThenResumes()
        {
            var go = new GameObject("exp");
            try
            {
                var exp = go.AddComponent<TestExperience>();
                exp.Initialise(new Campaign { Id = "y" }, Vector2.one * 0.05f);
                exp.NotifyTrackingLost();   // pack leaves the view while the card is showing
                exp.Begin();                // player taps Let's play
                Assert.IsTrue(exp.HasBegun);
                Assert.IsTrue(exp.IsPaused, "UI must show the paused card, not a frozen timer");
                Assert.IsFalse(exp.IsRunning);

                exp.NotifyTrackingFound();
                Assert.IsTrue(exp.IsRunning, "resumes once the pack is back");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }

        static readonly string[] Patterns = { "swirl", "fountain", "rain", "bubbles", "orbit" };
        static readonly string[] Shapes = { "cube", "chunk", "bar", "biscuit", "chip", "burntchip", "sphere", "drop", "capsule", "disc", "noodle", "fizz", "soapbubble", "germ", "kitkat2", "kitkatfinger", "kitkatwrapped", "cap", "caramel" };

        [Test]
        public void ProductCatalog_HasAtLeastTenPackCatchProducts_WithValidConfig()
        {
            var mechanics = new[] { "catch", "whack", "slice", "shake" };
            var products = LoadBundledFeed().Campaigns.Where(c => mechanics.Contains(c.Experience)).ToList();
            Assert.GreaterOrEqual(products.Count, 10, "expected 10+ product campaigns");
            Assert.That(products.Select(c => c.Experience).Distinct().Count(), Is.GreaterThanOrEqualTo(4),
                "products should use all four mechanics so the games don't feel the same");

            foreach (var c in products)
            {
                var cfg = c.Config;
                if (c.Experience == "catch")
                    Assert.That(Patterns, Does.Contain(cfg.Value<string>("pattern")), $"{c.Id}: unknown pattern");
                if (cfg["itemShape"] != null)
                    Assert.That(Shapes, Does.Contain(cfg.Value<string>("itemShape")), $"{c.Id}: unknown itemShape");
                Assert.That(new[] { "pop", "crunch", "fizz", "splash", "snap" }, Does.Contain(cfg.Value<string>("sfxHit")), $"{c.Id}: sfxHit");
                Assert.IsTrue(ColorUtility.TryParseHtmlString(cfg.Value<string>("cardColor"), out _), $"{c.Id}: cardColor");
                if (cfg["avoidShape"] != null)
                    Assert.That(Shapes, Does.Contain(cfg.Value<string>("avoidShape")), $"{c.Id}: unknown avoidShape");

                foreach (var key in new[] { "itemColor", "itemColor2", "bonusColor", "avoidColor", "splashColor", "ribbonColor" })
                    if (cfg[key] != null)
                        Assert.IsTrue(ColorUtility.TryParseHtmlString(cfg.Value<string>(key), out _), $"{c.Id}: bad colour {key}");

                var width = cfg.Value<float?>("printWidthCm");
                Assert.That(width, Is.InRange(3f, 60f), $"{c.Id}: printWidthCm needed for tracking size");

                if (cfg["spawnInterval"] != null)
                {
                    var duration = cfg.Value<float>("duration");
                    var interval = cfg.Value<float>("spawnInterval");
                    Assert.Greater(duration / interval, cfg.Value<int>("targetScore"), $"{c.Id}: target is unreachable");
                }
                Assert.That(c.Reward?.Label, Does.Contain("(demo)"), $"{c.Id}: demo rewards must be labelled as demo");
            }
        }

        // ---------- project wiring ----------

        [Test]
        public void Registry_HasPrefabForEveryBundledExperience_OrAFallback()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ExperienceRegistry>("Assets/PopScanAR/Experiences/ExperienceRegistry.asset");
            Assert.IsNotNull(registry, "run PopScanAR/2. Create scanner scene");
            foreach (var c in LoadBundledFeed().Campaigns)
                Assert.IsNotNull(registry.Get(c.Experience), $"no prefab (or fallback) for '{c.Experience}'");
            Assert.IsInstanceOf<CaramelSwirlExperience>(registry.Get("caramelswirl"));
            Assert.IsInstanceOf<PackCatchExperience>(registry.Get("catch"));
            Assert.IsInstanceOf<PackWhackExperience>(registry.Get("whack"));
            Assert.IsInstanceOf<PackSliceExperience>(registry.Get("slice"));
            Assert.IsInstanceOf<PackShakeExperience>(registry.Get("shake"));
        }

        [Test]
        public void Sfx_EverySoundSynthesises()
        {
            foreach (var n in new[] { "tap", "pop", "crunch", "fizz", "splash", "snap", "bonus", "bad", "found", "lost",
                         "count", "go", "tick", "win", "lose", "whoosh", "rattle" })
            {
                var clip = PopScanAR.Audio.Sfx.Get(n);
                Assert.IsNotNull(clip, n);
                Assert.That(clip.length, Is.InRange(0.02f, 2f), $"{n} length");
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                Assert.That(data.Max(Mathf.Abs), Is.InRange(0.05f, 1.0f), $"{n} is silent or clipping");
            }
            Assert.IsNull(PopScanAR.Audio.Sfx.Get("does-not-exist"));
        }

        [Test]
        public void EveryCampaign_HasIllustratedBanner_SeparateFromScanImage()
        {
            foreach (var c in LoadBundledFeed().Campaigns)
            {
                var key = c.Config?.Value<string>("bannerImage") ?? c.ImageName;
                var banner = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/PopScanAR/Resources/Banners/{key}.png");
                Assert.IsNotNull(banner, $"{c.Id}: add Resources/Banners/{key}.png (display art, not the scan crop)");
            }
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/PopScanAR/UI/Brand/popscan_logo.png"), "in-game logo");
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/PopScanAR/UI/Brand/popscan_icon_1024.png"), "app icon");
        }

        [Test]
        public void ScannerScene_HasAppShell()
        {
            var text = File.ReadAllText("Assets/PopScanAR/Scenes/Scanner.unity");
            Assert.That(text, Does.Contain("AppNavigator"), "run PopScanAR/7 to add Home + Rewards");
            Assert.That(text, Does.Not.Contain("session: {fileID: 0}"), "AppNavigator needs the ARSession");
            Assert.That(text, Does.Not.Contain("scanner: {fileID: 0}"), "AppNavigator needs the scanner");
        }

        [Test]
        public void ImageLibrary_HasSmoodhImages_WithSizes()
        {
            var lib = AssetDatabase.LoadAssetAtPath<UnityEngine.XR.ARSubsystems.XRReferenceImageLibrary>("Assets/PopScanAR/AR/PackImages.asset");
            Assert.IsNotNull(lib);
            var names = Enumerable.Range(0, lib.count).Select(i => lib[i]).ToList();
            foreach (var n in new[] { "smoodh_toffee_caramel", "smoodh_toffee_caramel@photo" })
            {
                var img = names.FirstOrDefault(i => i.name == n);
                Assert.IsNotNull(img.texture, $"{n} missing or has no texture");
                Assert.IsTrue(img.specifySize && img.size.x > 0.01f, $"{n} needs a physical size");
            }
        }

        [Test]
        public void ScannerScene_IsFirstInBuild_AndHasEventSystem()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).ToArray();
            Assert.That(scenes, Is.Not.Empty);
            Assert.AreEqual("Assets/PopScanAR/Scenes/Scanner.unity", scenes[0].path);

            var text = File.ReadAllText("Assets/PopScanAR/Scenes/Scanner.unity");
            Assert.That(text, Does.Not.Contain("registry: {fileID: 0}"),
                "ExperienceLoader in the scanner scene has no ExperienceRegistry (no game would ever load)");
            Assert.That(text, Does.Not.Contain("campaigns: {fileID: 0}"), "a component is missing its CampaignService");
            Assert.That(text, Does.Not.Contain("router: {fileID: 0}"), "Scanner UI is missing its TrackedImageRouter");
            Assert.That(text, Does.Not.Contain("loader: {fileID: 0}"), "TrackedImageRouter is missing its ExperienceLoader");
            Assert.That(text, Does.Contain("InputSystemUIInputModule").Or.Contain("m_EditorClassIdentifier: Unity.InputSystem::UnityEngine.InputSystem.UI.InputSystemUIInputModule"),
                "UI Toolkit needs an EventSystem with InputSystemUIInputModule for touch input");
        }

        [Test]
        public void UrpRenderers_DrawTheCameraFeed()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets/Settings" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var data = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.ScriptableRendererData>(path);
                Assert.IsTrue(data.rendererFeatures.Any(f => f is UnityEngine.XR.ARFoundation.ARBackgroundRendererFeature),
                    $"{path} is missing ARBackgroundRendererFeature (camera feed would be blank)");
            }
        }

        [Test]
        public void AndroidPlayerSettings_AreArReady()
        {
            Assert.AreEqual(UIOrientation.Portrait, PlayerSettings.defaultInterfaceOrientation);
            Assert.AreEqual(ScriptingImplementation.IL2CPP,
                PlayerSettings.GetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android));
            Assert.IsTrue((PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) != 0);
            Assert.GreaterOrEqual((int)PlayerSettings.Android.minSdkVersion, 25);
        }
    }
}
