using System;
using System.Collections.Generic;

namespace Goose.Core;

// Submerged stock is just a histogram. Unreleased toys have no scene nodes.
public sealed class ToySupply
{
    readonly Random random;
    readonly int[] stock;
    readonly bool endless;
    readonly bool newYear;
    readonly int total;
    public int Remaining { get; private set; }
    public int Limit { get; }
    public int RefillAt { get; }

    public ToySupply(Level level, Random random)
    {
        this.random = random;
        endless = level.Endless;
        newYear = level.NewYear;
        stock = new int[level.Kinds];
        Remaining = total = level.Sets * 3;
        Limit = Math.Max(6, level.SurfaceLimit);
        if (!endless) Limit = Math.Min(Remaining, Limit);
        // Leave room for at least one clear. Two remaining pieces also let
        // an odd limit reach the threshold without requiring a partial clear.
        RefillAt = Math.Clamp(level.RefillAt, 2, Math.Max(2, Limit - 3));
        for (int k = 0; k < stock.Length; k++)
            stock[k] = 3 * (level.Sets / level.Kinds + (k < level.Sets % level.Kinds ? 1 : 0));
    }

    public int[] Refill(IReadOnlyList<int> surface, IReadOnlyList<int> slots)
    {
        // Count the tray so moving or returning a toy cannot trigger a wave.
        int active = surface.Count + slots.Count;
        int room = Limit - active;
        if (active > RefillAt || room <= 0) return [];
        return endless ? RandomBatch(room) : DrawBatch(surface, slots, Math.Min(Remaining, room));
    }

    public int[] Shuffle(IReadOnlyList<int> surface, IReadOnlyList<int> slots)
    {
        if (endless) return RandomBatch(surface.Count);
        // Only change which toys are above water. Keep both the reserve size
        // and the scheduled time of the next wave unchanged.
        foreach (int kind in surface) stock[kind]++;
        Remaining += surface.Count;
        return DrawBatch([], slots, surface.Count);
    }

    int[] RandomBatch(int count)
    {
        var batch = new int[count];
        for (int i = 0; i < count; i++) batch[i] = random.Next(stock.Length);
        return batch;
    }

    int[] DrawBatch(IReadOnlyList<int> surface, IReadOnlyList<int> slots, int count)
    {
        var exposed = new int[stock.Length];
        foreach (int kind in surface) exposed[kind]++;
        foreach (int kind in slots) exposed[kind]++;
        var batch = new int[count];
        int distinct = 0;
        foreach (int copies in exposed)
            if (copies > 0) distinct++;
        bool opening = newYear && Remaining == total && distinct == 0;
        int index = 0;
        // Complete partial sets first, then draw whole sets when space permits.
        // This keeps enough triples in play to reach the next wave threshold.
        while (index < count)
        {
            int best = -1;
            float score = float.NegativeInfinity;
            for (int k = 0; k < stock.Length; k++)
            {
                if (stock[k] == 0) continue;
                float weight = (newYear ? 5 : 2) * (exposed[k] % 3) + random.NextSingle() + 1f / (1 + exposed[k] / 3);
                // Feature the animated pieces, red envelopes and lanterns in the opening batch. Later waves
                // finish exposed triples and favour roughly twelve active silhouettes.
                if (opening && (k < 4 || k is 6 or 9 or 10 or 18 or 19) && exposed[k] == 0) weight += 2;
                // Reserve a second set of the largest animated models for later waves.
                if (opening && k < 4 && exposed[k] >= 3) weight -= 2;
                if (newYear && distinct >= 12 && exposed[k] == 0) weight -= 3;
                if (weight > score) { score = weight; best = k; }
            }
            int take = Math.Min(count - index, 3 - exposed[best] % 3);
            if (exposed[best] == 0) distinct++;
            stock[best] -= take;
            Remaining -= take;
            exposed[best] += take;
            for (int i = 0; i < take; i++) batch[index++] = best;
        }
        random.Shuffle(batch);
        return batch;
    }
}
