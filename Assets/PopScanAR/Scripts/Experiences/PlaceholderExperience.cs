using UnityEngine;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// Stand-in experience used to prove the scan → JSON → spawn pipeline before the real
    /// mini-games exist. Draws a coloured slab over the image and a bobbing marker, then
    /// finishes after "duration" seconds (from the campaign config).
    /// </summary>
    public class PlaceholderExperience : ExperienceBase
    {
        Transform marker;
        float elapsed;
        float duration;

        public override int Score => Mathf.FloorToInt(elapsed);
        public override float Duration => duration;
        public override float TimeRemaining => Mathf.Max(0f, duration - elapsed);

        protected override void OnInitialise()
        {
            duration = GetConfig("duration", 10f);
            var colour = GetConfigColor("accent", new Color(0.24f, 0.35f, 1f));

            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(slab.GetComponent<Collider>());
            slab.transform.SetParent(transform, false);
            slab.transform.localScale = new Vector3(ImageSize.x, 0.004f, ImageSize.y);
            slab.transform.localPosition = new Vector3(0f, 0.002f, 0f);
            Tint(slab, new Color(colour.r, colour.g, colour.b, 1f));

            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(transform, false);
            var size = Mathf.Min(ImageSize.x, ImageSize.y) * 0.3f;
            ball.transform.localScale = Vector3.one * size;
            Tint(ball, new Color(1f, 0.69f, 0.6f));
            marker = ball.transform;
        }

        void Update()
        {
            if (marker == null) return;
            var h = Mathf.Min(ImageSize.x, ImageSize.y);
            var t = Time.time;
            marker.localPosition = new Vector3(0f, h * (0.35f + 0.1f * Mathf.Sin(t * 4f)), 0f);

            if (!IsRunning) return;
            elapsed += Time.deltaTime;
            if (elapsed >= duration) Finish(score: Score, earnedReward: true);
        }

        static void Tint(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            r.material.color = c;
        }
    }
}
