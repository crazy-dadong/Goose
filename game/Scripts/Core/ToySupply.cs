using System;
using System.Collections.Generic;

namespace Goose.Core;

public sealed class ToySupply
{
    readonly Random random;
    readonly Level level;
    readonly Queue<int> deck = new();
    public int Remaining => level.Endless ? 0 : deck.Count;
    public int Limit { get; }
    public int RefillAt { get; }

    public ToySupply(Level level, Random random)
    {
        this.random = random;
        this.level = level;
        Limit = Math.Max(6, level.SurfaceLimit);
        if (!level.Endless) Limit = Math.Min(level.Sets * 3, Limit);
        RefillAt = Math.Clamp(level.RefillAt, 3, Math.Max(3, Limit - 3));
        if (!level.Endless) Prepare(level.Sets);
    }

    void Prepare(int count)
    {
        var sets = new int[count];
        for (int i = 0; i < count; i++) sets[i] = i % level.Kinds;
        QueueSets(sets, true);
    }

    void QueueSets(int[] sets, bool ramped = false)
    {
        // The shuffle tool reshuffles freely; the opening keeps set order so
        // early deals read as clean triples, and ramps the dispersion window
        // with the set index for a linear difficulty curve.
        if (!ramped) random.Shuffle(sets);
        double maxSpread = Math.Min(14, (RefillAt - 1) / 2) * Math.Clamp(level.Dispersion, 0f, 1f);
        var pieces = new (double position, int kind)[sets.Length * 3];
        for (int i = 0; i < sets.Length; i++)
        {
            double spread = ramped ? maxSpread * System.Math.Pow(i / (double)sets.Length, 2) : maxSpread;
            for (int k = 0; k < 3; k++)
                pieces[i * 3 + k] = (i + (random.NextDouble() * 2 - 1) * spread, sets[i]);
        }
        Array.Sort(pieces);
        foreach (var piece in pieces) deck.Enqueue(piece.kind);
    }

    int Draw()
    {
        if (level.Endless && deck.Count == 0) Prepare(level.Kinds);
        return deck.Dequeue();
    }

    public int[] Opening() => DrawMany(Limit);

    int[] DrawMany(int count)
    {
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = Draw();
        return result;
    }

    public int[] Refill(int surface, int slots)
    {
        if (surface > RefillAt) return [];
        int room = Math.Min(Limit - surface - slots, Math.Max(1, level.RefillSize));
        if (!level.Endless) room = Math.Min(room, Remaining);
        return room > 0 ? DrawMany(room) : [];
    }

    public int[] Shuffle(IReadOnlyList<int> surface)
    {
        var counts = new int[level.Kinds];
        foreach (int kind in deck) counts[kind]++;
        foreach (int kind in surface) counts[kind]++;
        deck.Clear();
        // Only the explicit shuffle tool brings missing tray partners forward.
        var sets = new List<int>();
        for (int k = 0; k < counts.Length; k++)
        {
            for (int i = 0; i < counts[k] % 3; i++) deck.Enqueue(k);
            for (int i = 0; i < counts[k] / 3; i++) sets.Add(k);
        }
        QueueSets(sets.ToArray());
        return DrawMany(surface.Count);
    }
}
