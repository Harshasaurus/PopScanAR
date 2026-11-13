using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using PopScanAR.Campaigns;
using PopScanAR.Experiences;
using UnityEditor;
using UnityEditor.XR.ARSubsystems;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace PopScanAR.EditorTools
{
    /// <summary>
    /// Builds the shared "Pack Catch" game and syncs product photos into the AR image library.
    ///
    /// Photo naming, in Assets/PopScanAR/AR/Images:
    ///   {imageName}.png|.jpg          the main front-of-pack photo
    ///   {imageName}@{anything}.png    extra photos (other angles, other lighting) for the same campaign
    /// Physical width comes from the campaign's config.printWidthCm.
    /// </summary>
    public static class ProductCatalogSetup
    {
        const string Root = "Assets/PopScanAR";
        const string ImagesDir = Root + "/AR/Images";
        const string LibraryPath = Root + "/AR/PackImages.asset";
        const string RegistryPath = Root + "/Experiences/ExperienceRegistry.asset";
        const string PartsDir = Root + "/Experiences/Prefabs/Parts";
        const string PrefabPath = Root + "/Experiences/Prefabs/PackCatch.prefab";
        const string MaterialPath = Root + "/Experiences/Materials/PackItem.mat";
        const string FeedPath = "Assets/StreamingAssets/campaigns.json";
        static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg" };

        [MenuItem("PopScanAR/5. Set up product games and sync pack photos")]
        public static void Run()
        {
            var parts = BuildParts();
            Register("catch", BuildGamePrefab<PackCatchExperience>("PackCatch", parts));
            Register("whack", BuildGamePrefab<PackWhackExperience>("PackWhack", parts));
            Register("slice", BuildGamePrefab<PackSliceExperience>("PackSlice", parts));
            Register("shake", BuildGamePrefab<PackShakeExperience>("PackShake", parts));
            var report = SyncImages();
            AssetDatabase.SaveAssets();
            Debug.Log("[PopScanAR] Product setup done.\n" + report);
        }

        [MenuItem("PopScanAR/6. Sync pack photos only")]
        public static void SyncOnly()
        {
            var report = SyncImages();
            AssetDatabase.SaveAssets();
            Debug.Log("[PopScanAR] Pack photos synced.\n" + report);
        }

        static T BuildGamePrefab<T>(string name, GameObject[] parts) where T : PackGameBase
        {
            var root = new GameObject(name);
            var exp = root.AddComponent<T>();
            var so = new SerializedObject(exp);
            var arr = so.FindProperty("parts");
            arr.arraySize = parts.Length;
            for (int i = 0; i < parts.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = parts[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{Root}/Experiences/Prefabs/{name}.prefab");
            Object.DestroyImmediate(root);
            return prefab.GetComponent<T>();
        }

        static GameObject[] BuildParts()
        {
            Directory.CreateDirectory(PartsDir);
            Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
            AssetDatabase.Refresh();

            var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.7f);
                AssetDatabase.CreateAsset(mat, MaterialPath);
            }

            var parts = new[]
            {
                Part("ItemCube", PrimitiveType.Cube, mat),
                Part("ItemSphere", PrimitiveType.Sphere, mat),
                Part("ItemCylinder", PrimitiveType.Cylinder, mat),
                Part("ItemCapsule", PrimitiveType.Capsule, mat)
            };
            return parts;
        }

        static GameObject Part(string name, PrimitiveType type, Material mat)
        {
            var path = $"{PartsDir}/{name}.prefab";
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void Register(string key, ExperienceBase prefab)
        {
            var registry = AssetDatabase.LoadAssetAtPath<ExperienceRegistry>(RegistryPath);
            if (registry == null) { Debug.LogError("[PopScanAR] Run menu 2 first (no ExperienceRegistry)."); return; }
            var so = new SerializedObject(registry);
            var entries = so.FindProperty("entries");
            int index = -1;
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key) index = i;
            if (index < 0) { index = entries.arraySize; entries.InsertArrayElementAtIndex(index); }
            var e = entries.GetArrayElementAtIndex(index);
            e.FindPropertyRelative("key").stringValue = key;
            e.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(registry);
        }

        static string SyncImages()
        {
            var feed = JsonConvert.DeserializeObject<CampaignFeed>(File.ReadAllText(FeedPath));
            var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);
            if (library == null) return "No image library — run menu 2 first.";
            Directory.CreateDirectory(ImagesDir);

            var files = Directory.GetFiles(ImagesDir)
                .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(f => f.Replace('\\', '/'))
                .ToList();

            var found = new List<string>();
            var missing = new List<string>();

            foreach (var c in feed.Campaigns)
            {
                var matches = files.Where(f =>
                {
                    var stem = Path.GetFileNameWithoutExtension(f);
                    return stem == c.ImageName || stem.StartsWith(c.ImageName + "@");
                }).ToList();

                if (matches.Count == 0)
                {
                    if (!HasLibraryEntry(library, c.ImageName))
                        missing.Add($"{c.Brand}: add {ImagesDir}/{c.ImageName}.jpg");
                    continue;
                }

                var widthCm = c.Config?.Value<float?>("printWidthCm");
                foreach (var file in matches)
                {
                    var name = Path.GetFileNameWithoutExtension(file);
                    PrepareTexture(file);
                    var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(file);
                    var index = IndexOf(library, name);
                    var isNew = index < 0;
                    if (isNew) { library.Add(); index = library.count - 1; }
                    library.SetName(index, name);
                    library.SetTexture(index, tex, keepTexture: true);
                    if (widthCm.HasValue || isNew)
                    {
                        var w = (widthCm ?? 10f) / 100f;
                        library.SetSpecifySize(index, true);
                        library.SetSize(index, new Vector2(w, w * tex.height / tex.width));
                    }
                    found.Add($"{c.Brand}: {name} ({library[index].size.x * 100f:0.#} cm wide)");
                }
            }

            EditorUtility.SetDirty(library);
            return $"Tracking images ({found.Count}):\n  " + string.Join("\n  ", found) +
                   (missing.Count > 0 ? $"\nStill need a pack photo ({missing.Count}):\n  " + string.Join("\n  ", missing) : "");
        }

        static void PrepareTexture(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer) return;
            if (importer.npotScale == TextureImporterNPOTScale.None && !importer.mipmapEnabled) return;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        static int IndexOf(XRReferenceImageLibrary lib, string name)
        {
            for (int i = 0; i < lib.count; i++) if (lib[i].name == name) return i;
            return -1;
        }

        static bool HasLibraryEntry(XRReferenceImageLibrary lib, string imageName)
        {
            for (int i = 0; i < lib.count; i++)
                if (lib[i].name == imageName || lib[i].name.StartsWith(imageName + "@")) return true;
            return false;
        }
    }
}
