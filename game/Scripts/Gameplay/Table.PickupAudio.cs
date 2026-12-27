using Godot;
using System;
using System.Collections.Generic;

namespace Goose.Gameplay;

public partial class Table
{
    // Let the ring of one object decay under the next pick and the match cue.
    readonly AudioStreamPlayer[] pickupVoices = [new(), new(), new(), new()];
    readonly Dictionary<int, AudioStreamWav> pickupClips = new();
    int nextVoice;

    void PlayPickup(int kind)
    {
        if (Muted || DisplayServer.GetName() == "headless") return;
        if (!pickupClips.TryGetValue(kind, out var clip))
            pickupClips.Add(kind, clip = MakePickup(kind));
        var voice = pickupVoices[nextVoice];
        nextVoice = (nextVoice + 1) % pickupVoices.Length;
        voice.Stream = clip;
        voice.PitchScale = .984f + GD.Randf()*.032f;
        voice.Play();
    }

    enum Texture { Cloth, Wheels, Propeller, Paper, Click, Gold, Ceramic, Wood, Drum, Gong, Flute, Tin }

    const int PickupRate = 32000;

    // Layer short cuts of the existing gold, ring and gong sounds. Keep the
    // low impact separate from the bright edge so it survives on small speakers.
    static void MixGold(float[] samples, bool bar)
    {
        var original = (float[])samples.Clone();
        var ring = PickupSamples(9);
        var gong = PickupSamples(25);
        Array.Clear(samples);

        void Cut(float[] source, int delayMs, double speed, double gain, double decay)
        {
            int start = delayMs * PickupRate / 1000;
            double step = Math.Exp(-decay / PickupRate);
            for (int i = start; i < samples.Length && gain > .0001; i++, gain *= step)
            {
                double pos = (i-start)*speed;
                int index = (int)pos;
                if (index+1 >= source.Length) break;
                double value = source[index] + (source[index+1]-source[index])*(pos-index);
                samples[i] += (float)(gain*value);
            }
        }

        if (bar)
        {
            Cut(gong, 0, .76, 1.1, 47);
            Cut(original, 1, .69, .85, 26);
            Cut(ring, 2, 1.27, .73, 34);
            Cut(original, 5, 1.46, .64, 11);
            Cut(gong, 12, 1.23, .53, 58);
            Cut(ring, 32, 1.08, .36, 15);
        }
        else
        {
            Cut(gong, 0, 1.16, .86, 42);
            Cut(original, 0, .83, .78, 24);
            Cut(ring, 3, 1.49, .64, 25);
            Cut(original, 9, 1.24, .47, 20);
            Cut(gong, 78, 1.32, .49, 39);
            Cut(original, 79, 1.17, .69, 9);
            Cut(ring, 81, 1.26, .52, 13);
            Cut(ring, 93, 1.29, .23, 20);
        }
    }

    static float[] PickupSamples(int kind)
    {
        var (texture, hz) = kind switch
        {
            0 => (Texture.Cloth, 265), 1 => (Texture.Wheels, 182),
            2 => (Texture.Propeller, 226), 3 => (Texture.Paper, 680),
            4 => (Texture.Click, 782), 5 => (Texture.Click, 520),
            6 => (Texture.Paper, 1230), 7 => (Texture.Gold, 1206),
            8 => (Texture.Gold, 903), 9 => (Texture.Gold, 1542),
            10 => (Texture.Paper, 448), 11 => (Texture.Cloth, 360),
            12 => (Texture.Wood, 615), 13 => (Texture.Paper, 891),
            14 => (Texture.Cloth, 331), 15 => (Texture.Wood, 840),
            16 => (Texture.Wood, 483), 17 => (Texture.Ceramic, 1098),
            18 => (Texture.Wood, 1260), 19 => (Texture.Cloth, 421),
            20 => (Texture.Wood, 716), 21 => (Texture.Paper, 1460),
            22 => (Texture.Ceramic, 784), 23 => (Texture.Paper, 992),
            24 => (Texture.Drum, 152), 25 => (Texture.Gong, 384),
            26 => (Texture.Drum, 326), 27 => (Texture.Flute, 880),
            28 => (Texture.Ceramic, 942), 29 => (Texture.Ceramic, 1468),
            30 => (Texture.Wood, 390), 31 => (Texture.Tin, 654),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        const int rate = PickupRate;
        var samples = new float[rate * 3 / 5];

        void Partial(double ratio, double amplitude, double decay, double delay = 0, double bend = 0)
        {
            int start = (int)(delay * rate);
            for (int i = start; i < samples.Length; i++)
            {
                double t = (i-start)/(double)rate;
                double cycles = hz * ratio * t + bend * (1-Math.Exp(-35*t));
                samples[i] += (float)(amplitude * Math.Exp(-decay*t) * Math.Sin(Math.Tau*cycles));
            }
        }

        var rng = new Random(4021 + kind);
        void Rustle(double delay, double strength, double decay, double cutoff, double attack = .0005)
        {
            double low = 0, high = 0;
            for (int i = (int)(delay*rate); i < samples.Length; i++)
            {
                double t = i/(double)rate-delay;
                double noise = rng.NextDouble()*2-1;
                low += (noise-low)*cutoff;
                high += (low-high)*cutoff*.32;
                double envelope = (1-Math.Exp(-t/attack))*Math.Exp(-decay*t);
                samples[i] += (float)((low-high)*strength*envelope);
            }
        }

        if (texture is not (Texture.Paper or Texture.Cloth or Texture.Flute))
            Rustle(0,.46,270,.84);
        switch (texture)
        {
            case Texture.Gold:
                Partial(1,.62,10);
                Partial(2.39,.38,13);
                Partial(3.79,.19,26);
                Partial(1.006,.26,12,.032);
                Partial(1.52,.35,18,.072);
                Partial(2.69,.18,16,.072);
                Partial(3.18,.14,19,.072);
                Rustle(.072,.55,163,.61);
                break;
            case Texture.Ceramic:
                Partial(1,.70,16);
                Partial(1.567,.30,23);
                Partial(2.81,.14,36);
                Partial(1.033,.28,24,.059);
                Partial(2.47,.17,35,.059);
                Partial(.43,.28,74);
                break;
            case Texture.Tin:
            case Texture.Gong:
                Partial(1,.55,8,0,-.68);
                Partial(1.027,.29,9);
                Partial(2.68,.29,15);
                Partial(4.36,.18,21);
                Rustle(.007,.65,46,.69);
                break;
            case Texture.Drum:
                Partial(1,.82,18,0,1.6);
                Partial(1.57,.40,34);
                Partial(.96,.42,26,.09,.55);
                Rustle(0,1,62,.35);
                break;
            case Texture.Paper:
            case Texture.Cloth:
                bool paper = texture == Texture.Paper;
                Rustle(0,1.05,17,paper ? .47 : .13,.022);
                Rustle(.052,.68,24,paper ? .62 : .16,.024);
                if (paper)
                {
                    Rustle(.094,.52,45,.72,.004);
                    Rustle(.128,.37,58,.51,.008);
                }
                else Partial(1,.22,30,.018,1.2);
                break;
            case Texture.Wheels:
            case Texture.Propeller:
                for (int i = 0; i < 5; i++) Rustle(i*.032,.68,85,.45);
                Partial(1,.36,13,0,-2);
                Partial(2,.14,16,0,-3);
                break;
            case Texture.Flute:
                Partial(1,.4,12,0,-.55);
                Partial(1.25,.36,17,.086);
                Rustle(0,.25,20,.32);
                break;
            default:
                Partial(1,.63,38,0,.48);
                Partial(2.18,.23,67);
                Partial(texture == Texture.Click ? 1.48 : .82,.32,53,.04);
                break;
        }

        if (kind is 7 or 8) MixGold(samples, bar: kind == 8);
        return samples;
    }

    static AudioStreamWav MakePickup(int kind)
    {
        var samples = PickupSamples(kind);
        float peak = .5f;
        foreach (float sample in samples) peak = Math.Max(peak,Math.Abs(sample));
        byte[] pcm = new byte[samples.Length*2];
        for (int i = 0; i < samples.Length; i++)
        {
            float fade = Math.Min(1,Math.Min(i/24f,(samples.Length-1-i)/480f));
            short value = (short)(samples[i]/peak*13600*fade);
            pcm[2*i] = (byte)value;
            pcm[2*i+1] = (byte)(value >> 8);
        }
        return new AudioStreamWav { MixRate = PickupRate, Format = AudioStreamWav.FormatEnum.Format16Bits, Data = pcm };
    }
}
