using UnityEngine;

namespace PopScanAR.AR
{
    /// <summary>
    /// "Got it!" highlight on a detected pack: a glowing rounded outline that snaps onto the printed label
    /// with a little overshoot, then gently pulses while a bright shine travels around it.
    /// Drawn as flat glowing bands lying on the label (even width, clean corners at any viewing angle).
    /// Lives on the tracked image (local XZ plane = the label, +Y = out of the label towards the camera).
    /// </summary>
    public class ScanHighlight : MonoBehaviour
    {
        const int CornerSegments = 10, ShineSegments = 24;
        const float SnapSeconds = 0.4f, FadeOutSeconds = 0.25f, ShineLoopSeconds = 1.4f, ShineLength = 0.2f;

        Mesh glowMesh, coreMesh, shineMesh;
        Color[] glowColors, coreColors;
        Vector3[] path, normals;  // closed rounded rectangle around the label, with outward normals
        float[] cumulative;       // arc length at each path point, for the travelling shine
        float perimeter, age, visibility, band;
        bool visible;
        Color color;

        public static ScanHighlight Create(Transform image, Vector2 size, Color brand)
        {
            var go = new GameObject("ScanHighlight");
            go.transform.SetParent(image, false);
            var h = go.AddComponent<ScanHighlight>();
            h.Build(size, brand);
            return h;
        }

        void Build(Vector2 size, Color brand)
        {
            color = brand;
            var w = Mathf.Max(0.02f, size.x) * 1.06f;
            var h = Mathf.Max(0.02f, size.y) * 1.06f;
            band = Mathf.Min(w, h) * 0.05f;
            BuildPath(w, h, Mathf.Min(w, h) * 0.14f);

            // Soft round particle texture sampled across the band gives a glow that fades at both edges.
            var mat = Resources.Load<Material>("PackFX/Particle");
            glowMesh = MakeBandObject("Glow", mat, 0, out glowColors, band * 3.2f, 3001);
            coreMesh = MakeBandObject("Core", mat, 0, out coreColors, band * 0.9f, 3002);
            shineMesh = MakeBandObject("Shine", mat, ShineSegments, out _, band * 1.6f, 3003);
            transform.localPosition = new Vector3(0f, 0.0015f, 0f);
        }

        void BuildPath(float w, float h, float r)
        {
            var hx = w * 0.5f - r; var hz = h * 0.5f - r;
            var centres = new[] { new Vector2(hx, hz), new Vector2(-hx, hz), new Vector2(-hx, -hz), new Vector2(hx, -hz) };
            path = new Vector3[4 * (CornerSegments + 1)];
            normals = new Vector3[path.Length];
            int n = 0;
            for (int c = 0; c < 4; c++)
            for (int i = 0; i <= CornerSegments; i++)
            {
                var a = (c * 90f + i * 90f / CornerSegments) * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                path[n] = new Vector3(centres[c].x, 0f, centres[c].y) + dir * r;
                normals[n++] = dir;
            }
            cumulative = new float[path.Length + 1];
            for (int i = 1; i <= path.Length; i++)
                cumulative[i] = cumulative[i - 1] + Vector3.Distance(path[i - 1], path[i % path.Length]);
            perimeter = cumulative[path.Length];
        }

        /// <summary>Creates a band mesh object. shinePoints = 0 builds the full closed outline.</summary>
        Mesh MakeBandObject(string name, Material mat, int shinePoints, out Color[] colors, float width, int queue)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = "ScanHighlight" + name };
            mesh.MarkDynamic();
            var count = shinePoints > 0 ? shinePoints : path.Length + 1; // closed loop repeats the first point
            var verts = new Vector3[count * 2];
            var uvs = new Vector2[count * 2];
            colors = new Color[count * 2];
            var tris = new int[(count - 1) * 6];
            for (int i = 0; i < count; i++)
            {
                uvs[i * 2] = new Vector2(0f, 0.5f);
                uvs[i * 2 + 1] = new Vector2(1f, 0.5f);
                if (i < count - 1)
                {
                    int a = i * 2, t = i * 6;
                    tris[t] = a; tris[t + 1] = a + 2; tris[t + 2] = a + 1;
                    tris[t + 3] = a + 1; tris[t + 4] = a + 2; tris[t + 5] = a + 3;
                }
            }
            if (shinePoints == 0)
                for (int i = 0; i < count; i++)
                {
                    var p = path[i % path.Length]; var nrm = normals[i % path.Length];
                    verts[i * 2] = p - nrm * width * 0.5f;
                    verts[i * 2 + 1] = p + nrm * width * 0.5f;
                }
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.triangles = tris;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * perimeter);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            if (mat != null)
            {
                // Own instance so the three layers draw in a fixed order (glow under core under shine), double-sided.
                var m = new Material(mat) { renderQueue = queue };
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                mr.sharedMaterial = m;
            }
            return mesh;
        }

        /// <summary>Show (snap in) or hide (fade out) the highlight.</summary>
        public void SetVisible(bool show)
        {
            if (show == visible) return;
            visible = show;
            if (show) { age = 0f; gameObject.SetActive(true); }
        }

        void Update()
        {
            var dt = Time.deltaTime;
            age += dt;
            visibility = visible ? Mathf.Clamp01(age / (SnapSeconds * 0.5f)) : Mathf.Max(0f, visibility - dt / FadeOutSeconds);
            if (!visible && visibility <= 0f) { gameObject.SetActive(false); return; }

            // Snap: starts 25% bigger and settles onto the label with a small overshoot.
            var k = Mathf.Clamp01(age / SnapSeconds);
            var scale = visible ? Mathf.LerpUnclamped(1.25f, 1f, EaseOutBack(k)) : 1f;
            transform.localScale = new Vector3(scale, 1f, scale);

            // Flash bright as it lands, then breathe gently.
            var flash = visible ? Mathf.Exp(-5f * Mathf.Max(0f, age - SnapSeconds * 0.6f)) : 0f;
            var pulse = 0.8f + 0.2f * Mathf.Sin(age * 4f);
            var a = visibility * Mathf.Max(pulse, flash);

            Fill(glowMesh, glowColors, new Color(color.r, color.g, color.b, Mathf.Clamp01(0.9f * a + 0.3f * flash)));
            var light = Color.Lerp(color, Color.white, 0.75f);
            Fill(coreMesh, coreColors, new Color(light.r, light.g, light.b, a));
            UpdateShine(age / ShineLoopSeconds % 1f, a);
        }

        static void Fill(Mesh mesh, Color[] colors, Color c)
        {
            for (int i = 0; i < colors.Length; i++) colors[i] = c;
            mesh.colors = colors;
        }

        readonly Vector3[] shineVerts = new Vector3[ShineSegments * 2];
        readonly Color[] shineColors = new Color[ShineSegments * 2];

        void UpdateShine(float headFraction, float alpha)
        {
            var head = headFraction * perimeter;
            var len = ShineLength * perimeter;
            var width = band * 1.6f;
            for (int i = 0; i < ShineSegments; i++)
            {
                var f = i / (float)(ShineSegments - 1);           // 0 = tail, 1 = head
                PointAt(head - len + len * f, out var p, out var n);
                var w = width * (0.4f + 0.6f * f);
                shineVerts[i * 2] = p - n * w * 0.5f;
                shineVerts[i * 2 + 1] = p + n * w * 0.5f;
                var c = new Color(1f, 1f, 1f, alpha * Mathf.SmoothStep(0f, 1f, f) * Mathf.SmoothStep(0f, 1f, (1f - f) / 0.15f));
                shineColors[i * 2] = shineColors[i * 2 + 1] = c;
            }
            shineMesh.vertices = shineVerts;
            shineMesh.colors = shineColors;
        }

        void PointAt(float distance, out Vector3 point, out Vector3 normal)
        {
            distance = Mathf.Repeat(distance, perimeter);
            int i = 0;
            while (i < path.Length - 1 && cumulative[i + 1] < distance) i++;
            var seg = cumulative[i + 1] - cumulative[i];
            var t = seg > 0f ? (distance - cumulative[i]) / seg : 0f;
            var j = (i + 1) % path.Length;
            point = Vector3.Lerp(path[i], path[j], t);
            normal = Vector3.Slerp(normals[i], normals[j], t);
        }

        static float EaseOutBack(float x)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
        }
    }
}
