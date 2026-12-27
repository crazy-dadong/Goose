using System.Linq;
using System.Collections.Generic;
using Godot;
using Goose.Items;

namespace Goose.Gameplay;

public partial class Table
{
    readonly record struct Lift(Toy Toy, Vector2 Point, float StartY, float EndY, float Duration, float Reach, bool Central);
    readonly List<Lift> rising = new();

    float PlacementLimit(Vector2 direction, float inset)
    {
        if (!NewYear) return Bath.Radius - inset;
        return Mathf.Min((NewYearRoom.HalfWidth - inset) / Mathf.Max(.001f, Mathf.Abs(direction.X)),
            (NewYearRoom.HalfDepth - inset) / Mathf.Max(.001f, Mathf.Abs(direction.Y)));
    }

    void FillPile(int[] deck)
    {
        // Sample a low landing site on the current pile. This is a placement
        // bias only: after placement the toys are free to roll outwards.
        var submerged = new List<Toy>();
        var placed = new List<(Vector3 pos, float radius, float top)>(deck.Length);
        // Some small pieces start below the big ones. Their tips can be
        // spotted between the layers even while their centres are hidden.
        int baseCount = deck.Length >= 30 ? deck.Length * 2 / 3 : deck.Length;
        foreach (int kind in deck)
        {
            var toy = CreateToy(kind);
            if (placed.Count + submerged.Count >= baseCount && (NewYear ? FestivalSizes[kind] <= 1.28f : Sizes[kind] <= .8f))
            {
                submerged.Add(toy);
                continue;
            }
            var (bottom, top, reach) = hulls[kind].Extents(toy.Basis);
            float radius = (toy.Radius + reach) * (NewYear ? .391f : .44f);
            float score = float.PositiveInfinity;
            var best = Vector3.Zero;
            float rotation = random.NextSingle() * Mathf.Tau;
            for (int i = 0; i < 72; i++)
            {
                var direction = Vector2.Right.Rotated(-rotation - i * 2.39996f);
                float distance = Mathf.Sqrt((i + random.NextSingle()) / 72) * PlacementLimit(direction, .14f + reach);
                var p = direction * distance;
                float y = SupportHeight(toy) + bottom + .035f;
                foreach (var other in placed)
                {
                    float gap = radius + other.radius;
                    float x = p.X - other.pos.X, z = p.Y - other.pos.Z;
                    float overlap = gap * gap - x * x - z * z;
                    if (overlap <= 0) continue;
                    y = Mathf.Max(y, other.pos.Y + (bottom + other.top) * Mathf.Sqrt(overlap) / gap);
                }
                // Start inside the play area instead of dropping the last
                // layer from behind the HUD. It will press up from below.
                if (y + top > 8.4f - distance * .42f) continue;
                float rank = y + (NewYear ? .68f : .34f) * distance + random.NextSingle() * .14f;
                if (rank >= score) continue;
                score = rank;
                best = new Vector3(p.X, y, p.Y);
            }
            if (float.IsPositiveInfinity(score))
            {
                submerged.Add(toy);
                continue;
            }
            placed.Add((best, radius, top));
            Place(toy, best);
        }
        QueueLifts(submerged, .075f);
    }

    void Surface(int[] batch)
    {
        if (batch.Length != 0) QueueLifts(batch.Select(CreateToy).ToList(), batch.Length >= 12 ? .035f : .14f);
    }

    void QueueLifts(List<Toy> batch, float spacing, bool central = false)
    {
        if (batch.Count == 0) return;
        // Snapshot just the lower layer. Avoid querying live node transforms
        // in the placement loop and leave space for simultaneous lifts.
        var lower = new List<(Vector2 pos, float radius)>();
        foreach (var other in toys)
        {
            var p = other.Position;
            if (other.RiseTime == 0 && p.Y < SupportHeight(other) + 1.65f * other.Radius)
                lower.Add((new Vector2(p.X, p.Z), other.Radius));
        }
        float delay = 0;
        // Fast clears can queue another batch before the previous one surfaces.
        if (central)
            foreach (var lift in rising)
                if (lift.Central) delay = Mathf.Max(delay, lift.Toy.RiseTime - lift.Duration + spacing);
        float turn = random.NextSingle() * Mathf.Tau;
        foreach (var toy in batch)
        {
            var (bottom, top, reach) = hulls[toy.Kind].Extents(toy.Basis);
            float from = PlayFloorY - top - .08f;
            float to = SupportHeight(toy) + bottom + .035f;
            float duration = central ? .65f + .14f * (to - from) : .5f + .23f * (to - from);
            var scheduled = rising.OrderBy(lift => lift.Toy.RiseTime - lift.Duration).ToArray();
            float score = float.NegativeInfinity;
            var best = Vector2.Zero;
            float start = delay;
            float angle = random.NextSingle() * Mathf.Tau;
            for (int i = 0; i < 70; i++)
            {
                var direction = Vector2.Right.Rotated(i < 64 ? angle + i * 2.39996f : turn + (i - 64) * Mathf.Tau / 6);
                float radius = PlacementLimit(direction, .2f + reach);
                // Scale both axes by sqrt(area fraction), preserving the container shape.
                if (central) radius = Mathf.Min(radius, PlacementLimit(direction, 0) * Mathf.Sqrt(.2f));
                float distance = radius * (i < 64 ? Mathf.Sqrt((i + random.NextSingle()) / 64) : 1);
                var point = direction * distance;
                float gap = NewYear ? Mathf.Min(NewYearRoom.HalfWidth - Mathf.Abs(point.X),
                    NewYearRoom.HalfDepth - Mathf.Abs(point.Y)) - .1f : Bath.Radius - .1f - distance;
                foreach (var other in lower)
                    gap = Mathf.Min(gap, point.DistanceTo(other.pos) - other.radius);
                // Fit into gaps between lifts along overlapping paths.
                float earliest = delay;
                foreach (var lift in scheduled)
                {
                    if (earliest + duration + .04f <= lift.Toy.RiseTime - lift.Duration) break;
                    float combinedReach = lift.Reach + reach;
                    if (point.DistanceSquaredTo(lift.Point) < combinedReach * combinedReach)
                        earliest = Mathf.Max(earliest, lift.Toy.RiseTime + .04f);
                }
                float rank = gap + .28f * distance - (earliest - delay) * 8;
                if (rank <= score) continue;
                score = rank;
                best = point;
                start = earliest;
            }
            toy.FreezeMode = RigidBody3D.FreezeModeEnum.Kinematic;
            toy.Freeze = true;
            toy.CollisionLayer = toy.CollisionMask = 0;
            toy.RiseTime = duration + start;
            toy.Visible = false;
            Place(toy, new Vector3(best.X, from, best.Y));
            rising.Add(new Lift(toy, best, from, to, duration, reach, central));
            delay = start + spacing;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Mode is Screen.Pause or Screen.Result) return;
        for (int i = rising.Count - 1; i >= 0; i--)
        {
            var lift = rising[i];
            var toy = lift.Toy;
            toy.RiseTime = Mathf.Max(0, toy.RiseTime - (float)delta);
            if (toy.RiseTime > lift.Duration) continue;
            if (!toy.Visible)
            {
                // Start below every supported toy, before first contact.
                toy.CollisionLayer = toy.CollisionMask = ToyLayer;
                toy.Visible = true;
            }
            float t = 1 - toy.RiseTime / lift.Duration;
            var p = toy.Position;
            float y = Mathf.Lerp(lift.StartY, lift.EndY, Mathf.SmoothStep(0, 1, t));
            if (!NewYear && p.Y < Bath.WaterY && y >= Bath.WaterY) bath.Ripple(p);
            p.Y = y;
            toy.Position = p;
            if (toy.RiseTime > 0) continue;

            // Stop the vertical motion and let the new center pieces roll out.
            toy.CollisionMask = ToyLayer | SupportMask(toy);
            toy.Freeze = false;
            toy.Sleeping = false;
            toy.LinearVelocity = toy.AngularVelocity = Vector3.Zero;
            if (lift.Central)
                toy.LinearVelocity = new Vector3(lift.Point.X, 0, lift.Point.Y).Normalized() * .65f;
            rising.RemoveAt(i);
        }
    }
}
