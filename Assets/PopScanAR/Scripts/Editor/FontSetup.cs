using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;

namespace PopScanAR.EditorTools
{
    /// <summary>Creates UI Toolkit font assets for the Soft pop typefaces (Fredoka headings, Nunito body).</summary>
    public static class FontSetup
    {
        const string Dir = "Assets/PopScanAR/UI/Fonts";

        [MenuItem("PopScanAR/8. Create UI font assets (Fredoka + Nunito)")]
        public static void Create()
        {
            Make("Fredoka");
            Make("Nunito");
            Make("Fredoka-SemiBold");
            Make("Nunito-Bold");
            Make("Nunito-ExtraBold");

            // Real bold faces: "-unity-font-style: bold" now picks these instead of faking bold.
            // Fredoka headings use SemiBold (600) like the mockups; Nunito bold labels use Bold (700).
            // Nunito-ExtraBold is kept for future heavier labels.
            SetBold("Fredoka", "Fredoka-SemiBold");
            SetBold("Nunito", "Nunito-Bold");
            AssetDatabase.SaveAssets();
            Debug.Log("[PopScanAR] Font assets ready in " + Dir);
        }

        /// <summary>Bold (style) uses the 700 slot of the weight table.</summary>
        static void SetBold(string family, string boldFamily) => SetWeight(family, 7, boldFamily);

        static void SetWeight(string family, int slot, string weightFamily)
        {
            var fa = AssetDatabase.LoadAssetAtPath<FontAsset>($"{Dir}/{family} SDF.asset");
            var weight = AssetDatabase.LoadAssetAtPath<FontAsset>($"{Dir}/{weightFamily} SDF.asset");
            if (fa == null || weight == null) { Debug.LogError($"[PopScanAR] Can't map {weightFamily} into {family}"); return; }
            var so = new SerializedObject(fa);
            var table = so.FindProperty("m_FontWeightTable");
            if (table == null) { Debug.LogError("[PopScanAR] FontAsset has no m_FontWeightTable"); return; }
            if (table.arraySize < 10) table.arraySize = 10;
            table.GetArrayElementAtIndex(slot).FindPropertyRelative("regularTypeface").objectReferenceValue = weight;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(fa);
        }

        static void Make(string family)
        {
            var assetPath = $"{Dir}/{family} SDF.asset";
            if (AssetDatabase.LoadAssetAtPath<FontAsset>(assetPath) != null) return;

            var font = AssetDatabase.LoadAssetAtPath<Font>($"{Dir}/{family}.ttf");
            if (font == null) { Debug.LogError($"[PopScanAR] Missing {Dir}/{family}.ttf"); return; }

            // Dynamic atlas: glyphs are added on demand at runtime (any language the font covers).
            var fa = FontAsset.CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true);
            fa.name = $"{family} SDF";
            AssetDatabase.CreateAsset(fa, assetPath);

            fa.material.name = $"{family} SDF Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            for (int i = 0; i < fa.atlasTextures.Length; i++)
            {
                if (fa.atlasTextures[i] == null) continue;
                fa.atlasTextures[i].name = $"{family} SDF Atlas {i}";
                AssetDatabase.AddObjectToAsset(fa.atlasTextures[i], fa);
            }
            EditorUtility.SetDirty(fa);
        }
    }
}
