using System;
using UnityEngine;

namespace Aeternal.Audio
{
    /// <summary>The game's sound effects. Each is synthesized once by ChipSynth.</summary>
    public enum Sfx
    {
        Click, Card, Hit, Hurt, Shield, Dodge, Heal, Move, Miss,
        PlayerTurn, EnemyTurn, Shift, Coin, Victory, Defeat,
        ShiftLightning, ShiftWave, ShiftForge, Refuse,
        Hover, BossEntrance, BossDefeat, TimeReversal
    }

    /// <summary>The music loops: one per kind of screen.</summary>
    /// <remarks>New tracks go at the end: MapData.battleMusic is saved by number.</remarks>
    public enum MusicTrack
    {
        None, Menu, Map, Battle, BattleAtlantis, BattleHephaestia, BattleAbyss, Boss, Chronus,
        Prologue, BattleZeusonia, MapAtlantis, MapHephaestia, MapAbyss, Merchant, BossPoseidon, BossHephaestus, BossThanatos
    }

    /// <summary>
    /// Placeholder 8-bit audio generated in code (square, triangle and noise voices), so the
    /// game has sound before real assets exist (brief: 8-bit music and sound, build order 7).
    /// Swap in real clips by giving GameAudio's clip overrides; nothing else changes.
    /// Pure functions of their arguments: the same track always renders the same samples.
    /// </summary>
    public static class ChipSynth
    {
        public const int SampleRate = 22050;

        // ------------------------------------------------------------------
        // Sound effects
        // ------------------------------------------------------------------

        /// <summary>Renders one sound effect. Main thread only (creates an AudioClip).</summary>
        public static AudioClip Effect(Sfx sfx)
        {
            var rng = new System.Random((int)sfx + 1);
            float[] data;
            switch (sfx)
            {
                case Sfx.Click:
                    data = Render(0.05f, t => Square(880f * t) * Decay(t, 0.05f) * 0.22f);
                    break;
                case Sfx.Card:
                    data = Render(0.14f, Filtered(rng, t => Mathf.Lerp(0.6f, 0.08f, t / 0.14f), t => Decay(t, 0.14f) * 0.35f));
                    break;
                case Sfx.Hit:
                    data = Render(0.2f, t =>
                        (Noise(rng) * Decay(t, 0.06f) * 0.5f + Square(Sweep(t, 220f, 70f, 0.2f), 0.5f) * 0.35f) * Decay(t, 0.2f));
                    break;
                case Sfx.Hurt:
                    data = Render(0.28f, t =>
                        (Square(Sweep(t, 160f, 45f, 0.28f), 0.25f) * 0.45f + Noise(rng) * Decay(t, 0.1f) * 0.35f) * Decay(t, 0.28f));
                    break;
                case Sfx.Shield:
                    data = Render(0.22f, t =>
                        (Square(Sweep(t, 440f, 880f, 0.12f), 0.125f) * 0.2f + Triangle(Sweep(t, 880f, 1320f, 0.12f)) * 0.25f) * Decay(t, 0.22f));
                    break;
                case Sfx.Dodge:
                    data = Render(0.2f, Filtered(rng, t => Mathf.Lerp(0.05f, 0.7f, t / 0.2f), t => Mathf.Sin(Mathf.PI * t / 0.2f) * 0.3f));
                    break;
                case Sfx.Heal:
                    data = Arpeggio(new[] { 72, 76, 79, 84 }, 0.07f, 0.3f, triangle: true);
                    break;
                case Sfx.Move:
                    data = Render(0.08f, t => Triangle(Sweep(t, 320f, 200f, 0.08f)) * Decay(t, 0.08f) * 0.3f);
                    break;
                case Sfx.Miss:
                    data = Render(0.22f, Filtered(rng, t => Mathf.Lerp(0.3f, 0.05f, t / 0.22f), t => Mathf.Sin(Mathf.PI * t / 0.22f) * 0.22f));
                    break;
                case Sfx.PlayerTurn:
                    data = Render(0.35f, t => (Triangle(660f * t) * 0.25f + Triangle(990f * t) * 0.12f) * Decay(t, 0.35f));
                    break;
                case Sfx.EnemyTurn:
                    data = Render(0.35f, t => (Square(110f * t, 0.5f) * 0.12f + Square(116.5f * t, 0.5f) * 0.12f) * Decay(t, 0.35f));
                    break;
                case Sfx.Shift:
                    // The Steampunk deck: ratchet clicks, then a hiss of steam.
                    {
                        var hiss = Filtered(rng, t => Mathf.Lerp(0.7f, 0.2f, t / 0.5f), t => t < 0.18f ? 0f : Decay(t - 0.18f, 0.32f) * 0.3f);
                        data = Render(0.5f, t => hiss(t) + (t < 0.18f ? Square(Midi(60 + 4 * (int)(t / 0.045f)) * t, 0.25f) * 0.22f * Decay(t % 0.045f, 0.05f) : 0f));
                    }
                    break;
                case Sfx.ShiftLightning:
                    // A crack of noise, then a falling rumble under a bright ping.
                    data = Render(0.6f, t =>
                        Noise(rng) * Decay(t, 0.09f) * 0.55f
                        + Square(Sweep(t, 140f, 40f, 0.5f), 0.5f) * 0.3f * Decay(t, 0.6f)
                        + Triangle(1568f * t) * 0.18f * Decay(t, 0.25f));
                    break;
                case Sfx.ShiftWave:
                    // Muffled noise that opens and closes like a swell, with a low glide.
                    {
                        var swell = Filtered(rng, t => 0.04f + 0.3f * Mathf.Sin(Mathf.PI * t / 0.7f), t => Mathf.Sin(Mathf.PI * t / 0.7f) * 0.45f);
                        data = Render(0.7f, t => swell(t) + Triangle(Sweep(t, 196f, 294f, 0.6f)) * 0.2f * Mathf.Sin(Mathf.PI * t / 0.7f));
                    }
                    break;
                case Sfx.ShiftForge:
                    // Hammer on anvil: a thud and an inharmonic ring.
                    data = Render(0.55f, t =>
                        Noise(rng) * Decay(t, 0.04f) * 0.5f
                        + Square(Sweep(t, 110f, 55f, 0.12f), 0.5f) * 0.35f * Decay(t, 0.15f)
                        + (Triangle(1245f * t) * 0.16f + Triangle(1870f * t) * 0.1f + Triangle(2637f * t) * 0.06f) * Decay(t, 0.55f));
                    break;
                case Sfx.Refuse:
                    data = Render(0.16f, t => Square((t < 0.08f ? 175f : 131f) * t, 0.5f) * 0.2f * Decay(t % 0.08f, 0.09f));
                    break;
                case Sfx.Hover:
                    // A soft tick: quiet enough to play on every button and card the pointer crosses.
                    data = Render(0.03f, t => Triangle(1400f * t) * 0.07f * Decay(t, 0.03f));
                    break;
                case Sfx.BossEntrance:
                    // A low drum falling away under a rising horn fifth.
                    data = Render(1.1f, t => Mathf.Sin(2f * Mathf.PI * Sweep(t, 110f, 38f, 0.5f)) * 0.5f * Decay(t, 0.9f)
                        + (Square(Midi(45) * t, 0.3f) + Square(Midi(52) * t, 0.3f)) * 0.09f * Mathf.Clamp01(t / 0.25f) * Decay(t, 1.1f));
                    break;
                case Sfx.BossDefeat:
                    // Three falling blows, then a bright chord left ringing.
                    data = Render(1.6f, t =>
                    {
                        float blow = t < 0.6f ? Mathf.Sin(2f * Mathf.PI * Sweep(t % 0.2f, 160f, 50f, 0.15f)) * 0.4f * Decay(t % 0.2f, 0.2f) : 0f;
                        float chord = t < 0.6f ? 0f : (Triangle(Midi(60) * t) + Triangle(Midi(67) * t) + Triangle(Midi(76) * t)) * 0.12f * Decay(t - 0.6f, 1f);
                        return blow + chord;
                    });
                    break;
                case Sfx.TimeReversal:
                    // A clock run backwards: ticks speeding up under a tone bending down.
                    data = Render(1.4f, t =>
                    {
                        float gap = Mathf.Lerp(0.16f, 0.04f, t / 1.4f);
                        float tick = Square(2200f * t, 0.5f) * 0.12f * Decay(t % gap, 0.012f);
                        float bend = Triangle(Sweep(t, 660f, 110f, 1.4f)) * 0.14f * Mathf.Clamp01(t / 0.2f) * Decay(t, 1.4f);
                        return tick + bend;
                    });
                    break;
                case Sfx.Coin:
                    data = Arpeggio(new[] { 83, 88 }, 0.06f, 0.2f, triangle: false, tail: 0.1f);
                    break;
                case Sfx.Victory:
                    data = Arpeggio(new[] { 67, 72, 76, 79, 84 }, 0.11f, 0.3f, triangle: false, tail: 0.5f);
                    break;
                case Sfx.Defeat:
                    data = Arpeggio(new[] { 64, 63, 62, 61 }, 0.26f, 0.3f, triangle: true, tail: 0.4f);
                    break;
                default:
                    data = new float[1];
                    break;
            }
            return ToClip("Sfx " + sfx, data);
        }

        /// <summary>Notes (MIDI numbers) one after another; the last one rings for tail seconds.</summary>
        static float[] Arpeggio(int[] notes, float step, float volume, bool triangle, float tail = 0.15f)
        {
            float length = step * (notes.Length - 1) + tail;
            return Render(length, t =>
            {
                int i = Mathf.Min(notes.Length - 1, (int)(t / step));
                float local = t - i * step;
                float span = i == notes.Length - 1 ? tail : step;
                float f = Midi(notes[i]);
                float v = triangle ? Triangle(f * t) : Square(f * t, 0.25f) * 0.6f;
                return v * Decay(local, span * 1.2f) * volume;
            });
        }

        // ------------------------------------------------------------------
        // Music
        // ------------------------------------------------------------------

        /// <summary>How a track is voiced, so that two tracks differ in more than key and speed.</summary>
        enum Lead { Pulse, Triangle, Hollow, Saw }
        enum Bass { Walking, Held, Octaves }
        enum Drums { None, Rock, HalfTime, FourOnFloor, Toms }

        struct Song
        {
            public float bpm;
            public int key;          // MIDI note of the tonic
            public int[] chords;     // chord roots in semitones above the key, one per bar
            public bool[] minor;     // minor triad per chord
            public int[] scale;      // the melody's scale, semitones above the key (null: natural minor)
            public float lead, bass, drums;
            public Lead leadVoice;
            public Bass bassLine;
            public Drums kit;
            public float density;    // share of eighth notes the melody plays (0: the default)
            public bool arpeggio;    // chord tones ticking on every eighth
            public bool pad;         // the chord held softly under everything
            public float swing;      // how late the off-beat eighth falls, 0-0.3
            public int seed;
        }

        static readonly int[] NaturalMinor = { 0, 2, 3, 5, 7, 8, 10 };
        static readonly int[] HarmonicMinor = { 0, 2, 3, 5, 7, 8, 11 };
        static readonly int[] Dorian = { 0, 2, 3, 5, 7, 9, 10 };
        static readonly int[] Phrygian = { 0, 1, 3, 5, 7, 8, 10 };
        static readonly int[] Major = { 0, 2, 4, 5, 7, 9, 11 };
        static readonly int[] Lydian = { 0, 2, 4, 6, 7, 9, 11 };

        static readonly bool[] AllMinor = { true, true, true, true };

        static Song Describe(MusicTrack track)
        {
            switch (track)
            {
                case MusicTrack.Menu:
                    // A minor, slow: i - VI - III - VII.
                    return new Song { bpm = 76f, key = 57, chords = new[] { 0, 8, 3, 10 }, minor = new[] { true, false, false, false },
                        lead = 0.07f, bass = 0.16f, arpeggio = true, seed = 11 };
                case MusicTrack.Prologue:
                    // D dorian, a steady march through the steam city: held bass, hollow lead.
                    return new Song { bpm = 112f, key = 50, chords = new[] { 0, 0, 5, 7 }, minor = new[] { true, true, false, true }, scale = Dorian,
                        lead = 0.08f, bass = 0.18f, drums = 0.1f, leadVoice = Lead.Hollow, bassLine = Bass.Held, kit = Drums.HalfTime, density = 0.45f, seed = 131 };
                case MusicTrack.Map:
                    // Zeusonia's roads. D minor, walking: i - IV - i - VII.
                    return new Song { bpm = 96f, key = 50, chords = new[] { 0, 5, 0, 10 }, minor = new[] { true, false, true, false },
                        lead = 0.07f, bass = 0.15f, drums = 0.05f, kit = Drums.Rock, arpeggio = true, seed = 23 };
                case MusicTrack.MapAtlantis:
                    // F lydian, slow and floating: a pad, a triangle lead, no drums.
                    return new Song { bpm = 72f, key = 53, chords = new[] { 0, 2, 0, 7 }, minor = new[] { false, false, false, false }, scale = Lydian,
                        lead = 0.09f, bass = 0.13f, leadVoice = Lead.Triangle, bassLine = Bass.Held, pad = true, density = 0.4f, seed = 211 };
                case MusicTrack.MapHephaestia:
                    // C phrygian, heavy and slow: toms and a saw lead.
                    return new Song { bpm = 84f, key = 48, chords = new[] { 0, 1, 0, 10 }, minor = new[] { true, false, true, false }, scale = Phrygian,
                        lead = 0.06f, bass = 0.2f, drums = 0.1f, leadVoice = Lead.Saw, bassLine = Bass.Held, kit = Drums.Toms, density = 0.35f, seed = 223 };
                case MusicTrack.MapAbyss:
                    // B harmonic minor, nearly still: a pad and a few high notes.
                    return new Song { bpm = 58f, key = 47, chords = new[] { 0, 8, 0, 7 }, minor = new[] { true, false, true, false }, scale = HarmonicMinor,
                        lead = 0.07f, bass = 0.14f, leadVoice = Lead.Hollow, bassLine = Bass.Held, pad = true, density = 0.22f, seed = 227 };
                case MusicTrack.Merchant:
                    // G major, a light swung tune.
                    return new Song { bpm = 104f, key = 55, chords = new[] { 0, 9, 5, 7 }, minor = new[] { false, true, false, false }, scale = Major,
                        lead = 0.08f, bass = 0.15f, drums = 0.04f, leadVoice = Lead.Triangle, bassLine = Bass.Octaves, kit = Drums.Rock, swing = 0.22f, density = 0.6f, seed = 229 };
                case MusicTrack.BattleZeusonia:
                    // A minor, quick and bright: octave bass, busy pulse lead.
                    return new Song { bpm = 148f, key = 57, chords = new[] { 0, 10, 8, 7 }, minor = new[] { true, false, false, false }, scale = HarmonicMinor,
                        lead = 0.085f, bass = 0.17f, drums = 0.12f, bassLine = Bass.Octaves, kit = Drums.Rock, arpeggio = true, density = 0.7f, seed = 233 };
                case MusicTrack.BattleAtlantis:
                    // G dorian, rolling like a swell: swung, triangle lead.
                    return new Song { bpm = 124f, key = 55, chords = new[] { 0, 10, 5, 10 }, minor = new[] { true, false, false, false }, scale = Dorian,
                        lead = 0.1f, bass = 0.17f, drums = 0.09f, leadVoice = Lead.Triangle, kit = Drums.Rock, swing = 0.18f, pad = true, density = 0.6f, seed = 53 };
                case MusicTrack.BattleHephaestia:
                    // C phrygian, hammering: four on the floor, saw lead.
                    return new Song { bpm = 146f, key = 48, chords = new[] { 0, 1, 0, 7 }, minor = new[] { true, false, true, false }, scale = Phrygian,
                        lead = 0.065f, bass = 0.19f, drums = 0.15f, leadVoice = Lead.Saw, bassLine = Bass.Octaves, kit = Drums.FourOnFloor, density = 0.55f, seed = 71 };
                case MusicTrack.BattleAbyss:
                    // B minor, slow and cold: half-time drums, hollow lead over a pad.
                    return new Song { bpm = 104f, key = 47, chords = new[] { 0, 8, 5, 7 }, minor = new[] { true, false, true, false }, scale = HarmonicMinor,
                        lead = 0.08f, bass = 0.18f, drums = 0.1f, leadVoice = Lead.Hollow, bassLine = Bass.Held, kit = Drums.HalfTime, pad = true, density = 0.45f, seed = 89 };
                case MusicTrack.Boss:
                    // Zeus. F# minor, fast: i - VII - VI - V, the lead pushed forward.
                    return new Song { bpm = 158f, key = 54, chords = new[] { 0, 10, 8, 7 }, minor = new[] { true, false, false, false }, scale = HarmonicMinor,
                        lead = 0.1f, bass = 0.18f, drums = 0.15f, bassLine = Bass.Octaves, kit = Drums.Rock, arpeggio = true, density = 0.75f, seed = 97 };
                case MusicTrack.BossPoseidon:
                    // D dorian in a heavy swing: toms like breakers.
                    return new Song { bpm = 132f, key = 50, chords = new[] { 0, 5, 10, 7 }, minor = new[] { true, false, false, true }, scale = Dorian,
                        lead = 0.11f, bass = 0.19f, drums = 0.14f, leadVoice = Lead.Triangle, bassLine = Bass.Octaves, kit = Drums.Toms, swing = 0.2f, pad = true, density = 0.65f, seed = 239 };
                case MusicTrack.BossHephaestus:
                    // E phrygian, relentless: four on the floor under a saw.
                    return new Song { bpm = 164f, key = 52, chords = new[] { 0, 1, 3, 1 }, minor = new[] { true, false, false, false }, scale = Phrygian,
                        lead = 0.075f, bass = 0.2f, drums = 0.16f, leadVoice = Lead.Saw, bassLine = Bass.Octaves, kit = Drums.FourOnFloor, arpeggio = true, density = 0.65f, seed = 241 };
                case MusicTrack.BossThanatos:
                    // C harmonic minor, slow and inevitable: half-time, a tolling held bass.
                    return new Song { bpm = 92f, key = 48, chords = new[] { 0, 8, 5, 7 }, minor = new[] { true, false, true, false }, scale = HarmonicMinor,
                        lead = 0.1f, bass = 0.21f, drums = 0.13f, leadVoice = Lead.Hollow, bassLine = Bass.Held, kit = Drums.HalfTime, arpeggio = true, pad = true, density = 0.5f, seed = 251 };
                case MusicTrack.Chronus:
                    // C major, unhurried, no drums: I - vi - IV - V.
                    return new Song { bpm = 66f, key = 60, chords = new[] { 0, 9, 5, 7 }, minor = new[] { false, true, false, false }, scale = Major,
                        lead = 0.07f, bass = 0.14f, leadVoice = Lead.Triangle, arpeggio = true, seed = 5 };
                default:
                    // The plain battle theme. E minor, driving: i - VI - VII - V.
                    return new Song { bpm = 138f, key = 52, chords = new[] { 0, 8, 10, 7 }, minor = new[] { true, false, false, false },
                        lead = 0.08f, bass = 0.17f, drums = 0.12f, kit = Drums.Rock, arpeggio = true, seed = 37 };
            }
        }

        /// <summary>
        /// Renders a seamless loop of eight bars (the progression twice, the second time with a
        /// busier melody). Pure: safe to call off the main thread; turn it into a clip with ToClip.
        /// </summary>
        public static float[] RenderMusic(MusicTrack track)
        {
            var song = Describe(track);
            var rng = new System.Random(song.seed);
            float beat = 60f / song.bpm;
            float eighth = beat * 0.5f;
            int bars = song.chords.Length * 2;
            int eighthsPerBar = 8;
            int total = Mathf.CeilToInt(bars * 4 * beat * SampleRate);
            var data = new float[total];
            int[] scale = song.scale ?? NaturalMinor;
            float density = song.density > 0f ? song.density : 0.4f;

            // Melody: one choice per eighth note, stepping through the scale; the second half is busier.
            var melody = new int[bars * eighthsPerBar];
            int degree = 4;
            for (int i = 0; i < melody.Length; i++)
            {
                bool secondHalf = i >= melody.Length / 2;
                float play = Mathf.Clamp01(density + (secondHalf ? 0.15f : 0f)) * (i % 2 == 1 ? 0.7f : 1f);
                bool rest = rng.NextDouble() >= play;
                degree = Mathf.Clamp(degree + rng.Next(-2, 3), 0, scale.Length * 2 - 1);
                melody[i] = rest ? -1 : song.key + 12 + scale[degree % scale.Length] + 12 * (degree / scale.Length);
            }

            for (int s = 0; s < total; s++)
            {
                float t = (float)s / SampleRate;
                // Swing: the off-beat eighth of each beat starts late.
                int beatIndex = (int)(t / beat);
                float inBeat = t - beatIndex * beat;
                float split = eighth * (1f + song.swing);
                bool offBeat = inBeat >= split;
                int e = Mathf.Min(melody.Length - 1, beatIndex * 2 + (offBeat ? 1 : 0));
                float inEighth = offBeat ? inBeat - split : inBeat;
                float eighthLength = offBeat ? beat - split : split;
                int bar = e / eighthsPerBar;
                int eighthInBar = e % eighthsPerBar;
                float inBar = t - bar * 4f * beat;
                int chord = bar % song.chords.Length;
                int root = song.key + song.chords[chord];
                int third = song.minor[chord] ? 3 : 4;
                float sample = 0f;

                // Bass.
                switch (song.bassLine)
                {
                    case Bass.Held:     // one long note a bar, struck again half way
                        float inHalf = inBar % (2f * beat);
                        sample += Triangle(Midi(root - 12) * t) * song.bass * Decay(inHalf, beat * 2.4f);
                        break;
                    case Bass.Octaves:  // root low, root high, on every eighth
                        sample += Triangle(Midi(root - 12 + (e % 2 == 1 ? 12 : 0)) * t) * song.bass * Decay(inEighth, eighthLength * 1.5f);
                        break;
                    default:            // root and fifth alternating
                        sample += Triangle(Midi(root - 12 + (e % 2 == 1 ? 7 : 0)) * t) * song.bass * Decay(inEighth, eighthLength * 1.6f);
                        break;
                }

                // Arpeggio: chord tones on each eighth, soft narrow pulse.
                if (song.arpeggio)
                {
                    int[] triad = { 0, third, 7, 12 };
                    sample += Square(Midi(root + triad[e % 4]) * t, 0.125f) * song.bass * 0.3f * Decay(inEighth, eighthLength);
                }

                // Pad: the whole chord, quiet, swelling over the bar.
                if (song.pad)
                {
                    float swell = Mathf.Sin(Mathf.PI * Mathf.Clamp01(inBar / (4f * beat)));
                    sample += (Triangle(Midi(root) * t) + Triangle(Midi(root + third) * t) + Triangle(Midi(root + 7) * t)) * 0.035f * swell;
                }

                // Lead.
                if (melody[e] >= 0)
                {
                    float f = Midi(melody[e]) * t;
                    float voice;
                    switch (song.leadVoice)
                    {
                        case Lead.Triangle: voice = Triangle(f) * 1.5f; break;
                        case Lead.Hollow: voice = Square(f, 0.5f) * 0.8f; break;
                        case Lead.Saw: voice = (f - Mathf.Floor(f)) * 2f - 1f; break;
                        default: voice = Square(f, 0.25f); break;
                    }
                    sample += voice * song.lead * Decay(inEighth, eighthLength * 1.8f);
                }

                // Drums.
                if (song.kit != Drums.None && song.drums > 0f)
                {
                    bool kick, snare, hat = true;
                    switch (song.kit)
                    {
                        case Drums.HalfTime: kick = eighthInBar == 0; snare = eighthInBar == 4; hat = e % 2 == 0; break;
                        case Drums.FourOnFloor: kick = e % 2 == 0; snare = eighthInBar == 2 || eighthInBar == 6; break;
                        case Drums.Toms: kick = eighthInBar == 0 || eighthInBar == 3 || eighthInBar == 6; snare = false; hat = false; break;
                        default: kick = eighthInBar == 0 || eighthInBar == 4; snare = eighthInBar == 2 || eighthInBar == 6; break;
                    }
                    if (kick) sample += Mathf.Sin(2f * Mathf.PI * Sweep(inEighth, 140f, 45f, 0.08f)) * song.drums * 1.6f * Decay(inEighth, 0.12f);
                    if (snare) sample += Noise(rng) * song.drums * Decay(inEighth, 0.1f);
                    if (hat) sample += Noise(rng) * song.drums * 0.25f * Decay(inEighth, 0.025f);
                    // Toms answer the kick a fourth up.
                    if (song.kit == Drums.Toms && (eighthInBar == 2 || eighthInBar == 5 || eighthInBar == 7))
                        sample += Mathf.Sin(2f * Mathf.PI * Sweep(inEighth, 190f, 90f, 0.1f)) * song.drums * 1.2f * Decay(inEighth, 0.14f);
                }

                data[s] = sample / (1f + Mathf.Abs(sample)); // soft clip
            }

            // Fade the last few milliseconds into the first so the loop point doesn't click.
            int fade = Mathf.Min(256, total / 2);
            for (int i = 0; i < fade; i++)
            {
                float k = (float)i / fade;
                data[total - fade + i] = Mathf.Lerp(data[total - fade + i], data[i], k);
            }
            return data;
        }

        /// <summary>Wraps rendered samples in a mono AudioClip. Main thread only.</summary>
        public static AudioClip ToClip(string clipName, float[] data)
        {
            var clip = AudioClip.Create(clipName, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------
        // Voices and envelopes
        // ------------------------------------------------------------------

        static float[] Render(float seconds, Func<float, float> voice)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(seconds * SampleRate));
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(voice((float)i / SampleRate), -1f, 1f);
            return data;
        }

        /// <summary>Noise through a one-pole low-pass whose openness (0-1) changes over time.</summary>
        static Func<float, float> Filtered(System.Random rng, Func<float, float> openness, Func<float, float> envelope)
        {
            float state = 0f;
            return t =>
            {
                state += (Noise(rng) - state) * Mathf.Clamp01(openness(t));
                return state * envelope(t) * 2f;
            };
        }

        static float Square(float cycles, float duty = 0.5f) => (cycles - Mathf.Floor(cycles)) < duty ? 1f : -1f;

        static float Triangle(float cycles)
        {
            float p = cycles - Mathf.Floor(cycles);
            return 4f * Mathf.Abs(p - 0.5f) - 1f;
        }

        static float Noise(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);

        static float Decay(float t, float length) => t >= length ? 0f : (1f - t / length) * (1f - t / length);

        /// <summary>
        /// Phase (in cycles) of a tone gliding from one frequency to another over length
        /// seconds, then holding: the integral of the frequency, so the glide has no clicks.
        /// </summary>
        static float Sweep(float t, float from, float to, float length)
        {
            if (t <= length) return from * t + (to - from) * t * t / (2f * length);
            return from * length + (to - from) * length / 2f + to * (t - length);
        }

        static float Midi(int note) => 440f * Mathf.Pow(2f, (note - 69) / 12f);
    }
}
