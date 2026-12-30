using System;
using Godot;

namespace Goose.Gameplay;

/// Light gong-shang-jue-zhi-yu pluck loop synthesized at startup: upbeat
/// backing without shipping any audio asset. Restarts on Finished so the
/// loop stays seamless without relying on stream loop metadata.
public partial class Bgm : AudioStreamPlayer
{
    bool muted;

    public bool Muted
    {
        get => muted;
        set { muted = value; VolumeDb = value ? -80 : -13; }
    }

    public static Bgm Start(Node parent)
    {
        const int rate = 32000;
        var bgm = new Bgm
        {
            VolumeDb = -13,
            Stream = new AudioStreamWav
            {
                MixRate = rate,
                Format = AudioStreamWav.FormatEnum.Format16Bits,
                Data = Loop(rate)
            }
        };
        parent.AddChild(bgm);
        bgm.Finished += () => bgm.Play();
        bgm.Play();
        return bgm;
    }

    static byte[] Loop(int rate)
    {
        const double bpm = 132;
        double step = 60 / bpm / 2; // eighth notes
        int steps = 32;             // four bars of 4/4
        int total = (int)(step * steps * rate);
        var mix = new double[total];
        // G pentatonic over two octaves.
        double[] scale = [392, 440, 493.88, 587.33, 659.25, 784, 880, 987.77, 1174.66, 1318.5];
        int[] mel = [0,2,3,4, 3,2,3,7, 1,2,3,4, 4,3,2,1, 0,2,3,4, 3,2,3,7, 1,2,3,4, 2,1,0,-1];
        int[] bass = [0,0,3,3, 1,1,4,4, 0,0,3,3, 2,2,0,0];
        for (int s = 0; s < steps; s++)
        {
            double at = s * step;
            if (mel[s] >= 0) Pluck(mix, scale[mel[s]], at, rate, .30, step);
            if (s % 2 == 0) Pluck(mix, scale[bass[(s / 2) % 16]] * .5, at, rate, .20, step * 1.6);
            if (s % 2 == 1) Tick(mix, at, rate, .045);
        }
        double peak = 0;
        foreach (var v in mix) peak = Math.Max(peak, Math.Abs(v));
        if (peak < 1e-6) peak = 1;
        var data = new byte[total * 2];
        for (int i = 0; i < total; i++)
        {
            short sample = (short)Math.Round(mix[i] / peak * .85 * short.MaxValue);
            data[i * 2] = (byte)(sample & 0xff);
            data[i * 2 + 1] = (byte)((sample >> 8) & 0xff);
        }
        return data;
    }

    static void Pluck(double[] mix, double freq, double at, int rate, double amp, double hold)
    {
        int start = (int)(at * rate);
        int len = Math.Min(mix.Length - start, (int)(hold * rate));
        for (int i = 0; i < len; i++)
        {
            double t = i / (double)rate;
            double env = Math.Exp(-6.5 * t);
            double s = Math.Sin(2 * Math.PI * freq * t)
                + .40 * Math.Sin(4 * Math.PI * freq * t)
                + .12 * Math.Sin(6 * Math.PI * freq * t);
            mix[start + i] += amp * env * s;
        }
    }

    static void Tick(double[] mix, double at, int rate, double amp)
    {
        int start = (int)(at * rate);
        int len = Math.Min(mix.Length - start, rate / 20);
        for (int i = 0; i < len; i++)
            mix[start + i] += amp * Math.Exp(-70 * i / (double)rate) * (GD.Randf() * 2 - 1);
    }
}