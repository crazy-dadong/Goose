using System;
using System.Collections.Generic;
using System.Linq;
using GdUnit4;
using Goose.Core;
using static GdUnit4.Assertions;

namespace Goose.Gameplay.Tests;

[TestSuite]
public class SupplyTests
{
    [TestCase]
    public void EachLevelUsesItsConfiguredSurfaceLimit()
    {
        foreach (var level in Level.All.Where(level => !level.Endless))
        {
            var supply = new ToySupply(level, new Random(42));
            AssertThat(supply.Limit).IsEqual(level.SurfaceLimit);
            var first = supply.Refill(Array.Empty<int>(), Array.Empty<int>());
            AssertThat(first.Length).IsEqual(level.SurfaceLimit);
            // Moving two pieces into the tray doesn't open space for a new wave.
            AssertThat(supply.Refill(first[2..], first[..2]).Length).IsEqual(0);
            AssertThat(supply.Remaining + first.Length).IsEqual(level.Sets * 3);
        }
    }

    [TestCase]
    public void LimitCanBeAdjustedWithoutChangingKindsOrRoundingToTriples()
    {
        foreach (int limit in new[] { 6, 7, 17, 32, 46, 47, 48, 65, 88, 89, 90 })
        {
            var level = Level.All[2] with { SurfaceLimit = limit };
            AssertThat(new ToySupply(level, new Random(42)).Limit).IsEqual(limit);
            for (int seed = 0; seed < 6; seed++) Play(level, seed);
        }
    }

    [TestCase]
    public void LimitFitsTheRoundAndAllowsTwoClearsWhenPossible()
    {
        foreach (var (sets, limit, expected) in new[] { (1, 48, 3), (4, 99, 12), (4, 0, 6), (4, 5, 6) })
        {
            var level = new Level("Bounds", 3, sets, 60, SurfaceLimit: limit);
            AssertThat(new ToySupply(level, new Random(42)).Limit).IsEqual(expected);
            Play(level, 1);
        }
    }

    [TestCase]
    public void ShuffleKeepsReserveSizeAndCanRecoverATrappedPair()
    {
        var supply = new ToySupply(Level.All[2] with { SurfaceLimit = 12 }, new Random(123));
        var initial = supply.Refill([], []);
        var pair = initial.GroupBy(k => k).First(g => g.Count() >= 2).Key;
        var held = new[] { pair, pair };
        var rest = initial.ToList();
        rest.Remove(pair);
        rest.Remove(pair);
        int before = supply.Remaining;
        var next = supply.Shuffle(rest, held);
        AssertThat(supply.Remaining).IsEqual(before);
        AssertThat(next.Length).IsEqual(rest.Count);
        AssertThat(next.Contains(pair)).IsTrue();
    }

    [TestCase]
    public void RandomTripleChoicesCanDrainEveryLevel()
    {
        foreach (var level in Level.All.Where(level => !level.Endless))
            for (int seed = 0; seed < 100; seed++)
                Play(level, seed);
    }

    [TestCase]
    public void ALongRoundDoesNotNeedMoreLiveToys()
    {
        foreach (int sets in new[] { 100, 300 })
            for (int seed = 0; seed < 12; seed++)
                Play(new Level("Large stock", 9, sets, 3600), seed);
    }

    static void Play(Level level, int seed)
    {
        var supply = new ToySupply(level, new Random(seed));
        var random = new Random(seed + 1000);
        var round = new Round(level);
        var surface = new List<int>();
        var delivered = new int[level.Kinds];
        int total = level.Sets * 3;

        void Check(bool condition, string rule)
        {
            if (!condition)
                throw new InvalidOperationException(
                    $"{level.Name}, {level.Sets} sets, seed {seed}, matched {round.Matched}, " +
                    $"surface [{string.Join(",", surface)}], tray [{string.Join(",", round.Slots)}], " +
                    $"reserve {supply.Remaining}: {rule}");
        }

        void Refill()
        {
            int before = supply.Remaining;
            int used = surface.Count + round.Slots.Count;
            int[] batch = supply.Refill(surface, round.Slots);
            Check(before == supply.Remaining + batch.Length && supply.Remaining >= 0, "reserve debit");
            Check(batch.All(k => k >= 0 && k < level.Kinds), "invalid kind");
            foreach (int kind in batch) delivered[kind]++;
            int free = supply.Limit - used;
            Check(batch.Length == (used <= supply.RefillAt ? Math.Min(free, before) : 0), "refill threshold");
            surface.AddRange(batch);
            int active = surface.Count + round.Slots.Count;
            Check(active <= supply.Limit, "surface limit");
            Check(active + supply.Remaining + round.Matched * 3 == total, "toy conservation");
            if (batch.Length > 0 && supply.Remaining > 0)
            {
                int available = surface.Concat(round.Slots).GroupBy(k => k).Sum(g => g.Count() / 3);
                Check(available * 3 >= active - supply.RefillAt, "too few triples to reach the next wave");
            }
        }

        void Pick(int kind)
        {
            Check(surface.Remove(kind), "tried to pick a submerged toy");
            round.Pick(kind);
            Refill();
        }

        Refill();
        // Some runs carry an unmatched piece across waves, so a supplier that
        // ignores the tray cannot pass by dealing only to an empty tray.
        if ((seed & 1) != 0) Pick(surface[random.Next(surface.Count)]);
        for (int step = 0; step < level.Sets; step++)
        {
            var candidates = surface.Concat(round.Slots).GroupBy(k => k)
                .Where(g => g.Count() >= 3).Select(g => g.Key).ToArray();
            Check(candidates.Length > 0, "no attainable triple");
            int kind = candidates[random.Next(candidates.Length)];
            int needed = 3 - round.Slots.Count(k => k == kind);
            for (int n = 0; n < needed; n++) Pick(kind);
            Check(round.Matched == step + 1, "triple did not resolve");
        }
        AssertThat(supply.Remaining).IsEqual(0);
        for (int k = 0; k < delivered.Length; k++)
            AssertThat(delivered[k]).IsEqual((level.Sets / level.Kinds + (k < level.Sets % level.Kinds ? 1 : 0)) * 3);
        AssertThat(surface.Count + round.Slots.Count).IsEqual(0);
        AssertThat(round.State == Outcome.Won).IsTrue();
    }
}
