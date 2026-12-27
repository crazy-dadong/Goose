using System;
using System.Collections.Generic;
using System.Linq;

namespace Goose.Core;

public record Level(string Name, int Kinds, int Sets, int Seconds, int SurfaceLimit = 48,
    int RefillAt = 12, bool Endless = false, bool NewYear = false)
{
    public const int NewYearIndex = 3;
    // SurfaceLimit includes buried and rising toys, plus space to return the tray.
    // The camera and the geometry determine which parts of the pile are pickable.
    public static readonly Level[] All = [
        new("初夏池塘", 5, 27, 210, SurfaceLimit: 48),
        new("荷叶派对", 7, 29, 240, SurfaceLimit: 51, RefillAt: 15),
        new("满月温泉", 10, 41, 270, SurfaceLimit: 54, RefillAt: 18),
        new("新春开箱", 32, 64, 420, SurfaceLimit: 48, RefillAt: 18, NewYear: true),
        new("无尽浴场", 10, 0, 0, SurfaceLimit: 54, RefillAt: 18, Endless: true)
    ];

    public int[] Deal(Random random)
    {
        var deck = Enumerable.Range(0, Sets).SelectMany(i => Enumerable.Repeat(i % Kinds, 3)).ToArray();
        random.Shuffle(deck);
        return deck;
    }
}

public enum Outcome { Playing, Won, Full, Timeout }

public class Round(Level level)
{
    public const int Capacity = 7;
    readonly List<int> slots = new();
    public IReadOnlyList<int> Slots => slots;
    public int Matched { get; private set; }
    public int Undos { get; private set; } = 3;
    public int Returns { get; private set; } = 1;
    public int Shuffles { get; private set; } = 2;
    public double Time { get; private set; } = level.Seconds;
    public Outcome State { get; private set; }

    public bool Pick(int kind)
    {
        if (State != Outcome.Playing) return false;
        slots.Add(kind);
        bool match = slots.Count(k => k == kind) == 3;
        if (match)
        {
            slots.RemoveAll(k => k == kind);
            Matched++;
            if (!level.Endless && Matched == level.Sets) State = Outcome.Won;
        }
        else if (slots.Count == Capacity) State = Outcome.Full;
        return match;
    }

    public int[] ReturnItems(bool undo)
    {
        if (State != Outcome.Playing || slots.Count == 0 || (undo ? Undos : Returns) == 0) return [];
        if (undo) Undos--; else Returns--;
        int count = undo ? 1 : Math.Min(3, slots.Count);
        int start = slots.Count - count;
        var result = slots.GetRange(start, count);
        slots.RemoveRange(start, count);
        return result.ToArray();
    }

    public bool Shuffle()
    {
        if (State != Outcome.Playing || Shuffles == 0) return false;
        Shuffles--;
        return true;
    }

    public void Tick(double seconds)
    {
        if (State != Outcome.Playing || level.Endless) return;
        Time = Math.Max(0, Time - seconds);
        if (Time == 0) State = Outcome.Timeout;
    }
}
