using System.IO;
using PopScanAR.AR;
using PopScanAR.Campaigns;
using PopScanAR.Experiences;
using PopScanAR.UI;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace PopScanAR.EditorTools
{
    /// <summary>One-click project setup: PopScanAR menu in the Unity menu bar.</summary>
    public static class PopScanARSetup
    {
        const string Root = "Assets/PopScanAR";
        const string ScenePath = Root + "/Scenes/Scanner.unity";
        const string LibraryPath = Root + "/AR/PackImages.asset";
        const string RegistryPath = Root + "/Experiences/ExperienceRegistry.asset";
        const string PlaceholderPrefabPath = Root + "/Experiences/Prefabs/Placeholder.prefab";
        const string PanelSettingsPath = Root + "/UI/PopPanelSettings.asset";
        const string ThemePath = Root + "/UI/PopRuntimeTheme.tss";
        const string ScannerUxmlPath = Root + "/UI/ScannerScreen.uxml";

        [MenuItem("PopScanAR/1. Configure player settings")]
        public static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = string.IsNullOrEmpty(PlayerSettings.companyName) ? "PopScanAR" : PlayerSettings.companyName;
            PlayerSettings.productName = "PopScanAR";

            // The scanner UI is designed for portrait phones.
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;

            // Android: ARCore needs 64-bit IL2CPP; Unity 6.3 supports API 25 and up.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)25;

            // iOS: ARKit needs a camera permission string.
            PlayerSettings.iOS.cameraUsageDescription = "PopScanAR uses the camera to recognise product packs.";
            PlayerSettings.iOS.targetOSVersionString = "15.0";

            AssetDatabase.SaveAssets();
            Debug.Log("[PopScanAR] Player settings configured for Android (ARCore) and iOS (ARKit). " +
                      "Now enable ARCore / ARKit in Project Settings > XR Plug-in Management.");
        }

        [MenuItem("PopScanAR/2. Create scanner scene")]
        public static void CreateScannerScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureFolder(Root + "/Scenes");
            EnsureFolder(Root + "/AR");
            EnsureFolder(Root + "/Experiences/Prefabs");

            var library = GetOrCreateImageLibrary();
            var registry = GetOrCreateRegistry();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            if (!EditorApplication.ExecuteMenuItem("GameObject/XR/AR Session"))
                Debug.LogError("[PopScanAR] Couldn't add AR Session. Is AR Foundation installed?");
            if (!EditorApplication.ExecuteMenuItem("GameObject/XR/XR Origin (Mobile AR)"))
                Debug.LogError("[PopScanAR] Couldn't add XR Origin (Mobile AR). Is AR Foundation installed?");

            var origin = Object.FindFirstObjectByType<XROrigin>();
            if (origin == null)
            {
                Debug.LogError("[PopScanAR] No XR Origin in the scene; stopping.");
                return;
            }

            var imageManager = origin.gameObject.AddComponent<ARTrackedImageManager>();
            imageManager.referenceLibrary = library;
            imageManager.requestedMaxNumberOfMovingImages = 1;

            var app = new GameObject("PopScanAR");
            var service = app.AddComponent<CampaignService>();
            var loader = app.AddComponent<ExperienceLoader>();
            SetField(loader, "registry", registry);

            var router = origin.gameObject.AddComponent<TrackedImageRouter>();
            SetField(router, "campaigns", service);
            SetField(router, "loader", loader);

            AddScannerUI(router, service);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            Selection.activeObject = library;

            Debug.Log("[PopScanAR] Scanner scene created at " + ScenePath +
                      ". Add your pack images to " + LibraryPath + " (names must match imageName in campaigns.json).");
        }

        [MenuItem("PopScanAR/3. Add scanner UI to open scene")]
        public static void AddScannerUIToOpenScene()
        {
            var router = Object.FindFirstObjectByType<TrackedImageRouter>();
            var service = Object.FindFirstObjectByType<CampaignService>();
            if (router == null || service == null)
            {
                Debug.LogError("[PopScanAR] Open the scanner scene first (it needs a TrackedImageRouter and CampaignService).");
                return;
            }

            var existing = Object.FindFirstObjectByType<ScannerScreenController>();
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            AddScannerUI(router, service);
            EditorSceneManager.MarkSceneDirty(router.gameObject.scene);
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[PopScanAR] Scanner UI added.");
        }

        static void AddScannerUI(TrackedImageRouter router, CampaignService service)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ScannerUxmlPath);
            if (uxml == null)
            {
                Debug.LogError("[PopScanAR] Missing " + ScannerUxmlPath);
                return;
            }

            var go = new GameObject("Scanner UI");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = GetOrCreatePanelSettings();
            doc.visualTreeAsset = uxml;

            var controller = go.AddComponent<ScannerScreenController>();
            SetField(controller, "router", router);
            SetField(controller, "campaigns", service);

            EnsureEventSystem();
        }

        /// <summary>
        /// UI Toolkit gets touch input through an EventSystem when the project uses the Input System package.
        /// </summary>
        static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<UnityEngine.EventSystems.EventSystem>();
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }

        [MenuItem("PopScanAR/9. Apply app icon")]
        public static void ApplyAppIcon()
        {
            const string dir = Root + "/UI/Brand/";
            var full = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "popscan_icon_1024.png");
            var bg = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "popscan_icon_bg.png");
            var fg = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "popscan_icon_fg.png");
            if (full == null || bg == null || fg == null) { Debug.LogError("[PopScanAR] Icon images missing in " + dir); return; }

            // Default icon for every platform.
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { full }, IconKind.Any);

            // Android: adaptive (background + foreground layers), round and legacy.
            var android = NamedBuildTarget.Android;
            var adaptive = PlayerSettings.GetPlatformIcons(android, UnityEditor.Android.AndroidPlatformIconKind.Adaptive);
            foreach (var icon in adaptive) icon.SetTextures(bg, fg);
            PlayerSettings.SetPlatformIcons(android, UnityEditor.Android.AndroidPlatformIconKind.Adaptive, adaptive);

            foreach (var kind in new[] { UnityEditor.Android.AndroidPlatformIconKind.Round, UnityEditor.Android.AndroidPlatformIconKind.Legacy })
            {
                var icons = PlayerSettings.GetPlatformIcons(android, kind);
                foreach (var icon in icons) icon.SetTexture(full);
                PlayerSettings.SetPlatformIcons(android, kind, icons);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[PopScanAR] App icon applied (default, Android adaptive, round, legacy).");
        }

        [MenuItem("PopScanAR/7. Add app shell (Home + Rewards) to open scene")]
        public static void AddAppShellToOpenScene()
        {
            var scanner = Object.FindFirstObjectByType<ScannerScreenController>();
            var router = Object.FindFirstObjectByType<TrackedImageRouter>();
            var service = Object.FindFirstObjectByType<CampaignService>();
            var session = Object.FindFirstObjectByType<ARSession>();
            if (scanner == null || router == null || service == null)
            {
                Debug.LogError("[PopScanAR] Open the scanner scene with the scanner UI first (menu 2 or 3).");
                return;
            }

            var existing = Object.FindFirstObjectByType<AppNavigator>();
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Root + "/UI/AppShell.uxml");
            var go = new GameObject("App UI");
            var doc = go.AddComponent<UIDocument>();
            doc.panelSettings = GetOrCreatePanelSettings();
            doc.visualTreeAsset = uxml;
            doc.sortingOrder = 10; // above the scanner overlay

            var nav = go.AddComponent<AppNavigator>();
            SetField(nav, "scanner", scanner);
            SetField(nav, "router", router);
            SetField(nav, "campaigns", service);
            SetField(nav, "session", session);

            EditorSceneManager.MarkSceneDirty(scanner.gameObject.scene);
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[PopScanAR] App shell added: the app now opens on Home.");
        }

        static PanelSettings GetOrCreatePanelSettings()
        {
            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings != null) return settings;

            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(390, 844); // matches the design frames
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0f; // scale by width
            AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            AssetDatabase.SaveAssets();
            return settings;
        }

        static XRReferenceImageLibrary GetOrCreateImageLibrary()
        {
            var lib = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);
            if (lib != null) return lib;
            lib = ScriptableObject.CreateInstance<XRReferenceImageLibrary>();
            AssetDatabase.CreateAsset(lib, LibraryPath);
            AssetDatabase.SaveAssets();
            return lib;
        }

        static ExperienceRegistry GetOrCreateRegistry()
        {
            var registry = AssetDatabase.LoadAssetAtPath<ExperienceRegistry>(RegistryPath);
            if (registry != null) return registry;

            var placeholder = AssetDatabase.LoadAssetAtPath<GameObject>(PlaceholderPrefabPath);
            if (placeholder == null)
            {
                var go = new GameObject("Placeholder");
                go.AddComponent<PlaceholderExperience>();
                placeholder = PrefabUtility.SaveAsPrefabAsset(go, PlaceholderPrefabPath);
                Object.DestroyImmediate(go);
            }

            registry = ScriptableObject.CreateInstance<ExperienceRegistry>();
            AssetDatabase.CreateAsset(registry, RegistryPath);
            SetField(registry, "fallback", placeholder.GetComponent<PlaceholderExperience>());
            AssetDatabase.SaveAssets();
            return registry;
        }

        static void SetField(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogWarning($"[PopScanAR] {target.GetType().Name} has no field '{field}'.");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        static void AddSceneToBuild(string path)
        {
            var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
