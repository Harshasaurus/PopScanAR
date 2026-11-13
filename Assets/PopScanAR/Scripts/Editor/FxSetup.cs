using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PopScanAR.EditorTools
{
    /// <summary>Creates the materials the product pieces and particles use (Resources/PackFX), so URP shaders ship in the build.</summary>
    public static class FxSetup
    {
        const string Dir = "Assets/PopScanAR/Resources/PackFX";

        [MenuItem("PopScanAR/10. Build game item + particle materials")]
        public static void Build()
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");

            Lit("ItemLit", lit, 0.35f, false);
            Lit("ItemGlossy", lit, 0.8f, false);
            Lit("ItemBubble", lit, 0.95f, true);
            Particle("Particle", particles, "particle_soft", additive: false);
            Particle("ParticleSpark", particles, "particle_spark", additive: true);
            Particle("ParticleBubble", particles, "particle_bubble", additive: false);
            Particle("MilkRibbon", particles, "milk_ribbon", additive: false);
            Milk(lit);

            foreach (var t in new[] { "biscuit", "wafer_top", "wafer_inside", "chocolate", "chip", "chip_burnt", "germ", "bubble",
                         "particle_soft", "particle_spark", "particle_bubble", "kitkat_wrapper", "milk_chocolate", "fizz_bubble", "cap", "caramel", "milk_ribbon" })
                PrepareTexture($"{Dir}/{t}.png");

            AssetDatabase.SaveAssets();
            Debug.Log("[PopScanAR] Game item and particle materials ready in " + Dir);
        }

        static Material GetOrCreate(string name, Shader shader)
        {
            var path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else m.shader = shader;
            return m;
        }

        static void Lit(string name, Shader shader, float smoothness, bool transparent)
        {
            var m = GetOrCreate(name, shader);
            m.SetFloat("_Smoothness", smoothness);
            m.SetColor("_BaseColor", Color.white);
            if (transparent) MakeTransparent(m, additive: false);
            EditorUtility.SetDirty(m);
        }

        /// <summary>
        /// Poured milk: glossy, double-sided, with a soft self-glow so the shaded side stays creamy
        /// instead of going grey (stands in for light scattering through real milk).
        /// Emission is baked into the asset so the shader variant ships in the build.
        /// </summary>
        static void Milk(Shader lit)
        {
            var m = GetOrCreate("MilkStream", lit);
            m.SetColor("_BaseColor", new Color(1f, 0.985f, 0.95f));
            m.SetFloat("_Smoothness", 0.9f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetColor("_EmissionColor", new Color(0.5f, 0.49f, 0.46f));
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.EnableKeyword("_EMISSION");
            EditorUtility.SetDirty(m);
        }

        static void Particle(string name, Shader shader, string texture, bool additive)
        {
            var m = GetOrCreate(name, shader);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Dir}/{texture}.png");
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            MakeTransparent(m, additive);
            EditorUtility.SetDirty(m);
        }

        static void MakeTransparent(Material m, bool additive)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", 1f);
            m.SetFloat("_DstBlendAlpha", additive ? 1f : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;

            // Let URP's own material GUI logic apply blend state, passes and keywords
            // (setting the properties alone leaves the material rendering as opaque).
            BaseShaderGUI.SetupMaterialBlendMode(m);
            if (m.shader != null && m.shader.name.Contains("Particles"))
                UnityEditor.Rendering.Universal.ShaderGUI.ParticleGUI.SetMaterialKeywords(m);
            else
                BaseShaderGUI.SetMaterialKeywords(m, UnityEditor.Rendering.Universal.ShaderGUI.LitGUI.SetMaterialKeywords, null);
        }

        static void PrepareTexture(string path)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti) return;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }
    }
}
