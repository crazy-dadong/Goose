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
            var first = supply.Opening();
            AssertThat(first.Length).IsEqual(level.SurfaceLimit);
            // Moving two pieces into the tray doesn't open space for a new wave.
            AssertThat(supply.Refill(first.Length - 2, 2).Any()).IsFalse();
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
        var initial = supply.Opening();
        var pair = initial.GroupBy(k => k).First(g => g.Count() >= 2).Key;
        var rest = initial.ToList();
        rest.Remove(pair);
        rest.Remove(pair);
        int before = supply.Remaining;
        var next = supply.Shuffle(rest);
        AssertThat(supply.Remaining).IsEqual(before);
        AssertThat(next.Length).IsEqual(rest.Count);
        AssertThat(next.Contains(pair)).IsTrue();
    }

    [TestCase]
    public void BatchRefillKeepsTheOpeningOrderRegardlessOfTray()
    {
        var level = Level.All[3];
        var all = new ToySupply(level with { SurfaceLimit = level.Sets * 3 }, new Random(17)).Opening();
        var supply = new ToySupply(level, new Random(17));
        AssertThat(supply.Opening().SequenceEqual(all.Take(supply.Limit))).IsTrue();
        AssertThat(supply.Refill(73, 2).Any()).IsFalse();
        var batch = supply.Refill(72, 2);
        AssertThat(batch.Length).IsEqual(6);
        AssertThat(batch.SequenceEqual(all.Skip(supply.Limit).Take(6))).IsTrue();
        AssertThat(supply.Remaining).IsEqual(all.Length - supply.Limit - 6);
        int Clean(System.Collections.Generic.IEnumerable<int> seq)
        {
            int[] d = seq.ToArray();
            int n = 0;
            for (int i = 0; i + 2 < d.Length; i++)
                if (d[i] == d[i + 1] && d[i] == d[i + 2]) n++;
            return n;
        }
        // Progressive deal: the opening stays in clean triples while the tail mixes out.
        int head = Clean(all.Take(supply.Limit)), tail = Clean(all.Skip(all.Length - supply.Limit));
        AssertThat(head).IsGreater(tail + 10);
        AssertThat(all.Take(supply.Limit).GroupBy(k => k).Any(g => g.Count() % 3 != 0)).IsTrue();
    }

    [TestCase]
    public void OpeningIsLargerThanTheRecurringRefillBand()
    {
        var supply = new ToySupply(Level.All[0], new Random(12));
        AssertThat(supply.Opening().Length).IsEqual(72);
        AssertThat(supply.Refill(51, 0).Length).IsEqual(0);
        AssertThat(supply.Refill(48, 0).Length).IsEqual(6);
        AssertThat(supply.Refill(51, 0).Length).IsEqual(0);
        AssertThat(supply.Refill(48, 0).Length).IsEqual(3);
        AssertThat(supply.Remaining).IsEqual(0);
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
            int expected = surface.Count <= supply.RefillAt ? Math.Min(Math.Min(level.RefillSize, before), supply.Limit - surface.Count - round.Slots.Count) : 0;
            var batch = supply.Refill(surface.Count, round.Slots.Count);
            Check(batch.Length == expected && before == supply.Remaining + expected, "reserve balance");
            foreach (int kind in batch) delivered[kind]++;
            surface.AddRange(batch);
            int active = surface.Count + round.Slots.Count;
            Check(active <= supply.Limit, "surface limit");
            Check(active + supply.Remaining + round.Matched * 3 == total, "toy conservation");
        }

        void Pick(int kind)
        {
            Check(surface.Remove(kind), "tried to pick a submerged toy");
            bool match = round.Pick(kind);
            round.ResolvePendingMatch();
            if (match) Refill();
        }

        surface.AddRange(supply.Opening());
        foreach (int kind in surface) delivered[kind]++;
        Refill();
        // Carry an unmatched piece through subsequent refills on alternate runs.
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
