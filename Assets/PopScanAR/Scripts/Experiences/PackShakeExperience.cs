using System.Collections.Generic;
using PopScanAR.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// SHAKE: two phases.
    ///  1. Shake the phone to build pressure (a fizz column rises inside a gauge next to the bottle).
    ///     Taps also add a little pressure, so it works without an accelerometer.
    ///  2. When the gauge is full the drink BURSTS: a fountain of bubbles to pop for the rest of the time.
    /// Faster shaking = earlier burst = more time to pop = higher score.
    /// Config: shakeTarget (seconds of good shaking), burstInterval, itemShape, bonusChance, bonusPoints. Plus PackGameBase keys.
    /// </summary>
    public class PackShakeExperience : PackGameBase
    {
        class Bubble
        {
            public Transform T;
            public Vector3 Start, Velocity;
            public float Age, Life;
            public bool Bonus;
        }

        readonly List<Bubble> bubbles = new();
        readonly List<Transform> gauge = new();
        float pressure, shakeTarget, burstInterval, spawnTimer, bonusChance, rattleTimer;
        int bonusPoints;
        bool burst;
        Vector3 lastAccel;
        string shape, bonusShape;
        Transform tubeLiquid, tubeFoam;
        float tubeLen, tubeRadius;

        public float Pressure01 => Mathf.Clamp01(pressure / shakeTarget);

        protected override void OnSetup()
        {
            shakeTarget = GetConfig("shakeTarget", 3.5f);
            burstInterval = GetConfig("burstInterval", 0.18f);
            shape = GetConfig("itemShape", "sphere");
            bonusShape = GetConfig("bonusShape", shape);
            bonusChance = GetConfig("bonusChance", 0.1f);
            bonusPoints = GetConfig("bonusPoints", 3);
            BuildTube();
            UpdateGauge();
        }

        /// <summary>Pressure gauge: a glass tube beside the bottle that fills with the drink, with a foam head.</summary>
        void BuildTube()
        {
            tubeLen = H * 0.9f;
            tubeRadius = W * 0.11f;
            var drink = GetConfigColor("sprayColor", GetConfigColor("fizzColor", Color1));
            var root = new GameObject("PressureTube").transform;
            root.SetParent(transform, false);
            root.localPosition = new Vector3(W * 0.78f, W * 0.12f, 0f);
            root.localRotation = Quaternion.Euler(90f, 0f, 0f); // primitive Y axis -> up the label (+Z)
            gauge.Add(root);

            GameObject Prim(PrimitiveType t, Material m)
            {
                var g = GameObject.CreatePrimitive(t);
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root, false);
                var r = g.GetComponent<Renderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return g;
            }

            var liquid = Prim(PrimitiveType.Cylinder, PackItems.GetMaterial("liquid", drink, false));
            tubeLiquid = liquid.transform;
            var foam = Prim(PrimitiveType.Sphere, PackItems.GetMaterial("drop", new Color(1f, 0.98f, 0.94f), false));
            tubeFoam = foam.transform;
            var glass = Prim(PrimitiveType.Capsule, PackItems.GetMaterial("glass", Color.white, false));
            glass.transform.localScale = new Vector3(tubeRadius * 2.4f, tubeLen * 0.5f + tubeRadius, tubeRadius * 2.4f);
        }

        protected override void OnGameStart()
        {
            if (Accelerometer.current != null && !Accelerometer.current.enabled)
                InputSystem.EnableDevice(Accelerometer.current);
            lastAccel = Accelerometer.current != null ? Accelerometer.current.acceleration.ReadValue() : Vector3.zero;
            ShowPopup("Shake it!", Vector3.up * H * 0.1f + Vector3.forward * H * 0.3f, new Color(1f, 0.9f, 0.4f), 2f);
        }

        protected override void GameUpdate(float dt)
        {
            if (!burst) BuildPressure(dt);
            else BurstUpdate(dt);
        }

        void BuildPressure(float dt)
        {
            var shake = 0f;
            if (Accelerometer.current != null)
            {
                var a = Accelerometer.current.acceleration.ReadValue();
                shake = (a - lastAccel).magnitude / Mathf.Max(dt, 0.001f); // jerk, in g per second
                lastAccel = a;
            }

            // ~1 g/s of jerk counts as gentle movement; strong shaking is 10+.
            if (shake > 4f) pressure += dt * Mathf.Clamp(shake / 10f, 0.4f, 1.6f);
            if (TappedThisFrame(out _)) pressure += 0.12f;

            rattleTimer -= dt;
            if (shake > 4f && rattleTimer <= 0f)
            {
                Sfx.Play("rattle", 0.6f, 0.9f + Pressure01 * 0.6f);
                Haptics.Light();
                rattleTimer = 0.12f;
            }

            UpdateGauge();
            // The fizz inside the bottle builds up visibly as you shake.
            Fx.Fizz(GetConfigColor("fizzColor", Color1), new Vector3(0f, W * 0.15f - Depth * 0.5f, -H * 0.3f), W * 0.9f, H,
                12f + Pressure01 * 90f);
            if (Pressure01 >= 1f) Burst();
        }

        void UpdateGauge()
        {
            if (tubeLiquid == null) return;
            // Liquid level rises with pressure, sloshing a little; foam sits on top and bubbles up.
            var level = Mathf.Max(0.04f, Pressure01) * tubeLen;
            var slosh = Mathf.Sin(Time.time * 18f) * tubeRadius * 0.15f * Pressure01;
            tubeLiquid.localScale = new Vector3(tubeRadius * 2f, level * 0.5f, tubeRadius * 2f);
            tubeLiquid.localPosition = new Vector3(0f, -tubeLen * 0.5f + level * 0.5f, 0f);
            var foam = tubeRadius * (1.6f + Pressure01 * 0.8f + slosh / tubeRadius);
            tubeFoam.localScale = new Vector3(tubeRadius * 2.1f, foam, tubeRadius * 2.1f);
            tubeFoam.localPosition = new Vector3(0f, -tubeLen * 0.5f + level, 0f);
        }

        void Burst()
        {
            burst = true;
            Sfx.Play("fizz", 1f);
            // Geyser of drink spray and foam out of the top of the bottle.
            Fx.Spray(transform.TransformPoint(new Vector3(0f, W * 0.15f, H * 0.55f)), transform.forward,
                GetConfigColor("sprayColor", GetConfigColor("fizzColor", Color1)));
            Fx.Fizz(GetConfigColor("fizzColor", Color1), new Vector3(0f, W * 0.15f - Depth * 0.5f, -H * 0.3f), W * 0.9f, H, 40f);
            Sfx.Play("bonus", 0.8f, 0.8f);
            Haptics.Heavy();
            ShowPopup("BURST!", Vector3.up * H * 0.15f + Vector3.forward * H * 0.4f, BonusColor, 2.4f);
            // Early burst bonus: up to +10 for shaking fast.
            var bonus = Mathf.RoundToInt(10f * TimeRemaining / Mathf.Max(1f, Duration));
            if (bonus > 0) Hit(transform.TransformPoint(new Vector3(0f, W * 0.2f, H * 0.5f)), bonus, BonusColor, true);
            foreach (var g in gauge) Destroy(g.gameObject);
            gauge.Clear();
        }

        void BurstUpdate(float dt)
        {
            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                var bonus = Random.value < bonusChance;
                var go = SpawnShape(bonus ? bonusShape : shape, bonus ? BonusColor : (Random.value < 0.5f ? Color1 : Color2),
                    ItemSize * (bonus ? 1.1f : Random.Range(0.75f, 1.2f)));
                if (bonus) go.transform.localRotation = Random.rotation;
                bubbles.Add(new Bubble
                {
                    T = go.transform, Bonus = bonus,
                    Start = new Vector3(Random.Range(-W * 0.1f, W * 0.1f), W * 0.1f, H * 0.5f),
                    Velocity = new Vector3(Random.Range(-W, W) * 0.6f, Random.Range(0f, W * 0.5f), Random.Range(H * 0.8f, H * 1.4f)),
                    Life = Random.Range(1.6f, 2.4f)
                });
                spawnTimer = burstInterval;
            }

            for (int i = bubbles.Count - 1; i >= 0; i--)
            {
                var b = bubbles[i];
                b.Age += dt;
                if (b.Age >= b.Life) { Destroy(b.T.gameObject); bubbles.RemoveAt(i); continue; }
                // Rise, slow down, drift.
                b.T.localPosition = b.Start + b.Velocity * (b.Age - 0.25f * b.Age * b.Age)
                                    + new Vector3(Mathf.Sin(b.Age * 6f + i) * W * 0.04f, 0f, 0f);
                if (b.Bonus) b.T.localRotation *= Quaternion.Euler(220f * dt, 140f * dt, 0f); // caps tumble
            }

            if (!TappedThisFrame(out var ray)) return;
            Bubble best = null;
            var bestDist = ItemSize * 2f;
            foreach (var b in bubbles)
            {
                var d = RayDistance(ray, b.T.position);
                if (d < bestDist) { best = b; bestDist = d; }
            }
            if (best == null) { Miss(); return; }
            Hit(best.T.position, best.Bonus ? bonusPoints : 1, best.Bonus ? BonusColor : SplashColor, best.Bonus);
            Destroy(best.T.gameObject);
            bubbles.Remove(best);
        }

        protected override void OnGameEnd()
        {
            foreach (var b in bubbles) Destroy(b.T.gameObject);
            bubbles.Clear();
        }
    }
}
