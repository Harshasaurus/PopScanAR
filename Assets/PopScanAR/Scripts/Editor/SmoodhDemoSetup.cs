using System.IO;
using PopScanAR.Experiences;
using UnityEditor;
using UnityEditor.XR.ARSubsystems;
using UnityEngine;
using UnityEngine.XR.ARSubsystems;

namespace PopScanAR.EditorTools
{
    /// <summary>Builds the Smoodh "Caramel Swirl" demo: materials, prefab, registry entry and tracking image.</summary>
    public static class SmoodhDemoSetup
    {
        const string Root = "Assets/PopScanAR";
        const string MatDir = Root + "/Experiences/Materials";
        const string PrefabPath = Root + "/Experiences/Prefabs/CaramelSwirl.prefab";
        const string PartsDir = Root + "/Experiences/Prefabs/Parts";
        const string RegistryPath = Root + "/Experiences/ExperienceRegistry.asset";
        const string LibraryPath = Root + "/AR/PackImages.asset";
        const string ImagePath = Root + "/AR/Images/smoodh_toffee_caramel.png";
        const string ImageName = "smoodh_toffee_caramel";
        const string PhotoPath = Root + "/AR/Images/smoodh_toffee_caramel_photo.png";
        const string ExperienceKey = "caramelswirl";

        /// <summary>Printed width of the cropped label area on a real bottle, in metres. Measure yours.</summary>
        const float LabelWidthMetres = 0.05f;

        [MenuItem("PopScanAR/4. Add Smoodh Caramel Swirl demo")]
        public static void Build()
        {
            Directory.CreateDirectory(MatDir);
            Directory.CreateDirectory(PartsDir);
            AssetDatabase.Refresh();

            var caramel = Mat("Caramel", new Color(0.78f, 0.45f, 0.16f), 0.75f);
            var golden = Mat("GoldenToffee", new Color(1f, 0.74f, 0.2f), 0.9f, metallic: 0.35f);
            var milk = Mat("Milk", new Color(0.98f, 0.97f, 0.94f), 0.85f);

            var caramelPart = Part("CaramelCube", PrimitiveType.Cube, caramel);
            var goldenPart = Part("GoldenToffee", PrimitiveType.Cube, golden);
            var milkPart = Part("MilkDrop", PrimitiveType.Sphere, milk);

            var root = new GameObject("CaramelSwirl");
            var exp = root.AddComponent<CaramelSwirlExperience>();
            var so = new SerializedObject(exp);
            so.FindProperty("caramelPrefab").objectReferenceValue = caramelPart;
            so.FindProperty("goldenPrefab").objectReferenceValue = goldenPart;
            so.FindProperty("milkDropPrefab").objectReferenceValue = milkPart;
            so.ApplyModifiedPropertiesWithoutUndo();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);

            RegisterExperience(prefab.GetComponent<CaramelSwirlExperience>());
            AddTrackingImage(ImagePath, ImageName);
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(PhotoPath) != null)
                AddTrackingImage(PhotoPath, ImageName + "@photo"); // photo of the real bottle from the phone camera

            AssetDatabase.SaveAssets();
            Debug.Log("[PopScanAR] Smoodh Caramel Swirl demo ready: prefab, registry entry 'caramelswirl' and tracking image '" + ImageName + "'.");
        }

        static Material Mat(string name, Color color, float smoothness, float metallic = 0f)
        {
            var path = $"{MatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            mat.color = color;
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static GameObject Part(string name, PrimitiveType type, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>()); // taps use a ray-distance test
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PartsDir}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void RegisterExperience(ExperienceBase prefab)
        {
            var registry = AssetDatabase.LoadAssetAtPath<ExperienceRegistry>(RegistryPath);
            if (registry == null)
            {
                Debug.LogError("[PopScanAR] Run 'PopScanAR/2. Create scanner scene' first (no ExperienceRegistry).");
                return;
            }

            var so = new SerializedObject(registry);
            var entries = so.FindProperty("entries");
            int index = -1;
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == ExperienceKey)
                    index = i;
            if (index < 0)
            {
                index = entries.arraySize;
                entries.InsertArrayElementAtIndex(index);
            }
            var e = entries.GetArrayElementAtIndex(index);
            e.FindPropertyRelative("key").stringValue = ExperienceKey;
            e.FindPropertyRelative("prefab").objectReferenceValue = prefab;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(registry);
        }

        static void AddTrackingImage(string imagePath, string imageName)
        {
            // Keep the label at its real proportions and full detail for tracking.
            var importer = AssetImporter.GetAtPath(imagePath) as TextureImporter;
            if (importer != null && (importer.npotScale != TextureImporterNPOTScale.None || importer.mipmapEnabled))
            {
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            var library = AssetDatabase.LoadAssetAtPath<XRReferenceImageLibrary>(LibraryPath);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
            if (library == null || texture == null)
            {
                Debug.LogError("[PopScanAR] Missing " + (library == null ? LibraryPath : imagePath));
                return;
            }

            int index = -1;
            for (int i = 0; i < library.count; i++)
                if (library[i].name == imageName) index = i;
            if (index < 0)
            {
                library.Add();
                index = library.count - 1;
            }

            library.SetName(index, imageName);
            library.SetTexture(index, texture, keepTexture: true);
            library.SetSpecifySize(index, true);
            library.SetSize(index, new Vector2(LabelWidthMetres, LabelWidthMetres * texture.height / texture.width));
            EditorUtility.SetDirty(library);
        }
    }
}
