using System;
using System.Collections.Generic;
using Godot;
using Goose.Items;

namespace Goose.Gameplay;

public partial class Table
{
    const float DefaultPitch = 55;
    const float Distance = 22.65f;
    readonly Dictionary<int, (TriangleMesh mesh, float radiusSquared)> surfaces = new();
    readonly List<(Toy toy, float depth)> hits = new();
    Vector2 pointer, down;
    bool holding, rotating, hovering;
    float yaw, pitch, idleTime;
    float hoverCountdown;
    Toy? lit;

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
            Environment = new Godot.Environment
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
        AddChild(new DirectionalLight3D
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
        AddChild(new DirectionalLight3D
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
        camera.Position = Vector3.Up * Bath.WaterY +
            new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)).Rotated(Vector3.Up, b) * distance;
        // Frame the basin above center, leaving room for the tray at the bottom
        // and the pile's peak at the top.
        camera.Rotation = new Vector3(-a - .075f, b, 0);
    }

    void RegisterToy(Toy toy)
    {
        if (surfaces.ContainsKey(toy.Kind)) return;
        var faces = toy.Visual.Mesh.GetFaces();
        var triangles = new TriangleMesh();
        triangles.CreateFromFaces(faces);
        // Wings, ears and tails extend past the nominal physics radius.
        float radiusSquared = 0;
        foreach (var vertex in faces)
            radiusSquared = Math.Max(radiusSquared, vertex.LengthSquared());
        surfaces.Add(toy.Kind, (triangles, radiusSquared * 1.001f));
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
            var (mesh, radiusSquared) = surfaces[toy.Kind];
            var basis = transform.Basis;
            float scaleSquared = Math.Max(basis.X.LengthSquared(), Math.Max(basis.Y.LengthSquared(), basis.Z.LengthSquared()));
            var offset = transform.Origin - origin;
            float chordSquared = radiusSquared * scaleSquared - offset.Cross(ray).LengthSquared();
            if (chordSquared < 0 || !toy.Visible) continue;
            // Skip an exact mesh query only if the entire sphere is behind
            // a confirmed hit. The open centre of a ring is never a hit.
            if (!collectHits && offset.Dot(ray) - Mathf.Sqrt(chordSquared) >= nearestDepth) continue;
            var inverse = transform.AffineInverse();
            using var result = mesh.IntersectRay(inverse * origin, (inverse.Basis * ray).Normalized());
            if (result.Count == 0) continue;
            var point = transform * result["position"].AsVector3();
            if (point.Y < Bath.WaterY || BlockedByWall(origin, ray, point)) continue;
            float depth = (point - origin).Dot(ray);
            if (collectHits) hits.Add((toy, depth));
            if (depth >= nearestDepth) continue;
            nearestDepth = depth;
            nearest = toy;
            if (collectHits && hits.Count > 1) (hits[0], hits[^1]) = (hits[^1], hits[0]);
        }
        return nearest;
    }

    // A ray to a point below the lip must enter through the open top.
    static bool BlockedByWall(Vector3 origin, Vector3 ray, Vector3 point)
    {
        if (point.Y >= Bath.RimY || ray.Y >= 0) return false;
        var p = origin + ray * ((Bath.RimY - origin.Y) / ray.Y);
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
