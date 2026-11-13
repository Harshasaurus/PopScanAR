using System.Collections.Generic;
using PopScanAR.Audio;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PopScanAR.Experiences
{
    /// <summary>
    /// Shared "game feel" for the product mini-games: brand-coloured primitive items, a 3-2-1-Go countdown,
    /// combo multiplier, floating score popups, splashes, last-seconds ticking, sounds and haptics.
    /// Subclasses implement OnGameStart / GameUpdate and call Hit()/Penalty()/Miss().
    ///
    /// Common config keys: duration, targetScore, itemColor, itemColor2, bonusColor, avoidColor, splashColor,
    /// itemScale, sfxHit (pop|crunch|fizz|splash|snap), packDepth.
    /// </summary>
    public abstract class PackGameBase : ExperienceBase
    {
        [Tooltip("Primitive parts in this order: cube, sphere, cylinder, capsule (assigned by the setup menu).")]
        [SerializeField] protected GameObject[] parts = new GameObject[4];

        protected float W, H, ItemSize, Depth, Elapsed;
        protected Color Color1, Color2, BonusColor, AvoidColor, SplashColor;
        protected Camera Cam;
        protected string HitSound;
        protected PackFx Fx;
        string fxKind;

        float duration, countdown = -1f, lastHitTime = -10f;
        int score, targetScore, combo, lastTickSecond = -1;
        bool started;
        MaterialPropertyBlock block;

        class Splash { public Transform T; public Vector3 V; public float Age, Scale; }
        class Popup { public Transform T; public TextMesh Text; public float Age; public Vector3 Start; }

        readonly List<Splash> splashes = new();
        readonly List<Popup> popups = new();
        static Font popupFont;

        public override int Score => score;
        public override float Duration => duration;
        public override float TimeRemaining => Mathf.Max(0f, duration - Elapsed);
        protected int Combo => combo;
        protected bool GameRunning => IsRunning && started;

        protected sealed override void OnInitialise()
        {
            block = new MaterialPropertyBlock();
            duration = GetConfig("duration", 20f);
            targetScore = GetConfig("targetScore", 20);
            Color1 = GetConfigColor("itemColor", new Color(0.24f, 0.35f, 1f));
            Color2 = GetConfigColor("itemColor2", Color1);
            BonusColor = GetConfigColor("bonusColor", new Color(1f, 0.8f, 0.2f));
            AvoidColor = GetConfigColor("avoidColor", new Color(0.3f, 0.3f, 0.3f));
            SplashColor = GetConfigColor("splashColor", Color.white);
            HitSound = GetConfig("sfxHit", "pop");

            W = Mathf.Max(0.02f, ImageSize.x);
            H = Mathf.Max(0.02f, ImageSize.y);
            Depth = GetConfig("packDepth", 0f) * W;
            ItemSize = W * GetConfig("itemScale", 0.2f);

            Fx = PackFx.Create(transform, W);
            fxKind = GetConfig("fx", "crumbs");
            OnSetup();

            // Drinks fizz continuously around the bottle/can.
            if (!string.IsNullOrEmpty(GetConfig<string>("fizzColor", null)))
                Fx.Fizz(GetConfigColor("fizzColor", Color.white), new Vector3(0f, W * 0.15f - Depth * 0.5f, -H * 0.3f), W * 0.9f, H, GetConfig("fizzRate", 22f));
        }

        protected override void OnBegin()
        {
            Cam = Camera.main;
            countdown = 3f;
            Sfx.Play("count");
            ShowPopup("3", Vector3.up * H * 0.1f, Color.white, 2.2f);
        }

        protected override void OnPause() => Sfx.Play("lost", 0.6f);
        protected override void OnResume() => Sfx.Play("found", 0.6f);

        // ---------- subclass hooks ----------

        protected virtual void OnSetup() { }
        protected abstract void OnGameStart();
        protected abstract void GameUpdate(float dt);
        protected virtual void OnGameEnd() { }
        protected virtual void IdleUpdate(float dt) { }

        // ---------- loop ----------

        void Update()
        {
            var dt = Time.deltaTime;
            IdleUpdate(dt);
            UpdateSplashes(dt);
            UpdatePopups(dt);
            if (!IsRunning) return;

            if (!started)
            {
                var before = Mathf.CeilToInt(countdown);
                countdown -= dt;
                var after = Mathf.CeilToInt(countdown);
                if (countdown <= 0f)
                {
                    started = true;
                    Sfx.Play("go");
                    Haptics.Medium();
                    ShowPopup("Go!", Vector3.up * H * 0.1f, new Color(1f, 0.85f, 0.3f), 2.6f);
                    OnGameStart();
                }
                else if (after != before)
                {
                    Sfx.Play("count");
                    ShowPopup(after.ToString(), Vector3.up * H * 0.1f, Color.white, 2.2f);
                }
                return;
            }

            Elapsed += dt;
            GameUpdate(dt);

            var left = Mathf.CeilToInt(duration - Elapsed);
            if (left <= 5 && left > 0 && left != lastTickSecond)
            {
                lastTickSecond = left;
                Sfx.Play("tick", 0.8f, 1f + (5 - left) * 0.08f);
            }

            if (Elapsed >= duration)
            {
                OnGameEnd();
                var won = score >= targetScore;
                Sfx.Play(won ? "win" : "lose");
                if (won) Haptics.Heavy();
                Finish(score, won);
            }
        }

        // ---------- scoring ----------

        /// <summary>Award points with the combo multiplier. Returns the points actually given.</summary>
        protected int Hit(Vector3 worldPos, int basePoints, Color splashColor, bool bonus = false)
        {
            combo = Time.time - lastHitTime < 1.2f ? combo + 1 : 1;
            lastHitTime = Time.time;
            var mult = Mathf.Min(3, 1 + combo / 5);
            var pts = basePoints * mult;
            score += pts;

            // Quick successive hits climb up a musical scale, so streaks sound (and feel) rewarding.
            if (bonus) Sfx.PlayVaried("bonus", 0.9f); else Sfx.PlayCombo(HitSound, combo, 0.8f);
            if (bonus) Haptics.Medium(); else Haptics.Light();
            Fx.Hit(fxKind, worldPos, splashColor, bonus);

            var label = mult > 1 ? $"+{pts}  x{mult}" : $"+{pts}";
            ShowPopupWorld(label, worldPos, bonus ? BonusColor : Color.white, bonus ? 1.6f : 1.1f);
            if (combo == 5 || combo == 10) Sfx.Play("bonus", 0.6f, 1.3f);
            return pts;
        }

        protected void Penalty(Vector3 worldPos, int points)
        {
            combo = 0;
            score = Mathf.Max(0, score - points);
            Sfx.Play("bad");
            Haptics.Medium();
            Fx.Penalty(worldPos, AvoidColor);
            ShowPopupWorld($"-{points}", worldPos, new Color(1f, 0.35f, 0.3f), 1.3f);
        }

        protected void Miss()
        {
            combo = 0;
            Sfx.Play("tap", 0.4f);
        }

        // ---------- input helpers ----------

        protected bool TappedThisFrame(out Ray ray)
        {
            ray = default;
            var p = Pointer.current;
            if (p == null || !p.press.wasPressedThisFrame || Cam == null) return false;
            ray = Cam.ScreenPointToRay(p.position.ReadValue());
            return true;
        }

        protected static float RayDistance(Ray ray, Vector3 point) =>
            Vector3.Cross(ray.direction, point - ray.origin).magnitude;

        // ---------- visuals ----------

        protected GameObject SpawnShape(string shapeName, Color color, float size)
        {
            // Real product pieces (biscuit, chunk, wafer finger, chip, noodle, drop, fizz, soap bubble, germ).
            if (PackItems.Supports(shapeName))
                return PackItems.Create(shapeName, color, size, transform, bonus: color == BonusColor);

            int index; Vector3 scale;
            switch (shapeName)
            {
                case "sphere": index = 1; scale = Vector3.one; break;
                case "drop": index = 1; scale = new Vector3(0.8f, 0.8f, 1.15f); break;
                case "chip": index = 1; scale = new Vector3(1.1f, 0.22f, 0.85f); break;
                case "chunk": index = 0; scale = new Vector3(1f, 0.45f, 1f); break;
                case "bar": index = 0; scale = new Vector3(0.35f, 0.3f, 1.4f); break;
                case "biscuit": index = 0; scale = new Vector3(1.2f, 0.18f, 0.85f); break;
                case "capsule": index = 3; scale = new Vector3(0.35f, 0.6f, 0.35f); break;
                case "disc": index = 2; scale = new Vector3(1f, 0.12f, 1f); break;
                default: index = 0; scale = Vector3.one; break;
            }

            var prefab = parts != null && index < parts.Length ? parts[index] : null;
            GameObject go;
            if (prefab != null) go = Instantiate(prefab, transform);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
            }
            go.transform.localScale = scale * size;
            Tint(go, color);
            return go;
        }

        protected void Tint(GameObject go, Color color)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            // Product pieces carry their own textured materials (named "kind|colour"); don't flatten them.
            if (r.sharedMaterial != null && r.sharedMaterial.name.Contains("|")) return;
            r.GetPropertyBlock(block);
            block.SetColor("_BaseColor", color);
            block.SetColor("_Color", color);
            r.SetPropertyBlock(block);
        }

        protected void SpawnSplash(Vector3 worldPos, Color c, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var s = ItemSize * Random.Range(0.18f, 0.38f);
                var drop = SpawnShape("sphere", c, s);
                drop.transform.position = worldPos;
                splashes.Add(new Splash { T = drop.transform, V = Random.onUnitSphere * ItemSize * Random.Range(6f, 10f), Scale = s });
            }
        }

        void UpdateSplashes(float dt)
        {
            for (int i = splashes.Count - 1; i >= 0; i--)
            {
                var s = splashes[i];
                s.Age += dt;
                s.T.position += s.V * dt;
                s.V *= 1f - 4f * dt;
                var k = 1f - s.Age / 0.45f;
                if (k <= 0f) { Destroy(s.T.gameObject); splashes.RemoveAt(i); continue; }
                s.T.localScale = Vector3.one * s.Scale * k;
            }
        }

        protected void ShowPopupWorld(string text, Vector3 worldPos, Color color, float scale) =>
            ShowPopup(text, transform.InverseTransformPoint(worldPos), color, scale);

        /// <summary>Floating text that rises and fades, always facing the camera.</summary>
        protected void ShowPopup(string text, Vector3 localPos, Color color, float scale)
        {
            if (popupFont == null) popupFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var go = new GameObject("Popup");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = localPos + Vector3.up * W * 0.15f;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = popupFont;
            tm.fontSize = 64;
            tm.characterSize = W * 0.012f * scale;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontStyle = FontStyle.Bold;
            tm.color = color;
            go.GetComponent<MeshRenderer>().sharedMaterial = popupFont.material;
            popups.Add(new Popup { T = go.transform, Text = tm, Start = go.transform.localPosition });
        }

        void UpdatePopups(float dt)
        {
            var cam = Cam != null ? Cam : Camera.main;
            for (int i = popups.Count - 1; i >= 0; i--)
            {
                var p = popups[i];
                p.Age += dt;
                var k = p.Age / 0.8f;
                if (k >= 1f) { Destroy(p.T.gameObject); popups.RemoveAt(i); continue; }
                p.T.localPosition = p.Start + new Vector3(0f, 0f, H * 0.35f * k);
                if (cam != null) p.T.rotation = Quaternion.LookRotation(p.T.position - cam.transform.position, cam.transform.up);
                var c = p.Text.color;
                c.a = 1f - k * k;
                p.Text.color = c;
            }
        }
    }
}
