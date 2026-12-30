using System;
using System.Collections.Generic;
using Godot;
using Goose.Items;

namespace Goose.Gameplay;

public partial class Table
{
    const float DefaultPitch = 55;
    const float Distance = 22.65f;
    readonly Dictionary<int, (TriangleMesh body, TriangleMesh[] moving, float radiusSquared)> surfaces = new();
    readonly List<(Toy toy, float depth)> hits = new();
    Vector2 pointer, down;
    bool holding, rotating, hovering;
    float yaw, pitch, idleTime;
    float hoverCountdown;
    Toy? lit;

    DirectionalLight3D keyLight = null!, fillLight = null!;
    Godot.Environment lighting = null!;

    void SetupView()
    {
        string renderer = RenderingServer.GetCurrentRenderingMethod();
        bool mobile = renderer == "mobile";
        camera.Projection = Camera3D.ProjectionType.Perspective;
        camera.Fov = 63.5f;
        camera.Near = .25f;
        camera.Far = 80;
        AddChild(camera);
        AddChild(new WorldEnvironment
        {
            Environment = lighting = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial {
                    SkyTopColor = new Color("92c2ec"), SkyHorizonColor = new Color("fff5e8"),
                    GroundHorizonColor = new Color("eddacf"), GroundBottomColor = new Color("89afbf"),
                    SunAngleMax = 0
                }},
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color("ecf4ff"),
                AmbientLightEnergy = .38f,
                SsaoEnabled = renderer == "forward_plus",
                SsaoRadius = 1.05f,
                SsaoIntensity = 2.9f,
                SsaoPower = 1.75f,
                SsaoLightAffect = .65f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                // Mobile's lower HDR range needs a lower white point.
                TonemapWhite = mobile ? 2f : 4.2f,
                TonemapExposure = 1.06f,
                AdjustmentEnabled = mobile,
                AdjustmentSaturation = mobile ? 1.15f : 1f
            }
        });
        AddChild(keyLight = new DirectionalLight3D
        {
            RotationDegrees = new(-49, -39, 0),
            LightColor = new Color("fff4e1"), LightEnergy = 1.49f,
            ShadowEnabled = true, ShadowOpacity = .94f,
            LightAngularDistance = .9f, ShadowBlur = 1f,
            ShadowBias = .02f, ShadowNormalBias = .65f,
            // The whole play area fits a single shadow map at phone resolution.
            DirectionalShadowMode = mobile ? DirectionalLight3D.ShadowMode.Orthogonal :
                DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = mobile ? 33 : 39
        });
        AddChild(fillLight = new DirectionalLight3D
        {
            RotationDegrees = new(-28, 143, 0), LightColor = new Color("d1fbff"),
            LightEnergy = .38f, LightSpecular = .75f
        });
    }

    void ResetView()
    {
        EndGesture();
        hovering = false;
        yaw = idleTime = 0;
        pitch = DefaultPitch;
        AimCamera();
    }

    void AimCamera()
    {
        float a = Mathf.DegToRad(pitch);
        float b = Mathf.DegToRad(yaw);
        // Allow headroom for the top tier, especially on shorter displays.
        float distance = Distance + Mathf.Clamp((supply?.Limit ?? 0) - 30, 0, 30) * .075f;
        // The widened box needs extra stand-off to keep its rim inside the frame.
        if (NewYear) distance += 3.6f;
        camera.Position = Vector3.Up * (NewYear ? 1.65f : 1.18f) +
            new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)).Rotated(Vector3.Up, b) * distance;
        // Frame the basin above center, leaving room for the tray at the bottom
        // and the pile's peak at the top.
        camera.Rotation = new Vector3(-a - .075f, b, 0);
    }

    void RegisterToy(Toy toy)
    {
        if (surfaces.ContainsKey(toy.ModelId)) return;
        var faces = toy.PickMesh.GetFaces();
        var body = new TriangleMesh();
        var moving = new TriangleMesh[toy.Visual.GetChildCount()];
        body.CreateFromFaces(moving.Length == 0 ? faces : toy.Visual.Mesh.GetFaces());
        float motionReach = 0;
        for (int i = 0; i < moving.Length; i++)
        {
            var part = toy.Visual.GetChild<MeshInstance3D>(i);
            var triangles = part.Mesh.GetFaces();
            moving[i] = new TriangleMesh();
            moving[i].CreateFromFaces(triangles);
            foreach (var vertex in triangles)
                motionReach = Mathf.Max(motionReach, part.Position.Length() + vertex.Length());
        }
        // Wings, ears and tails extend past the nominal physics radius.
        float radiusSquared = motionReach * motionReach;
        foreach (var vertex in faces)
            radiusSquared = Math.Max(radiusSquared, vertex.LengthSquared());
        surfaces.Add(toy.ModelId, (body, moving, radiusSquared * 1.001f));
    }

    // Each shared mesh has one spatial index. Transform the camera ray to the
    // instance's own coordinates so hits follow the actual outline and scale.
    Toy? FindToy(Vector2 screen, bool collectHits = false)
    {
        hits.Clear();
        Vector3 origin = camera.ProjectRayOrigin(screen);
        Vector3 ray = camera.ProjectRayNormal(screen);
        Toy? nearest = null;
        float nearestDepth = float.PositiveInfinity;
        foreach (var toy in toys)
        {
            var transform = toy.Visual.GlobalTransform;
            var (body, moving, radiusSquared) = surfaces[toy.ModelId];
            var basis = transform.Basis;
            float scaleSquared = Math.Max(basis.X.LengthSquared(), Math.Max(basis.Y.LengthSquared(), basis.Z.LengthSquared()));
            var offset = transform.Origin - origin;
            float chordSquared = radiusSquared * scaleSquared - offset.Cross(ray).LengthSquared();
            if (chordSquared < 0 || !toy.Visible) continue;
            // Skip an exact mesh query only if the entire sphere is behind
            // a confirmed hit. The open centre of a ring is never a hit.
            if (!collectHits && offset.Dot(ray) - Mathf.Sqrt(chordSquared) >= nearestDepth) continue;
            float depth = PickDepth(body, transform, origin, ray);
            for (int i = 0; i < moving.Length; i++)
                depth = Mathf.Min(depth, PickDepth(moving[i], toy.Visual.GetChild<Node3D>(i).GlobalTransform, origin, ray));
            if (float.IsPositiveInfinity(depth)) continue;
            if (collectHits) hits.Add((toy, depth));
            if (depth >= nearestDepth) continue;
            nearestDepth = depth;
            nearest = toy;
            if (collectHits && hits.Count > 1) (hits[0], hits[^1]) = (hits[^1], hits[0]);
        }
        return nearest;
    }

    float PickDepth(TriangleMesh mesh, Transform3D transform, Vector3 origin, Vector3 ray)
    {
        var inverse = transform.AffineInverse();
        using var result = mesh.IntersectRay(inverse * origin, (inverse.Basis * ray).Normalized());
        if (result.Count == 0) return float.PositiveInfinity;
        var point = transform * result["position"].AsVector3();
        if (point.Y < (NewYear ? NewYearRoom.FloorY : Bath.WaterY) || BlockedByWall(origin, ray, point))
            return float.PositiveInfinity;
        return (point - origin).Dot(ray);
    }

    // A ray to a point below the lip must enter through the open top.
    bool BlockedByWall(Vector3 origin, Vector3 ray, Vector3 point)
    {
        float rim = NewYear ? NewYearRoom.RimY : Bath.RimY;
        if (point.Y >= rim || ray.Y >= 0) return false;
        var p = origin + ray * ((rim - origin.Y) / ray.Y);
        if (NewYear) return Mathf.Abs(p.X) > NewYearRoom.HalfWidth || Mathf.Abs(p.Z) > NewYearRoom.HalfDepth;
        return p.X * p.X + p.Z * p.Z > Bath.Radius * Bath.Radius;
    }

    bool InPlayArea(Vector2 point) => hud.InPlayArea(point);

    void EndGesture()
    {
        holding = rotating = false;
        hoverCountdown = 0;
        SetLit(null);
    }

    void HandlePointer(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } key && Mode == Screen.Play)
        {
            if (key.Keycode == Key.Home) { yaw = 0; pitch = DefaultPitch; AimCamera(); }
        }
        if (e is InputEventMouseMotion move)
        {
            pointer = move.Position;
            hovering = move.Device != InputEvent.DeviceIdEmulation;
            hoverCountdown = 0;
            if (holding && (rotating || pointer.DistanceTo(down) > 10))
            {
                rotating = true;
                yaw = Mathf.Clamp(yaw - move.Relative.X * .21f, -28, 28);
                pitch = Mathf.Clamp(pitch + move.Relative.Y * .14f, 42, 72);
                AimCamera();
            }
        }
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse) return;
        if (mouse.Device == InputEvent.DeviceIdEmulation) hovering = false;
        pointer = mouse.Position;
        if (mouse.Pressed)
        {
            if (pending >= 0 || hud.Click(pointer) || Mode != Screen.Play) return;
            if (!InPlayArea(pointer)) return;
            down = pointer;
            holding = true;
        }
        else if (holding)
        {
            var toy = rotating || !InPlayArea(pointer) ? null : FindToy(pointer);
            EndGesture();
            if (toy != null) Pick(toy);
        }
    }

    void UpdateView(float delta)
    {
        if (Mode == Screen.Menu)
        {
            idleTime += delta;
            yaw = Mathf.Sin(idleTime * .39f) * 10;
            AimCamera();
            return;
        }
        if (Mode != Screen.Play) return;
        if (rotating || pending >= 0 || (!holding && !hovering) || !InPlayArea(pointer))
        {
            SetLit(null);
            return;
        }
        hoverCountdown -= delta;
        if (!holding && hoverCountdown > 0) return;
        hoverCountdown = .09f;
        SetLit(FindToy(pointer));
    }

    // Point the emissive highlight at the toy the pointer would pick.
    void SetLit(Toy? toy)
    {
        if (lit == toy) return;
        lit?.SetHighlight(false);
        lit = toy;
        lit?.SetHighlight(true);
    }

}
