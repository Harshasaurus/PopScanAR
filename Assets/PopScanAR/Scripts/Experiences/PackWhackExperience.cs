using System.Collections.Generic;
using UnityEngine;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// WHACK: items pop out of spots on the front of the pack and duck back in. Tap them while they're out.
    /// They stay out for less time as the round goes on; "avoid" items (e.g. burnt chips) cost points.
    /// Config: itemShape, avoidShape, columns, rows, upSeconds, spawnInterval, avoidChance, avoidPenalty,
    /// bonusChance, bonusPoints. Plus PackGameBase keys.
    /// </summary>
    public class PackWhackExperience : PackGameBase
    {
        class Mole
        {
            public Transform T;
            public int Hole;
            public bool Avoid, Bonus, Hit;
            public float Age, Up;
        }

        readonly List<Mole> moles = new();
        readonly List<Vector3> holes = new();
        readonly List<Transform> holeMarks = new();
        float spawnTimer, spawnInterval, upSeconds, avoidChance, bonusChance;
        int bonusPoints, avoidPenalty;
        string shape, avoidShape;

        protected override void OnSetup()
        {
            shape = GetConfig("itemShape", "chip");
            avoidShape = GetConfig("avoidShape", shape);
            spawnInterval = GetConfig("spawnInterval", 0.55f);
            upSeconds = GetConfig("upSeconds", 1.1f);
            avoidChance = GetConfig("avoidChance", 0.15f);
            avoidPenalty = GetConfig("avoidPenalty", 2);
            bonusChance = GetConfig("bonusChance", 0.1f);
            bonusPoints = GetConfig("bonusPoints", 3);

            var cols = Mathf.Clamp(GetConfig("columns", 3), 1, 5);
            var rows = Mathf.Clamp(GetConfig("rows", 3), 1, 5);
            for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                var x = Mathf.Lerp(-W * 0.32f, W * 0.32f, cols == 1 ? 0.5f : c / (float)(cols - 1));
                var z = Mathf.Lerp(-H * 0.32f, H * 0.32f, rows == 1 ? 0.5f : r / (float)(rows - 1));
                var pos = new Vector3(x, 0.002f, z);
                holes.Add(pos);

                // Soft see-through shadow on the pack so players see where things pop from, without hiding the art.
                var mark = SpawnShape("disc", new Color(0f, 0f, 0f, 1f), ItemSize * 0.9f);
                var mr = mark.GetComponent<Renderer>();
                if (mr != null)
                {
                    mr.SetPropertyBlock(null); // drop the solid colour SpawnShape applied
                    mr.sharedMaterial = PackItems.GetMaterial("hole", Color.black, false);
                }
                mark.transform.localPosition = pos;
                mark.transform.localRotation = Quaternion.identity;
                mark.transform.localScale = new Vector3(ItemSize * 0.75f, ItemSize * 0.01f, ItemSize * 0.75f);
                holeMarks.Add(mark.transform);
            }
        }

        protected override void OnGameStart() => spawnTimer = 0f;

        protected override void GameUpdate(float dt)
        {
            var ramp = Mathf.Lerp(1f, 0.55f, Elapsed / Mathf.Max(1f, Duration));
            spawnTimer -= dt;
            if (spawnTimer <= 0f)
            {
                SpawnMole(upSeconds * ramp);
                spawnTimer = spawnInterval * ramp * Random.Range(0.7f, 1.2f);
            }

            for (int i = moles.Count - 1; i >= 0; i--)
            {
                var m = moles[i];
                m.Age += dt;
                // Pop up fast, hover, drop back. Hit ones fly off.
                float height;
                if (m.Hit) height = ItemSize * (1.2f + m.Age * 8f);
                else
                {
                    var k = m.Age / m.Up;
                    height = ItemSize * 1.3f * (k < 0.15f ? k / 0.15f : k > 0.8f ? (1f - k) / 0.2f : 1f);
                    if (k >= 1f) { Destroy(m.T.gameObject); moles.RemoveAt(i); continue; }
                }
                if (m.Hit && m.Age > 0.25f) { Destroy(m.T.gameObject); moles.RemoveAt(i); continue; }
                m.T.localPosition = holes[m.Hole] + new Vector3(0f, Mathf.Max(0f, height), 0f);
                m.T.localRotation = Quaternion.Euler(0f, Time.time * 90f, Mathf.Sin(Time.time * 6f + m.Hole) * 15f);
            }

            if (!TappedThisFrame(out var ray)) return;
            Mole best = null;
            var bestDist = ItemSize * 1.8f;
            foreach (var m in moles)
            {
                if (m.Hit) continue;
                var d = RayDistance(ray, m.T.position);
                if (d < bestDist) { best = m; bestDist = d; }
            }
            if (best == null) { Miss(); return; }

            best.Hit = true;
            best.Age = 0f;
            if (best.Avoid) Penalty(best.T.position, avoidPenalty);
            else Hit(best.T.position, best.Bonus ? bonusPoints : 1, best.Bonus ? BonusColor : SplashColor, best.Bonus);
        }

        void SpawnMole(float up)
        {
            var free = new List<int>();
            for (int i = 0; i < holes.Count; i++)
                if (!moles.Exists(m => m.Hole == i)) free.Add(i);
            if (free.Count == 0) return;

            var roll = Random.value;
            var avoid = roll < avoidChance;
            var bonus = !avoid && roll < avoidChance + bonusChance;
            var color = avoid ? AvoidColor : bonus ? BonusColor : (Random.value < 0.5f ? Color1 : Color2);
            var go = SpawnShape(avoid ? avoidShape : shape, color, ItemSize * (bonus ? 1.25f : 1.05f));
            moles.Add(new Mole { T = go.transform, Hole = free[Random.Range(0, free.Count)], Avoid = avoid, Bonus = bonus, Up = up });
            PopScanAR.Audio.Sfx.Play("tap", 0.25f, 1.6f);
        }

        protected override void OnGameEnd()
        {
            foreach (var m in moles) Destroy(m.T.gameObject);
            moles.Clear();
        }
    }
}
