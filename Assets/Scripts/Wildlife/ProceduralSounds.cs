namespace GarMonkz.Wildlife
{
    using System;
    using System.Collections.Generic;
    using UnityEngine;

    /// <summary>
    /// Small synthesizer for the ambience + critters: every clip is generated in code (no audio assets). Loops are
    /// made seamless by cross-fading their tail into their head. All clips are mono 22.05 kHz and cached.
    /// </summary>
    public static class ProceduralSounds
    {
        public const int Rate = 22050;
        private static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        private static AudioClip Make(string name, float seconds, bool loop, Action<float[], System.Random> fill)
        {
            if (cache.TryGetValue(name, out var c) && c != null) return c;
            int n = Mathf.CeilToInt(seconds * Rate);
            int xf = loop ? Rate : 0; // 1 s crossfade for loops
            var data = new float[n + xf];
            var rnd = new System.Random(name.GetHashCode());
            fill(data, rnd);
            if (loop)
            {
                for (int i = 0; i < xf; i++) { float t = i / (float)xf; data[i] = data[i] * t + data[n + i] * (1f - t); }
                Array.Resize(ref data, n);
            }
            // normalise to a sane peak
            float peak = 0f; foreach (var s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
            if (peak > 1e-5f) { float k = 0.9f / peak; for (int i = 0; i < data.Length; i++) data[i] *= k; }
            var clip = AudioClip.Create(name, data.Length, 1, Rate, false);
            clip.SetData(data, 0);
            cache[name] = clip;
            return clip;
        }

        private static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);
        private static float Env(float t, float attack, float decay) => t < attack ? t / attack : Mathf.Exp(-(t - attack) / decay);

        // ---------------------------------------------------------------- beds (loops)
        /// <summary>Soft breeze: low-passed noise whose cutoff + level swell in slow gusts.</summary>
        public static AudioClip Wind() => Make("Ambience Wind", 14f, true, (d, r) =>
        {
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float gust = 0.55f + 0.45f * Mathf.Sin(t * 0.45f) * Mathf.Sin(t * 0.17f + 1.3f);
                float a = Mathf.Lerp(0.008f, 0.05f, gust);
                lp += (Noise(r) - lp) * a; lp2 += (lp - lp2) * a;
                d[i] = lp2 * (0.4f + 0.6f * gust) + (lp - lp2) * 0.15f * gust; // a little leafy rustle on top
            }
        });

        /// <summary>Distant ocean: deep brown noise in long swells (two waves per loop).</summary>
        public static AudioClip Ocean() => Make("Ambience Ocean", 12f, true, (d, r) =>
        {
            float b = 0f, lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                b = Mathf.Clamp(b + Noise(r) * 0.02f, -1f, 1f) * 0.999f;
                float swell = Mathf.Pow(0.5f + 0.5f * Mathf.Sin(t / 6f * Mathf.PI * 2f - 1.2f), 2.2f);
                lp += (Noise(r) - lp) * Mathf.Lerp(0.01f, 0.07f, swell);
                d[i] = b * 0.6f + lp * (0.25f + 0.9f * swell);
            }
        });

        /// <summary>Hollow cave room tone (filtered low noise); pitch it down for deeper zones.</summary>
        public static AudioClip CaveTone() => Make("Ambience Cave Tone", 10f, true, (d, r) =>
        {
            float a = 0f, b = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                a += (Noise(r) - a) * 0.012f; b += (a - b) * 0.02f;
                d[i] = b * (0.8f + 0.2f * Mathf.Sin(t * 0.6f)) + 0.15f * Mathf.Sin(t * 2f * Mathf.PI * 48f) * (0.5f + 0.5f * Mathf.Sin(t * 0.3f));
            }
        });

        /// <summary>Crystalline wind hum: glassy partials beating slowly over airy noise.</summary>
        public static AudioClip CrystalHum() => Make("Ambience Crystal Hum", 12f, true, (d, r) =>
        {
            float[] f = { 220f, 331f, 440.7f, 662f, 881.3f, 1324f };
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, s = 0f;
                for (int k = 0; k < f.Length; k++)
                    s += Mathf.Sin(2f * Mathf.PI * f[k] * t + k) * (0.5f + 0.5f * Mathf.Sin(t * (0.21f + k * 0.07f) + k * 1.7f)) / (1f + k * 0.6f);
                lp += (Noise(r) - lp) * 0.06f;
                d[i] = s * 0.35f + lp * (0.4f + 0.3f * Mathf.Sin(t * 0.5f));
            }
        });

        /// <summary>Volcanic rumble: sub-bass noise in heavy swells + a 34 Hz throb.</summary>
        public static AudioClip Rumble() => Make("Ambience Rumble", 10f, true, (d, r) =>
        {
            float a = 0f, b = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                a += (Noise(r) - a) * 0.004f; b += (a - b) * 0.006f;
                float swell = 0.5f + 0.5f * Mathf.Sin(t * 0.9f) * Mathf.Sin(t * 0.37f + 0.5f);
                d[i] = b * 6f * (0.4f + 0.6f * swell) + 0.3f * Mathf.Sin(2f * Mathf.PI * 34f * t) * swell;
            }
        });

        /// <summary>Void resonance: detuned low drones slowly phasing against each other.</summary>
        public static AudioClip VoidDrone() => Make("Ambience Void Drone", 14f, true, (d, r) =>
        {
            float[] f = { 55f, 55.6f, 82.4f, 110.35f, 164.9f };
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate, s = 0f;
                for (int k = 0; k < f.Length; k++) s += Mathf.Sin(2f * Mathf.PI * f[k] * t + Mathf.Sin(t * 0.13f * (k + 1)) * 2f) / (1f + k * 0.8f);
                lp += (Noise(r) - lp) * 0.01f;
                d[i] = s * (0.6f + 0.4f * Mathf.Sin(t * 0.22f)) + lp * 0.8f;
            }
        });

        // ---------------------------------------------------------------- one-shots
        /// <summary>Water drip: a falling-pitch "plink" with a tiny splash.</summary>
        public static AudioClip Drip(int v) => Make("Drip " + v, 0.6f, false, (d, r) =>
        {
            float f0 = 1100f + v * 170f, phase = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float f = Mathf.Lerp(f0, f0 * 0.45f, Mathf.Clamp01(t / 0.05f));
                phase += 2f * Mathf.PI * f / Rate;
                d[i] = Mathf.Sin(phase) * Env(t, 0.002f, 0.07f) + Noise(r) * 0.15f * Env(t, 0.001f, 0.012f)
                     + Mathf.Sin(phase * 0.5f) * 0.3f * Env(Mathf.Max(0, t - 0.09f), 0.01f, 0.12f) * (t > 0.09f ? 1f : 0f); // echo-ish tail
            }
        });

        /// <summary>Calm bird call: 2-5 quick warbled sine sweeps.</summary>
        public static AudioClip Chirp(int v) => Make("Chirp " + v, 1.1f, false, (d, r) =>
        {
            int notes = 2 + v % 4; float phase = 0f;
            float baseF = 2300f + v * 380f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate; float slot = 0.16f; int k = Mathf.FloorToInt(t / slot);
                if (k >= notes) { d[i] = 0f; continue; }
                float lt = t - k * slot;
                float f = baseF * (1f + 0.25f * Mathf.Sin(k * 2.1f + v)) * (1f + 0.35f * Mathf.Sin(lt * 70f)) * (k % 2 == 0 ? 1f + lt * 4f : 1.3f - lt * 3f);
                phase += 2f * Mathf.PI * f / Rate;
                d[i] = Mathf.Sin(phase) * Mathf.Sin(Mathf.Clamp01(lt / 0.11f) * Mathf.PI);
            }
        });

        /// <summary>Lava crackle: a sparse burst of filtered clicks.</summary>
        public static AudioClip Crackle(int v) => Make("Crackle " + v, 0.9f, false, (d, r) =>
        {
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float click = r.NextDouble() < 0.0025 * (1.0 - t) ? Noise(r) * 3f : 0f;
                lp += (click - lp) * 0.35f;
                d[i] = lp + Noise(r) * 0.03f * Env(t, 0.01f, 0.3f);
            }
        });

        /// <summary>Eerie whisper: band-limited breathy noise with syllable-like swells.</summary>
        public static AudioClip Whisper(int v) => Make("Whisper " + v, 1.8f, false, (d, r) =>
        {
            float a = 0f, b = 0f; int syl = 3 + v % 3;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float s = Noise(r); a += (s - a) * 0.25f; b += (a - b) * 0.08f;
                float band = a - b; // crude band-pass ~ 400-2500 Hz
                float env = 0f;
                for (int k = 0; k < syl; k++) { float c = 0.2f + k * 0.38f + v * 0.03f; env += Mathf.Exp(-Mathf.Pow((t - c) / 0.1f, 2f)); }
                d[i] = band * env * (1f - t / 1.8f);
            }
        });

        /// <summary>Bat wing flutter: soft noise flaps at ~13 Hz.</summary>
        public static AudioClip Flutter() => Make("Bat Flutter", 1.4f, false, (d, r) =>
        {
            float lp = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float flap = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 13f * 2f * Mathf.PI)), 6f);
                lp += (Noise(r) - lp) * 0.12f;
                d[i] = lp * flap * Env(t, 0.05f, 0.6f);
            }
        });

        /// <summary>Tiny bat squeak.</summary>
        public static AudioClip Squeak(int v) => Make("Bat Squeak " + v, 0.25f, false, (d, r) =>
        {
            float phase = 0f, f0 = 4200f + v * 600f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate; float f = f0 * (1f - t * 1.5f);
                phase += 2f * Mathf.PI * f / Rate; d[i] = Mathf.Sin(phase) * Env(t, 0.005f, 0.05f);
            }
        });

        /// <summary>Beetle skitter: rapid tiny ticks.</summary>
        public static AudioClip Skitter() => Make("Beetle Skitter", 0.8f, false, (d, r) =>
        {
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate; float tick = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 38f * 2f * Mathf.PI)), 30f);
                d[i] = Noise(r) * tick * Env(t, 0.02f, 0.4f);
            }
        });
    }
}
