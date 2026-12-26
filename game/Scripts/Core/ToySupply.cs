using System;
using System.Collections.Generic;
using System.Linq;

namespace Goose.Core;

// Submerged stock is just a histogram. Unreleased toys have no scene nodes.
public sealed class ToySupply
{
    readonly Random random;
    readonly int[] stock;
    public int Remaining { get; private set; }
    public int Limit { get; }

    public ToySupply(Level level, Random random)
    {
        this.random = random;
        Limit = level.Kinds <= 5 ? 18 : level.Kinds <= 7 ? 15 : 12;
        stock = new int[level.Kinds];
        Remaining = level.Sets * 3;
        for (int i = 0; i < level.Sets; i++) stock[i % level.Kinds] += 3;
    }

    public int[] Refill(IReadOnlyList<int> surface, IReadOnlyList<int> slots)
    {
        // Reserve space for returned pieces, including when undo follows a refill.
        int room = Limit - surface.Count - slots.Count;
        if (room < 6 || Remaining == 0) return [];
        return DrawBatch(surface, slots, Math.Min(Remaining, room));
    }

    public int[] Shuffle(IReadOnlyList<int> surface, IReadOnlyList<int> slots)
    {
        // Only change which toys are above water. Keep both the reserve size
        // and the scheduled time of the next wave unchanged.
        foreach (int kind in surface) stock[kind]++;
        Remaining += surface.Count;
        return DrawBatch([], slots, surface.Count);
    }

    int[] DrawBatch(IReadOnlyList<int> surface, IReadOnlyList<int> slots, int count)
    {
        var exposed = new int[stock.Length];
        foreach (int kind in surface) exposed[kind]++;
        foreach (int kind in slots) exposed[kind]++;
        var batch = new int[count];
        int index = 0;
        void Draw(int k)
        {
            stock[k]--;
            Remaining--;
            exposed[k]++;
            batch[index++] = k;
        }
        // A wave lasts for two clears. First complete outstanding partial sets,
        // then mix other shapes into the pile so uncovering them still matters.
        while (index < count && exposed.Sum(n => n / 3) < 2)
        {
            int best = -1;
            float score = float.NegativeInfinity;
            for (int k = 0; k < stock.Length; k++)
            {
                if (stock[k] == 0) continue;
                float weight = exposed[k] % 3 + random.NextSingle() - (exposed[k] >= 3 ? 1 : 0);
                if (weight > score) { score = weight; best = k; }
            }
            int need = 3 - exposed[best] % 3;
            for (int i = 0; i < need && index < count; i++) Draw(best);
        }
        while (index < count)
        {
            int best = -1;
            float score = float.NegativeInfinity;
            for (int k = 0; k < stock.Length; k++)
            {
                if (stock[k] == 0) continue;
                float weight = random.NextSingle() - .30f * exposed[k];
                if (weight > score) { score = weight; best = k; }
            }
            Draw(best);
        }
        random.Shuffle(batch);
        return batch;
    }
}
