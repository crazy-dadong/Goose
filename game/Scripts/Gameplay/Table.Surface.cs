using Godot;
using Goose.Items;

namespace Goose.Gameplay;

public partial class Table
{
    const float RiseDuration = .48f;
    float gathering;

    void Surface(int[] batch)
    {
        for (int i = 0; i < batch.Length; i++)
        {
            int kind = batch[i];
            float radius = SizeOf(kind);
            var best = Vector3.Zero;
            float clearance = float.NegativeInfinity;
            // Emerge in a gap, preferably near the outside of the remaining mound.
            for (int j = 0; j < 36; j++)
            {
                float angle = (j + random.NextSingle()) * Mathf.Tau / 36;
                float distance = (5.83f - radius * 1.18f) * (.6f + .4f * random.NextSingle());
                var point = Vector3.Right.Rotated(Vector3.Up, angle) * distance;
                float space = 6 - distance;
                foreach (var other in toys)
                {
                    var off = other.Position - point;
                    off.Y = 0;
                    space = Mathf.Min(space, off.Length() - other.Radius);
                }
                if (space <= clearance) continue;
                clearance = space;
                best = point;
            }
            best.Y = Bath.WaterY - radius * 1.6f;
            Spawn(kind, best, RiseDuration + i * .085f);
        }
    }

    void Rise(Toy toy, float dt)
    {
        toy.RiseTime = Mathf.Max(0, toy.RiseTime - dt);
        if (toy.RiseTime > RiseDuration) return;
        var p = toy.Position;
        float t = 1 - toy.RiseTime / RiseDuration;
        float y = Mathf.Lerp(Bath.WaterY - toy.Radius * 1.6f, SupportY + 1.18f * toy.Radius,
            Mathf.SmoothStep(0, 1, t));
        if (p.Y < Bath.WaterY && y >= Bath.WaterY) bath.Ripple(p);
        p.Y = y;
        toy.Position = p;
        toy.Visible = true;
        if (toy.RiseTime > 0) return;

        // Only hand the toy to physics once it is clear of the support plane.
        toy.CollisionMask = toy.CollisionLayer = 1;
        toy.Freeze = false;
        toy.Sleeping = false;
        toy.LinearVelocity = new Vector3(-p.X * .75f, 2.4f, -p.Z * .75f);
        toy.AngularVelocity = new Vector3(p.Z, 0, -p.X) * .4f;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Mode is Screen.Pause or Screen.Result) return;
        if (gathering <= 0) return;
        gathering -= (float)delta;
        // The late stages have fewer, lighter toys. A stronger pulse pushes
        // the outer layer underneath the centre before the current fades.
        float current = (5.6f + Stage * 2.0f) * Mathf.Clamp(gathering * 2, 0, 1);
        foreach (var toy in toys)
        {
            if (toy.RiseTime > 0)
            {
                Rise(toy, (float)delta);
                continue;
            }
            // A brief inward current crowds toys toward the middle. Once it
            // subsides, unforced bodies can sleep instead of simulating forever.
            var radial = toy.Position;
            radial.Y = 0;
            if (!toy.Sleeping && radial.LengthSquared() > 1.5f)
                toy.ApplyCentralForce(-radial * (toy.Mass * current));
        }
    }
}
