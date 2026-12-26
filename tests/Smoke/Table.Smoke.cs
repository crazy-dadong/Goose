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
        ulong startFrame = Engine.GetProcessFrames();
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
            if (!toy.Visible) return null;
            int probes = toy.Kind == 3 ? 8 : 7;
            for (int i = 0; i < probes; i++)
            {
                Vector3 local = toy.Kind == 3
                    ? new Vector3(0, -.115f, .85f).Rotated(Vector3.Up, i * Mathf.Tau / 8)
                    : (i switch { 1 => Vector3.Up, 2 => Vector3.Down, 3 => Vector3.Right,
                        4 => Vector3.Left, 5 => Vector3.Forward, 6 => Vector3.Back, _ => Vector3.Zero }) * .5f;
                var p = camera.UnprojectPosition(toy.Visual.ToGlobal(local));
                if (InPlayArea(p) && FindToy(p) == toy) return p;
            }
            return null;
        }
        // Wait until the pile is at rest. Stage starts, tosses, shuffles and
        // returned toys disturb it, and a pick is only safe on settled positions.
        async Task Settle(int max = 600)
        {
            int waited = 0;
            while (waited < max && toys.Any(t => t.RiseTime > 0 || !t.Sleeping && t.LinearVelocity.LengthSquared() > .25f))
            {
                await Frames(10);
                waited += 10;
            }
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
            Expect(loaded > 0 && loaded < 121, "both toys and water visible");
            Expect(toys.Count(t => t.Basis.Y.Y < .75f) >= 2, "toy orientations vary");
            using var ring = new TriangleMesh(); ring.CreateFromFaces(Toy.Model(3,shapes).GetFaces());
            using var hole = ring.IntersectRay(Vector3.Up * 3, Vector3.Down);
            using var rim = ring.IntersectRay(new Vector3(.85f, 3, 0), Vector3.Down);
            Expect(hole.Count == 0 && rim.Count != 0, "ring opening is pick-through");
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
            Expect(Stage == 2 && toys.Count == 12 && Underwater == 78, "level selection");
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
            Expect(yaw > 15 && pitch <= 43 && toys.Count == 12 && Underwater == 78, "drag changes perspective without picking");
            Snapshot("orbit");
            yaw = 0; pitch = DefaultPitch; AimCamera();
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
            var pos = toys.OrderByDescending(t => t.Position.Y).Select(Target).First(p => p.HasValue)!.Value;
            using (var move = new InputEventMouseMotion { Position = pos }) _Input(move);
            await Frames(3);
            Expect(lit != null && lit.Visual.MaterialOverride != null, "hover highlight");
            Snapshot("highlight");
            Click(pos);
            await Frames(16);
            Expect(Game.Slots.Count == 1 && toys.Count == 11 && Underwater == 78, "pickup");
            Click(hud.BottomPoint(new(100,1130)));
            await Frames(5);
            Expect(Game.Slots.Count == 0 && toys.Count == 12 && Underwater == 78, "undo");
            var rising = toys.Single(t => t.RiseTime > 0);
            Expect(FindToy(camera.UnprojectPosition(rising.Position)) != rising, "can't pick below water");
            Pause(true);
            float before = rising.RiseTime;
            await Frames(5);
            Expect(before == rising.RiseTime && rising.Freeze, "freeze emergence during pause");
            Pause(false);
            await Frames(40);
            Expect(rising.RiseTime == 0 && !rising.Freeze && rising.Visible, "finish surfacing");
            Click(hud.BottomPoint(new(600,1130)));
            await Frames(30);
            Expect(Game.Shuffles == 1 && toys.Count == 12 && Underwater == 78, "shuffle");
            // Support removal: Godot keeps sleeping bodies asleep when the
            // body they rest on is freed, so Pick wakes the neighbours. Park
            // the pile, rest a small toy on a flat-roofed base, put the pair
            // to sleep, and verify the resting toy drops into the gap left.
            Fill([5,7,3,2]);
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
                base_.Position = new(0, SupportY + base_.Radius, 0);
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
                await Frames(200);
                await Settle(600);
                int total = Level.All[stage].Sets * 3;
                Expect(Stage == stage && toys.Count == supply.Limit && toys.Count + Underwater == total, "level transition");
                int picks = 0, itemUses = 0, waits = 0, waves = 0;
                for (int i = 0; i < total * 4 && Mode == Screen.Play; i++)
                {
                    int Count(int k) => Game.Slots.Count(s => s == k);
                    int slot = Game.Slots.Count;
                    // Select a whole visible set when possible, or toss to uncover another side.
                    var exposed = toys.Select(t => (k: t.Kind, p: Target(t))).Where(t => t.p.HasValue).ToArray();
                    var pick = exposed.Where(t => Count(t.k) + exposed.Count(x => x.k == t.k) >= 3 &&
                        3 - Count(t.k) <= Round.Capacity - slot)
                        .OrderByDescending(t => Count(t.k)).FirstOrDefault();
                    if (pick.p.HasValue)
                    {
                        picks++;
                        int reserve = Underwater;
                        Click(pick.p!.Value);
                        await Frames(13);
                        Expect(toys.Count + Game.Slots.Count + 3 * Game.Matched + Underwater == total && toys.Count + Game.Slots.Count <= supply.Limit, "item conservation");
                        if (Underwater < reserve)
                        {
                            waves++;
                            int added = reserve - Underwater;
                            Expect(added <= 6 && toys.Count(t => t.RiseTime > 0) == added, "wave starts underwater");
                            await Frames(22);
                            if (stage == 2 && waves == 1) Snapshot("surfacing");
                            await Frames(60);
                            Expect(toys.All(t => t.RiseTime == 0 && t.Visible), "whole wave surfaced");
                        }
                        if (stage == 0 && i == 1) Snapshot("playing");
                        continue;
                    }
                    // Undo and return free slot space, so only spend them when
                    // something is exposed but the tray is too full to grow.
                    // With nothing exposed the only fix is to re-open the pile.
                    itemUses++;
                    if (exposed.Length > 0 && Game.Undos > 0 && slot >= 2) { Tool(0); await Frames(30); await Settle(360); continue; }
                    if (exposed.Length > 0 && Game.Returns > 0 && slot >= 3) { Tool(2); await Frames(30); await Settle(360); continue; }
                    if (Cooldown <= 0) { Tool(1); await Frames(30); await Settle(600); continue; }
                    if (Game.Shuffles > 0) { Tool(3); await Frames(30); await Settle(600); continue; }
                    waits++;
                    await Frames(30); // wait out the flip cooldown before trying again
                }
                if (Game.State != Outcome.Won)
                    GD.Print($"stalemate stage {stage + 1}: toys {toys.Count} picks {picks} items {itemUses} waits {waits} slots [{string.Join(",", Game.Slots)}] U{Game.Undos} R{Game.Returns} S{Game.Shuffles} exposed {toys.Count(t => Target(t) != null)}");
                Expect(Game.State == Outcome.Won, "stalemate without win");
                await Frames(10);
                Expect(Game.State == Outcome.Won && toys.Count == 0 && Underwater == 0, "win");
                Expect(waves == (total - supply.Limit + 5) / 6, "expected number of waves");
                GD.Print($"Level {stage + 1} cleared: {waves} waves, cap {supply.Limit}, {picks} picks, {itemUses} tool attempts");
                if (stage == 0) Snapshot("win");
                Click(hud.ModalPoint(new(360,660)));
            }
            await Frames(5);
            Expect(Stage == 2 && toys.Count == 12 && Underwater == 78, "replay");
            Game.Tick(999);
            await Frames(5);
            Expect(Mode == Screen.Result && Game.State == Outcome.Timeout, "timeout");
            Click(hud.ModalPoint(new(230,780)));
            await Frames(5);
            Expect(Mode == Screen.Menu, "return to menu");
            GD.Print($"GOOSE SMOKE PASSED in {Engine.GetProcessFrames() - startFrame} frames");
            GetTree().Quit();
        }
        catch (Exception ex)
        {
            GD.PrintErr(ex.ToString());
            GetTree().Quit(1);
        }
    }
}
