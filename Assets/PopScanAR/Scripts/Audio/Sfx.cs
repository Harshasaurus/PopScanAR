using System;
using System.Collections.Generic;
using UnityEngine;

namespace PopScanAR.Audio
{
    /// <summary>
    /// Playful cartoon sound effects synthesised at runtime, so the app ships without audio files.
    /// Names: tap, pop, crunch, fizz, splash, snap, bonus, bad, found, lost, count, go, tick, win, lose, whoosh, rattle.
    /// </summary>
    public static class Sfx
    {
        const int Rate = 44100;
        const int Voices = 8;
        static readonly Dictionary<string, AudioClip> clips = new();
        static AudioSource[] sources;
        static int nextVoice;
        static System.Random rng = new(1234);

        public static float Volume = 0.9f;

        // Major-scale steps (semitones) used to make each combo hit sound a note higher.
        static readonly int[] ComboScale = { 0, 2, 4, 5, 7, 9, 11, 12, 14, 16 };

        public static void Play(string name, float volume = 1f, float pitch = 1f)
        {
            if (string.IsNullOrEmpty(name)) return;
            var clip = Get(name);
            if (clip == null) return;
            EnsureSources();
            // Round-robin voices, so a pitched sound never re-pitches one that is still ringing.
            var s = sources[nextVoice];
            nextVoice = (nextVoice + 1) % Voices;
            s.pitch = pitch;
            s.volume = volume * Volume;
            s.clip = clip;
            s.Play();
        }

        /// <summary>Plays with a little random pitch so repeated hits don't sound robotic.</summary>
        public static void PlayVaried(string name, float volume = 1f) =>
            Play(name, volume, UnityEngine.Random.Range(0.94f, 1.07f));

        /// <summary>Hit sound that climbs up a major scale with each consecutive combo hit (1 = first hit).</summary>
        public static void PlayCombo(string name, int combo, float volume = 1f)
        {
            var step = ComboScale[Mathf.Clamp(combo - 1, 0, ComboScale.Length - 1)];
            Play(name, volume, Mathf.Pow(2f, step / 12f) * UnityEngine.Random.Range(0.985f, 1.015f));
        }

        public static AudioClip Get(string name)
        {
            // Unity can destroy cached clips (e.g. leaving play mode in the editor), so re-synthesise those.
            if (clips.TryGetValue(name, out var c) && c != null) return c;
            var data = Synth(name);
            if (data == null) return null;
            c = AudioClip.Create("sfx_" + name, data.Length, 1, Rate, false);
            c.SetData(data, 0);
            clips[name] = c;
            return c;
        }

        static void EnsureSources()
        {
            if (sources != null && sources[0] != null) return;
            if (UnityEngine.Object.FindFirstObjectByType<AudioListener>() == null && Camera.main != null)
                Camera.main.gameObject.AddComponent<AudioListener>();
            var go = new GameObject("PopScanAR Sfx");
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            sources = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                sources[i] = s;
            }
        }

        // ---------- sound design ----------

        const float C5 = 523.25f, E5 = 659.25f, G5 = 783.99f, C6 = 1046.5f, E6 = 1318.5f, G6 = 1568f, C7 = 2093f;

        static float[] Synth(string name)
        {
            switch (name)
            {
                case "tap": return Tap();
                case "pop": return Pop();
                case "splash": return Splash();
                case "crunch": return Crunch();
                case "snap": return Snap();
                case "fizz": return Fizz();
                case "bonus": return Bonus();
                case "bad": return Bad();
                case "found": return Found();
                case "lost": return Lost();
                case "count": return Count();
                case "go": return Go();
                case "tick": return Tick();
                case "win": return Win();
                case "lose": return Lose();
                case "whoosh": return Whoosh();
                case "rattle": return Rattle();
                default: return null;
            }
        }

        /// <summary>Soft bubbly UI click.</summary>
        static float[] Tap()
        {
            var b = Buf(0.07f);
            Add(b, Chirp(850f, 1500f, 0.04f, 0.55f, roundness: 1.2f), 0f);
            Add(b, NoiseBurst(0.006f, 0.25f, 0.9f), 0f);
            return Normalise(b, 0.6f);
        }

        /// <summary>Cartoon "bloop": a fast upward pitch bend with a tiny echo blip.</summary>
        static float[] Pop()
        {
            var b = Buf(0.18f);
            Add(b, Chirp(300f, 1150f, 0.075f, 0.9f, roundness: 1.8f), 0f);
            Add(b, NoiseBurst(0.005f, 0.35f, 0.8f), 0f);
            Add(b, Chirp(1250f, 1900f, 0.035f, 0.35f, roundness: 1.2f), 0.06f);
            return Normalise(b, 0.9f);
        }

        /// <summary>Milky "plop" with droplets flicking off afterwards.</summary>
        static float[] Splash()
        {
            var b = Buf(0.32f);
            Add(b, Chirp(170f, 560f, 0.09f, 0.95f, roundness: 1.4f), 0f);
            Add(b, Noise(0.22f, 0.18f, 0.35f, 14f), 0.01f);
            Add(b, Chirp(720f, 1750f, 0.035f, 0.42f), 0.06f);
            Add(b, Chirp(980f, 2300f, 0.03f, 0.32f), 0.11f);
            Add(b, Chirp(820f, 1950f, 0.032f, 0.26f), 0.16f);
            Add(b, Chirp(1150f, 2600f, 0.025f, 0.18f), 0.21f);
            return Normalise(b, 0.9f);
        }

        /// <summary>Crunchy bite: low thump plus a burst of crackles.</summary>
        static float[] Crunch()
        {
            var b = Buf(0.2f);
            Add(b, Chirp(160f, 60f, 0.09f, 0.7f, roundness: 1.5f), 0f);
            for (int i = 0; i < 9; i++)
                Add(b, NoiseBurst(Rand(0.006f, 0.02f), Rand(0.35f, 0.8f), Rand(0.5f, 0.95f)), Rand(0f, 0.13f));
            return Normalise(b, 0.9f);
        }

        /// <summary>Crisp wafer snap.</summary>
        static float[] Snap()
        {
            var b = Buf(0.12f);
            Add(b, NoiseBurst(0.012f, 1f, 0.97f), 0f);
            Add(b, Chirp(2600f, 1700f, 0.03f, 0.5f), 0f);
            Add(b, Chirp(240f, 110f, 0.06f, 0.6f, roundness: 1.4f), 0.004f);
            Add(b, NoiseBurst(0.008f, 0.5f, 0.95f), 0.025f);
            return Normalise(b, 0.9f);
        }

        /// <summary>Fizzy hiss with tiny bubbles popping in it.</summary>
        static float[] Fizz()
        {
            var b = Buf(0.55f);
            Add(b, Noise(0.5f, 0.3f, 0.9f, 5f, highpass: true), 0f);
            for (int i = 0; i < 18; i++)
            {
                var f = Rand(1600f, 3200f);
                Add(b, Chirp(f, f * 1.5f, 0.015f, Rand(0.12f, 0.3f)), Rand(0f, 0.45f));
            }
            return Normalise(b, 0.8f);
        }

        /// <summary>Sparkly bell arpeggio with a shimmer on top.</summary>
        static float[] Bonus()
        {
            var b = Buf(0.6f);
            var notes = new[] { C6, E6, G6, C7 };
            for (int i = 0; i < notes.Length; i++) Add(b, Bell(notes[i], 0.35f, 0.5f, 10f), i * 0.05f);
            Sparkles(b, 0.12f, 0.45f, 10, 0.15f);
            return Normalise(b, 0.85f);
        }

        /// <summary>Cartoon "bwong" that droops down, for hitting something you shouldn't.</summary>
        static float[] Bad()
        {
            var b = Buf(0.42f);
            Add(b, Wobble(330f, 85f, 0.4f, 0.8f, vibratoHz: 16f, vibratoDepth: 0.06f, grit: 2.2f), 0f);
            Add(b, Chirp(120f, 50f, 0.12f, 0.6f, roundness: 1.5f), 0f);
            return Normalise(b, 0.75f);
        }

        /// <summary>Magical "ta-da": a quick upward swish into a bright chord.</summary>
        static float[] Found()
        {
            var b = Buf(0.75f);
            Add(b, Chirp(500f, 1050f, 0.1f, 0.35f, roundness: 1.3f), 0f);
            Add(b, Bell(C6, 0.6f, 0.35f, 5f), 0.09f);
            Add(b, Bell(E6, 0.6f, 0.28f, 5f), 0.09f);
            Add(b, Bell(G6, 0.6f, 0.25f, 5f), 0.09f);
            Sparkles(b, 0.12f, 0.5f, 6, 0.1f);
            return Normalise(b, 0.75f);
        }

        /// <summary>Soft "uh-oh" when the pack leaves the camera.</summary>
        static float[] Lost()
        {
            var b = Buf(0.45f);
            Add(b, Wobble(G5, G5 * 0.97f, 0.16f, 0.5f, grit: 1.3f), 0f);
            Add(b, Wobble(E5 * 0.9f, E5 * 0.82f, 0.28f, 0.5f, vibratoHz: 6f, vibratoDepth: 0.02f, grit: 1.3f), 0.15f);
            return Normalise(b, 0.55f);
        }

        /// <summary>Wood-block "tock" for the 3-2-1 countdown.</summary>
        static float[] Count()
        {
            var b = Buf(0.12f);
            Add(b, Bell(880f, 0.1f, 0.7f, 45f, partial: 2.4f), 0f);
            Add(b, NoiseBurst(0.004f, 0.3f, 0.9f), 0f);
            return Normalise(b, 0.7f);
        }

        /// <summary>Bright "ding!" chord with a little whoosh into it.</summary>
        static float[] Go()
        {
            var b = Buf(0.7f);
            Add(b, Chirp(700f, 1400f, 0.06f, 0.3f), 0f);
            Add(b, Bell(C6, 0.6f, 0.45f, 5f), 0.05f);
            Add(b, Bell(G6, 0.6f, 0.35f, 5f), 0.05f);
            Add(b, Bell(C7, 0.6f, 0.25f, 6f), 0.05f);
            return Normalise(b, 0.8f);
        }

        /// <summary>Clock tick for the last seconds.</summary>
        static float[] Tick()
        {
            var b = Buf(0.05f);
            Add(b, NoiseBurst(0.004f, 0.5f, 0.95f), 0f);
            Add(b, Bell(2000f, 0.04f, 0.4f, 90f), 0f);
            return Normalise(b, 0.5f);
        }

        /// <summary>Victory fanfare: quick brassy run up into a held, shimmering chord.</summary>
        static float[] Win()
        {
            var b = Buf(1.6f);
            var run = new[] { C5, E5, G5 };
            for (int i = 0; i < run.Length; i++) Add(b, Brass(run[i], 0.13f, 0.5f), i * 0.1f);
            Add(b, Brass(C6, 1.05f, 0.5f, vibrato: true), 0.3f);
            Add(b, Brass(E5, 1.05f, 0.35f, vibrato: true), 0.3f);
            Add(b, Brass(G5, 1.05f, 0.35f, vibrato: true), 0.3f);
            Add(b, Bell(C7, 0.8f, 0.25f, 4f), 0.3f);
            Sparkles(b, 0.35f, 1.2f, 16, 0.12f);
            return Normalise(b, 0.85f);
        }

        /// <summary>Sad trombone: "wah, wah, wah, waaah".</summary>
        static float[] Lose()
        {
            var b = Buf(1.55f);
            var notes = new[] { 392f, 370f, 349.2f };
            for (int i = 0; i < notes.Length; i++)
                Add(b, Wobble(notes[i], notes[i] * 0.97f, 0.26f, 0.5f, grit: 2f, attack: 0.03f), i * 0.28f);
            Add(b, Wobble(329.6f, 300f, 0.7f, 0.55f, vibratoHz: 6f, vibratoDepth: 0.03f, grit: 2f, attack: 0.03f), 0.84f);
            return Normalise(b, 0.7f);
        }

        static float[] Whoosh()
        {
            var b = Buf(0.35f);
            float lp = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                var k = i / (float)b.Length;
                var n = (float)(rng.NextDouble() * 2 - 1);
                lp += (n - lp) * Mathf.Lerp(0.03f, 0.45f, k);
                b[i] = 0.7f * lp * Mathf.Sin(k * Mathf.PI);
            }
            return Normalise(b, 0.7f);
        }

        static float[] Rattle()
        {
            var b = Buf(0.2f);
            for (int i = 0; i < 7; i++)
                Add(b, NoiseBurst(Rand(0.008f, 0.015f), Rand(0.4f, 0.8f), Rand(0.6f, 0.9f)), i * 0.026f + Rand(0f, 0.006f));
            return Normalise(b, 0.6f);
        }

        // ---------- building blocks ----------

        static float[] Buf(float seconds) => new float[Mathf.Max(1, (int)(seconds * Rate))];
        static float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        static void Add(float[] dst, float[] src, float atSeconds)
        {
            var o = (int)(atSeconds * Rate);
            for (int i = 0; i < src.Length && o + i < dst.Length; i++) dst[o + i] += src[i];
        }

        /// <summary>Pitch sweep with a quick attack and decay. roundness &gt; 1 squashes the sine into a fuller, toy-like tone.</summary>
        static float[] Chirp(float f0, float f1, float seconds, float amp, float roundness = 1f)
        {
            var b = Buf(seconds);
            double phase = 0;
            for (int i = 0; i < b.Length; i++)
            {
                var k = i / (float)b.Length;
                var f = f0 * Mathf.Pow(f1 / f0, Mathf.Sqrt(k));
                phase += 2 * Math.PI * f / Rate;
                var s = (float)Math.Sin(phase);
                if (roundness > 1f) s = (float)Math.Tanh(s * roundness) / (float)Math.Tanh(roundness);
                var env = Mathf.Min(1f, i / 40f) * Mathf.Pow(1f - k, 1.6f);
                b[i] = amp * env * s;
            }
            return b;
        }

        /// <summary>Struck bell / chime: fundamental plus a fast-fading inharmonic partial.</summary>
        static float[] Bell(float f, float seconds, float amp, float decay, float partial = 2.76f)
        {
            var b = Buf(seconds);
            for (int i = 0; i < b.Length; i++)
            {
                var t = i / (float)Rate;
                var w = 2f * Mathf.PI * f * t;
                var env = Mathf.Exp(-decay * t) * Mathf.Min(1f, i / 30f) * Mathf.Min(1f, (b.Length - i) / 200f);
                b[i] = amp * env * (Mathf.Sin(w) * 0.75f + Mathf.Sin(w * 2f) * 0.12f + Mathf.Sin(w * partial) * 0.35f * Mathf.Exp(-decay * 2f * t));
            }
            return b;
        }

        /// <summary>Brassy note (soft-clipped sine with harmonics), optional vibrato that fades in.</summary>
        static float[] Brass(float f, float seconds, float amp, bool vibrato = false)
        {
            var b = Buf(seconds);
            double phase = 0;
            for (int i = 0; i < b.Length; i++)
            {
                var t = i / (float)Rate;
                var vib = vibrato ? 1f + 0.012f * Mathf.Sin(2f * Mathf.PI * 5.5f * t) * Mathf.Clamp01(t / 0.25f) : 1f;
                phase += 2 * Math.PI * f * vib / Rate;
                var s = (float)Math.Tanh(Math.Sin(phase) * 2.2) * 0.8f + (float)Math.Sin(phase * 2) * 0.15f;
                var env = Mathf.Clamp01(t / 0.015f) * Mathf.Clamp01((seconds - t) / 0.08f) * (vibrato ? Mathf.Lerp(1f, 0.7f, t / seconds) : 1f);
                b[i] = amp * env * s;
            }
            return b;
        }

        /// <summary>Gliding, gritty cartoon voice (trombone "wah", "bwong").</summary>
        static float[] Wobble(float f0, float f1, float seconds, float amp, float vibratoHz = 0f, float vibratoDepth = 0f, float grit = 1.5f, float attack = 0.01f)
        {
            var b = Buf(seconds);
            double phase = 0;
            for (int i = 0; i < b.Length; i++)
            {
                var t = i / (float)Rate;
                var k = t / seconds;
                var f = Mathf.Lerp(f0, f1, k) * (1f + vibratoDepth * Mathf.Sin(2f * Mathf.PI * vibratoHz * t));
                phase += 2 * Math.PI * f / Rate;
                var s = (float)Math.Tanh(Math.Sin(phase) * grit);
                // "Wah" mouth: brighten then darken by mixing in the 2nd and 3rd harmonics.
                var mouth = Mathf.Sin(Mathf.PI * Mathf.Clamp01(k * 1.4f));
                s = s * 0.75f + mouth * ((float)Math.Sin(phase * 2) * 0.2f + (float)Math.Sin(phase * 3) * 0.1f);
                var env = Mathf.Clamp01(t / attack) * Mathf.Clamp01((seconds - t) / 0.06f);
                b[i] = amp * env * s;
            }
            return b;
        }

        static float[] NoiseBurst(float seconds, float amp, float brightness) => Noise(seconds, amp, brightness, 4f / Mathf.Max(0.001f, seconds), highpass: brightness > 0.9f);

        static float[] Noise(float seconds, float amp, float brightness, float decay, bool highpass = false)
        {
            var b = Buf(seconds);
            float lp = 0f, prev = 0f;
            for (int i = 0; i < b.Length; i++)
            {
                var t = i / (float)Rate;
                var n = (float)(rng.NextDouble() * 2 - 1);
                lp += (n - lp) * Mathf.Clamp01(brightness);
                var v = highpass ? lp - prev : lp;
                prev = lp;
                var env = Mathf.Exp(-decay * t) * Mathf.Min(1f, i / 20f) * Mathf.Min(1f, (b.Length - i) / 40f);
                b[i] = amp * v * env * (highpass ? 2.5f : 1f);
            }
            return b;
        }

        /// <summary>Tiny high glints scattered over a time range.</summary>
        static void Sparkles(float[] b, float from, float to, int count, float amp)
        {
            for (int i = 0; i < count; i++)
            {
                var f = Rand(2800f, 5200f);
                Add(b, Bell(f, 0.08f, amp * Rand(0.5f, 1f), 40f), Rand(from, to));
            }
        }

        static float[] Normalise(float[] b, float peak)
        {
            var max = 0f;
            foreach (var v in b) max = Mathf.Max(max, Mathf.Abs(v));
            if (max > 0f)
                for (int i = 0; i < b.Length; i++) b[i] *= peak / max;
            return b;
        }
    }
}
