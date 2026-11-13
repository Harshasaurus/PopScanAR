using System.Collections.Generic;
using UnityEngine;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// CATCH: items come out of the pack and fly past; tap them.
    /// Config: pattern (swirl|fountain|rain|bubbles|orbit), itemShape, avoidShape, spawnInterval, travelSeconds,
    /// bonusChance, bonusPoints, avoidChance, avoidPenalty, ribbonColor. Plus PackGameBase keys.
    /// Tracked-image space: origin = label centre, +Y = towards the camera, +Z = up the label.
    /// </summary>
    public class PackCatchExperience : PackGameBase
    {
        enum Kind { Normal, Bonus, Avoid }

        class Piece
        {
            public Transform T;
            public Kind Kind;
            public float Age, Life, Spin, Angle, Radius, Phase;
            public Vector3 Start, Velocity;
        }

        readonly List<Piece> pieces = new();
        readonly List<Transform> ribbon = new();

        float spawnTimer, spawnInterval, travel, bonusChance, avoidChance;
        int bonusPoints, avoidPenalty;
        string pattern, shape, avoidShape;
        float swirlSpeed, spinScale;

        protected override void OnSetup()
        {
            spawnInterval = GetConfig("spawnInterval", 0.5f);
            travel = GetConfig("travelSeconds", 3f);
            pattern = GetConfig("pattern", "fountain").ToLowerInvariant();
            shape = GetConfig("itemShape", "cube").ToLowerInvariant();
            avoidShape = GetConfig("avoidShape", "sphere").ToLowerInvariant();
            bonusChance = GetConfig("bonusChance", 0.1f);
            bonusPoints = GetConfig("bonusPoints", 3);
            avoidChance = GetConfig("avoidChance", 0f);
            avoidPenalty = GetConfig("avoidPenalty", 2);
            swirlSpeed = GetConfig("swirlSpeed", 360f);   // degrees per second around the pack
            spinScale = GetConfig("spinScale", 1f);        // how fast pieces tumble

            if (GetConfig("milkStream", false))
                BuildMilkStreams(GetConfigColor("ribbonColor", new Color(1f, 0.99f, 0.96f)));
            else if (!string.IsNullOrEmpty(GetConfig<string>("ribbonColor", null)))
            {
                var c = GetConfigColor("ribbonColor", Color.white);
                for (int i = 0; i < 140; i++)
                {
                    var t = i / 139f;
                    ribbon.Add(SpawnShape("sphere", c, W * 0.2f * Mathf.Lerp(0.25f, 0.85f, Mathf.Sin(t * Mathf.PI))).transform);
                }
            }
        }

        protected override void OnGameStart() => spawnTimer = 0f;

        protected override void IdleUpdate(float dt)
        {
            for (int i = 0; i < ribbon.Count; i++)
            {
                var t = i / (float)(ribbon.Count - 1);
                ribbon[i].localPosition = SwirlPoint(t * 540f + Time.time * 40f, t, W * 0.95f);
            }

            // Milk streams: thick glossy tubes of milk pour up and around the bottle, tapering at both ends.
            for (int i = 0; i < streams.Count; i++)
            {
                var s = streams[i];
                s.Head += dt / StreamCycleSeconds;
                if (s.Head > 1f + StreamLength) s.Head -= 1f + StreamLength;
                UpdateStreamMesh(s);
                ShedDrops(s, dt);
            }
            UpdateDrops(dt);
        }

        // Milk stream look and speed: one stream takes StreamCycleSeconds to pour from the bottom to the top.
        const float StreamCycleSeconds = 7f, StreamTurns = 420f, StreamLength = 0.6f;
        const int BodyRings = 56, CapRings = 6, StreamSides = 14;
        const int StreamRings = BodyRings + 2 * CapRings;

        class Stream { public Mesh Mesh; public Vector3[] Verts, Normals; public float Head, Phase, DropTimer; }
        class Drop { public Transform T; public Vector3 V; public float Age, Life, Size; }
        readonly List<Stream> streams = new();
        readonly List<Drop> drops = new();
        Material milkMat;

        Vector3 StreamCentre(Stream s, float t) =>
            SwirlPoint(s.Phase + t * StreamTurns, t, W * Mathf.Lerp(0.8f, 1.02f, Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI)));

        void BuildMilkStreams(Color milk)
        {
            // Glossy, lit, softly self-glowing milk (built by the FX setup menu); falls back to a glossy lit copy.
            var mat = Resources.Load<Material>("PackFX/MilkStream");
            if (mat == null)
            {
                mat = new Material(PackItems.GetMaterial("drop", milk, false)) { name = "MilkStream" };
                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.88f);
                if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
            }
            milkMat = mat;

            var tris = new int[(StreamRings - 1) * StreamSides * 6];
            for (int r = 0, k = 0; r < StreamRings - 1; r++)
            for (int j = 0; j < StreamSides; j++)
            {
                int a = r * StreamSides + j, b = a + StreamSides, c = r * StreamSides + (j + 1) % StreamSides, d = c + StreamSides;
                tris[k++] = a; tris[k++] = b; tris[k++] = c;
                tris[k++] = c; tris[k++] = b; tris[k++] = d;
            }

            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("MilkStream");
                go.transform.SetParent(transform, false);
                var mesh = new Mesh { name = "MilkStream" };
                mesh.MarkDynamic();
                var s = new Stream
                {
                    Mesh = mesh, Phase = i * 120f, Head = i * (1f + StreamLength) / 3f,
                    Verts = new Vector3[StreamRings * StreamSides], Normals = new Vector3[StreamRings * StreamSides]
                };
                mesh.vertices = s.Verts;
                mesh.normals = s.Normals;
                mesh.triangles = tris;
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (W + H + Depth) * 4f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                UpdateStreamMesh(s);
                streams.Add(s);
            }
        }

        void UpdateStreamMesh(Stream s)
        {
            var thickness = W * 0.1f;
            Vector3 tailC = default, tailT = default, tailSide = default, tailUp = default, headC = default, headT = default, headSide = default, headUp = default;
            float tailR = 0f, headR = 0f;

            // Only the part of the stream between the bottle base and top is drawn, capped round at both cut ends.
            // The whole stream thins in as it starts pouring and thins out as its tail leaves the top.
            var tail = s.Head - StreamLength;
            var t0 = Mathf.Max(0f, tail);
            var t1 = Mathf.Min(1f, s.Head);
            var fade = Mathf.SmoothStep(0f, 1f, s.Head / 0.15f) * Mathf.SmoothStep(0f, 1f, (1f - tail) / 0.15f);
            if (t1 <= t0) { fade = 0f; t1 = t0; }

            for (int r = 0; r < BodyRings; r++)
            {
                var t = Mathf.Lerp(t0, t1, r / (float)(BodyRings - 1));
                var u = (t - tail) / StreamLength;                 // 0 = tail, 1 = head
                var tc = t;
                // Thin trailing tail that swells into a fuller, rounded head (like the leading edge of a pour).
                var radius = thickness * fade
                             * (0.35f + 0.65f * Mathf.SmoothStep(0f, 1f, u / 0.45f))
                             * (1f + 0.12f * Mathf.SmoothStep(0f, 1f, (u - 0.8f) / 0.2f))
                             * (1f + 0.07f * Mathf.Sin(u * 18f + Time.time * 3f + s.Phase));
                var c = StreamCentre(s, tc);
                var tangent = (StreamCentre(s, tc + 0.01f) - StreamCentre(s, tc - 0.01f)).normalized;
                var side = Vector3.Cross(Vector3.forward, tangent).normalized;
                var up = Vector3.Cross(tangent, side);
                WriteRing(s, CapRings + r, c, side, up, tangent, radius, 0f);
                if (r == 0) { tailC = c; tailT = tangent; tailSide = side; tailUp = up; tailR = radius; }
                if (r == BodyRings - 1) { headC = c; headT = tangent; headSide = side; headUp = up; headR = radius; }
            }

            // Hemispherical caps so neither end comes to a sharp point.
            for (int k = 1; k <= CapRings; k++)
            {
                var phi = k / (float)CapRings * Mathf.PI * 0.5f;
                var sin = Mathf.Sin(phi); var cos = Mathf.Cos(phi);
                WriteRing(s, CapRings - k, tailC - tailT * (tailR * sin), tailSide, tailUp, tailT, tailR * cos, -sin);
                WriteRing(s, CapRings + BodyRings - 1 + k, headC + headT * (headR * sin), headSide, headUp, headT, headR * cos, sin);
            }

            s.Mesh.vertices = s.Verts;
            s.Mesh.normals = s.Normals;
        }

        void WriteRing(Stream s, int ring, Vector3 c, Vector3 side, Vector3 up, Vector3 tangent, float radius, float capSin)
        {
            var capCos = Mathf.Sqrt(Mathf.Max(0f, 1f - capSin * capSin));
            for (int j = 0; j < StreamSides; j++)
            {
                var a = j * Mathf.PI * 2f / StreamSides;
                var cos = Mathf.Cos(a); var sin = Mathf.Sin(a);
                // Slightly flattened so it reads as a flowing ribbon of milk rather than a pipe.
                s.Verts[ring * StreamSides + j] = c + side * (cos * radius * 0.8f) + up * (sin * radius);
                s.Normals[ring * StreamSides + j] = (side * cos + up * sin) * capCos + tangent * capSin;
            }
        }

        // Small drops break off the head of each stream and fall away.
        void ShedDrops(Stream s, float dt)
        {
            if (s.Head < 0.12f || s.Head > 0.95f) return;
            s.DropTimer -= dt;
            if (s.DropTimer > 0f) return;
            s.DropTimer = Random.Range(0.25f, 0.6f);

            var head = StreamCentre(s, s.Head);
            var tangent = (StreamCentre(s, s.Head + 0.01f) - StreamCentre(s, s.Head - 0.01f)) / 0.02f / StreamCycleSeconds;
            var outward = new Vector3(head.x, head.y + Depth, 0f).normalized;
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshRenderer>().sharedMaterial = milkMat;
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var size = W * Random.Range(0.05f, 0.09f);
            go.transform.localPosition = head + outward * W * 0.06f;
            go.transform.localScale = Vector3.one * size;
            drops.Add(new Drop
            {
                T = go.transform, Size = size, Life = Random.Range(0.6f, 0.9f),
                V = tangent * 0.6f + outward * W * Random.Range(0.4f, 0.9f) + Vector3.forward * W * Random.Range(0.2f, 0.6f)
            });
        }

        void UpdateDrops(float dt)
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var d = drops[i];
                d.Age += dt;
                var k = d.Age / d.Life;
                if (k >= 1f) { Destroy(d.T.gameObject); drops.RemoveAt(i); continue; }
                d.V += Vector3.back * (H * 2.5f * dt);              // gentle gravity down the bottle (-Z)
                d.T.localPosition += d.V * dt;
                // Stretch along the direction of travel like a falling drop, and shrink away at the end.
                var stretch = 1f + Mathf.Clamp(d.V.magnitude / W, 0f, 0.8f);
                d.T.localRotation = Quaternion.LookRotation(d.V.sqrMagnitude > 1e-8f ? d.V : Vector3.back, Vector3.up);
                d.T.localScale = new Vector3(1f, 1f, stretch) * d.Size * (1f - k * k);
            }
        }

        protected override void GameUpdate(float dt)
        {
            // Ramp up over the round: spawns get ~40% faster by the end.
            var ramp = Mathf.Lerp(1f, 0.6f, Elapsed / Mathf.Max(1f, Duration));
            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                SpawnPiece();
                spawnTimer = spawnInterval * ramp * Random.Range(0.75f, 1.25f);
            }

            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var p = pieces[i];
                p.Age += dt;
                var k = p.Age / p.Life;
                if (k >= 1f) { Destroy(p.T.gameObject); pieces.RemoveAt(i); continue; }
                p.T.localPosition = Position(p, k);
                p.T.localRotation *= Quaternion.Euler(p.Spin * spinScale * dt, p.Spin * spinScale * 0.6f * dt, p.Spin * spinScale * 0.3f * dt);
            }

            if (!TappedThisFrame(out var ray)) return;
            Piece best = null;
            var bestDist = ItemSize * 2f;
            foreach (var p in pieces)
            {
                var d = RayDistance(ray, p.T.position);
                if (d < bestDist) { best = p; bestDist = d; }
            }
            if (best == null) { Miss(); return; }

            if (best.Kind == Kind.Avoid) Penalty(best.T.position, avoidPenalty);
            else Hit(best.T.position, best.Kind == Kind.Bonus ? bonusPoints : 1,
                best.Kind == Kind.Bonus ? BonusColor : SplashColor, best.Kind == Kind.Bonus);
            Destroy(best.T.gameObject);
            pieces.Remove(best);
        }

        protected override void OnGameEnd()
        {
            foreach (var p in pieces) Destroy(p.T.gameObject);
            pieces.Clear();
        }

        Vector3 SwirlPoint(float angleDeg, float t, float radius)
        {
            var a = angleDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * radius, -Depth + Mathf.Cos(a) * radius, Mathf.Lerp(-H * 0.75f, H * 0.75f, t));
        }

        Vector3 Position(Piece p, float k)
        {
            switch (pattern)
            {
                case "swirl": return SwirlPoint(p.Angle + swirlSpeed * p.Age, k, p.Radius);
                case "rain":
                    return Vector3.Lerp(p.Start, new Vector3(p.Start.x, p.Start.y, -H * 0.75f), k)
                           + new Vector3(Mathf.Sin(p.Phase + p.Age * 3f) * W * 0.05f, 0f, 0f);
                case "bubbles":
                    return Vector3.Lerp(p.Start, new Vector3(p.Start.x, p.Start.y, H * 1.1f), k)
                           + new Vector3(Mathf.Sin(p.Phase + p.Age * 5f) * W * 0.08f, 0f, 0f);
                case "orbit":
                {
                    var a = (p.Angle + p.Age * 120f) * Mathf.Deg2Rad;
                    var r = p.Radius * Mathf.Sin(k * Mathf.PI) + W * 0.1f;
                    return new Vector3(Mathf.Cos(a) * r, W * 0.35f, Mathf.Sin(a) * r);
                }
                default:
                {
                    var apex = travel * 0.4f;
                    var g = 2f * H * 0.9f / (apex * apex);
                    return p.Start + p.Velocity * p.Age + new Vector3(0f, 0f, -0.5f * g * p.Age * p.Age);
                }
            }
        }

        void SpawnPiece()
        {
            var roll = Random.value;
            var kind = roll < avoidChance ? Kind.Avoid : roll < avoidChance + bonusChance ? Kind.Bonus : Kind.Normal;
            var color = kind == Kind.Avoid ? AvoidColor : kind == Kind.Bonus ? BonusColor : (Random.value < 0.5f ? Color1 : Color2);
            var go = SpawnShape(kind == Kind.Avoid ? avoidShape : shape, color, ItemSize * (kind == Kind.Bonus ? 1.2f : 1f));
            go.transform.localRotation = Random.rotation;

            var p = new Piece
            {
                T = go.transform, Kind = kind,
                Life = travel * Random.Range(0.85f, 1.15f),
                Spin = Random.Range(60f, 180f),
                Angle = Random.Range(0f, 360f),
                Radius = W * Random.Range(0.6f, 1f),
                Phase = Random.Range(0f, 6.28f)
            };

            switch (pattern)
            {
                case "rain": p.Start = new Vector3(Random.Range(-W * 0.9f, W * 0.9f), Random.Range(W * 0.1f, W * 0.6f), H * 0.9f); break;
                case "bubbles": p.Start = new Vector3(Random.Range(-W * 0.7f, W * 0.7f), -Depth * 0.5f + Random.Range(W * 0.2f, W * 0.7f), -H * 0.5f); break;
                case "fountain":
                    p.Start = new Vector3(Random.Range(-W * 0.25f, W * 0.25f), W * 0.1f, H * 0.5f);
                    p.Velocity = new Vector3(Random.Range(-W, W) * 0.6f / travel, Random.Range(W * 0.2f, W * 0.6f) / travel, 2f * H * 0.9f / (travel * 0.4f));
                    break;
            }
            go.transform.localPosition = Position(p, 0f);
            pieces.Add(p);
        }
    }
}
