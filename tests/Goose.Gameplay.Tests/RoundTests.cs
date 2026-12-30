using System;
using System.Linq;
using GdUnit4;
using Goose.Core;
using static GdUnit4.Assertions;

namespace Goose.Gameplay.Tests;

[TestSuite]
public class RoundTests
{
    [TestCase]
    public void DeckAlwaysHasCompleteSets()
    {
        foreach (var level in Level.All.Where(level => !level.Endless))
            for (int seed = 0; seed < 100; seed++)
            {
                var deck = level.Deal(new Random(seed));
                AssertThat(deck.Length).IsEqual(level.Sets * 3);
                AssertThat(deck.GroupBy(x => x).All(group => group.Count() % 3 == 0)).IsTrue();
                AssertThat(deck.Distinct().Count()).IsEqual(level.Kinds);
            }
    }

    [TestCase]
    public void SeventhPickCanClearANonAdjacentTriple()
    {
        var game = new Round(Level.All[0]);
        foreach (int i in new[] { 1, 2, 3, 1, 2, 4 }) game.Pick(i);
        AssertThat(game.Pick(1)).IsTrue();
        game.ResolvePendingMatch();
        AssertThat(string.Join(",", game.Slots)).IsEqual("2,3,2,4");
        AssertThat(game.State == Outcome.Playing).IsTrue();
    }

    [TestCase]
    public void RapidPicksBeyondATripleStillResolve()
    {
        // Reported bug: five picks of one kind while the third is still armed
        // must resolve the triple and keep the extras, not strand the tray.
        var game = new Round(Level.All[3]);
        game.Pick(5); game.Pick(5);
        AssertThat(game.Pick(5)).IsTrue();
        game.Pick(5); game.Pick(5);
        AssertThat(game.ResolvePendingMatch()).IsTrue();
        AssertThat(game.Matched).IsEqual(1);
        AssertThat(game.Slots.Count).IsEqual(2);
        AssertThat(game.Pick(5)).IsTrue();
        AssertThat(game.ResolvePendingMatch()).IsTrue();
        AssertThat(game.Matched).IsEqual(2);
        AssertThat(game.Slots.Count).IsEqual(0);
    }

    [TestCase]
    public void SixPicksResolveAsTwoTriples()
    {
        // Picking a whole set's worth during the hold window must resolve as
        // two triples: the extras re-arm instead of stranding in the tray.
        var game = new Round(Level.All[3]);
        foreach (int i in new[] { 2, 2, 2, 2, 2, 2 }) game.Pick(i);
        AssertThat(game.ResolvePendingMatch()).IsTrue();
        AssertThat(game.Matched).IsEqual(1);
        AssertThat(game.Slots.Count).IsEqual(3);
        AssertThat(game.HasPendingMatch).IsTrue();
        AssertThat(game.ResolvePendingMatch()).IsTrue();
        AssertThat(game.Matched).IsEqual(2);
        AssertThat(game.Slots.Count).IsEqual(0);
    }

    [TestCase]
    public void TwoArmedTriplesResolveIndependently()
    {
        var game = new Round(Level.All[3]);
        foreach (int i in new[] { 1, 1, 1, 2, 2, 2 }) game.Pick(i);
        AssertThat(game.ResolvePendingMatch()).IsTrue();
        AssertThat(game.ResolvePendingMatch()).IsTrue();
        AssertThat(game.Matched).IsEqual(2);
        AssertThat(game.Slots.Count).IsEqual(0);
    }

    [TestCase]
    public void UndoOfAnArmedTripleDoesNotStrandSlots()
    {
        var game = new Round(Level.All[3]);
        game.Pick(7); game.Pick(7); game.Pick(7);
        AssertThat(game.ReturnItems(true).Length).IsEqual(1);
        AssertThat(game.ResolvePendingMatch()).IsFalse();
        AssertThat(game.Matched).IsEqual(0);
        AssertThat(game.Slots.Count).IsEqual(2);
        AssertThat(game.Pick(7)).IsTrue();
        AssertThat(game.ResolvePendingMatch()).IsTrue();
        AssertThat(game.Matched).IsEqual(1);
        AssertThat(game.Slots.Count).IsEqual(0);
    }

    [TestCase]
    public void OverflowEndsTheRound()
    {
        var game = new Round(Level.All[1]);
        for (int i = 0; i < 7; i++) game.Pick(i);
        AssertThat(game.State == Outcome.Full).IsTrue();
        AssertThat(game.ReturnItems(false).Length).IsEqual(0);
        game.Pick(0);
        AssertThat(game.Slots.Count).IsEqual(7);
    }

    [TestCase]
    public void ToolsHaveLimitedCharges()
    {
        var game = new Round(Level.All[0]);
        game.ReturnItems(true);
        AssertThat(game.Undos).IsEqual(3);
        foreach (int i in new[] { 1, 2, 3, 4, 0 }) game.Pick(i);
        AssertThat(game.ReturnItems(true).Single()).IsEqual(0);
        AssertThat(string.Join(",", game.ReturnItems(false))).IsEqual("2,3,4");
        AssertThat(game.ReturnItems(false).Length).IsEqual(0);
        AssertThat(game.Slots.Single()).IsEqual(1);
        AssertThat(game.Shuffle()).IsTrue();
        AssertThat(game.Shuffle()).IsTrue();
        AssertThat(game.Shuffle()).IsFalse();
    }

    [TestCase]
    public void TimeoutLocksInput()
    {
        var game = new Round(Level.All[0]);
        game.Tick(Level.All[0].Seconds + 1);
        game.Pick(1);
        AssertThat(game.State == Outcome.Timeout).IsTrue();
        AssertThat(game.Slots.Count).IsEqual(0);
    }

    [TestCase]
    public void EveryLevelCanBeWon()
    {
        foreach (var level in Level.All.Where(level => !level.Endless))
        {
            var game = new Round(level);
            foreach (int i in level.Deal(new Random(42)).Order()) { game.Pick(i); game.ResolvePendingMatch(); }
            game.Tick(999);
            AssertThat(game.State == Outcome.Won).IsTrue();
            AssertThat(game.Slots.Count).IsEqual(0);
        }
    }
}
