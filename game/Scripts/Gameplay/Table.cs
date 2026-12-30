using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Goose.Core;
using Goose.Items;
using Goose.UI;

namespace Goose.Gameplay;

public partial class Table : Node3D
{
    public enum Screen { Menu, Play, Pause, Result, Loading }
    public Screen Mode { get; private set; }
    public int Stage { get; private set; }
    // Override individual level limits from the main scene's inspector.
    [Export] public int[] SurfaceLimits { get; set; } = Level.All.Select(level => level.SurfaceLimit).ToArray();
    [Export] public int[] RefillThresholds { get; set; } = Level.All.Select(level => level.RefillAt).ToArray();
    [Export] public int[] RefillSizes { get; set; } = Level.All.Select(level => level.RefillSize).ToArray();
    [Export(PropertyHint.Range, "0,1,0.05")] public float Dispersion { get; set; } = 1f;
    public Level LevelInfo { get; private set; } = null!;
    public bool NewYear => LevelInfo.NewYear;
    public Round Game { get; private set; } = null!;
    public float Cooldown { get; private set; }
    public bool Muted { get; private set; }
    public int Cleared { get; private set; }
    readonly List<Toy> toys = new();
    readonly Dictionary<string, Mesh> shapes = new();
    readonly Dictionary<int, ToyHull> hulls = new();
    readonly Random random = new();
    readonly ConfigFile settings = new();
    readonly Vector3 center = Vector3.Zero;
    readonly AudioStreamPlayer sound = new();
    readonly Hud hud = new();
    readonly Camera3D camera = new();
    readonly Bath bath = new();
    readonly StaticBody3D tub = new();
    NewYearRoom? newYearRoom;
    ToySupply supply = null!;
    public int Underwater => supply.Remaining;
    const float SupportY = Bath.WaterY - .52f;
    const float RodSupportY = Bath.WaterY - .04f;
    const uint ToyLayer = 1, SupportLayer = 2, RodSupportLayer = 4, BoxSupportLayer = 8;
    float PlayFloorY => NewYear ? NewYearRoom.FloorY : SupportY;
    float SupportHeight(Toy toy) => NewYear ? NewYearRoom.FloorY :
        toy.ModelId == Toy.FishingRodKind ? RodSupportY : SupportY;
    uint SupportMask(Toy toy) => NewYear ? BoxSupportLayer :
        toy.ModelId == Toy.FishingRodKind ? RodSupportLayer : SupportLayer;
    // The size of a species is stable across shuffles and undo operations.
    static readonly float[] Sizes = [1.39f, 1.16f, .67f, 1.32f, .80f, 1.05f, .75f, .58f, .94f, .80f];
    static readonly float[] FestivalSizes =
    [
        1.45f, 1.30f, 1.39f, 1.40f, 1.52f, 1.70f, 1.24f, 1.46f,
        1.28f, 1.61f, 1.37f, 1.53f, 1.40f, 1.51f, 1.07f, 1.45f,
        1.25f, 1.54f, 1.49f, 1.44f, 1.26f, 1.56f, 1.36f, 1.43f,
        1.44f, 1.49f, 1.49f, 1.55f, 1.47f, 1.37f, 1.48f, 1.31f
    ];
    float SizeOf(int kind) => NewYear ? FestivalSizes[kind] * 1.41f :
        Sizes[kind] * (1.1f - (LevelInfo.Endless ? Level.NewYearIndex : Stage) * .05f) * 1.25f;
    float delay;
    int pending = -1;
    int praiseStreak;
    double praiseSince = -9;
    bool matchArmed;
    float matchHold;
    Bgm? bgm;
    bool refillPending;
    public override void _Ready()
    {
        if (FileAccess.FileExists("user://goose.cfg")) settings.Load("user://goose.cfg");
        Cleared = settings.GetValue("game", "cleared", 0).AsInt32();
        Muted = settings.GetValue("game", "mute", false).AsBool();
        AddChild(sound);
        bgm = Bgm.Start(this);
        bgm.Muted = Muted;
        foreach (var voice in pickupVoices) AddChild(voice);
        SetupView();
        AddChild(bath);
        // A rising toy pushes the pile from below. It can cross the support
        // plane until its lowest collision point clears that plane.
        AddSupportPlane(SupportY, SupportLayer);
        AddSupportPlane(RodSupportY, RodSupportLayer);
        AddSupportPlane(NewYearRoom.FloorY, BoxSupportLayer);
        AddChild(tub);
        const float wallRadius = 6.21f * Bath.RadiusScale;
        for (int i = 0; i < 24; i++)
        {
            float a = i * Mathf.Tau / 24;
            tub.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = new(1.8f * Bath.RadiusScale, 24, .5f * Bath.RadiusScale) },
                Position = new Vector3(Mathf.Sin(a) * wallRadius, 10, Mathf.Cos(a) * wallRadius),
                Rotation = new(0, a, 0)
            });
        }
        hud.Table = this;
        AddChild(hud);
        hud.MakeIcons(shapes);
        SetupLayout();
        Start(0, true);
#if TOOLS
        if (OS.GetCmdlineUserArgs().Contains("--smoke")) RunSmoke();
#endif
    }

    void AddSupportPlane(float height, uint layer)
    {
        var raft = new StaticBody3D { CollisionLayer = layer, CollisionMask = 0 };
        raft.AddChild(new CollisionShape3D { Position = Vector3.Up * (height - 1), Shape = new BoxShape3D { Size = new(18, 2, 18) } });
        AddChild(raft);
    }

    public void Start(int index, bool menu = false)
    {
        if (index == Level.NewYearIndex && newYearRoom == null)
        {
            // First New Year entry bakes the room, 32 species and the icon
            // atlas; keep the loading overlay up while that heavy work runs.
            Mode = Screen.Loading;
            hud.QueueRedraw();
            LoadThenBegin(index, menu);
            return;
        }
        BeginStart(index, menu);
    }

    async void LoadThenBegin(int index, bool menu)
    {
        // Two frames let the overlay paint before the bake hitches.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        BeginStart(index, menu);
    }

    void BeginStart(int index, bool menu)
    {
        if (Stage != index) hulls.Clear();
        Stage = index;
        LevelInfo = Level.All[index];
        LevelInfo = LevelInfo with
        {
            SurfaceLimit = LevelOverride(SurfaceLimits, index, LevelInfo.SurfaceLimit),
            RefillAt = LevelOverride(RefillThresholds, index, LevelInfo.RefillAt),
            RefillSize = LevelOverride(RefillSizes, index, LevelInfo.RefillSize),
            Dispersion = Dispersion
        };
        bath.Visible = !NewYear;
        lighting.AmbientLightEnergy = NewYear ? .26f : .38f;
        keyLight.LightEnergy = NewYear ? 1.19f : 1.49f;
        keyLight.LightAngularDistance = NewYear ? 2.6f : .9f;
        fillLight.LightEnergy = NewYear ? .21f : .38f;
        keyLight.LightColor = new Color(NewYear ? "ffdfbb" : "fff4e1");
        tub.CollisionLayer = NewYear ? 0u : ToyLayer;
        if (NewYear && newYearRoom == null)
        {
            newYearRoom = new NewYearRoom();
            AddChild(newYearRoom);
            hud.MakeFestivalIcons(shapes);
        }
        newYearRoom?.SetActive(NewYear);
        Game = new Round(LevelInfo);
        delay = Cooldown = 0;
        refillPending = false;
        pending = -1;
        matchArmed = false;
        Mode = menu ? Screen.Menu : Screen.Play;
        supply = new ToySupply(LevelInfo, random);
        ResetView();
        // The FOV cap depends on the level, so re-frame whenever the stage changes.
        RefreshLayout();
        hud.Reset();
        Fill(supply.Opening(), true);
    }

    static int LevelOverride(int[] settings, int stage, int fallback)
    {
        // Four-entry arrays saved before New Year still customize Endless.
        if (settings.Length == Level.NewYearIndex + 1)
        {
            if (stage == Level.NewYearIndex) return fallback;
            if (stage > Level.NewYearIndex) stage--;
        }
        return stage < settings.Length ? settings[stage] : fallback;
    }

    void Fill(int[] deck, bool pour = false)
    {
        SetLit(null);
        foreach (var toy in toys) { RemoveChild(toy); toy.QueueFree(); }
        rising.Clear();
        dropping.Clear();
        toys.Clear();
        // The opening deal pours in from above; shuffles keep the seeded pile.
        FillPile(deck, pour);
    }

    Toy CreateToy(int kind)
    {
        var toy = new Toy
        {
            Rotation = new Vector3(-.2f + (random.NextSingle() - .5f) * 1.1f,
                (random.NextSingle() - .5f) * 4.1f, (random.NextSingle() - .5f) * 1.63f),
            CollisionLayer = ToyLayer
        };
        toy.Setup(kind, NewYear ? kind + Toy.FestivalOffset : kind, SizeOf(kind), shapes, hulls);
        if (NewYear)
        {
            // Per-unit tint jitter so the six copies of a species don't clone.
            // Duplicate keeps every finish parameter; only tint differs.
            var mat = (ShaderMaterial)toy.Visual.Mesh.SurfaceGetMaterial(0).Duplicate();
            mat.SetShaderParameter("tint", new Color(1f + (random.NextSingle() - .5f) * .07f,
                1f + (random.NextSingle() - .5f) * .07f, 1f + (random.NextSingle() - .5f) * .07f));
            toy.Visual.SetSurfaceOverrideMaterial(0, mat);
        }
        toy.CollisionMask = ToyLayer | SupportMask(toy);
        toy.Mass = Mathf.Pow(toy.Radius, 1.45f);
        return toy;
    }

    void Place(Toy toy, Vector3 position)
    {
        toy.Position = position;
        toys.Add(toy);
        AddChild(toy);
        RegisterToy(toy);
    }

    public override void _Process(double delta)
    {
        UpdateView((float)delta);
        if (Mode != Screen.Play) return;
        if (NewYear)
        {
            newYearRoom!.Advance((float)delta);
            foreach (var toy in toys) toy.AnimateFestival((float)delta);
        }
        Cooldown = Math.Max(0, Cooldown - (float)delta);
        if (pending >= 0)
        {
            delay -= (float)delta;
            if (delay <= 0 || (!LevelInfo.Endless && Game.Time <= delta))
            {
                // A pending triple is about to free its slots; flush it first
                // so a nearly full tray never overflows on account of the hold.
                if (Game.HasPendingMatch && Game.Slots.Count + 1 >= Round.Capacity)
                    FlushArmedMatch();
                // Arm the fly-in wait only when this pick completes a triple;
                // a pick landing mid-hold must not cancel an armed resolve.
                if (Game.Pick(pending)) { matchArmed = true; matchHold = .38f; }
                pending = -1;
            }
        }
        if (matchArmed)
        {
            // Hold the triple in the tray so its fly-in visibly lands, then
            // clear it with the burst and praise. The third pick's icon lands
            // well within the hold, so the clear never waits on later flights;
            // a still-flying pick gets retargeted below instead.
            matchHold -= (float)delta;
            if (matchHold <= 0)
            {
                if (FlushArmedMatch() && Game.HasPendingMatch) matchHold = .24f;
                else matchArmed = false;
            }
        }
        // Keep only one batch waiting below the floor, even during rapid clears.
        if (refillPending && pending < 0 && Game.State == Outcome.Playing &&
            !rising.Exists(l => l.Central && l.Toy.RiseTime > l.Duration))
        {
            var batch = supply.Refill(toys.Count, Game.Slots.Count);
            if (batch.Length > 0) QueueLifts(batch.Select(CreateToy).ToList(), .28f, central: true);
            refillPending = batch.Length > 0 && toys.Count <= supply.RefillAt;
        }
        Game.Tick(delta);
        if (Game.State == Outcome.Playing) return;
        Mode = Screen.Result;
        pending = -1;
        EndGesture();
        if (Game.State == Outcome.Won)
        {
            Cleared |= 1 << Stage;
            Save();
            Tone(1050);
        }
        else Tone(175);
    }

    /// <summary>Clears the next armed triple with its burst and praise.</summary>
    bool FlushArmedMatch()
    {
        if (!Game.ResolvePendingMatch()) return false;
        hud.Burst();
        praiseStreak = Time.GetTicksMsec() / 1000.0 - praiseSince < 3.5 ? praiseStreak + 1 : 1;
        praiseSince = Time.GetTicksMsec() / 1000.0;
        var (word, color) = praiseStreak == 1 ? ("Good", "ffce52") :
            praiseStreak == 2 ? ("Nice", "80e6cd") : ("Unbelievable!", "cf4b30");
        hud.Praise(word, color);
        Tone(820 + Mathf.Min(praiseStreak, 4) * 130);
        // The clear shifts a still-flying pick left in the tray; re-aim it at
        // the slot it will actually occupy.
        if (hud.Flying && Game.Slots.Contains(hud.FlyKind))
            hud.RetargetFlight(Game.Slots.Count - 1);
        refillPending = toys.Count <= supply.RefillAt;
        return true;
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Escape && pending < 0)
            {
                if (Mode == Screen.Play || Mode == Screen.Pause) Pause(Mode == Screen.Play);
            }
            if (key.Keycode == Key.Space && Mode == Screen.Play && pending < 0) Tool(1);
        }
        HandlePointer(e);
    }

    void Pick(Toy hit)
    {
        if (pending >= 0 || Mode != Screen.Play) return;
        pending = hit.Kind;
        delay = .14f;
        hud.Fly(pending, camera.UnprojectPosition(hit.Position), Game.Slots.Count);
        if (!NewYear) bath.Ripple(hit.Position);
        SetLit(null);
        if (hit.RiseTime > 0) rising.RemoveAll(lift => lift.Toy == hit);
        toys.Remove(hit);
        hit.QueueFree();
        // Godot leaves sleeping bodies asleep when the body they rest on is
        // freed, so wake the neighbours to let the pile settle into the gap.
        foreach (var toy in toys)
            if ((toy.Position - hit.Position).Length() < (toy.Radius + hit.Radius) * 1.4f)
                toy.Sleeping = false;
        if (NewYear) PlayPickup(hit.Kind);
        else Tone(440 + Game.Slots.Count * 49);
    }

    public void Pause(bool pause)
    {
        EndGesture();
        Mode = pause ? Screen.Pause : Screen.Play;
        foreach (var toy in toys) toy.Freeze = pause || toy.RiseTime > 0;
    }
    public void ToggleMute()
    {
        Muted = !Muted;
        if (Muted)
        {
            sound.Stop();
            foreach (var voice in pickupVoices) voice.Stop();
        }
        if (bgm != null) bgm.Muted = Muted;
        Save();
        Tone(660);
    }
    void Save()
    {
        if (OS.GetCmdlineUserArgs().Contains("--smoke")) return;
        settings.SetValue("game", "cleared", Cleared);
        settings.SetValue("game", "mute", Muted);
        settings.Save("user://goose.cfg");
    }

    public void Tool(int id)
    {
        if (Mode != Screen.Play || pending >= 0) return;
        EndGesture();
        if (id == 1)
        {
            if (Cooldown > 0) return;
            Cooldown = 2;
            foreach (var toy in toys)
            {
                if (toy.RiseTime > 0) continue;
                var dir = Vector3.Right.Rotated(Vector3.Up, GD.Randf() * Mathf.Tau);
                toy.Sleeping = false;
                // Kick the bottom of the pile harder to turn buried pieces over.
                float lift = Mathf.Clamp(8.4f - (toy.Position.Y - (NewYear ? NewYearRoom.FloorY : Bath.WaterY)), 3, 8.4f);
                toy.LinearVelocity = dir * 3.5f + Vector3.Up * (lift + GD.Randf());
                toy.AngularVelocity = new Vector3(dir.Z, GD.Randf() - .5f, -dir.X) * (3 + GD.Randf() * 5);
            }
        }
        else if (id == 3)
        {
            if (!Game.Shuffle()) return;
            Fill(supply.Shuffle(toys.Select(t => t.Kind).ToArray()));
        }
        else
        {
            // Returned members simply drop out of any armed triple; the
            // resolve skips what no longer has three in the tray.
            var returned = Game.ReturnItems(id == 0);
            if (returned.Length == 0) return;
            Surface(returned);
        }
        Tone(310);
    }

    void Tone(float hz)
    {
        if (Muted || DisplayServer.GetName() == "headless") return;
        var data = new byte[4410];
        for (int i = 0; i < data.Length; i++)
        {
            float t = i / 22050f;
            data[i] = unchecked((byte)(int)(52 * Mathf.Sin(Mathf.Tau * hz * t) * Mathf.Exp(-20 * t)));
        }
        sound.Stream = new AudioStreamWav { MixRate = 22050, Format = AudioStreamWav.FormatEnum.Format8Bits, Data = data };
        sound.Play();
    }
}
