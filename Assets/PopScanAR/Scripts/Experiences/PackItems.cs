using System.Collections.Generic;
using UnityEngine;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// Product-shaped game pieces built in code: Parle-G style biscuits, chocolate chunks, KitKat-style fingers,
    /// rippled chips (and burnt ones), curly noodles, milk drops, fizz bubbles, soap bubbles and cartoon germs.
    /// Meshes are generated once and shared; materials come from Resources/PackFX (built by the setup menu)
    /// so the shaders are included in the player build.
    /// Item space: roughly 1 unit across, Y = up out of the pack, Z = along the pack.
    /// </summary>
    public static class PackItems
    {
        static readonly Dictionary<string, Mesh> meshes = new();
        static readonly Dictionary<string, Material> materials = new();
        static Material litBase, glossyBase, bubbleBase;

        static readonly HashSet<string> kinds = new()
        {
            "biscuit", "chunk", "bar", "chip", "burntchip", "noodle", "drop", "fizz", "soapbubble", "germ",
            "kitkat2", "kitkatfinger", "kitkatwrapped", "cap", "caramel"
        };

        public static bool Supports(string kind) => kind != null && kinds.Contains(kind);

        /// <summary>Creates a piece. Textured kinds keep their real look; <paramref name="tint"/> is used for
        /// untextured kinds, and for textured ones only when <paramref name="bonus"/> (a golden/branded glow).</summary>
        public static GameObject Create(string kind, Color tint, float size, Transform parent, bool bonus = false)
        {
            var go = new GameObject(kind);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * size;

            if (kind == "germ") { BuildGerm(go, tint, bonus); return go; }

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mf.sharedMesh = GetMesh(kind);
            mr.sharedMaterial = GetMaterial(kind, tint, bonus);

            if (kind == "fizz" || kind == "soapbubble") go.AddComponent<Wobble>().Amount = 0.06f;
            return go;
        }

        // ---------- materials ----------

        static void LoadBases()
        {
            if (litBase != null) return;
            litBase = Resources.Load<Material>("PackFX/ItemLit");
            glossyBase = Resources.Load<Material>("PackFX/ItemGlossy") ?? litBase;
            bubbleBase = Resources.Load<Material>("PackFX/ItemBubble") ?? glossyBase;
        }

        public static Material GetMaterial(string kind, Color tint, bool bonus)
        {
            LoadBases();
            string tex = null; Material baseMat = litBase; var color = tint; var smooth = 0.35f;
            switch (kind)
            {
                case "biscuit": tex = "biscuit"; color = bonus ? new Color(1f, 0.86f, 0.45f) : Color.white; smooth = 0.25f; break;
                case "chunk": tex = "chocolate"; baseMat = glossyBase; color = bonus ? Color.Lerp(Color.white, tint, 0.6f) : Color.white; smooth = 0.75f; break;
                case "bar": tex = "wafer_top"; baseMat = glossyBase; color = bonus ? Color.Lerp(Color.white, tint, 0.5f) : Color.white; smooth = 0.7f; break;
                case "chip": tex = "chip"; color = bonus ? new Color(1f, 0.95f, 0.6f) : Color.white; smooth = 0.45f; break;
                case "burntchip": tex = "chip_burnt"; color = Color.white; smooth = 0.2f; break;
                case "noodle": baseMat = glossyBase; smooth = 0.6f; break;
                case "drop": baseMat = glossyBase; smooth = 0.95f; break;
                case "fizz": baseMat = bubbleBase; tex = "fizz_bubble"; color = new Color(Mathf.Lerp(tint.r, 1f, 0.4f), Mathf.Lerp(tint.g, 1f, 0.4f), Mathf.Lerp(tint.b, 1f, 0.4f), 0.85f); smooth = 1f; break;
                case "kitkatfinger":
                case "kitkat2": tex = "wafer_top"; baseMat = glossyBase; color = new Color(1f, 0.95f, 0.9f); smooth = 0.65f; break;
                case "kitkatwrapped": tex = "kitkat_wrapper"; baseMat = glossyBase; color = Color.white; smooth = 0.7f; break;
                case "cap": tex = "cap"; baseMat = glossyBase; color = tint; smooth = 0.85f; break;
                case "caramel": tex = "caramel"; baseMat = glossyBase; color = bonus ? new Color(1f, 0.9f, 0.6f) : Color.white; smooth = 0.9f; break;
                case "glass": baseMat = bubbleBase; color = new Color(1f, 1f, 1f, 0.16f); smooth = 1f; break;
                case "liquid": baseMat = litBase; color = tint; smooth = 0.45f; break;              // drink in the gauge
                case "hole": baseMat = bubbleBase; color = new Color(0.08f, 0.04f, 0.02f, 0.38f); smooth = 0f; break; // soft shadow on the pack
                case "soapbubble": baseMat = bubbleBase; tex = "bubble"; color = new Color(1f, 1f, 1f, 0.7f); smooth = 1f; break;
                case "germbody": tex = "germ"; color = bonus ? new Color(0.75f, 0.9f, 0.6f) : Color.white; smooth = 0.5f; break;
            }

            var key = $"{kind}|{ColorUtility.ToHtmlStringRGBA(color)}";
            if (materials.TryGetValue(key, out var m) && m != null) return m;

            m = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = key;
            if (tex != null)
            {
                var t = Resources.Load<Texture2D>("PackFX/" + tex);
                if (t != null) { if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t); m.mainTexture = t; }
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            m.color = color;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", kind == "cap" ? 0.55f : kind == "kitkatwrapped" ? 0.25f : 0f);
            materials[key] = m;
            return m;
        }

        // ---------- meshes ----------

        public static Mesh GetMesh(string kind)
        {
            if (meshes.TryGetValue(kind, out var mesh) && mesh != null) return mesh;
            mesh = kind switch
            {
                "biscuit" => RoundedSlab(1.2f, 0.85f, 0.16f, 0.14f),
                "chunk" => Pillow(1f, 1f, 0.42f, 0.72f),
                "bar" => Finger(0.36f, 0.3f, 1.4f),
                "chip" or "burntchip" => Chip(),
                "noodle" => Noodle(),
                "drop" => Lathe(DropProfile(), 24),
                "fizz" or "soapbubble" => Lathe(SphereProfile(), 24),
                "germbody" => Lathe(SphereProfile(), 20),
                "spike" => Lathe(new[] { new Vector2(0.001f, 1f), new Vector2(0.18f, 0.2f), new Vector2(0.26f, 0f) }, 10),
                "eye" => Lathe(SphereProfile(), 12),
                "kitkatfinger" => KitKatFinger(),
                "kitkat2" => KitKatTwoFinger(),
                "kitkatwrapped" => WrappedBar(),
                "cap" => BottleCap(),
                "caramel" => RoundedSlab(0.82f, 0.82f, 0.62f, 0.2f),
                _ => Lathe(SphereProfile(), 16)
            };
            mesh.name = kind;
            meshes[kind] = mesh;
            return mesh;
        }

        /// <summary>Rounded-rectangle slab (biscuit): top face mapped to the texture, sides and bottom.</summary>
        static Mesh RoundedSlab(float w, float d, float h, float r)
        {
            var outline = new List<Vector2>();
            const int seg = 6;
            var corners = new[] { new Vector2(w / 2 - r, d / 2 - r), new Vector2(-w / 2 + r, d / 2 - r), new Vector2(-w / 2 + r, -d / 2 + r), new Vector2(w / 2 - r, -d / 2 + r) };
            for (int c = 0; c < 4; c++)
                for (int i = 0; i <= seg; i++)
                {
                    var a = (c * 90f + i * 90f / seg) * Mathf.Deg2Rad;
                    outline.Add(corners[c] + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
            return Extrude(outline, h, w, d);
        }

        static Mesh Extrude(List<Vector2> outline, float h, float w, float d)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            int n = outline.Count;
            // top
            int top = v.Count; v.Add(new Vector3(0, h / 2, 0)); uv.Add(new Vector2(0.5f, 0.5f));
            foreach (var p in outline) { v.Add(new Vector3(p.x, h / 2, p.y)); uv.Add(new Vector2(p.x / w + 0.5f, p.y / d + 0.5f)); }
            for (int i = 0; i < n; i++) { tris.Add(top); tris.Add(top + 1 + (i + 1) % n); tris.Add(top + 1 + i); }
            // bottom
            int bot = v.Count; v.Add(new Vector3(0, -h / 2, 0)); uv.Add(new Vector2(0.5f, 0.5f));
            foreach (var p in outline) { v.Add(new Vector3(p.x, -h / 2, p.y)); uv.Add(new Vector2(p.x / w + 0.5f, p.y / d + 0.5f)); }
            for (int i = 0; i < n; i++) { tris.Add(bot); tris.Add(bot + 1 + i); tris.Add(bot + 1 + (i + 1) % n); }
            // sides (use the darker rim of the texture)
            int side = v.Count;
            for (int i = 0; i < n; i++)
            {
                var p = outline[i];
                v.Add(new Vector3(p.x, h / 2, p.y)); uv.Add(new Vector2(0.02f, 0.02f));
                v.Add(new Vector3(p.x, -h / 2, p.y)); uv.Add(new Vector2(0.01f, 0.01f));
            }
            for (int i = 0; i < n; i++)
            {
                int a = side + i * 2, b = side + ((i + 1) % n) * 2;
                tris.Add(a); tris.Add(b); tris.Add(a + 1);
                tris.Add(b); tris.Add(b + 1); tris.Add(a + 1);
            }
            return Finish(v, uv, tris);
        }

        /// <summary>Chocolate segment: square base, sloped sides, smaller raised top ("pillow").</summary>
        static Mesh Pillow(float w, float d, float h, float topScale)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            Vector3[] b = { new(-w / 2, 0, -d / 2), new(w / 2, 0, -d / 2), new(w / 2, 0, d / 2), new(-w / 2, 0, d / 2) };
            Vector3[] t = new Vector3[4];
            for (int i = 0; i < 4; i++) t[i] = new Vector3(b[i].x * topScale, h, b[i].z * topScale);
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3)
            {
                int s = v.Count; v.AddRange(new[] { p0, p1, p2, p3 });
                uv.AddRange(new[] { new Vector2(p0.x + 0.5f, p0.z + 0.5f), new Vector2(p1.x + 0.5f, p1.z + 0.5f), new Vector2(p2.x + 0.5f, p2.z + 0.5f), new Vector2(p3.x + 0.5f, p3.z + 0.5f) });
                tris.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
            }
            Quad(t[0], t[1], t[2], t[3]);              // top
            Quad(b[3], b[2], b[1], b[0]);              // bottom
            for (int i = 0; i < 4; i++)                // sloped sides
            {
                int j = (i + 1) % 4;
                Quad(b[i], b[j], t[j], t[i]);
            }
            var m = Finish(v, uv, tris, recentre: true);
            return m;
        }

        /// <summary>Wafer finger: rounded-top bar along Z; the top carries the embossed texture.</summary>
        static Mesh Finger(float w, float h, float len)
        {
            var profile = new List<Vector2>();
            profile.Add(new Vector2(-w / 2, -h / 2));
            profile.Add(new Vector2(w / 2, -h / 2));
            const int seg = 10;
            for (int i = 0; i <= seg; i++)
            {
                var a = Mathf.PI * i / seg; // 0..pi across the top
                profile.Add(new Vector2(Mathf.Cos(a) * w / 2, h / 2 - w / 2 + Mathf.Sin(a) * w / 2));
            }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            int n = profile.Count;
            for (int end = 0; end < 2; end++)
                for (int i = 0; i < n; i++)
                {
                    var p = profile[i];
                    v.Add(new Vector3(p.x, p.y, (end - 0.5f) * len));
                    uv.Add(new Vector2(end, (p.x / w + 0.5f)));
                }
            for (int i = 0; i < n; i++)
            {
                int a = i, b = (i + 1) % n;
                tris.Add(a); tris.Add(n + b); tris.Add(b);
                tris.Add(a); tris.Add(n + a); tris.Add(n + b);
            }
            // end caps
            for (int end = 0; end < 2; end++)
            {
                int c = v.Count; v.Add(new Vector3(0, 0, (end - 0.5f) * len)); uv.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i < n; i++)
                {
                    int a = end * n + i, b = end * n + (i + 1) % n;
                    if (end == 0) { tris.Add(c); tris.Add(b); tris.Add(a); } else { tris.Add(c); tris.Add(a); tris.Add(b); }
                }
            }
            return Finish(v, uv, tris);
        }

        // ---------- KitKat ----------

        /// <summary>One wafer finger: flat bottom, sloped sides, embossed top running along Z.
        /// The top maps the whole wafer_top texture; sides and ends sample its dark lower band.</summary>
        static Mesh KitKatFinger() => FingerMesh(0f);

        static Mesh FingerMesh(float xOffset)
        {
            const float len = 1.3f, wb = 0.34f, wt = 0.25f, h = 0.26f, y0 = -0.13f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            var side = new Vector2(0.5f, 0.92f); // dark chocolate band of the texture
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int s = v.Count; v.AddRange(new[] { a, b, c, d }); uv.AddRange(new[] { ua, ub, uc, ud });
                tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            float x = xOffset, zf = -len / 2, zb = len / 2;
            Vector3 bl0 = new(x - wb / 2, y0, zf), br0 = new(x + wb / 2, y0, zf), tl0 = new(x - wt / 2, y0 + h, zf), tr0 = new(x + wt / 2, y0 + h, zf);
            Vector3 bl1 = new(x - wb / 2, y0, zb), br1 = new(x + wb / 2, y0, zb), tl1 = new(x - wt / 2, y0 + h, zb), tr1 = new(x + wt / 2, y0 + h, zb);
            // top: texture runs along the length (u along Z)
            Quad(tl0, tl1, tr1, tr0, new Vector2(0f, 0.15f), new Vector2(1f, 0.15f), new Vector2(1f, 0.85f), new Vector2(0f, 0.85f));
            Quad(bl1, bl0, br0, br1, side, side, side, side);         // bottom
            Quad(bl0, bl1, tl1, tl0, side, side, side, side);         // left slope
            Quad(br1, br0, tr0, tr1, side, side, side, side);         // right slope
            Quad(bl0, tl0, tr0, br0, side, side, side, side);         // front end
            Quad(br1, tr1, tl1, bl1, side, side, side, side);         // back end
            return Finish(v, uv, tris);
        }

        /// <summary>Classic two-finger bar: two fingers joined by a thin chocolate base.</summary>
        static Mesh KitKatTwoFinger()
        {
            var parts = new[]
            {
                new CombineInstance { mesh = FingerMesh(-0.19f), transform = Matrix4x4.identity },
                new CombineInstance { mesh = FingerMesh(0.19f), transform = Matrix4x4.identity },
                new CombineInstance { mesh = Box(0.74f, 0.06f, 1.3f, new Vector2(0.5f, 0.92f)), transform = Matrix4x4.Translate(new Vector3(0f, -0.16f, 0f)) }
            };
            var m = new Mesh();
            m.CombineMeshes(parts, true, true);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Wrapped bar (bonus): foil box, wrapper art on top along the length, crimped look from the ends.</summary>
        static Mesh WrappedBar()
        {
            const float w = 0.8f, h = 0.26f, len = 1.45f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            var red = new Vector2(0.03f, 0.5f);
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int s = v.Count; v.AddRange(new[] { a, b, c, d }); uv.AddRange(new[] { ua, ub, uc, ud });
                tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            float x0 = -w / 2, x1 = w / 2, y0 = -h / 2, y1 = h / 2, z0 = -len / 2, z1 = len / 2;
            Quad(new(x0, y1, z0), new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0), new(0, 0), new(1, 0), new(1, 1), new(0, 1)); // top
            Quad(new(x0, y0, z1), new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), red, red, red, red);                         // bottom
            Quad(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), red, red, red, red);                         // left
            Quad(new(x1, y0, z1), new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), red, red, red, red);                         // right
            // crimped ends: thin flared seals
            Quad(new(x0 - 0.04f, y0 + 0.08f, z0 - 0.08f), new(x0, y1, z0), new(x1, y1, z0), new(x1 + 0.04f, y0 + 0.08f, z0 - 0.08f), red, red, red, red);
            Quad(new(x1 + 0.04f, y0 + 0.08f, z1 + 0.08f), new(x1, y1, z1), new(x0, y1, z1), new(x0 - 0.04f, y0 + 0.08f, z1 + 0.08f), red, red, red, red);
            Quad(new(x0, y0, z0), new(x0 - 0.04f, y0 + 0.08f, z0 - 0.08f), new(x1 + 0.04f, y0 + 0.08f, z0 - 0.08f), new(x1, y0, z0), red, red, red, red);
            Quad(new(x1, y0, z1), new(x1 + 0.04f, y0 + 0.08f, z1 + 0.08f), new(x0 - 0.04f, y0 + 0.08f, z1 + 0.08f), new(x0, y0, z1), red, red, red, red);
            return Finish(v, uv, tris);
        }

        static Mesh Box(float w, float h, float d, Vector2 uvAll)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            Vector3[] c =
            {
                new(-w / 2, -h / 2, -d / 2), new(w / 2, -h / 2, -d / 2), new(w / 2, h / 2, -d / 2), new(-w / 2, h / 2, -d / 2),
                new(-w / 2, -h / 2, d / 2), new(w / 2, -h / 2, d / 2), new(w / 2, h / 2, d / 2), new(-w / 2, h / 2, d / 2)
            };
            int[][] faces = { new[] { 0, 3, 2, 1 }, new[] { 4, 5, 6, 7 }, new[] { 0, 1, 5, 4 }, new[] { 3, 7, 6, 2 }, new[] { 0, 4, 7, 3 }, new[] { 1, 2, 6, 5 } };
            foreach (var f in faces)
            {
                int s = v.Count;
                foreach (var i in f) { v.Add(c[i]); uv.Add(uvAll); }
                tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            return Finish(v, uv, tris);
        }

        // ---------- bottle cap ----------

        /// <summary>Crown cork: crimped (21 teeth) skirt with a pressed top.</summary>
        static Mesh BottleCap()
        {
            var outline = new List<Vector2>();
            const int teeth = 21, steps = teeth * 2;
            for (int i = 0; i < steps; i++)
            {
                var a = i * Mathf.PI * 2f / steps;
                var r = i % 2 == 0 ? 0.5f : 0.45f;
                outline.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r));
            }
            // Same direction (increasing angle) as the biscuit outline, so faces wind the same way.
            return Extrude(outline, 0.2f, 1f, 1f);
        }

        /// <summary>Potato chip: a curled, rippled oval, double-sided.</summary>
        static Mesh Chip()
        {
            const int n = 14;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            for (int side = 0; side < 2; side++)
            {
                int start = v.Count;
                for (int iz = 0; iz <= n; iz++)
                    for (int ix = 0; ix <= n; ix++)
                    {
                        var u = ix / (float)n * 2f - 1f; var w = iz / (float)n * 2f - 1f;
                        // squash the square grid into an oval
                        var r = Mathf.Max(Mathf.Abs(u), Mathf.Abs(w));
                        var len = Mathf.Sqrt(u * u + w * w);
                        var k = len > 0.0001f ? r / len : 0f;
                        var x = u * k * 0.55f; var z = w * k * 0.42f;
                        var y = 0.18f * (x * x * 3f - z * z * 2.5f) + 0.025f * Mathf.Sin(x * 18f) + (side == 1 ? -0.012f : 0.012f);
                        v.Add(new Vector3(x, y, z)); uv.Add(new Vector2(x + 0.5f, z + 0.5f));
                    }
                for (int iz = 0; iz < n; iz++)
                    for (int ix = 0; ix < n; ix++)
                    {
                        int a = start + iz * (n + 1) + ix, b = a + 1, c = a + n + 1, d = c + 1;
                        if (side == 0) { tris.AddRange(new[] { a, c, b, b, c, d }); }
                        else { tris.AddRange(new[] { a, b, c, b, d, c }); }
                    }
            }
            return Finish(v, uv, tris);
        }

        /// <summary>Curly noodle: a tube following a wavy spiral.</summary>
        static Mesh Noodle()
        {
            const int len = 40, ring = 8; const float radius = 0.065f;
            var path = new Vector3[len];
            for (int i = 0; i < len; i++)
            {
                var t = i / (float)(len - 1);
                path[i] = new Vector3(Mathf.Sin(t * Mathf.PI * 4f) * 0.28f, Mathf.Cos(t * Mathf.PI * 4f) * 0.12f, (t - 0.5f) * 1.3f);
            }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            for (int i = 0; i < len; i++)
            {
                var fwd = (path[Mathf.Min(i + 1, len - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                var side = Vector3.Cross(fwd, Vector3.up).normalized;
                if (side.sqrMagnitude < 0.01f) side = Vector3.right;
                var up = Vector3.Cross(side, fwd);
                for (int j = 0; j < ring; j++)
                {
                    var a = j * Mathf.PI * 2f / ring;
                    v.Add(path[i] + (side * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius);
                    uv.Add(new Vector2(j / (float)ring, i / (float)len));
                }
            }
            for (int i = 0; i < len - 1; i++)
                for (int j = 0; j < ring; j++)
                {
                    int a = i * ring + j, b = i * ring + (j + 1) % ring, c = a + ring, d = b + ring;
                    tris.AddRange(new[] { a, c, b, b, c, d });
                }
            return Finish(v, uv, tris);
        }

        static Vector2[] SphereProfile()
        {
            var p = new Vector2[13];
            for (int i = 0; i < p.Length; i++)
            {
                var a = Mathf.PI * i / (p.Length - 1);
                p[i] = new Vector2(Mathf.Sin(a) * 0.5f + 0.0001f, Mathf.Cos(a) * 0.5f);
            }
            return p;
        }

        static Vector2[] DropProfile()
        {
            var p = new Vector2[16];
            for (int i = 0; i < p.Length; i++)
            {
                var t = i / (float)(p.Length - 1);               // 0 = tip (top), 1 = bottom
                var y = Mathf.Lerp(0.6f, -0.45f, t);
                var r = Mathf.Sin(t * Mathf.PI) * Mathf.Pow(t, 0.6f) * 0.42f;
                p[i] = new Vector2(r + 0.0001f, y);
            }
            return p;
        }

        /// <summary>Surface of revolution around Y from a (radius, height) profile listed top to bottom.</summary>
        static Mesh Lathe(IList<Vector2> profile, int seg)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tris = new List<int>();
            int rows = profile.Count;
            for (int i = 0; i < rows; i++)
                for (int j = 0; j <= seg; j++)
                {
                    var a = j * Mathf.PI * 2f / seg;
                    v.Add(new Vector3(Mathf.Cos(a) * profile[i].x, profile[i].y, Mathf.Sin(a) * profile[i].x));
                    uv.Add(new Vector2(j / (float)seg, 1f - i / (float)(rows - 1)));
                }
            for (int i = 0; i < rows - 1; i++)
                for (int j = 0; j < seg; j++)
                {
                    int a = i * (seg + 1) + j, b = a + 1, c = a + seg + 1, d = c + 1;
                    tris.AddRange(new[] { a, b, c, b, d, c });
                }
            return Finish(v, uv, tris);
        }

        static Mesh Finish(List<Vector3> v, List<Vector2> uv, List<int> tris, bool recentre = false)
        {
            if (recentre)
            {
                var c = Vector3.zero; foreach (var p in v) c += p; c /= v.Count;
                for (int i = 0; i < v.Count; i++) v[i] -= new Vector3(0f, c.y, 0f);
            }
            var m = new Mesh();
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        // ---------- germ: spiky body + angry cartoon face ----------

        static void BuildGerm(GameObject root, Color tint, bool bonus)
        {
            var bodyMat = GetMaterial("germbody", tint, bonus);
            var spikeMat = GetMaterial("noodle", bonus ? new Color(0.25f, 0.55f, 0.18f) : new Color(0.35f, 0.7f, 0.2f), false);
            var white = GetMaterial("drop", Color.white, false);
            var black = GetMaterial("noodle", new Color(0.1f, 0.1f, 0.15f), false);

            Part(root.transform, "body", GetMesh("germbody"), bodyMat, Vector3.zero, Quaternion.identity, Vector3.one);
            // spikes around the body (golden-angle spread)
            for (int i = 0; i < 14; i++)
            {
                var y = 1f - (i + 0.5f) / 14f * 2f;
                var r = Mathf.Sqrt(1f - y * y);
                var a = i * 2.39996f;
                var dir = new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                if (Vector3.Dot(dir, Vector3.up) > 0.75f) continue; // keep the face clear
                Part(root.transform, "spike", GetMesh("spike"), spikeMat, dir * 0.42f, Quaternion.FromToRotation(Vector3.up, dir), Vector3.one * 0.32f);
            }
            // face looks out of the pack (+Y), slightly toward the viewer
            foreach (var sx in new[] { -1f, 1f })
            {
                var eye = Part(root.transform, "eye", GetMesh("eye"), white, new Vector3(sx * 0.15f, 0.45f, 0.1f), Quaternion.identity, Vector3.one * 0.22f);
                Part(eye.transform, "pupil", GetMesh("eye"), black, new Vector3(0f, 0.32f, -0.05f), Quaternion.identity, Vector3.one * 0.5f);
                // angry brow
                var brow = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(brow.GetComponent<Collider>());
                brow.transform.SetParent(root.transform, false);
                brow.transform.localPosition = new Vector3(sx * 0.15f, 0.52f, 0.26f);
                brow.transform.localRotation = Quaternion.Euler(0f, 0f, sx * -22f);
                brow.transform.localScale = new Vector3(0.22f, 0.05f, 0.05f);
                brow.GetComponent<Renderer>().sharedMaterial = black;
            }
            root.AddComponent<Wobble>().Amount = 0.1f;
            root.AddComponent<FaceCamera>();
        }

        static GameObject Part(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Quaternion rot, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localRotation = rot; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }

    /// <summary>Keeps a germ's face (local +Y) turned toward the player, with a little wiggle.</summary>
    public class FaceCamera : MonoBehaviour
    {
        Camera cam;
        float phase;
        void Start() { cam = Camera.main; phase = Random.value * 10f; }
        void LateUpdate()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;
            var toCam = (cam.transform.position - transform.position).normalized;
            transform.rotation = Quaternion.FromToRotation(Vector3.up, toCam) * Quaternion.Euler(0f, Mathf.Sin(Time.time * 3f + phase) * 25f, 0f);
        }
    }

    /// <summary>Squash-and-stretch jiggle for bubbles and germs, so they feel alive.</summary>
    public class Wobble : MonoBehaviour
    {
        public float Amount = 0.08f;
        public float Speed = 7f;
        Vector3 baseScale;
        float phase;

        void Start() { baseScale = transform.localScale; phase = Random.value * 10f; }

        void Update()
        {
            var t = Time.time * Speed + phase;
            var s = Mathf.Sin(t) * Amount;
            transform.localScale = new Vector3(baseScale.x * (1f + s), baseScale.y * (1f - s), baseScale.z * (1f + s * 0.5f));
        }
    }
}
