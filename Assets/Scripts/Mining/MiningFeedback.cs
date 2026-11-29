namespace GarMonkz.Mining
{
    using System.Collections.Generic;
    using UnityEngine;
    using UnityEngine.InputSystem;
    using UnityEngine.InputSystem.XR;

    public enum MiningSound
    {
        Pop,
        Click,
        Cash,
        Deny,
        Upgrade,
        Hit,
        Hurt,
        Death,
        Crack,
        Shatter,
        Whoosh,
        Sizzle,
        Clunk,
        Explosion,
        Rumble,
        Siren,
        Chime,
        HoldTone,
        Crit,
        Zip,
        Furnace,
        Echo,
        Scan,
    }

    /// <summary>
    /// Shared sound + haptic feedback for the mining system. Sounds are generated in code (no audio assets needed)
    /// and cached; replace them later by assigning real clips through <see cref="Override"/>.
    /// </summary>
    public static class MiningFeedback
    {
        private const int SampleRate = 44100;
        private static readonly Dictionary<MiningSound, AudioClip> Clips = new Dictionary<MiningSound, AudioClip>();

        /// <summary>Use your own clip for a sound instead of the generated one.</summary>
        public static void Override(MiningSound sound, AudioClip clip)
        {
            Clips[sound] = clip;
        }

        /// <summary>Global sound-effects level (the SFX slider in the Room & Settings panel).</summary>
        public static float SfxVolume { get; set; } = 1f;

        public static void Play(MiningSound sound, Vector3 position, float volume = 0.8f)
        {
            AudioSource.PlayClipAtPoint(Get(sound), position, volume * SfxVolume);
        }

        /// <summary>One-shot 3D sound at a custom pitch (e.g. a crit chime that climbs with each crit in a row).</summary>
        public static void Play(MiningSound sound, Vector3 position, float volume, float pitch)
        {
            if (Mathf.Approximately(pitch, 1f)) { Play(sound, position, volume); return; }
            var clip = Get(sound);
            var go = new GameObject("One shot audio (" + sound + ")");
            go.transform.position = position;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip; src.volume = volume * SfxVolume; src.pitch = pitch; src.spatialBlend = 1f;
            src.Play();
            Object.Destroy(go, clip.length / Mathf.Max(0.1f, pitch) + 0.1f);
        }

        /// <summary>Haptic pulse on one controller. Does nothing if that controller isn't connected.</summary>
        public static void Haptic(bool rightHand, float amplitude, float duration)
        {
            var usage = rightHand ? CommonUsages.RightHand : CommonUsages.LeftHand;
            var controller = InputSystem.GetDevice<XRControllerWithRumble>(usage);
            if (controller != null)
            {
                controller.SendImpulse(Mathf.Clamp01(amplitude), duration);
            }
        }

        public static void HapticBoth(float amplitude, float duration)
        {
            Haptic(false, amplitude, duration);
            Haptic(true, amplitude, duration);
        }

        /// <summary>The (generated or overridden) clip for a sound, e.g. for a looping AudioSource.</summary>
        public static AudioClip GetClip(MiningSound sound) => Get(sound);

        private static AudioClip Get(MiningSound sound)
        {
            if (!Clips.TryGetValue(sound, out var clip) || clip == null)
            {
                clip = Build(sound);
                Clips[sound] = clip;
            }
            return clip;
        }

        private static AudioClip Build(MiningSound sound)
        {
            float[] data;
            switch (sound)
            {
                case MiningSound.Pop:
                    data = new float[Samples(0.11f)];
                    Tone(data, 0f, 0.11f, 950f, 420f, 28f, 0.05f, false);
                    break;
                case MiningSound.Click:
                    data = new float[Samples(0.05f)];
                    Tone(data, 0f, 0.05f, 1900f, 1400f, 70f, 0.25f, true);
                    break;
                case MiningSound.Cash:
                    data = new float[Samples(0.34f)];
                    Tone(data, 0f, 0.14f, 1320f, 1320f, 14f, 0f, false);
                    Tone(data, 0.1f, 0.24f, 1760f, 1760f, 9f, 0f, false);
                    break;
                case MiningSound.Deny:
                    data = new float[Samples(0.26f)];
                    Tone(data, 0f, 0.12f, 240f, 220f, 10f, 0f, true);
                    Tone(data, 0.13f, 0.13f, 190f, 170f, 10f, 0f, true);
                    break;
                case MiningSound.Upgrade:
                    data = new float[Samples(0.42f)];
                    Tone(data, 0f, 0.14f, 660f, 660f, 12f, 0f, false);
                    Tone(data, 0.12f, 0.14f, 880f, 880f, 12f, 0f, false);
                    Tone(data, 0.24f, 0.18f, 1320f, 1320f, 9f, 0f, false);
                    break;
                case MiningSound.Hurt:
                    data = new float[Samples(0.16f)];
                    Tone(data, 0f, 0.16f, 420f, 180f, 18f, 0.35f, true);
                    break;
                case MiningSound.Death:
                    data = new float[Samples(0.9f)];
                    Tone(data, 0f, 0.3f, 330f, 260f, 4f, 0.1f, true);
                    Tone(data, 0.28f, 0.3f, 247f, 196f, 4f, 0.1f, true);
                    Tone(data, 0.56f, 0.34f, 165f, 110f, 3f, 0.15f, true);
                    break;
                case MiningSound.Crack:
                    data = new float[Samples(0.6f)];
                    for (int k = 0; k < 7; k++) Tone(data, k * 0.08f, 0.05f, 900f - k * 60f, 500f, 60f, 0.85f, true);
                    break;
                case MiningSound.Shatter:
                    data = new float[Samples(0.4f)];
                    Tone(data, 0f, 0.4f, 2400f, 900f, 10f, 0.9f, false);
                    Tone(data, 0f, 0.15f, 180f, 90f, 20f, 0.3f, false);
                    break;
                case MiningSound.Whoosh:
                    data = new float[Samples(0.55f)];
                    Tone(data, 0f, 0.55f, 120f, 520f, 4f, 0.92f, false);
                    break;
                case MiningSound.Sizzle:
                    data = new float[Samples(0.3f)];
                    Tone(data, 0f, 0.3f, 3000f, 2600f, 9f, 0.97f, false);
                    break;
                case MiningSound.Clunk:
                    data = new float[Samples(0.25f)];
                    Tone(data, 0f, 0.12f, 140f, 90f, 22f, 0.35f, true);
                    Tone(data, 0.09f, 0.14f, 210f, 150f, 26f, 0.3f, true);
                    break;
                case MiningSound.Explosion:
                    data = new float[Samples(1.4f)];
                    Tone(data, 0f, 1.4f, 90f, 30f, 2.6f, 0.75f, false);
                    Tone(data, 0f, 0.35f, 1600f, 300f, 9f, 0.95f, false);
                    break;
                case MiningSound.Rumble:
                    data = new float[Samples(2.2f)];
                    Tone(data, 0f, 2.2f, 55f, 38f, 1.2f, 0.7f, false);
                    Tone(data, 0.3f, 1.6f, 70f, 45f, 1.6f, 0.6f, false);
                    break;
                case MiningSound.Siren:
                    data = new float[Samples(2.4f)];
                    for (int k = 0; k < 4; k++) { Tone(data, k * 0.6f, 0.3f, 600f, 950f, 1.5f, 0f, true); Tone(data, k * 0.6f + 0.3f, 0.3f, 950f, 600f, 1.5f, 0f, true); }
                    break;
                case MiningSound.Chime:
                    data = new float[Samples(1.2f)];
                    Tone(data, 0f, 1.2f, 1046f, 1046f, 3f, 0f, false);
                    Tone(data, 0.15f, 1.05f, 1318f, 1318f, 3f, 0f, false);
                    Tone(data, 0.3f, 0.9f, 1568f, 1568f, 3f, 0f, false);
                    Tone(data, 0.45f, 0.75f, 2093f, 2093f, 3.5f, 0f, false);
                    break;
                case MiningSound.HoldTone:
                    // Exactly 110 cycles of 440 Hz (0.25 s) with no decay, so it loops seamlessly; pitch it up while holding.
                    data = new float[Samples(0.25f)];
                    for (int k = 0; k < data.Length; k++)
                    {
                        float t = k / (float)SampleRate;
                        data[k] = Mathf.Sin(2f * Mathf.PI * 440f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.2f;
                    }
                    break;
                case MiningSound.Crit:
                    // Bright, fast rising sparkle: a sharp metallic tick then a high E-major arpeggio with shimmer.
                    data = new float[Samples(0.55f)];
                    Tone(data, 0f, 0.04f, 4200f, 2600f, 60f, 0.5f, false);
                    Tone(data, 0.01f, 0.30f, 1318f, 1318f, 9f, 0f, false);
                    Tone(data, 0.05f, 0.30f, 1976f, 1976f, 9f, 0f, false);
                    Tone(data, 0.09f, 0.32f, 2637f, 2637f, 8f, 0f, false);
                    Tone(data, 0.13f, 0.42f, 3951f, 3951f, 7f, 0.05f, false);
                    break;
                case MiningSound.Zip:
                    // Seamless metallic cable whine for a looping AudioSource: whole cycles of every partial in 0.5 s
                    // (160/320/480/1120 Hz) plus grit, amplitude-wobbled at 24 Hz like a pulley rattling over strands.
                    data = new float[Samples(0.5f)];
                    {
                        var rng = new System.Random(77);
                        for (int k = 0; k < data.Length; k++)
                        {
                            float t = k / (float)SampleRate;
                            float wobble = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 24f * t);
                            float tone = Mathf.Sin(2f * Mathf.PI * 160f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 320f * t) * 0.25f
                                       + Mathf.Sin(2f * Mathf.PI * 480f * t) * 0.15f + Mathf.Sin(2f * Mathf.PI * 1120f * t) * 0.12f;
                            float grit = ((float)rng.NextDouble() * 2f - 1f) * 0.35f;
                            data[k] = (tone + grit) * wobble;
                        }
                    }
                    break;
                case MiningSound.Furnace:
                    // Seamless 1 s loop: low grinder drone (whole cycles), gravel crunch and fire roar.
                    data = new float[Samples(1f)];
                    {
                        var rng = new System.Random(311);
                        float lp = 0f;
                        for (int k = 0; k < data.Length; k++)
                        {
                            float t = k / (float)SampleRate;
                            float drone = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.2f + Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.08f;
                            float noise = (float)rng.NextDouble() * 2f - 1f;
                            lp += (noise - lp) * 0.08f;                         // low-passed roar
                            float crunch = (rng.NextDouble() < 0.004 ? 1f : 0f) * ((float)rng.NextDouble() - 0.5f) * 1.6f;
                            float grind = 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 6f * t);
                            data[k] = drone * grind + lp * 0.9f + crunch;
                        }
                    }
                    break;
                case MiningSound.Echo:
                    // Bright crystalline chime that echoes back off the cave walls (decaying repeats).
                    data = new float[Samples(2.6f)];
                    for (int rep = 0; rep < 5; rep++)
                    {
                        float st = rep * 0.42f, amp = Mathf.Pow(0.5f, rep);
                        float[] notes = { 1568f, 2093f, 2637f };
                        for (int nn = 0; nn < notes.Length; nn++)
                        {
                            var tmp = new float[Samples(0.9f)];
                            Tone(tmp, nn * 0.06f, 0.84f - nn * 0.06f, notes[nn], notes[nn] * 0.995f, 4.5f, 0f, false);
                            int s0 = Samples(st);
                            for (int k = 0; k < tmp.Length && s0 + k < data.Length; k++) data[s0 + k] += tmp[k] * amp;
                        }
                    }
                    break;
                case MiningSound.Scan:
                    // Rising radar sweep with three quick blips.
                    data = new float[Samples(0.9f)];
                    Tone(data, 0f, 0.5f, 500f, 1900f, 2.5f, 0.05f, false);
                    for (int b = 0; b < 3; b++) Tone(data, 0.45f + b * 0.12f, 0.09f, 2400f, 2400f, 25f, 0f, true);
                    break;
                default: // Hit
                    data = new float[Samples(0.09f)];
                    Tone(data, 0f, 0.09f, 320f, 140f, 35f, 0.6f, false);
                    break;
            }

            float peak = 0.001f;
            foreach (var s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
            for (int i = 0; i < data.Length; i++) data[i] = data[i] / peak * 0.9f;

            var clip = AudioClip.Create("Mining" + sound, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static int Samples(float seconds) => Mathf.CeilToInt(seconds * SampleRate);

        /// <summary>Adds a decaying tone (frequency sweep f0 -> f1, optional noise / square wave) into the buffer.</summary>
        private static void Tone(float[] buffer, float start, float length, float f0, float f1, float decay, float noise, bool square)
        {
            int s0 = Samples(start);
            int n = Mathf.Min(Samples(length), buffer.Length - s0);
            float phase = 0f;
            var rng = new System.Random(1234);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SampleRate;
                float freq = Mathf.Lerp(f0, f1, i / (float)n);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float wave = Mathf.Sin(phase);
                if (square) wave = Mathf.Sign(wave) * 0.6f;
                float env = Mathf.Exp(-t * decay) * Mathf.Clamp01(i / 60f); // tiny attack avoids clicks
                float sample = (wave * (1f - noise) + ((float)rng.NextDouble() * 2f - 1f) * noise) * env;
                buffer[s0 + i] += sample;
            }
        }
    }
}
