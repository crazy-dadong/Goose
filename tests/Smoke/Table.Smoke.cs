using Godot;
using Goose.Core;
using Goose.Items;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Goose.Gameplay;

public partial class Table
{
    // Exercise the actual main scene, including hit tests, animations and HUD navigation.
    async void RunSmoke()
    {
        async Task Frames(int n)
        {
            for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        void Expect(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException(what);
        }
        void Click(Vector2 point)
        {
            using var e = new InputEventMouseButton { Position = point, ButtonIndex = MouseButton.Left, Pressed = true };
            _Input(e);
            e.Pressed = false;
            _Input(e);
        }
        void Snapshot(string name)
        {
            if (DisplayServer.GetName() == "headless") return;
            using var img = GetViewport().GetTexture().GetImage();
            img.SavePng(ProjectSettings.GlobalizePath($"res://../work/{name}.png"));
        }
        Vector2? Target(Toy toy)
        {
            // Aim at the float tube instead of its empty center. Other models
            // have solid centers, except when another toy is in front of them.
            int probes = toy.Kind == 3 ? 8 : 1;
            for (int i = 0; i < probes; i++)
            {
                Vector3 local = toy.Kind == 3
                    ? new Vector3(0, -.115f, .85f).Rotated(Vector3.Up, i * Mathf.Tau / 8)
                    : Vector3.Zero;
                var p = camera.UnprojectPosition(toy.Visual.ToGlobal(local));
                if (InPlayArea(p) && FindToy(p) == toy) return p;
            }
            return null;
        }
        void CheckPile()
        {
            int maxDepth = 0, overlaps = 0, loaded = 0;
            for (int y = -5; y <= 5; y++)
                for (int x = -5; x <= 5; x++)
                {
                    var screen = camera.UnprojectPosition(new Vector3(x * .85f, 1.5f, y * .85f));
                    if (!InPlayArea(screen) || FindToy(screen) == null) continue;
                    loaded++;
                    maxDepth = Math.Max(maxDepth, hits.Count);
                    if (hits.Count >= 2) overlaps++;
                }
            GD.Print($"Pile rays: {overlaps}/{loaded} multi-hit; max depth {maxDepth}");
            Expect(maxDepth >= 3 && overlaps > 15, "multiple visible layers");
            Expect(toys.Count(t => t.Basis.Y.Y < .75f) > 10, "toy orientations vary");
            using var hole = surfaces[3].IntersectRay(Vector3.Up * 3, Vector3.Down);
            using var rim = surfaces[3].IntersectRay(new Vector3(.85f, 3, 0), Vector3.Down);
            Expect(hole.Count == 0 && rim.Count != 0, "ring opening is pick-through");
        }
        async Task CheckPicking(bool xray)
        {
            // Locate an actual overlap in the settled 90-toy scene. Freeze it
            // so the same camera ray is tested before, during and after the press.
            foreach (var t in toys) t.Freeze = true;
            await Frames(2);
            Toy? back = null, front = null;
            Vector2 p = default;
            foreach (var t in toys.Where(t => !Large(t)))
            {
                p = camera.UnprojectPosition(t.Position);
                if (!InPlayArea(p)) continue;
                front = FindToy(p);
                if (front == null || !Large(front) || hits.Count < 2 || hits[1].toy != t) continue;
                back = t;
                break;
            }
            if (front == null || back == null) throw new InvalidOperationException("No overlap for penetration test");
            if (xray)
            {
                Click(hud.TopPoint(new(594,222)));
                await Frames(3);
                Expect(FindToy(p) == back && front.IsGhost, "xray passes through");
                Click(p);
            }
            else
            {
                using var press = new InputEventMouseButton { Position = p, ButtonIndex = MouseButton.Left, Pressed = true };
                _Input(press);
                await Frames(30);
                Expect(front.IsGhost && highlighted == back, "long press shows hidden target");
                Snapshot("peek");
                press.Pressed = false;
                _Input(press);
            }
            await Frames(13);
            Expect(toys.Contains(front) && !toys.Contains(back) && Game.Slots.Count == 1 && Game.Slots[0] == back.Kind,
                "pick only the hidden toy");
            if (xray) { Click(hud.TopPoint(new(594,222))); await Frames(3); }
            Expect(!front.IsGhost, "foreground restored");
            Click(hud.BottomPoint(new(100,1130)));
            foreach (var t in toys) t.Freeze = false;
            await Frames(55);
            Expect(toys.Count == 90 && Game.Slots.Count == 0, "undo after penetration");
            GD.Print(xray ? "X-ray pick passed" : "Long press pick passed");
        }
        try
        {
            var window = GetWindow();
            var phone = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--phone="));
            if (phone != null)
            {
                var dimensions = phone[8..].Split('x');
                var requested = new Vector2I(int.Parse(dimensions[0]), int.Parse(dimensions[1]));
                window.Size = requested;
                await Frames(4);
                Expect(window.Size == requested, $"requested {requested}, got {window.Size}");
            }
            GD.Print($"Window {window.Size} logical {GetViewport().GetVisibleRect().Size}");
            await Frames(135);
            Snapshot("menu");
            if (OS.GetCmdlineUserArgs().Contains("--layouts"))
            {
                var initial = window.Size;
                foreach (var size in new[] { new Vector2I(1080, 1920), new(1080,2340), new(1206,2622), initial })
                {
                    window.Size = size;
                    await Frames(6);
                    var view = window.GetVisibleRect();
                    Expect(window.Size == size, $"physical size {window.Size} vs {size}");
                    Expect(Mathf.Abs(view.Size.X - 720) < 1 && Mathf.Abs(view.Size.Y - 720f * size.Y / size.X) < 2, "native aspect");
                    Expect(view.HasPoint(hud.BottomPoint(new(650,1220))), "bottom controls fit");
                    var point = camera.UnprojectPosition(Vector3.Zero);
                    Expect(camera.ProjectRayNormal(point).Dot((-camera.GlobalPosition).Normalized()) > .9999f, "camera mapping");
                    Snapshot($"layout-{size.X}x{size.Y}");
                    GD.Print($"Layout {size} passed at {view.Size}");
                }
            }
            Click(hud.BottomPoint(new(360,1174)));
            await Frames(145);
            Expect(Stage == 2 && toys.Count == 90, "level selection");
            CheckPile();
            Snapshot("stage3");
            using (var button = new InputEventMouseButton { Position = new(380,500), ButtonIndex = MouseButton.Left, Pressed = true })
            {
                _Input(button);
                using var drag = new InputEventMouseMotion { Position = new(295,335), Relative = new(-85,-165) };
                _Input(drag);
                button.Pressed = false;
                button.Position = drag.Position;
                _Input(button);
            }
            await Frames(10);
            Expect(yaw > 15 && pitch < 40 && toys.Count == 90, "drag changes perspective without picking");
            Snapshot("orbit");
            Click(hud.TopPoint(new(594,222)));
            await Frames(10);
            Expect(Xray && toys.All(t => Large(t) == t.IsGhost), "xray visibility");
            Snapshot("xray");
            Click(hud.TopPoint(new(594,222)));
            await Frames(5);
            yaw = 0; pitch = DefaultPitch; AimCamera();
            await CheckPicking(false);
            await CheckPicking(true);
            if (OS.GetCmdlineUserArgs().Contains("--preview")) { GetTree().Quit(); return; }
            Click(hud.TopPoint(new(610,80)));
            var time = Game.Time;
            await Frames(10);
            Expect(Mode == Screen.Pause && Game.Time == time, "pause");
            Click(hud.ModalPoint(new(360,660)));
            await Frames(4);
            Click(hud.BottomPoint(new(266,1130)));
            await Frames(110);
            Expect(toys.All(t => (t.Position - center).Slide(Vector3.Up).Length() < 6 && t.Position.Y > 0), "containment");
            var pos = toys.OrderByDescending(t => t.Position.Y).Select(t => camera.UnprojectPosition(t.Position))
                .First(p => InPlayArea(p) && FindToy(p) != null);
            Click(pos);
            await Frames(16);
            Expect(Game.Slots.Count == 1 && toys.Count == 89, "pickup");
            Click(hud.BottomPoint(new(100,1130)));
            await Frames(5);
            Expect(Game.Slots.Count == 0 && toys.Count == 90, "undo");
            Click(hud.BottomPoint(new(600,1130)));
            await Frames(30);
            Expect(Game.Shuffles == 1 && toys.Count == 90, "shuffle");
            // Support removal: Godot keeps sleeping bodies asleep when the
            // body they rest on is freed, so Pick wakes the neighbours. Park
            // the pile, rest a small toy on a flat-roofed base, put the pair
            // to sleep, and verify the resting toy drops into the gap left.
            foreach (var t in toys) { t.Freeze = true; t.Position = new(0, -30, 0); t.LinearVelocity = t.AngularVelocity = Vector3.Zero; }
            Toy base_ = null!, top = null!;
            bool stacked = false;
            (int Base, int Top)[] pairs = [(5, 7), (5, 2), (3, 7), (3, 2)];
            foreach (var (baseKind, topKind) in pairs)
            {
                if (stacked) break;
                base_ = toys.First(t => t.Kind == baseKind);
                top = toys.First(t => t.Kind == topKind && t != base_);
                base_.Freeze = top.Freeze = false;
                base_.Sleeping = top.Sleeping = false;
                base_.Rotation = Vector3.Zero;
                base_.Position = new(0, base_.Radius, 0);
                base_.LinearVelocity = base_.AngularVelocity = Vector3.Zero;
                await Frames(45);
                top.Rotation = Vector3.Zero;
                top.Position = base_.Position + new Vector3(0, base_.Radius * .8f + .15f, 0);
                top.LinearVelocity = top.AngularVelocity = Vector3.Zero;
                await Frames(60);
                float dy = top.Position.Y - base_.Position.Y;
                float dxz = new Vector2(top.Position.X - base_.Position.X, top.Position.Z - base_.Position.Z).Length();
                GD.Print($"probe k{baseKind}/{topKind}: baseY={base_.Position.Y:0.000} topY={top.Position.Y:0.000} dy={dy:0.000} dxz={dxz:0.000}");
                stacked = dy > .25f && dxz < .5f;
                if (!stacked)
                {
                    base_.Freeze = top.Freeze = true;
                    base_.Sleeping = top.Sleeping = false;
                    base_.Position = top.Position = new(0, -30, 0);
                    base_.LinearVelocity = base_.AngularVelocity = top.LinearVelocity = top.AngularVelocity = Vector3.Zero;
                    continue;
                }
                top.Sleeping = base_.Sleeping = true;
                await Frames(20);
                top.Sleeping = base_.Sleeping = true;
                stacked = top.Sleeping && base_.Sleeping;
            }
            Expect(stacked, "stable sleeping pair");
            float rest = top.Position.Y;
            Pick(base_);
            await Frames(180);
            Expect(top.Position.Y < rest - .3f, "resting toy drops into the gap");
            Start(0);
            for (int stage = 0; stage < Level.All.Length; stage++)
            {
                await Frames(145);
                int total = Level.All[stage].Sets * 3;
                Expect(Stage == stage && toys.Count == total, "level transition");
                for (int i = 0; i < total + 10 && Mode == Screen.Play; i++)
                {
                    var visible = toys.Select(t => (t.Kind, p: Target(t))).Where(t => t.p.HasValue)
                        .GroupBy(t => t.Kind).OrderByDescending(gr => Game.Slots.Count(k => k == gr.Key) * 10 + gr.Count()).ToArray();
                    Expect(visible.Length > 0, $"visible pick with {toys.Count} remaining");
                    Click(visible.First().First().p!.Value);
                    await Frames(13);
                    Expect(toys.Count + Game.Slots.Count + 3 * Game.Matched == total, "item conservation");
                    if (stage == 0 && i == 1) Snapshot("playing");
                }
                await Frames(10);
                Expect(Game.State == Outcome.Won && toys.Count == 0, "win");
                GD.Print($"Level {stage + 1} cleared");
                if (stage == 0) Snapshot("win");
                Click(hud.ModalPoint(new(360,660)));
            }
            await Frames(5);
            Expect(Stage == 2 && toys.Count == 90, "replay");
            Game.Tick(999);
            await Frames(5);
            Expect(Mode == Screen.Result && Game.State == Outcome.Timeout, "timeout");
            Click(hud.ModalPoint(new(230,780)));
            await Frames(5);
            Expect(Mode == Screen.Menu, "return to menu");
            GD.Print("GOOSE SMOKE PASSED");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PrintErr(ex.ToString());
            GetTree().Quit(1);
        }
    }
}
