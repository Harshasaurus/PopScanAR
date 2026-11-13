using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// SLICE: items are tossed up from the pack; swipe through them to snap them in two.
    /// Slicing several in one swipe gives a combo. Avoid items cost points.
    /// Config: itemShape, avoidShape, spawnInterval, travelSeconds, avoidChance, avoidPenalty, bonusChance, bonusPoints.
    /// </summary>
    public class PackSliceExperience : PackGameBase
    {
        class Item
        {
            public Transform T;
            public Vector3 Start, Velocity;
            public float Age, Life, Spin;
            public bool Avoid, Bonus;
            public Color Color;
            public string Shape;
        }

        class Half
        {
            public Transform T;
            public Vector3 Velocity;
            public float Age;
        }

        readonly List<Item> items = new();
        readonly List<Half> halves = new();
        readonly List<Transform> trail = new();
        float spawnTimer, spawnInterval, travel, avoidChance, bonusChance;
        int avoidPenalty, bonusPoints, slicedThisSwipe;
        string shape, avoidShape, bonusShape;
        Vector2 lastPointer;
        bool swiping;

        protected override void OnSetup()
        {
            shape = GetConfig("itemShape", "bar");
            avoidShape = GetConfig("avoidShape", "sphere");
            bonusShape = GetConfig("bonusShape", shape);
            spawnInterval = GetConfig("spawnInterval", 0.6f);
            travel = GetConfig("travelSeconds", 2.4f);
            avoidChance = GetConfig("avoidChance", 0.12f);
            avoidPenalty = GetConfig("avoidPenalty", 2);
            bonusChance = GetConfig("bonusChance", 0.1f);
            bonusPoints = GetConfig("bonusPoints", 3);
        }

        protected override void OnGameStart() => spawnTimer = 0f;

        protected override void GameUpdate(float dt)
        {
            var ramp = Mathf.Lerp(1f, 0.6f, Elapsed / Mathf.Max(1f, Duration));
            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                var burst = Random.value < 0.25f ? 2 : 1;
                for (int b = 0; b < burst; b++) Toss();
                spawnTimer = spawnInterval * ramp * Random.Range(0.8f, 1.2f);
            }

            var apex = travel * 0.45f;
            var g = 2f * H * 1.1f / (apex * apex);
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var it = items[i];
                it.Age += dt;
                if (it.Age >= it.Life) { Destroy(it.T.gameObject); items.RemoveAt(i); continue; }
                it.T.localPosition = it.Start + it.Velocity * it.Age + new Vector3(0f, 0f, -0.5f * g * it.Age * it.Age);
                it.T.localRotation *= Quaternion.Euler(it.Spin * dt, 0f, it.Spin * 0.7f * dt);
            }

            for (int i = halves.Count - 1; i >= 0; i--)
            {
                var h = halves[i];
                h.Age += dt;
                if (h.Age > 0.7f) { Destroy(h.T.gameObject); halves.RemoveAt(i); continue; }
                h.Velocity += new Vector3(0f, 0f, -g * dt);
                h.T.localPosition += h.Velocity * dt;
                h.T.localRotation *= Quaternion.Euler(400f * dt, 0f, 200f * dt);
            }

            HandleSwipe();
        }

        void Toss()
        {
            var roll = Random.value;
            var avoid = roll < avoidChance;
            var bonus = !avoid && roll < avoidChance + bonusChance;
            var color = avoid ? AvoidColor : bonus ? BonusColor : (Random.value < 0.5f ? Color1 : Color2);
            var kind = avoid ? avoidShape : bonus ? bonusShape : shape;
            var go = SpawnShape(kind, color, ItemSize * (bonus ? 1.1f : 1f));
            go.transform.localRotation = Random.rotation;
            var apex = travel * 0.45f;
            items.Add(new Item
            {
                T = go.transform,
                Start = new Vector3(Random.Range(-W * 0.4f, W * 0.4f), W * 0.15f, -H * 0.3f),
                Velocity = new Vector3(Random.Range(-W, W) * 0.5f / travel, Random.Range(0f, W * 0.4f) / travel, 2f * H * 1.1f / apex),
                Life = travel, Spin = Random.Range(90f, 240f), Avoid = avoid, Bonus = bonus, Color = color, Shape = kind
            });
            PopScanAR.Audio.Sfx.Play("whoosh", 0.35f, Random.Range(1.1f, 1.4f));
        }

        void HandleSwipe()
        {
            var p = Pointer.current;
            if (p == null || Cam == null) return;
            var pos = p.position.ReadValue();

            if (p.press.wasPressedThisFrame) { swiping = true; slicedThisSwipe = 0; lastPointer = pos; return; }
            if (!p.press.isPressed)
            {
                if (swiping && slicedThisSwipe == 0) Miss();
                swiping = false;
                return;
            }
            if (!swiping) return;

            // Sample along the finger's path this frame so fast swipes don't skip items.
            var steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(lastPointer, pos) / 12f), 1, 12);
            for (int s = 1; s <= steps; s++)
            {
                var ray = Cam.ScreenPointToRay(Vector2.Lerp(lastPointer, pos, s / (float)steps));
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    var it = items[i];
                    if (RayDistance(ray, it.T.position) > ItemSize * 1.3f) continue;
                    Slice(it, (pos - lastPointer).normalized);
                    items.RemoveAt(i);
                }
            }
            lastPointer = pos;
        }

        void Slice(Item it, Vector2 dir)
        {
            slicedThisSwipe++;
            if (it.Avoid) Penalty(it.T.position, avoidPenalty);
            else
            {
                var pts = (it.Bonus ? bonusPoints : 1) + (slicedThisSwipe >= 2 ? 1 : 0); // multi-slice bonus
                Hit(it.T.position, pts, it.Bonus ? BonusColor : SplashColor, it.Bonus);
                if (slicedThisSwipe >= 2) PopScanAR.Audio.Sfx.Play("bonus", 0.5f, 1.2f + slicedThisSwipe * 0.1f);
            }

            // Two halves fly apart across the swipe direction.
            var side = new Vector3(-dir.y, 0f, dir.x).normalized;
            if (side == Vector3.zero) side = Vector3.right;
            for (int s = -1; s <= 1; s += 2)
            {
                GameObject half;
                if (it.Shape == "kitkat2" || it.Shape == "kitkatwrapped")
                {
                    // "Have a break": the bar snaps into two separate fingers.
                    half = SpawnShape("kitkatfinger", Color.white, it.T.localScale.x);
                    var fingerSide = it.T.TransformDirection(Vector3.right) * s;
                    half.transform.position = it.T.position + fingerSide * it.T.lossyScale.x * 0.2f;
                    half.transform.rotation = it.T.rotation;
                }
                else
                {
                    half = Instantiate(it.T.gameObject, transform);
                    half.transform.localPosition = it.T.localPosition + side * s * ItemSize * 0.3f;
                    half.transform.localRotation = it.T.localRotation;
                    half.transform.localScale = Vector3.Scale(it.T.localScale, new Vector3(1f, 1f, 0.5f));
                    Tint(half, it.Color);
                }
                halves.Add(new Half { T = half.transform, Velocity = side * s * W * 0.8f + new Vector3(0f, 0f, H * 0.6f) });
            }
            if (it.Shape == "kitkat2" || it.Shape == "kitkatwrapped") PopScanAR.Audio.Sfx.Play("snap", 0.9f, 0.9f);
            Destroy(it.T.gameObject);
        }

        protected override void OnGameEnd()
        {
            foreach (var it in items) Destroy(it.T.gameObject);
            items.Clear();
        }
    }
}
