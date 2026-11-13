using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// "Caramel Swirl" for a flavoured-milk bottle: caramel cubes spiral up around the bottle
    /// inside a milk ribbon. Tap cubes to catch them (+1, golden toffee +3). Missed cubes fly off the top.
    ///
    /// Tracked-image space: origin = label centre, +Y = out of the label towards the camera,
    /// +Z = up the label, X = across. The swirl axis runs up the bottle, slightly behind the label.
    /// </summary>
    public class CaramelSwirlExperience : ExperienceBase
    {
        [Header("Prefab parts (assigned by the setup menu)")]
        [SerializeField] GameObject caramelPrefab;
        [SerializeField] GameObject goldenPrefab;
        [SerializeField] GameObject milkDropPrefab;

        [Header("Feel")]
        [SerializeField] float spinDegreesPerSecond = 90f;
        [SerializeField] float splashLife = 0.45f;

        class Piece
        {
            public Transform T;
            public float Angle;     // degrees around the bottle
            public float Height;    // 0 = bottom of label, 1 = top
            public float Spin;
            public int Points;
        }

        class Splash
        {
            public Transform T;
            public Vector3 Velocity;
            public float Age;
            public float StartScale;
        }

        readonly List<Piece> pieces = new();
        readonly List<Splash> splashes = new();
        readonly List<Transform> ribbon = new();

        float duration, elapsed, spawnTimer, spawnInterval, riseSeconds, goldenChance;
        int score, targetScore, streak;
        float lastCatchTime = -10f;
        float radius, halfHeight, axisDepth, cubeSize;
        Camera cam;

        public override int Score => score;
        public override float Duration => duration;
        public override float TimeRemaining => Mathf.Max(0f, duration - elapsed);

        protected override void OnInitialise()
        {
            duration = GetConfig("duration", 20f);
            targetScore = GetConfig("targetScore", 15);
            spawnInterval = GetConfig("spawnInterval", 0.55f);
            riseSeconds = GetConfig("riseSeconds", 3.2f);
            goldenChance = GetConfig("goldenChance", 0.12f);

            // Size everything from the printed label so it fits any bottle size.
            var w = Mathf.Max(0.02f, ImageSize.x);
            var h = Mathf.Max(0.02f, ImageSize.y);
            radius = w * 0.95f;
            halfHeight = h * 0.75f;
            axisDepth = -w * 0.45f; // bottle centre sits behind the label
            cubeSize = w * 0.22f;

            BuildRibbon();
        }

        protected override void OnBegin()
        {
            cam = Camera.main;
            spawnTimer = 0f;
        }

        void BuildRibbon()
        {
            // A still milk swirl around the bottle so the scene reads before the game starts.
            if (milkDropPrefab == null) return;
            // Overlapping beads read as one creamy ribbon that is thick in the middle and tapers at the ends.
            const int beads = 140;
            for (int i = 0; i < beads; i++)
            {
                var t = i / (float)(beads - 1);
                var bead = Instantiate(milkDropPrefab, transform);
                bead.transform.localPosition = SwirlPoint(t * 540f, t);
                bead.transform.localScale = Vector3.one * cubeSize * Mathf.Lerp(0.25f, 0.85f, Mathf.Sin(t * Mathf.PI));
                ribbon.Add(bead.transform);
            }
        }

        Vector3 SwirlPoint(float angleDeg, float height01)
        {
            var a = angleDeg * Mathf.Deg2Rad;
            return new Vector3(
                Mathf.Sin(a) * radius,
                axisDepth + Mathf.Cos(a) * radius,
                Mathf.Lerp(-halfHeight, halfHeight, height01));
        }

        void Update()
        {
            // The ribbon slowly turns even when idle or paused, so the bottle always looks alive.
            for (int i = 0; i < ribbon.Count; i++)
            {
                var t = i / (float)(ribbon.Count - 1);
                ribbon[i].localPosition = SwirlPoint(t * 540f + Time.time * 40f, t);
            }

            UpdateSplashes(Time.deltaTime);

            if (!IsRunning) return;

            var dt = Time.deltaTime;
            elapsed += dt;

            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                SpawnPiece();
                spawnTimer = spawnInterval * Random.Range(0.75f, 1.25f);
            }

            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var p = pieces[i];
                p.Height += dt / riseSeconds;
                p.Angle += spinDegreesPerSecond * dt;
                p.T.localPosition = SwirlPoint(p.Angle, p.Height);
                p.T.localRotation *= Quaternion.Euler(p.Spin * dt, p.Spin * 0.6f * dt, 0f);
                if (p.Height >= 1.05f)
                {
                    Destroy(p.T.gameObject);
                    pieces.RemoveAt(i);
                }
            }

            HandleTap();

            if (elapsed >= duration)
            {
                foreach (var p in pieces) Destroy(p.T.gameObject);
                pieces.Clear();
                PopScanAR.Audio.Sfx.Play(score >= targetScore ? "win" : "lose");
                Finish(score, score >= targetScore);
            }
        }

        void SpawnPiece()
        {
            var golden = goldenPrefab != null && Random.value < goldenChance;
            var prefab = golden ? goldenPrefab : caramelPrefab;
            if (prefab == null) return;

            var go = Instantiate(prefab, transform);
            go.transform.localScale = Vector3.one * cubeSize * (golden ? 1.15f : 1f);
            go.transform.localRotation = Random.rotation;
            var piece = new Piece
            {
                T = go.transform,
                Angle = Random.Range(0f, 360f),
                Height = 0f,
                Spin = Random.Range(60f, 160f),
                Points = golden ? 3 : 1
            };
            go.transform.localPosition = SwirlPoint(piece.Angle, 0f);
            pieces.Add(piece);
        }

        void HandleTap()
        {
            var pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame || cam == null) return;

            var ray = cam.ScreenPointToRay(pointer.position.ReadValue());
            // Generous hit test: closest piece to the ray within about two cube sizes (moving targets, fingers are big).
            Piece best = null;
            var bestDist = cubeSize * 2f;
            foreach (var p in pieces)
            {
                var d = Vector3.Cross(ray.direction, p.T.position - ray.origin).magnitude;
                if (d < bestDist) { best = p; bestDist = d; }
            }
            if (best == null)
            {
                Debug.Log($"[PopScanAR] Tap missed ({pieces.Count} pieces in play)");
                return;
            }

            score += best.Points;
            Debug.Log($"[PopScanAR] Caught +{best.Points} → score {score}");
            if (Time.time - lastCatchTime > 1.2f) streak = 0;
            if (best.Points > 1) PopScanAR.Audio.Sfx.PlayVaried("bonus", 0.8f); else PopScanAR.Audio.Sfx.PlayCombo("splash", ++streak, 0.8f);
            lastCatchTime = Time.time;
            if (best.Points > 1) PopScanAR.Audio.Haptics.Medium(); else PopScanAR.Audio.Haptics.Light();
            SpawnSplash(best.T.position, best.Points > 1 ? 10 : 6);
            Destroy(best.T.gameObject);
            pieces.Remove(best);
        }

        void SpawnSplash(Vector3 worldPos, int count)
        {
            if (milkDropPrefab == null) return;
            for (int i = 0; i < count; i++)
            {
                var drop = Instantiate(milkDropPrefab, transform);
                drop.transform.position = worldPos;
                var s = cubeSize * Random.Range(0.25f, 0.45f);
                drop.transform.localScale = Vector3.one * s;
                splashes.Add(new Splash
                {
                    T = drop.transform,
                    Velocity = Random.onUnitSphere * cubeSize * Random.Range(6f, 10f),
                    StartScale = s
                });
            }
        }

        void UpdateSplashes(float dt)
        {
            for (int i = splashes.Count - 1; i >= 0; i--)
            {
                var s = splashes[i];
                s.Age += dt;
                s.T.position += s.Velocity * dt;
                s.Velocity *= 1f - 4f * dt;
                var k = 1f - s.Age / splashLife;
                if (k <= 0f)
                {
                    Destroy(s.T.gameObject);
                    splashes.RemoveAt(i);
                    continue;
                }
                s.T.localScale = Vector3.one * s.StartScale * k;
            }
        }
    }
}
