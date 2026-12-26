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
    public enum Screen { Menu, Play, Pause, Result }
    public Screen Mode { get; private set; }
    public int Stage { get; private set; }
    public Level LevelInfo => Level.All[Stage];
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
    ToySupply supply = null!;
    public int Underwater => supply.Remaining;
    const float SupportY = Bath.WaterY - .32f;
    // The size of a species is stable across shuffles and undo operations.
    static readonly float[] Sizes = [1.39f, 1.16f, .67f, 1.32f, .80f, 1.05f, .75f, .58f, .94f];
    float SizeOf(int kind) => Sizes[kind] * (1.1f - Stage * .05f) * 1.25f;
    float delay;
    int pending = -1;
    public override void _Ready()
    {
        if (FileAccess.FileExists("user://goose.cfg")) settings.Load("user://goose.cfg");
        Cleared = settings.GetValue("game", "cleared", 0).AsInt32();
        Muted = settings.GetValue("game", "mute", false).AsBool();
        AddChild(sound);
        SetupView();
        AddChild(bath);
        var tub = new StaticBody3D { Position = center };
        AddChild(tub);
        // A support plane below the waterline carries only the floating layer.
        tub.AddChild(new CollisionShape3D { Position = Vector3.Up * (SupportY - 1), Shape = new BoxShape3D { Size = new(18, 2, 18) } });
        for (int i = 0; i < 24; i++)
        {
            float a = i * Mathf.Tau / 24;
            tub.AddChild(new CollisionShape3D
            {
                Shape = new BoxShape3D { Size = new(1.8f, 24, .5f) },
                Position = new Vector3(Mathf.Sin(a) * 6.21f, 10, Mathf.Cos(a) * 6.21f),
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

    public void Start(int index, bool menu = false)
    {
        Stage = index;
        hulls.Clear();
        Game = new Round(LevelInfo);
        delay = Cooldown = 0;
        pending = -1;
        Mode = menu ? Screen.Menu : Screen.Play;
        ResetView();
        hud.Reset();
        supply = new ToySupply(LevelInfo, random);
        Fill(supply.Refill([], Game.Slots));
    }

    void Fill(int[] deck)
    {
        SetLit(null);
        foreach (var toy in toys) { RemoveChild(toy); toy.QueueFree(); }
        toys.Clear();
        // Start with a low raft of toys. Feed the rest through the water instead
        // of spawning a tall column that clips the camera on the first frame.
        var order = deck.OrderBy(i => Sizes[i] * .30f + random.NextSingle() * 1.65f).ToArray();
        int count = Math.Min(order.Length, 7);
        foreach (int kind in order.Take(count))
        {
            float r = SizeOf(kind);
            Vector3 best = Vector3.Up * 99;
            float score = float.MaxValue;
            for (int i = 0; i < 30; i++)
            {
                float distance = Mathf.Sqrt(random.NextSingle()) * (5.70f - r * 1.1f);
                var p = Vector3.Right.Rotated(Vector3.Up, random.NextSingle() * Mathf.Tau) * distance;
                float y = SupportY + r + .33f;
                foreach (var other in toys)
                {
                    var diff = p - other.Position;
                    float gap = (r + other.Radius) * 1.016f;
                    float vertical = gap * gap - diff.X * diff.X - diff.Z * diff.Z;
                    if (vertical > 0) y = Mathf.Max(y, other.Position.Y + Mathf.Sqrt(vertical));
                }
                float rank = y + .48f * distance + random.NextSingle() * .38f;
                if (rank < score)
                {
                    best = new Vector3(p.X, y, p.Z);
                    score = rank;
                }
            }
            Spawn(kind, best);
        }
        Surface(order[count..]);
    }

    void Spawn(int kind, Vector3 offset, float rise = 0)
    {
        var toy = new Toy { Position = center + offset, Rotation = new(
            -.2f + (random.NextSingle() - .5f) * 1.1f,
            (random.NextSingle() - .5f) * 4.1f, (random.NextSingle() - .5f) * 1.63f) };
        toy.Setup(kind, SizeOf(kind), shapes, hulls);
        toy.Mass = Mathf.Pow(toy.Radius, 1.45f);
        if (rise > 0)
        {
            toy.RiseTime = rise;
            toy.Freeze = true;
            toy.CollisionLayer = toy.CollisionMask = 0;
            toy.Visible = false;
        }
        toys.Add(toy);
        AddChild(toy);
        RegisterToy(toy);
        if (rise == 0) toy.LinearVelocity = new(random.NextSingle() - .5f, -3.2f, random.NextSingle() - .5f);
        gathering = Math.Max(gathering, 1.45f + rise);
    }

    public override void _Process(double delta)
    {
        UpdateView((float)delta);
        if (Mode != Screen.Play) return;
        Cooldown = Math.Max(0, Cooldown - (float)delta);
        if (pending >= 0)
        {
            delay -= (float)delta;
            if (delay <= 0 || Game.Time <= delta)
            {
                bool match = Game.Pick(pending);
                pending = -1;
                if (match)
                {
                    hud.Burst();
                    Tone(820);
                    if (Game.State == Outcome.Playing)
                        Surface(supply.Refill(toys.Select(t => t.Kind).ToArray(), Game.Slots));
                }
            }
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
        bath.Ripple(hit.Position);
        SetLit(null);
        toys.Remove(hit);
        hit.QueueFree();
        // Godot leaves sleeping bodies asleep when the body they rest on is
        // freed, so wake the neighbours to let the pile settle into the gap.
        foreach (var toy in toys)
            if ((toy.Position - hit.Position).Length() < (toy.Radius + hit.Radius) * 1.4f)
                toy.Sleeping = false;
        Tone(440 + Game.Slots.Count * 49);
    }

    public void Pause(bool pause)
    {
        EndGesture();
        Mode = pause ? Screen.Pause : Screen.Play;
        foreach (var toy in toys) toy.Freeze = pause || toy.RiseTime > 0;
    }
    public void ToggleMute() { Muted = !Muted; Save(); Tone(660); }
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
            gathering = 1.8f;
            foreach (var toy in toys)
            {
                if (toy.RiseTime > 0) continue;
                var dir = Vector3.Right.Rotated(Vector3.Up, GD.Randf() * Mathf.Tau);
                toy.Sleeping = false;
                // Kick the bottom of the pile harder to turn buried pieces over.
                float lift = Mathf.Clamp(10 - (toy.Position.Y - Bath.WaterY) * 1.6f, 4, 10);
                toy.LinearVelocity = dir * 4 + Vector3.Up * (lift + GD.Randf() * 2);
                toy.AngularVelocity = new Vector3(dir.Z, GD.Randf() - .5f, -dir.X) * (3 + GD.Randf() * 5);
            }
        }
        else if (id == 3)
        {
            if (!Game.Shuffle()) return;
            Fill(supply.Shuffle(toys.Select(t => t.Kind).ToArray(), Game.Slots));
        }
        else
        {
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
