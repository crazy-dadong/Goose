using Godot;
using System;
using System.Collections.Generic;

namespace Goose.Gameplay;

/// <summary>The visible bath and pick rays use the same level waterline and rim.</summary>
public partial class Bath : Node3D
{
    public const float WaterY = -.4f, RimY = 2.98f;
    public const float Radius = 6.72f;
    public const float RadiusScale = Radius / 6f;
    const float BottomY = -1.34f;
    const string Ivory = "fff3d5", Brass = "f5ad4f", Honey = "ba692e", Teal = "1b958d";
    readonly Dictionary<string, StandardMaterial3D> materials = new();
    readonly Dictionary<(Mesh, string), List<Transform3D>> parts = new();
    readonly SphereMesh orb = new() { Radius = 1, Height = 2, RadialSegments = 20, Rings = 12 };
    readonly CylinderMesh rod = new() { TopRadius = 1, BottomRadius = 1, Height = 1, RadialSegments = 28 };
    ShaderMaterial water = null!;
    readonly Vector3[] ripples = new Vector3[3];
    int nextRipple;

    public override void _Ready()
    {
        Name = "Spa";
        AddSurface("Tiles", new PlaneMesh { Size = new(140, 140) }, "tiles", -1.4f);
        // The top face seals the bowl at the pick waterline. Hidden objects must
        // not bleed through the colour or depth buffer as they surface.
        water = AddSurface("Water", new CylinderMesh
        {
            TopRadius = 6.01f * RadiusScale, BottomRadius = 6.01f * RadiusScale, Height = .12f, RadialSegments = 128
        }, "water", WaterY - .06f);
        water.SetShaderParameter("basin_radius", Radius);
        SetProcess(false);
        Backdrop();
        Basin();
        AddBubbles();
        Faucet();
        Decor();

        // Repeated details (flowers, leaves, brass fittings) share one draw per mesh and finish.
        foreach (var ((geometry, finish), instances) in parts)
        {
            var batch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = geometry,
                InstanceCount = instances.Count
            };
            for (int i = 0; i < instances.Count; i++) batch.SetInstanceTransform(i, instances[i]);
            AddChild(new MultiMeshInstance3D { Multimesh = batch, MaterialOverride = Paint(finish) });
        }
        parts.Clear();
    }

    // Share one material and a bounded set of ripple origins, even for a whole
    // wave of new toys. No particles or nodes are needed per interaction.
    public void Ripple(Vector3 worldPosition)
    {
        var point = ToLocal(worldPosition);
        ripples[nextRipple] = new Vector3(point.X, point.Z, 1);
        nextRipple = (nextRipple + 1) % ripples.Length;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        bool active = false;
        for (int i = 0; i < ripples.Length; i++)
        {
            ripples[i].Z = Mathf.Max(0, ripples[i].Z - (float)delta * 1.08f);
            active |= ripples[i].Z > 0;
        }
        water.SetShaderParameter("ripples", ripples);
        if (!active) SetProcess(false);
    }

    void AddBubbles()
    {
        var foam = new ShaderMaterial { Shader = GD.Load<Shader>("res://scenes/main/bubbles.gdshader") };
        var bubbles = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = orb,
            InstanceCount = 22
        };
        for (int i = 0; i < bubbles.InstanceCount; i++)
        {
            float a = Mathf.Tau * i / bubbles.InstanceCount;
            float r = .10f + .034f * (i * 13 % 6);
            float distance = Radius - .45f + .25f * Mathf.Sin(i * 17);
            Vector3 p = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * distance + Vector3.Up * WaterY;
            bubbles.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.One * r), p));
        }
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = bubbles, MaterialOverride = foam, ExtraCullMargin = 4,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    ShaderMaterial AddSurface(string name, Mesh mesh, string effect, float height)
    {
        var finish = new ShaderMaterial { Shader = GD.Load<Shader>($"res://scenes/main/bath_{effect}.gdshader") };
        AddChild(new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = finish, Position = Vector3.Up * height });
        return finish;
    }

    StandardMaterial3D Paint(string color)
    {
        if (materials.TryGetValue(color, out var cached)) return cached;
        bool metal = color is Brass or Honey;
        return materials[color] = new StandardMaterial3D
        {
            AlbedoColor = new Color(color),
            Metallic = metal ? .37f : 0f,
            Roughness = metal ? .23f : .46f,
            ClearcoatEnabled = color is Brass or Ivory or Teal,
            Clearcoat = .34f
        };
    }

    void Piece(Mesh shape, string color, Vector3 center, Vector3 scale, Basis? rotation = null)
    {
        var key = (shape, color);
        if (!parts.TryGetValue(key, out var group)) parts[key] = group = new();
        group.Add(new Transform3D((rotation ?? Basis.Identity) * Basis.FromScale(scale), center));
    }

    void Ball(string color, Vector3 p, float r) => Piece(orb, color, p, Vector3.One * r);
    void Post(string color, Vector3 p, float r, float h) => Piece(rod, color, p, new(r, h, r));

    void Span(string color, Vector3 a, Vector3 b, float r, bool rounded = false)
    {
        var axis = b - a;
        var basis = new Basis(new Quaternion(Vector3.Up, axis.Normalized()));
        Piece(rounded ? orb : rod, color, (a + b) / 2, new(r, axis.Length() * (rounded ? .5f : 1), r), basis);
    }

    // Join closed cross sections. Reversing the profile turns the outer shell into the inner bowl.
    void Sweep(string name, string color, int rows, int sides, Func<int, float, Vector3> vertex)
    {
        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        for (int row = 0; row < rows; row++)
            for (int s = 0; s < sides; s++)
                mesh.AddVertex(vertex(row, Mathf.Tau * s / sides));
        for (int row = 0; row < rows - 1; row++)
            for (int s = 0; s < sides; s++)
            {
                int a = row * sides + s, b = row * sides + (s + 1) % sides;
                mesh.AddIndex(a); mesh.AddIndex(a + sides); mesh.AddIndex(b);
                mesh.AddIndex(b); mesh.AddIndex(a + sides); mesh.AddIndex(b + sides);
            }
        mesh.GenerateNormals();
        AddChild(new MeshInstance3D { Name = name, Mesh = mesh.Commit(), MaterialOverride = Paint(color) });
    }

    void Basin()
    {
        void Ring(string name, string color, int flutes, params (float Radius, float Y)[] profile)
        {
            Sweep(name, color, profile.Length, flutes > 0 ? flutes * 8 : 160, (i, a) =>
            {
                var (radius, y) = profile[i];
                // Stretch the straight wall, keeping the foot and rim profiles intact.
                y += (RimY - 1.46f) * Mathf.Clamp((y + .64f) / 1.1f, 0, 1);
                radius *= RadiusScale;
                if (flutes > 0) radius += .046f * Mathf.Cos(flutes * a);
                return new(radius * Mathf.Sin(a), y, radius * Mathf.Cos(a));
            });
        }
        Ring("Foot", "175b5b", 0, (5.82f, -1.4f), (5.93f, -1.36f), (5.98f, -1.14f), (6.06f, -1.09f));
        Ring("LowerBand", Brass, 0, (5.90f, -1.25f), (6.04f, -1.23f), (6.13f, -1.11f), (6.10f, -.98f));
        Ring("FlutedBody", Teal, 68, (6.01f, -1.15f), (6.13f, -1.01f), (6.24f, -.64f),
            (6.31f, .46f), (6.33f, 1.04f), (6.26f, 1.16f));
        Ring("BrassBead", Brass, 0, (6.29f, .88f), (6.40f, .92f), (6.42f, 1.04f), (6.36f, 1.10f));
        Ring("Porcelain", Ivory, 0, (6.27f, 1.02f), (6.44f, 1.07f), (6.52f, 1.18f), (6.51f, 1.31f),
            (6.46f, 1.4f), (6.34f, 1.46f), (6.16f, 1.46f), (6.04f, 1.39f), (5.98f, 1.27f),
            (5.98f, 1.14f), (6.02f, 1.00f));
        Ring("Lining", "84d9d6", 0, (6.02f, 1.00f), (5.98f, .64f),
            (5.98f, -.64f), (5.96f, -1.03f), (5.80f, -1.22f), (5.2f, BottomY), (0f, BottomY));
    }

    void Faucet()
    {
        var basePoint = BasinAnchor(-2.58f, RimY - .01f, -5.68f);
        var tilt = new Basis(Vector3.Up, .43f);
        Vector3 At(float x, float y, float z = 0) => basePoint + tilt * new Vector3(x, y, z);
        Post(Honey, At(0, .01f), .35f, .14f);
        Piece(orb, Brass, At(0, .095f), new(.36f, .16f, .36f));
        Post(Brass, At(0, .68f), .154f, 1.24f);
        Post(Honey, At(0, .42f), .192f, .07f);
        Post(Brass, At(0, .48f), .201f, .085f);
        Sweep("SwanNeck", Brass, 33, 20, (i, a) =>
        {
            float t = Mathf.Pi * i / 32;
            float b = .69f - .154f * Mathf.Cos(a);
            return At(.154f * Mathf.Sin(a), 1.295f + b * Mathf.Sin(t), .69f - b * Mathf.Cos(t));
        });
        Post(Brass, At(0, 1.22f, 1.38f), .154f, .18f);
        Post(Honey, At(0, 1.13f, 1.38f), .213f, .14f);
        Post(Brass, At(0, 1.08f, 1.38f), .226f, .092f);
        Post("513739", At(0, 1.02f, 1.38f), .163f, .026f);
        foreach (int side in new[] { -1, 1 })
        {
            float x = side * .78f;
            Post(Brass, At(x, .045f), .25f, .16f);
            Post(Honey, At(x, .22f), .103f, .33f);
            Ball(Brass, At(x, .405f), .185f);
            Span(Brass, At(x - .31f, .41f), At(x + .31f, .41f), .081f);
            Span(Brass, At(x, .41f, -.26f), At(x, .41f, .26f), .081f);
            foreach (int end in new[] { -1, 1 })
            {
                Ball(Ivory, At(x + .31f * end, .41f), .119f);
                Ball(Ivory, At(x, .41f, .26f * end), .119f);
            }
            Post(side < 0 ? "ff8463" : "77e1ff", At(x, .57f), .096f, .055f);
        }
    }

    void Decor()
    {
        // The tray and its feet stay outside the radius of the porcelain.
        var seat = BasinAnchor(3.18f, .48f, -7.29f);
        for (int i = 0; i < 3; i++)
        {
            var outwards = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / 3);
            Span("a75733", seat + outwards * .83f, seat + outwards * 1.02f - Vector3.Up * 1.88f, .145f);
        }
        Post("bb7047", seat, 1.34f, .32f);
        Post("e19959", seat + Vector3.Up * .16f, 1.36f, .135f);
        Post("fabb74", seat + Vector3.Up * .23f, 1.26f, .04f);
        Pump(seat + new Vector3(-.42f, .25f, -.19f), "db89ad", 1.08f);
        Pump(seat + new Vector3(.57f, .25f, .25f), "75c3ce", .81f);
        Plant(BasinAnchor(-6.53f, -1.4f, -5.07f), 1.52f, "cf7350");
        Plant(BasinAnchor(6.51f, -1.4f, -6.18f), 1.67f, "f7b47f");
        Plant(BasinAnchor(6.54f, -1.4f, 3.98f), .95f, "e58961");
        Towels();
    }

    static Vector3 BasinAnchor(float x, float y, float z) => new(x * RadiusScale, y, z * RadiusScale);

    void Backdrop()
    {
        // A shallow arc keeps the room framed on either side of the orbit. Leave
        // the front open so the low camera never passes through the wall.
        const int segments = 96;
        const float radius = 14.6f;
        var tile = new ShaderMaterial { Shader = GD.Load<Shader>("res://scenes/main/bath_wall.gdshader") };
        void Arc(string name, Material material, params (float R, float Y)[] profile)
        {
            using var mesh = new SurfaceTool();
            mesh.Begin(Mesh.PrimitiveType.Triangles);
            for (int i = 0; i < profile.Length; i++)
                for (int j = 0; j <= segments; j++)
                {
                    float a = 3.1f * (j / (float)segments - .5f);
                    var (r, y) = profile[i];
                    mesh.AddVertex(new(Mathf.Sin(a) * r, y, -Mathf.Cos(a) * r));
                    if (i == 0 || j == 0) continue;
                    int n = i * (segments + 1) + j;
                    mesh.AddIndex(n - segments - 2); mesh.AddIndex(n - 1); mesh.AddIndex(n);
                    mesh.AddIndex(n - segments - 2); mesh.AddIndex(n); mesh.AddIndex(n - segments - 1);
                }
            mesh.GenerateNormals();
            AddChild(new MeshInstance3D
            {
                Name = name, Mesh = mesh.Commit(), MaterialOverride = material,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
        }
        Arc("MintWall", tile, (radius, -1.45f), (radius, 13));
        Arc("Skirting", Paint(Ivory), (14.35f, -1.45f), (14.35f, -1.12f), (14.42f, -1.04f), (radius, -1.02f));
        Arc("TileEdging", Paint("529b93"), (14.4f, -1.0f), (14.4f, -.91f), (radius, -.9f));
        Arc("Cornice", Paint(Ivory), (radius, 2.68f), (14.4f, 2.74f), (14.36f, 2.88f),
            (14.39f, 3.01f), (radius, 3.06f));
        Arc("CorniceBead", Paint(Brass), (14.34f, 2.76f), (14.34f, 2.82f), (14.4f, 2.85f));

        var shelf = new BoxMesh();
        foreach (int side in new[] { -1, 1 })
        {
            var tilt = new Basis(Vector3.Up, -.486f * side);
            Vector3 At(float x, float h, float z = 0) => tilt * new Vector3(x, h, z - 13.99f);
            Piece(shelf, "c47d4e", At(0, -.035f), new(3.5f, .23f, 1.29f), tilt);
            Piece(shelf, "e7aa73", At(0, .066f), new(3.57f, .095f, 1.33f), tilt);
            foreach (int sign in new[] { -1, 1 })
                Span(Brass, At(1.32f * sign, -.74f, -.51f), At(1.32f * sign, -.08f, .46f), .064f);
            if (side < 0)
            {
                Roll(-.82f, .52f, "f8e7cf", "edc9aa");
                Roll(.02f, .52f, "e4b4bf", "cc849a");
                Roll(.86f, .52f, "8bc9bf", "68a49d");
                Roll(-.4f, 1.23f, "8bc9bf", "68a49d");
                Roll(.44f, 1.23f, "f8e7cf", "edc9aa");
            }
            else
            {
                Pump(At(-.95f, .12f), "f8bd88", .78f);
                Pump(At(-.07f, .12f), "b7a6cb", .95f);
                Post("edb896", At(.92f, .43f), .49f, .61f);
                Post(Ivory, At(.92f, .81f), .51f, .19f);
            }

            void Roll(float x, float y, string towel, string fold)
            {
                Span(towel, At(x, y, -.48f), At(x, y, .5f), .415f);
                Span(fold, At(x, y, .49f), At(x, y, .518f), .298f);
                Span(towel, At(x, y, .51f), At(x, y, .542f), .222f);
                Span(fold, At(x, y, .54f), At(x, y, .56f), .109f);
            }
        }
    }

    void Plant(Vector3 foot, float scale, string planter)
    {
        Vector3 At(float h) => foot + Vector3.Up * (h * scale);
        Post(planter, At(.55f), .68f * scale, 1.10f * scale);
        Post(Ivory, At(.91f), .685f * scale, .09f * scale);
        Post(planter, At(1.07f), .76f * scale, .22f * scale);
        Post("78432b", At(1.18f), .66f * scale, .03f * scale);
        for (int i = 0; i < 14; i++)
        {
            float a = 2.4f * i;
            Vector3 axis = Vector3.Right.Rotated(Vector3.Up, a);
            var origin = At(1.12f) + axis * .15f * scale;
            var tip = At(1.63f + .085f * i) + axis * (1.53f - .083f * i) * scale;
            var upward = (tip - origin).Normalized();
            var side = Vector3.Up.Cross(upward).Normalized();
            var normal = side.Cross(upward);
            string color = (i % 4) switch { 0 => "439865", 1 => "98c560", 2 => "63b96e", _ => "379a78" };
            Piece(orb, color, (origin + tip) / 2, new(.33f * scale, origin.DistanceTo(tip) * .5f, .114f * scale),
                new Basis(side, upward, normal));
            if (i == 4 || i == 10) Blossom(tip - axis * .12f * scale, .34f * scale);
        }
    }

    void Blossom(Vector3 point, float size)
    {
        for (int j = 0; j < 5; j++)
        {
            Vector3 petal = Vector3.Right.Rotated(Vector3.Up, j * Mathf.Tau / 5);
            Span("fff4e4", point, point + (petal + Vector3.Up * .31f) * size, .35f * size, true);
        }
        Ball("ffae2d", point + Vector3.Up * .22f * size, size * .37f);
    }

    void Pump(Vector3 foot, string color, float s)
    {
        Vector3 At(float h) => foot + Vector3.Up * h * s;
        Post(color, At(.69f), .45f * s, 1.24f * s);
        Piece(orb, color, At(.085f), new Vector3(.45f, .084f, .45f) * s);
        Piece(orb, color, At(1.30f), new Vector3(.45f, .265f, .45f) * s);
        Post(Ivory, At(.69f), .454f * s, .65f * s);
        Ball(color, At(.69f) + Vector3.Back * .422f * s, .16f * s);
        Post(Brass, At(1.58f), .23f * s, .21f * s);
        Post(Ivory, At(1.79f), .098f * s, .24f * s);
        Span(Brass, At(1.93f) + Vector3.Right * .15f * s, At(1.93f) + Vector3.Left * .48f * s, .087f * s);
        Ball(Brass, At(1.93f) + Vector3.Left * .48f * s, .091f * s);
    }

    void Towels()
    {
        var start = BasinAnchor(-5.64f, -1.4f, 4.53f);
        string[] colors = ["df8b94", Ivory, "67c8c0"];
        for (int i = 0; i < colors.Length; i++)
        {
            var rotation = new Basis(Vector3.Up, -.49f + i * .08f);
            var center = start + Vector3.Up * (.21f + i * .415f);
            Sweep("Towel", colors[i], 13, 36, (row, angle) =>
            {
                float v = (row - 6) * Mathf.Pi / 12;
                float Rounded(float a) => Mathf.Sign(a) * Mathf.Pow(Mathf.Abs(a), .37f);
                float r = Rounded(Mathf.Cos(v));
                if (row == 0 || row == 12) r = 0;
                return center + rotation * new Vector3(1.06f * r * Rounded(Mathf.Sin(angle)),
                    .24f * Rounded(Mathf.Sin(v)), .67f * r * Rounded(Mathf.Cos(angle)));
            });
        }
        var soap = start + new Vector3(-.19f, 1.4f, .077f);
        Piece(orb, "ffaf91", soap, new(.55f, .19f, .36f), new Basis(Vector3.Up, -.41f));
        Blossom(soap + new Vector3(.58f, -.072f, .18f), .31f);
    }
}
