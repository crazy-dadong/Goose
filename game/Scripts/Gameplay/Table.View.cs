using System;
using System.Collections.Generic;
using Godot;
using Goose.Items;

namespace Goose.Gameplay;

public partial class Table
{
    public bool Xray { get; private set; }
    const float DefaultPitch = 54;
    const float Distance = 22;
    const float FirstPeek = .32f, NextPeek = .85f;
    readonly Dictionary<int, TriangleMesh> surfaces = new();
    readonly List<(Toy toy, float depth)> hits = new();
    readonly Node2D focus = new();
    readonly HashSet<Toy> hidden = new();
    readonly HashSet<Toy> occluders = new();
    Vector2 pointer, down;
    bool holding, rotating, hovering;
    float holdTime, yaw, pitch, idleTime;
    Toy? highlighted;
    bool Large(Toy t) => Sizes[t.Kind] > .8f;

    void SetupView()
    {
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
                SsaoEnabled = RenderingServer.GetCurrentRenderingMethod() == "forward_plus",
                SsaoRadius = 1.05f,
                SsaoIntensity = 2.9f,
                SsaoPower = 1.75f,
                SsaoLightAffect = .65f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
                TonemapWhite = 4.2f,
                TonemapExposure = 1.06f
            }
        });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-49, -39, 0),
            LightColor = new Color("fff4e1"), LightEnergy = 1.49f,
            ShadowEnabled = true, ShadowOpacity = .94f,
            LightAngularDistance = .9f, ShadowBlur = 1f,
            ShadowBias = .02f, ShadowNormalBias = .65f,
            DirectionalShadowMaxDistance = 39
        });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-28, 143, 0), LightColor = new Color("d1fbff"),
            LightEnergy = .38f, LightSpecular = .75f
        });
        AddChild(focus);
        focus.Draw += DrawFocus;
    }

    void ResetView()
    {
        Xray = false;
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
        camera.Position = new Vector3(0, Mathf.Sin(a), Mathf.Cos(a)).Rotated(Vector3.Up, b) * Distance;
        // Frame the basin above center, leaving room for the tray at the bottom.
        camera.Rotation = new Vector3(-a - .067f, b, 0);
    }

    void RegisterToy(Toy toy)
    {
        if (!surfaces.ContainsKey(toy.Kind))
        {
            var triangles = new TriangleMesh();
            triangles.CreateFromFaces(toy.Visual.Mesh.GetFaces());
            surfaces.Add(toy.Kind, triangles);
        }
        toy.SetGhost(Xray && Large(toy));
    }

    // Each shared mesh has one spatial index. Transform the camera ray to the
    // instance's own coordinates so hits follow the actual outline and scale.
    Toy? FindToy(Vector2 screen, int layer = 0)
    {
        hits.Clear();
        Vector3 origin = camera.ProjectRayOrigin(screen);
        Vector3 ray = camera.ProjectRayNormal(screen);
        foreach (var toy in toys)
        {
            if (Xray && Large(toy)) continue;
            if ((toy.Position - origin).Cross(ray).LengthSquared() > 2.56f * toy.Radius * toy.Radius) continue;
            var transform = toy.Visual.GlobalTransform;
            var inverse = transform.AffineInverse();
            using var result = surfaces[toy.Kind].IntersectRay(inverse * origin, (inverse.Basis * ray).Normalized());
            if (result.Count == 0) continue;
            var point = transform * result["position"].AsVector3();
            hits.Add((toy, (point - origin).Dot(ray)));
        }
        hits.Sort((a, b) => a.depth.CompareTo(b.depth));
        return hits.Count == 0 ? null : hits[Math.Min(layer, hits.Count - 1)].toy;
    }

    public void ToggleXray()
    {
        EndGesture();
        Xray = !Xray && toys.Exists(t => !Large(t));
        foreach (var toy in toys) toy.SetGhost(Xray && Large(toy));
    }

    bool InPlayArea(Vector2 point) => hud.InPlayArea(point);

    void EndGesture()
    {
        foreach (var toy in hidden) toy.SetGhost(Xray && Large(toy));
        hidden.Clear();
        holding = rotating = false;
        holdTime = 0;
        highlighted = null;
        focus.QueueRedraw();
    }

    void HandlePointer(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } key && Mode == Screen.Play)
        {
            if (key.Keycode == Key.X) ToggleXray();
            if (key.Keycode == Key.Home) { yaw = 0; pitch = DefaultPitch; AimCamera(); }
        }
        if (e is InputEventMouseMotion move)
        {
            pointer = move.Position;
            hovering = true;
            if (holding && holdTime < FirstPeek && (rotating || pointer.DistanceTo(down) > 10))
            {
                rotating = true;
                yaw = Mathf.Clamp(yaw - move.Relative.X * .21f, -28, 28);
                pitch = Mathf.Clamp(pitch + move.Relative.Y * .14f, 33, 67);
                AimCamera();
            }
        }
        if (e is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse) return;
        pointer = mouse.Position;
        if (mouse.Pressed)
        {
            if (pending >= 0 || hud.Click(pointer) || Mode != Screen.Play) return;
            if (!InPlayArea(pointer)) return;
            down = pointer;
            holding = true;
            holdTime = 0;
        }
        else if (holding)
        {
            var toy = rotating || !InPlayArea(pointer) ? null :
                PeekLayer > 0 && highlighted != null ? highlighted : FindToy(pointer, PeekLayer);
            EndGesture();
            if (toy != null) Pick(toy);
        }
    }

    int PeekLayer => holdTime < FirstPeek ? 0 : 1 + (int)((holdTime - FirstPeek) / NextPeek);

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
        if (holding && !rotating) holdTime += delta;
        highlighted = null;
        if (!rotating && (holding || hovering) && InPlayArea(pointer) && pending < 0)
            highlighted = FindToy(pointer, PeekLayer);
        if (PeekLayer > 0)
        {
            occluders.Clear();
            for (int i = 0; highlighted != null && i < hits.Count && hits[i].toy != highlighted; i++)
            {
                var toy = hits[i].toy;
                occluders.Add(toy);
                if (hidden.Add(toy)) toy.SetGhost(true);
            }
            foreach (var toy in hidden)
                if (!occluders.Contains(toy)) toy.SetGhost(false);
            hidden.IntersectWith(occluders);
        }
        focus.QueueRedraw();
    }

    void DrawFocus()
    {
        if (highlighted == null || Mode != Screen.Play) return;
        var p = highlighted.Position;
        Vector2 screen = camera.UnprojectPosition(p);
        float r = screen.DistanceTo(camera.UnprojectPosition(p + camera.GlobalBasis.X * highlighted.Radius)) + 4;
        bool peek = PeekLayer > 0 || Xray;
        for (int i = 0; i < 4; i++)
        {
            float start = Mathf.Pi * (.5f * i + .15f);
            focus.DrawArc(screen, r + 1, start, start + .62f, 15, new Color("17434f99"), 6, true);
            focus.DrawArc(screen, r, start, start + .62f, 15, new Color(peek ? "fff279" : "ffffff"), 4, true);
        }
        if (holding && holdTime > 0 && hits.Count > 1 && PeekLayer < hits.Count - 1)
        {
            float progress = PeekLayer == 0 ? holdTime / FirstPeek : (holdTime - FirstPeek) % NextPeek / NextPeek;
            focus.DrawArc(screen, r, -Mathf.Pi / 2, progress * Mathf.Tau - Mathf.Pi / 2, 64, new Color("ffe345"), 5, true);
        }
        if (PeekLayer > 0)
        {
            // A portrait beside the finger lets the player confirm a buried toy
            // even if only a sliver of the actual mesh is unobstructed.
            var centerPoint = hud.ModalPoint(new(360, 640));
            var bubble = pointer + new Vector2(pointer.X > centerPoint.X ? -111 : 111,
                pointer.Y < centerPoint.Y ? 90 : -90);
            focus.DrawLine(pointer, bubble, new Color("17434faa"), 6, true);
            focus.DrawLine(pointer, bubble, new Color("fff279"), 3, true);
            focus.DrawCircle(bubble, 51, new Color("17434f"), true, -1, true);
            focus.DrawCircle(bubble, 47, new Color("fff279"), true, -1, true);
            focus.DrawCircle(bubble, 42, new Color("fff9ea"), true, -1, true);
            hud.DrawPortrait(focus, highlighted.Kind, bubble, 42);
        }
    }

}
