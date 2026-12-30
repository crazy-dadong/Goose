using System;
using System.Collections.Generic;
using System.Linq;

namespace Goose.Core;

public record Level(string Name, int Kinds, int Sets, int Seconds, int SurfaceLimit = 72,
    int RefillAt = 48, bool Endless = false, bool NewYear = false, float Dispersion = 1f,
    int RefillSize = 6)
{
    public const int NewYearIndex = 3;
    // SurfaceLimit includes buried and rising toys, plus space to return the tray.
    // The camera and the geometry determine which parts of the pile are pickable.
    public static readonly Level[] All = [
        new("初夏池塘", 5, 27, 210),
        new("荷叶派对", 7, 29, 240),
        new("满月温泉", 10, 41, 270),
        new("新春开箱", 32, 64, 420, SurfaceLimit: 96, RefillAt: 72, NewYear: true),
        new("无尽浴场", 10, 0, 0, Endless: true)
    ];

    public int[] Deal(Random random)
    {
        // Canonical ramped deal: clean triples early, mixed later. ToySupply
        // uses its own dispersion queue; this stays for tests and reference.
        var deck = Enumerable.Range(0, Sets).SelectMany(i => Enumerable.Repeat(i % Kinds, 3)).ToArray();
        for (int i = 0; i < deck.Length - 1; i++)
        {
            int reach = System.Math.Min((int)(System.Math.Pow(i / (double)deck.Length, 3) * 48),
                deck.Length - i - 1);
            if (reach < 2) continue;
            int j = i + 1 + random.Next(reach);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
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
        // A triple stays in the slots until Table resolves it after the
        // fly-in animation lands, so the picked item visibly enters its slot.
        // A queue keeps several armed triples independent; a fourth pick
        // landing mid-hold simply stays until another triple completes.
        if (match) pendingQueue.Enqueue(kind);
        else if (slots.Count == Capacity) State = Outcome.Full;
        return match;
    }

    readonly Queue<int> pendingQueue = new();
    public bool HasPendingMatch => pendingQueue.Count > 0;

    public bool ResolvePendingMatch()
    {
        if (State != Outcome.Playing) return false;
        // Resolve one armed triple. Undo/return may have shrunk it below
        // three; skip those entries so nothing strands in the tray.
        while (pendingQueue.Count > 0)
        {
            int kind = pendingQueue.Dequeue();
            if (slots.Count(k => k == kind) < 3) continue;
            for (int i = 0; i < 3; i++) slots.Remove(kind);
            Matched++;
            // Extras picked during the hold window may have formed a fresh
            // triple; re-arm it so nothing strands without a pending flag.
            if (slots.Count(k => k == kind) >= 3) pendingQueue.Enqueue(kind);
            if (!level.Endless && Matched == level.Sets) State = Outcome.Won;
            return true;
        }
        return false;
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
