using UnityEngine;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// Particle effects for the product games, built in code on top of materials in Resources/PackFX:
    /// crumbs (biscuits, chips, chocolate), splash (milk), fizz bubbles (soda), sparks (zaps, bonuses),
    /// a continuous fizz column for drinks, and a big spray for the shake burst.
    /// One emitter per sprite type per experience; bursts use Emit() so nothing is instantiated per hit.
    /// </summary>
    public class PackFx : MonoBehaviour
    {
        ParticleSystem soft, spark, bubble, ambient;
        float scale = 0.05f; // ~label width in metres

        public static PackFx Create(Transform parent, float labelWidth)
        {
            var go = new GameObject("PackFx");
            go.transform.SetParent(parent, false);
            var fx = go.AddComponent<PackFx>();
            fx.scale = labelWidth;
            fx.soft = fx.Emitter("Soft", "PackFX/Particle", 0.6f);
            fx.spark = fx.Emitter("Spark", "PackFX/ParticleSpark", 0f);
            fx.bubble = fx.Emitter("Bubble", "PackFX/ParticleBubble", -0.15f);
            return fx;
        }

        ParticleSystem Emitter(string name, string material, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity * scale * 8f;
            main.maxParticles = 400;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;

            var col = ps.colorOverLifetime; col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            var size = ps.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.35f));

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            var mat = Resources.Load<Material>(material);
            if (mat != null) r.sharedMaterial = mat;
            return ps;
        }

        void Burst(ParticleSystem ps, Vector3 pos, Color color, int count, float speed, float size, float life, Vector3 bias)
        {
            if (ps == null) return;
            var p = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                p.position = pos;
                p.velocity = (Random.onUnitSphere + bias) * speed * Random.Range(0.5f, 1.2f);
                p.startColor = Color.Lerp(color, Color.white, Random.value * 0.25f);
                p.startSize = size * 2.2f * Random.Range(0.6f, 1.3f); // sizes are tuned per label width; x2.2 reads well on a phone
                p.startLifetime = life * Random.Range(0.7f, 1.2f);
                p.rotation = Random.Range(0f, 360f);
                ps.Emit(p, 1);
            }
        }

        // ---------- effects ----------

        /// <summary>Hit effect chosen by the product: crumbs | splash | bubbles | sparks.</summary>
        public void Hit(string kind, Vector3 pos, Color color, bool bonus)
        {
            var s = scale;
            switch (kind)
            {
                case "crumbs":
                    Burst(soft, pos, color, bonus ? 22 : 14, s * 2.2f, s * 0.07f, 0.6f, Vector3.up * 0.6f);
                    break;
                case "splash":
                    Burst(soft, pos, color, bonus ? 26 : 18, s * 2.6f, s * 0.08f, 0.55f, Vector3.up * 0.9f);
                    break;
                case "bubbles":
                    Burst(bubble, pos, color, bonus ? 18 : 10, s * 1.6f, s * 0.09f, 0.8f, Vector3.up * 0.5f);
                    Burst(soft, pos, color, 8, s * 2f, s * 0.05f, 0.4f, Vector3.zero);
                    break;
                case "sparks":
                    Burst(spark, pos, new Color(1f, 0.95f, 0.5f), bonus ? 16 : 10, s * 2.4f, s * 0.12f, 0.45f, Vector3.zero);
                    Burst(soft, pos, color, 12, s * 1.8f, s * 0.08f, 0.5f, Vector3.zero); // goo
                    break;
                default:
                    Burst(soft, pos, color, 10, s * 2f, s * 0.07f, 0.5f, Vector3.zero);
                    break;
            }
            if (bonus) Burst(spark, pos, new Color(1f, 0.85f, 0.3f), 10, s * 3f, s * 0.14f, 0.55f, Vector3.up * 0.3f);
        }

        /// <summary>Penalty: a pale pop ring (popping a soap bubble, grabbing a burnt chip).</summary>
        public void Penalty(Vector3 pos, Color color)
        {
            Burst(bubble, pos, Color.white, 10, scale * 2.2f, scale * 0.07f, 0.45f, Vector3.zero);
            Burst(soft, pos, color, 10, scale * 1.4f, scale * 0.06f, 0.5f, Vector3.zero);
        }

        /// <summary>The shake burst: a geyser of drink spray and foam from the top of the bottle.</summary>
        public void Spray(Vector3 pos, Vector3 up, Color drink)
        {
            Burst(soft, pos, drink, 160, scale * 6f, scale * 0.12f, 1.2f, up * 1.8f);
            Burst(bubble, pos, Color.Lerp(drink, Color.white, 0.6f), 80, scale * 4f, scale * 0.1f, 1.5f, up * 1.5f);
            Burst(spark, pos, Color.white, 20, scale * 4f, scale * 0.1f, 0.6f, up);
        }

        /// <summary>Continuous fizz rising around a drink. Call with null to stop.</summary>
        public void Fizz(Color? color, Vector3 localCentre, float width, float height, float rate)
        {
            if (color == null)
            {
                if (ambient != null) ambient.Stop();
                return;
            }
            if (ambient == null)
            {
                ambient = Emitter("Fizz", "PackFX/ParticleBubble", -0.05f);
                var main = ambient.main; main.loop = true; main.simulationSpace = ParticleSystemSimulationSpace.Local;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(height * 0.6f, height * 1.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(scale * 0.03f, scale * 0.08f);
                var shape = ambient.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box;
                // Box emitters shoot along their local +Z, which is "up the label" in tracked-image space.
                shape.scale = new Vector3(width, scale * 0.2f, height * 0.6f);
                var noise = ambient.noise; noise.enabled = true; noise.strength = scale * 0.4f; noise.frequency = 1.5f;
            }
            ambient.transform.localPosition = localCentre;
            var m = ambient.main; m.startColor = new ParticleSystem.MinMaxGradient(color.Value, Color.white);
            var em = ambient.emission; em.enabled = true; em.rateOverTime = rate;
            if (!ambient.isPlaying) ambient.Play();
        }
    }
}
