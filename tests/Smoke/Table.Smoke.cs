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
        Vector2? Target(Toy toy, int required = 1)
        {
            // Probe the rim of open models so a ray through the hole cannot win.
            if (!toy.Visible) return null;
            bool ring = toy.ModelId is 3 or Toy.FestivalOffset + 9 or Toy.FestivalOffset + 19;
            int probes = ring ? 8 : 7;
            for (int i = 0; i < probes; i++)
            {
                Vector3 local = ring
                    ? new Vector3(0, 0, toy.ModelId == 3 ? .85f : .66f).Rotated(Vector3.Up, i * Mathf.Tau / 8)
                    : (i switch { 1 => Vector3.Up, 2 => Vector3.Down, 3 => Vector3.Right,
                        4 => Vector3.Left, 5 => Vector3.Forward, 6 => Vector3.Back, _ => Vector3.Zero }) * .5f;
                var p = camera.UnprojectPosition(toy.Visual.ToGlobal(local));
                if (InPlayArea(p) && FindToy(p) == toy && --required == 0) return p;
            }
            return null;
        }
        // Wait until the pile is at rest. Stage starts, tosses, shuffles and
        // returned toys disturb it, and a pick is only safe on settled positions.
        async Task Settle(int max = 600)
        {
            int waited = 0;
            while (waited < max && (dropping.Count > 0 || toys.Any(t => t.RiseTime > 0 || !t.Sleeping && t.LinearVelocity.LengthSquared() > .25f)))
            {
                await Frames(10);
                waited += 10;
            }
        }
        async Task WaitForWave()
        {
            float wait = toys.Max(t => t.RiseTime);
            foreach (var drop in dropping) wait = Mathf.Max(wait, drop.Time);
            if (wait > 3.5f)
                GD.Print($"Long queue: {wait:F2} seconds {string.Join(", ", rising.Select(l => $"k{l.Toy.Kind} {l.Reach:F1}r {l.Toy.RiseTime:F2}s"))}");
            int budget = (int)Math.Ceiling(wait * 60) + 120;
            for (int i = 0; i < budget && (rising.Count > 0 || dropping.Count > 0); i += 6) await Frames(6);
            Expect(rising.Count == 0 && dropping.Count == 0 && toys.All(t => t.RiseTime == 0 && t.Visible && !t.Freeze),
                $"whole wave surfaced (stage {Stage+1}, {Mode}, {wait:F2}s budget, {rising.Count} left)");
        }
        async Task WaitForPlay()
        {
            for (int i = 0; i < 900 && Mode == Screen.Loading; i++) await Frames(5);
            Expect(Mode != Screen.Loading, "level finished loading");
        }
        // Collect raw timings outside of the auto-player. Fixed-timestep
        // desktop samples are useful for comparisons, not a phone FPS estimate.
        async Task ProfilePile()
        {
            async Task Sample(string label, int count)
            {
                var costs = new double[count];
                var initial = toys.Select(t => t.Position).ToArray();
                var last = initial.ToArray();
                float maxStep = 0, maxLift = 0;
                int awake = 0;
                for (int frame = 0; frame < count; frame++)
                {
                    ulong then = Time.GetTicksUsec();
                    await Frames(1);
                    costs[frame] = (Time.GetTicksUsec() - then) / 1000.0;
                    for (int i = 0; i < toys.Count; i++)
                    {
                        var p = toys[i].Position;
                        float step = last[i].DistanceTo(p);
                        if (step > .24f && step > maxStep)
                            GD.Print($"jump frame {frame}, index {i} kind {toys[i].Kind} time {toys[i].RiseTime:F2} position {last[i]} -> {p} velocity {toys[i].LinearVelocity}");
                        maxStep = Math.Max(maxStep, step);
                        last[i] = p;
                        if (i < toys.Count - 6) maxLift = Math.Max(maxLift, p.Y - initial[i].Y);
                    }
                    awake += toys.Count(t => !t.Sleeping && !t.Freeze);
                }
                Array.Sort(costs);
                GD.Print($"{label}: awake {awake / (float)count:F1}, last {toys.Count(t => !t.Sleeping)}, frame p50/p95 {costs[count/2]:F2}/{costs[count*95/100]:F2} ms, max step {maxStep:F3}, neighbour lift {maxLift:F2}, draw calls {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)}");
                Expect(maxStep < .36f, "no teleport on contact or handoff");
            }

            GD.Print($"3D physics: {ProjectSettings.GetSetting("physics/3d/physics_engine")}");
            await Frames(180);
            await Sample("rest", 120);
            for (int trial = 0; trial < 3; trial++)
            {
                var six = toys.OrderByDescending(t => t.Position.Y).Take(6).ToArray();
                var sixKinds = six.Select(t => t.Kind).ToArray();
                foreach (var t in six) { toys.Remove(t); t.QueueFree(); }
                foreach (var t in toys) t.Sleeping = false;
                await Frames(150);
                var before = Time.GetTicksUsec();
                Surface(sixKinds);
                GD.Print($"prepare wave: {(Time.GetTicksUsec() - before) / 1000.0:F2} ms");
                int frames = (int)Math.Ceiling(toys.Max(t => t.RiseTime) * 60) + 25;
                await Sample("lift", frames);
                Expect(rising.Count == 0, "wave finished");
                await Frames(180);
            }
            await Sample("settled", 120);
        }

        void CheckPile()
        {
            int maxDepth = 0, overlaps = 0, loaded = 0;
            for (int y = -5; y <= 5; y++)
                for (int x = -5; x <= 5; x++)
                {
                    var screen = camera.UnprojectPosition(new Vector3(x * .85f, 1.5f, y * .85f));
                    if (!InPlayArea(screen)) continue;
                    var front = FindToy(screen, collectHits: true);
                    if (front == null) continue;
                    loaded++;
                    maxDepth = Math.Max(maxDepth, hits.Count);
                    if (hits.Count >= 2) overlaps++;
                    Expect(FindToy(screen) == front, "closest visible triangle wins");
                }
            int water = 0;
            for (int i = 0; i < 64; i++)
            {
                var p = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / 64) * (Bath.Radius - .3f) + Vector3.Up * Bath.WaterY;
                var screen = camera.UnprojectPosition(p);
                if (InPlayArea(screen) && FindToy(screen) == null) water++;
            }
            GD.Print($"Pile: {toys.Count} toys, {toys.Count(t => Target(t, 4) != null)} with >=4 exposed probes, {toys.Count(t => Target(t) != null)} with >=1, {overlaps}/{loaded} multi-hit, depth {maxDepth}, water {water}/64, peak {toys.Max(t => t.Position.Y):F2}");
            Expect(loaded > 0 && water > 0, "both toys and water visible");
            if (supply.Limit >= 36) Expect(overlaps > 0 && maxDepth >= 2, "multiple toy layers");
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
            if (OS.GetCmdlineUserArgs().Contains("--new-year-preview"))
            {
                Click(hud.BottomPoint(new(360,1106)));
                await Frames(2);
                Snapshot("new-year-loading");
                await WaitForPlay();
                await Frames(24);
                Snapshot("new-year-pour");
                await Frames(176);
                await WaitForWave();
                Expect(Stage == Level.NewYearIndex && NewYear && toys.Count == supply.Limit, "New Year menu entry");
                await Settle();
                GD.Print($"New Year settled peak {toys.Max(t => t.Position.Y):F2}, visible {toys.Count(t => Target(t) != null)}/{toys.Count}");
                Snapshot("new-year-room");
                if (DisplayServer.GetName() != "headless")
                {
                    using var atlas = hud.FestivalIcons.GetImage();
                    atlas.SavePng(ProjectSettings.GlobalizePath("res://../work/new-year-models.png"));
                    var sampler = new System.Collections.Generic.List<byte>();
                    foreach (int id in new[] { 7, 8, 28, 29, 0, 6, 24, 25, 27 })
                    {
                        using var clip = MakePickup(id);
                        sampler.AddRange(clip.Data);
                    }
                    using var reel = new AudioStreamWav
                    {
                        Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = 32000, Data = sampler.ToArray()
                    };
                    Expect(reel.SaveToWav(ProjectSettings.GlobalizePath("res://../work/new-year-pickups.wav")) == Error.Ok,
                        "export pickup audio preview");
                }
                foreach (int kind in new[] { 9, 19 })
                {
                    // The opening deck is shuffled, so a ring species may not be on the field yet.
                    if (!surfaces.ContainsKey(Toy.FestivalOffset + kind)) continue;
                    var ring = surfaces[Toy.FestivalOffset + kind].body;
                    using var centerRay = ring.IntersectRay(Vector3.Up * 3, Vector3.Down);
                    using var rimRay = ring.IntersectRay(new(.66f, 3, 0), Vector3.Down);
                    Expect(centerRay.Count == 0 && rimRay.Count > 0, "festival ring has a pick-through center");
                }
                // The shuffled opening no longer guarantees any particular species.
                Fill([0, 1, 2, 3, .. toys.Select(t => t.Kind).Skip(4)]);
                await WaitForWave();
                var animated = toys.Where(t => t.Visual.GetChildCount() > 0).GroupBy(t => t.Kind).Select(g => g.First()).ToArray();
                Expect(animated.Length == 4 && animated.All(t => t.Kind < 4), "four animated species");
                var parts = animated.Select(t => t.Visual.GetChild<Node3D>(0)).ToArray();
                var initial = parts.Select(p => p.Basis).ToArray();
                var moved = new bool[parts.Length];
                for (int frame = 0; frame < 200; frame++)
                {
                    await Frames(1);
                    for (int i = 0; i < parts.Length; i++) moved[i] |= !parts[i].Basis.IsEqualApprox(initial[i]);
                }
                Expect(moved.All(m => m), "all four New Year species animate");
                // A click can miss a tumbling toy; retry until the slot fills.
                for (int i = 0; i < 3 && Game.Slots.Count == 0; i++)
                {
                    var pick = toys.Select(Target).First(p => p.HasValue)!.Value;
                    Click(pick);
                    await Frames(16);
                }
                Expect(Game.Slots.Count == 1, "New Year reward can be picked");
                Snapshot("new-year-pick");
                hud.Praise("Unbelievable!", "cf4b30");
                await Frames(12);
                Snapshot("new-year-praise");
                // Regression: rapid same-kind picks must still resolve. The
                // armed triple used to be cancelled by the next pick landing
                // inside its fly-in hold window.
                var rapid = toys.GroupBy(t => t.Kind)
                    .Where(g => !Game.Slots.Contains(g.Key))
                    .Select(g => (kind: g.Key, spots: g.Select(Target).Count(p => p.HasValue)))
                    .OrderByDescending(x => x.spots).First();
                int picks = Mathf.Min(4, rapid.spots);
                GD.Print($"Rapid same-kind regression: kind {rapid.kind}, {rapid.spots} pickable, {picks} picks");
                if (picks >= 3)
                {
                    int matched = Game.Matched;
                    for (int i = 0; i < picks; i++)
                        for (int tries = 0; tries < 4; tries++)
                        {
                            int held = Game.Slots.Count(k => k == rapid.kind);
                            var spot = toys.Where(t => t.Kind == rapid.kind)
                                .Select(Target).FirstOrDefault(p => p.HasValue);
                            if (spot == null) break;
                            Click(spot.Value);
                            await Frames(10);
                            if (Game.Slots.Count(k => k == rapid.kind) > held) break;
                        }
                    if (picks == 3)
                    {
                        // A different-kind pick landing inside the hold window
                        // must not cancel the armed resolve either.
                        var other = toys.Where(t => t.Kind != rapid.kind && !Game.Slots.Contains(t.Kind))
                            .Select(Target).FirstOrDefault(p => p.HasValue);
                        if (other.HasValue) { Click(other.Value); await Frames(10); }
                    }
                    await Frames(60);
                    Expect(Game.Matched == matched + 1, "rapid same-kind picks resolve the triple");
                    Expect(Game.Slots.Count(k => k == rapid.kind) == picks - 3,
                        "only the completed triple leaves the tray");
                }
                // Mid-game restock: drop to the refill threshold over a covered
                // pile and screenshot the emergence to confirm the birth stays hidden.
                refillPending = true;
                await Frames(50);
                Snapshot("new-year-restock-full");
                foreach (var t in toys.Take(24).ToArray()) { toys.Remove(t); t.QueueFree(); }
                await Settle(240);
                refillPending = toys.Count <= supply.RefillAt;
                await Frames(60);
                Snapshot("new-year-restock");
                GD.Print("NEW YEAR PREVIEW PASSED");
                GetTree().Quit();
                return;
            }
            Click(hud.BottomPoint(new(360,1032)));
            await WaitForPlay();
            await Frames(3);
            GD.Print($"Initial peak {toys.Max(t => t.Position.Y):F2}, {rising.Count} surfacing by {toys.Max(t => t.RiseTime):F2}s");
            await Frames(17);
            Snapshot("opening");
            await Frames(86);
            await WaitForWave();
            Expect(Stage == 2 && toys.Count == supply.Limit && Underwater == LevelInfo.Sets * 3 - supply.Limit, "level selection");
            CheckPile();
            Snapshot("stage3");
            if (OS.GetCmdlineUserArgs().Contains("--pile-profile"))
            {
                await ProfilePile();
                GetTree().Quit();
                return;
            }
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
            Expect(yaw > 15 && pitch <= 43 && toys.Count == supply.Limit && Underwater == LevelInfo.Sets * 3 - supply.Limit, "drag changes perspective without picking");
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
            Expect(toys.All(t => (t.Position - center).Slide(Vector3.Up).Length() < Bath.Radius && t.Position.Y > SupportHeight(t)), "containment");
            var pos = toys.OrderByDescending(t => t.Position.Y).Select(Target).First(p => p.HasValue)!.Value;
            using (var move = new InputEventMouseMotion { Position = pos }) _Input(move);
            await Frames(3);
            Expect(lit != null && lit.Visual.MaterialOverride != null, "hover highlight");
            Snapshot("highlight");
            using (var touch = new InputEventMouseButton
            {
                Device = (int)InputEvent.DeviceIdEmulation,
                Position = pos, ButtonIndex = MouseButton.Left, Pressed = true
            })
            {
                _Input(touch);
                UpdateView(0);
                Expect(lit != null && !hovering, "touch highlights only while held");
                touch.Pressed = false;
                _Input(touch);
            }
            Expect(lit == null, "touch pickup clears highlight immediately");
            await Frames(16);
            Expect(Game.Slots.Count == 1 && toys.Count == supply.Limit - 1 && Underwater == LevelInfo.Sets * 3 - supply.Limit, "pickup");
            var next = toys.OrderByDescending(t => t.Position.Y).Select(Target).First(p => p.HasValue)!.Value;
            using (var move = new InputEventMouseMotion { Device = (int)InputEvent.DeviceIdEmulation, Position = next }) _Input(move);
            UpdateView(.1f);
            Expect(lit == null && !hovering, "touch motion after pickup does not resume hover");
            using (var move = new InputEventMouseMotion { Position = next }) _Input(move);
            UpdateView(.1f);
            Expect(lit != null, "real mouse can resume hover after touch pickup");
            Click(hud.BottomPoint(new(100,1130)));
            await Frames(5);
            Expect(Game.Slots.Count == 0 && toys.Count == supply.Limit && Underwater == LevelInfo.Sets * 3 - supply.Limit, "undo");
            var returnedToy = toys.Single(t => t.RiseTime > 0);
            Expect(FindToy(camera.UnprojectPosition(returnedToy.Position)) != returnedToy, "can't pick below water");
            Pause(true);
            float before = returnedToy.RiseTime;
            await Frames(5);
            Expect(before == returnedToy.RiseTime && returnedToy.Freeze, "freeze emergence during pause");
            Pause(false);
            await Frames(100);
            Expect(returnedToy.RiseTime == 0 && !returnedToy.Freeze && returnedToy.Visible, "finish surfacing");
            Click(hud.BottomPoint(new(600,1130)));
            await Frames(30);
            Expect(Game.Shuffles == 1 && toys.Count == supply.Limit && Underwater == LevelInfo.Sets * 3 - supply.Limit, "shuffle");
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
            for (int stage = 0; stage < Level.All.Length - 1; stage++)
            {
                await Frames(200);
                await Settle(600);
                int total = Level.All[stage].Sets * 3;
                Expect(Stage == stage && toys.Count == supply.Limit && toys.Count + Underwater == total, "level transition");
                var pickedKinds = new int[LevelInfo.Kinds];
                int picks = 0, itemUses = 0, waits = 0;
                int reserve = Underwater;
                for (int i = 0; i < total * 4 && Mode == Screen.Play; i++)
                {
                    if (Underwater < reserve)
                    {
                        int added = reserve - Underwater;
                        Expect(added == Math.Min(reserve, LevelInfo.RefillSize), "batch size");
                        // Refill lifts must emerge centrally. Returns and older
                        // lifts may still be rising (or the batch may already
                        // have surfaced during a tool wait), so check the
                        // position invariant instead of the queue tail.
                        Expect(rising.Where(l => l.Central).All(l => NewYear ?
                            Mathf.Abs(l.Point.X) <= NewYearRoom.HalfWidth * Mathf.Sqrt(.2f) + .001f &&
                            Mathf.Abs(l.Point.Y) <= NewYearRoom.HalfDepth * Mathf.Sqrt(.2f) + .001f :
                            l.Point.LengthSquared() <= Bath.Radius * Bath.Radius * .2f + .001f),
                            "central refill");
                        GD.Print($"Central refill: {added} pieces, last lift in {(rising.Count > 0 ? rising.Max(l => l.Toy.RiseTime) : 0f):F2}s");
                        reserve = Underwater;
                        if (stage == 2) Snapshot("surfacing");
                        if (NewYear) Snapshot("new-year-restock");
                    }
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
                        Click(pick.p!.Value);
                        await Frames(13);
                        pickedKinds[pick.k]++;
                        if (NewYear && Underwater == 0 && toys.Count == 12) Snapshot("new-year-last-12");
                        Expect(toys.Count + Game.Slots.Count + 3 * Game.Matched + Underwater == total && toys.Count + Game.Slots.Count <= supply.Limit, "item conservation");
                        if (stage == 0 && i == 1) Snapshot("playing");
                        continue;
                    }
                    if (rising.Count > 0)
                    {
                        await Frames(20);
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
                if (NewYear) Expect(pickedKinds.Length == Toy.FestivalNames.Length && pickedKinds.All(count => count >= 6),
                    "New Year delivers two triples of all 32 species");
                GD.Print($"Level {stage + 1} cleared: {total - supply.Limit} replenished pieces, cap {supply.Limit}, {picks} picks, {itemUses} tool attempts");
                if (stage == 0) Snapshot("win");
                Click(hud.ModalPoint(new(360,660)));
                await WaitForPlay();
            }
            await Frames(5);
            Expect(Stage == 4 && LevelInfo.Endless && toys.Count == supply.Limit, "enter endless after stage 4");
            await WaitForWave();
            int expectedCount = supply.Limit;
            while (Game.Matched < 16)
            {
                var triple = toys.GroupBy(t => t.Kind).First(g => g.Count() >= 3).Take(3).ToArray();
                foreach (var toy in triple)
                {
                    Pick(toy);
                    await Frames(13);
                }
                await WaitForWave();
                expectedCount -= 3;
                if (expectedCount <= supply.RefillAt) expectedCount += LevelInfo.RefillSize;
                // Resolves and refill draws land asynchronously; give them a
                // beat so the model compares like with like.
                for (int w = 0; w < 30 && toys.Count != expectedCount; w++) await Frames(6);
                Expect(toys.Count == expectedCount &&
                    toys.All(t => t.Kind >= 0 && t.Kind < LevelInfo.Kinds),
                    $"endless batch refill (toys {toys.Count} expected {expectedCount}, " +
                    $"slots [{string.Join(",", Game.Slots)}], matched {Game.Matched}, rising {rising.Count}, " +
                    $"badKinds {toys.Count(t => t.Kind < 0 || t.Kind >= LevelInfo.Kinds)})");
            }
            Game.Tick(999);
            await Frames(5);
            Expect(Mode == Screen.Play && Game.Matched == 16, "endless has no win or timeout");
            Start(2);
            Game.Tick(999);
            await Frames(5);
            Expect(Mode == Screen.Result && Game.State == Outcome.Timeout, "timeout");
            Click(hud.ModalPoint(new(230,780)));
            await Frames(5);
            Expect(Mode == Screen.Menu, "return to menu");
            Click(hud.BottomPoint(new(360,1170)));
            await WaitForPlay();
            await Frames(5);
            Expect(Stage == 4 && Mode == Screen.Play && Game.Matched == 0, "endless menu entry and reset");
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
