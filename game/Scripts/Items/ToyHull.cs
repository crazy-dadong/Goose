using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Goose.Items;

// Proxies are shared per species for a round. The actual mesh is still used for picking.
public sealed class ToyHull
{
    readonly List<(Shape3D shape, Transform3D local)> parts = new();
    // Local support vertices include even the float's off-centre head and rim.
    readonly List<Vector3> support = new();
    static readonly Vector3[] directions = Directions();

    static Vector3[] Directions()
    {
        var samples = new List<Vector3> { Vector3.Up, Vector3.Down, Vector3.Right,
            Vector3.Left, Vector3.Forward, Vector3.Back };
        for (int i = 0; i < 42; i++)
        {
            float y = 1 - (i + .5f) / 21f;
            float r = Mathf.Sqrt(1 - y * y);
            samples.Add(new Vector3(r * Mathf.Cos(i * 2.39996f), y, r * Mathf.Sin(i * 2.39996f)));
        }
        return samples.ToArray();
    }

    public ToyHull(Mesh mesh, int kind, float radius)
    {
        using var arrays = mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        void Shell(Func<Vector3, bool> accepts)
        {
            // Keep only extremal points. Round corners make a jammed pile easier to loosen.
            var cloud = vertices.Where(accepts).ToArray();
            if (cloud.Length < 4) throw new InvalidOperationException($"Empty hull for kind {kind}");
            var points = new HashSet<Vector3>();
            foreach (var d in directions)
            {
                Vector3 tip = cloud[0];
                float max = d.Dot(tip);
                foreach (var v in cloud)
                {
                    float score = d.Dot(v);
                    if (score > max) { max = score; tip = v; }
                }
                points.Add(tip * radius);
            }
            support.AddRange(points);
            var shape = new ConvexPolygonShape3D { Points = points.ToArray(), Margin = .018f * radius };
            parts.Add((shape, Transform3D.Identity));
        }
        switch (kind)
        {
            case Toy.FestivalOffset + 9:
            case Toy.FestivalOffset + 19:
                for (int i = 0; i < 10; i++)
                {
                    var radial = Vector3.Back.Rotated(Vector3.Up, i*Mathf.Tau/10);
                    Shell(v => v.Dot(radial) >= .94f * new Vector2(v.X, v.Z).Length());
                }
                break;
            case 0:
                Shell(v => v.Y <= .04f || v.Z < -.7f);
                Shell(v => v.Y >= -.1f && v.Z > -.28f);
                break;
            case 1:
                Shell(v => Mathf.Abs(v.X) < .48f);
                Shell(v => Mathf.Abs(v.X) > .4f && v.Y > .05f && v.Z > -.62f);
                Shell(v => Mathf.Abs(v.X) > .4f && v.Y <= .05f && v.Z > -.62f);
                break;
            case 3:
                // A single convex hull would seal the hole. Eight overlapping segments
                // leave the center permeable to a small toy or a pointed wing.
                var segment = new BoxShape3D { Size = new Vector3(.69f, .44f, .51f) * radius,
                    Margin = .055f * radius };
                for (int i = 0; i < 8; i++)
                {
                    var basis = new Basis(Vector3.Up, i * Mathf.Tau / 8);
                    parts.Add((segment, new Transform3D(basis, basis * new Vector3(0, -.115f, .835f) * radius)));
                    var pose = parts[^1].local;
                    var box = new Aabb(-segment.Size * .5f, segment.Size);
                    for (int c = 0; c < 8; c++) support.Add(pose * box.GetEndpoint(c));
                }
                Shell(v => v.Y > .12f && v.Z > .45f);
                break;
            case 4:
                Shell(v => v.Y < .69f);
                Shell(v => v.Y > .61f && v.X < 0);
                Shell(v => v.Y > .61f && v.X > 0);
                break;
            case 5:
                Shell(v => v.Z < -.10f);
                Shell(v => v.Z > -.20f);
                break;
            case 6:
                Shell(v => v.Z < -.55f);
                Shell(v => v.Z > -.65f);
                break;
            default:
                Shell(_ => true);
                break;
        }
    }

    public (float bottom, float top, float reach) Extents(Basis orientation)
    {
        float bottom = 0, top = 0, reachSquared = 0;
        foreach (var v in support)
        {
            var p = orientation * v;
            bottom = Mathf.Max(bottom, -p.Y);
            top = Mathf.Max(top, p.Y);
            reachSquared = Mathf.Max(reachSquared, p.X * p.X + p.Z * p.Z);
        }
        return (bottom, top, Mathf.Sqrt(reachSquared));
    }

    public void Attach(RigidBody3D toy)
    {
        foreach (var (shape, local) in parts)
            toy.AddChild(new CollisionShape3D { Shape = shape, Transform = local });
    }
}
