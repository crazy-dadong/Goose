using Godot;
using System;
using System.Collections.Generic;
using Goose.Core;
using Goose.Gameplay;
using Goose.Items;
using Screen = Goose.Gameplay.Table.Screen;

namespace Goose.UI;

public partial class Hud : Node2D
{
    public Table Table = null!;
    readonly SystemFont font = new() { FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC", "Arial"], FontWeight = 700 };
    readonly List<(Rect2 rect, Action action)> buttons = new();
    readonly Dictionary<(string fill, int radius, string rim, int border, int shadow), StyleBoxFlat> styles = new();
    const string Ink = "174c56", Cream = "fff9e8", Gold = "ffce52", Mint = "80e6cd";
    const string Lilac = "d1c3ff", Snow = "ffffff", Coral = "cf4b30";
    static readonly string[] ToolNames = ["撤回", "颠盆", "移出", "洗牌"];
    Screen drawnMode;
    (Screen mode, int stage, int time, int cd, int slots, int matched, bool muted) last;
    float flight, burst, clock;
    double praiseT;
    string praise = "", praiseColor = "ffce52";
    int flySlot = -1, landedSlot = -1;
    float slotPop;
    Vector2 from;
    int kind;
    Rect2 viewport = new(0, 0, 720, 1280);
    Vector2 top, bottom, modal, origin;
    float fit = 1;

    // Drawing and hit-testing both use these three anchors. The model camera
    // and flight animation use the full viewport, including extra height.
    public float Layout(Rect2 view, Rect2 safe)
    {
        viewport = view;
        fit = Mathf.Min(safe.Size.X / 720, safe.Size.Y / 1280);
        float x = safe.GetCenter().X - 360 * fit;
        top = new(x, safe.Position.Y);
        bottom = new(x, safe.End.Y - 1280 * fit);
        modal = (top + bottom) * .5f;
        buttons.Clear();
        QueueRedraw();
        return fit;
    }
    public Vector2 TopPoint(Vector2 design) => top + design * fit;
    public Vector2 BottomPoint(Vector2 design) => bottom + design * fit;
    public Vector2 ModalPoint(Vector2 design) => modal + design * fit;
    public bool InPlayArea(Vector2 point) =>
        point.Y > top.Y + 168 * fit && point.Y < bottom.Y + 897 * fit;
    void Anchor(Vector2 offset)
    {
        origin = offset;
        DrawSetTransform(origin, 0, Vector2.One * fit);
    }
    public void Reset()
    {
        flight = burst = 0;
        buttons.Clear();
        QueueRedraw();
    }
    public void Burst() => burst = .56f;
    public bool Flying => flight > 0;
    public void Praise(string word, string color)
    {
        praise = word;
        praiseColor = color;
        praiseT = .95;
        QueueRedraw();
    }
    public void Fly(int id, Vector2 start, int slot)
    {
        kind = id;
        from = start;
        flight = .34f;
        flySlot = slot;
    }
    public int FlyKind => kind;
    // A tray clear can shift the flying pick's landing slot; re-aim mid-air.
    public void RetargetFlight(int slot) => flySlot = Mathf.Max(0, slot);
    public override void _Process(double delta)
    {
        clock += (float)delta;
        var game = Table.Game;
        var current = (Table.Mode, Table.Stage, (int)Math.Ceiling(game.Time), (int)Math.Ceiling(Table.Cooldown),
            game.Slots.Count, game.Matched, Table.Muted);
        // A stationary HUD reuses its canvas draw commands between timer ticks.
        if (current != last || Table.Mode == Screen.Menu || flight > 0 || burst > 0 || praiseT > 0 || slotPop > 0) QueueRedraw();
        last = current;
        flight -= (float)delta;
        if (flight <= 0 && flySlot >= 0) { landedSlot = flySlot; flySlot = -1; slotPop = .22f; }
        slotPop = Mathf.Max(0, slotPop - (float)delta);
        burst -= (float)delta;
        praiseT = Math.Max(0, praiseT - delta);
    }
    public bool Click(Vector2 p)
    {
        if (drawnMode != Table.Mode) return true;
        foreach (var b in buttons)
            if (b.rect.HasPoint(p)) { b.action(); QueueRedraw(); return true; }
        return Table.Mode != Screen.Play || !InPlayArea(p);
    }
    void Dot(float x, float y, float r, string c) => DrawCircle(new(x, y), r, new Color(c), true, -1, true);
    void Line(float x, float y, float u, float v, float w, string c = Ink)
    {
        DrawLine(new(x, y), new(u, v), new Color(c), w, true);
        Dot(x, y, w / 2, c);
        Dot(u, v, w / 2, c);
    }
    void Box(float x, float y, float w, float h, float r, string fill, string rim = Snow, int border = 0, int shadow = 0)
    {
        int radius = Mathf.RoundToInt(r);
        var key = (fill, radius, rim, border, shadow);
        if (!styles.TryGetValue(key, out var style))
        {
            style = new StyleBoxFlat
            {
                BgColor = new Color(fill), BorderColor = new Color(rim), CornerDetail = 12,
                ShadowSize = shadow, ShadowColor = new Color("12374248"), ShadowOffset = new Vector2(0, shadow * .55f)
            };
            style.SetCornerRadiusAll(radius);
            style.SetBorderWidthAll(border);
            styles[key] = style;
        }
        DrawStyleBox(style, new Rect2(x, y, w, h));
    }
    void Panel(int x, int y, int w, int h, string color, int radius = 34)
    {
        Box(x, y + 6, w, h, radius, "e1b87d", "af794d", 2, 12);
        Box(x, y, w, h, radius, color, Snow, 4);
        Box(x + 7, y + 7, w - 14, h - 14, radius - 6, "00000000", "f4dda9", 2);
    }
    void Label(string s, float x, float y, int size, string color = Ink, int stroke = 0, string edge = Cream)
    {
        var pos = new Vector2(x - font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X / 2, y + (font.GetAscent(size) - font.GetDescent(size)) / 2);
        if (stroke > 0) DrawStringOutline(font, pos.Round(), s, HorizontalAlignment.Left, -1, size, stroke, new Color(edge));
        DrawString(font, pos.Round(), s, HorizontalAlignment.Left, -1, size, new Color(color));
    }
    void Button(int x, int y, int w, int h, string text, string color, Action act, int size = 29)
    {
        int r = Math.Min(32, h / 2);
        string lip = color switch
        {
            Gold => "e29531", Mint => "3ba894", Lilac => "9484ce",
            Cream => "daaf72", _ => "99ada9"
        };
        Box(x, y + 5, w, h, r, lip, lip, 1, 7);
        Box(x, y, w, h, r, color, "ffffffe0", 3);
        Box(x + 9, y + 6, w - 18, h * .42f, r - 7, "ffffff36");
        if (text.Length != 0) Label(text, x + w / 2, y + h / 2, size);
        buttons.Add((new Rect2(origin + new Vector2(x, y) * fit, new Vector2(w, h + 5) * fit), act));
    }
    Texture2D icons = null!;
    public Texture2D FestivalIcons { get; private set; } = null!;
    const int PortraitSize = 320;
    const int PortraitColumns = 4;
    const int FestivalPortraitSize = 176;
    const int FestivalPortraitColumns = 8;
    static readonly Vector3[] PortraitAngles =
    [
        new(24,43,0), new(31,29,0), new(13,15,0), new(45,20,0), new(9,19,-12),
        new(19,39,0), new(15,62,0), new(12,17,0), new(12,17,0), new(18,12,30)
    ];
    // Bake the portraits in one isolated viewport, once per game session.
    public void MakeIcons(Dictionary<string, Mesh> shapes) =>
        icons = MakeAtlas(shapes, 0, PortraitAngles.Length, PortraitColumns, PortraitSize);

    public void MakeFestivalIcons(Dictionary<string, Mesh> shapes) =>
        FestivalIcons = MakeAtlas(shapes, Toy.FestivalOffset, Toy.FestivalNames.Length, FestivalPortraitColumns, FestivalPortraitSize);

    Texture2D MakeAtlas(Dictionary<string, Mesh> shapes, int offset, int count, int columns, int cellSize)
    {
        int rows = (count + columns - 1) / columns;
        var atlas = new SubViewport
        {
            Size = new Vector2I(columns, rows) * cellSize, OwnWorld3D = true, TransparentBg = true,
            Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        AddChild(atlas);
        atlas.AddChild(new Camera3D
        {
            Position = new Vector3(0, 0, 6), Projection = Camera3D.ProjectionType.Orthogonal,
            Size = rows * 2.4f, Environment = new Godot.Environment
            {
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = Colors.White, AmbientLightEnergy = .68f
            }
        });
        atlas.AddChild(new DirectionalLight3D { RotationDegrees = new(-38, -32, 0), LightEnergy = 1.15f });
        for (int i = 0; i < count; i++)
        {
            // Fit the rotated silhouette, including propellers, wings and long ears.
            var model = Toy.Model(i + offset, shapes);
            var angle = offset == 0 ? PortraitAngles[i] : new Vector3(42, 23, -8);
            var rotation = Basis.FromEuler(angle * (Mathf.Pi / 180));
            var vertices = model.GetFaces();
            var bounds = new Aabb(rotation * vertices[0], Vector3.Zero);
            foreach (var vertex in vertices) bounds = bounds.Expand(rotation * vertex);
            float size = 2.08f / Mathf.Max(bounds.Size.X, bounds.Size.Y);
            Vector3 center = new(2.4f * (i % columns - (columns - 1) * .5f),
                2.4f * ((rows - 1) * .5f - i / columns), 0);
            atlas.AddChild(new MeshInstance3D
            {
                Mesh = model,
                Transform = new Transform3D(rotation.Scaled(Vector3.One * size), center - bounds.GetCenter() * size)
            });
        }
        return atlas.GetTexture();
    }
    void Face(int id, float x, float y, float r) => DrawPortrait(this, id, new(x, y), r);
    void ItemFace(int id, float x, float y, float r) =>
        Face(id + (Table.NewYear ? Toy.FestivalOffset : 0), x, y, r);
    public void DrawPortrait(CanvasItem canvas, int id, Vector2 position, float r)
    {
        float s = r * 1.21f;
        bool festival = id >= Toy.FestivalOffset;
        if (festival) id -= Toy.FestivalOffset;
        int cellSize = festival ? FestivalPortraitSize : PortraitSize;
        int columns = festival ? FestivalPortraitColumns : PortraitColumns;
        var source = new Rect2(cellSize * (id % columns), cellSize * (id / columns), cellSize, cellSize);
        canvas.DrawTextureRectRegion(festival ? FestivalIcons : icons,
            new Rect2(position.X - s, position.Y - s, 2 * s, 2 * s), source);
    }
    void Sparkle(float x, float y, float r)
    {
        DrawColoredPolygon([new(x, y - r), new(x + r * .25f, y - r * .25f), new(x + r * .8f, y),
            new(x + r * .25f, y + r * .25f), new(x, y + r), new(x - r * .25f, y + r * .25f),
            new(x - r * .8f, y), new(x - r * .25f, y - r * .25f)], new Color("ffb936"));
    }
    void Menu()
    {
        const string title = "泡泡捞捞";
        // Paint the lower title edge first so the characters read as a single embossed logo.
        for (int layer = 0; layer < 2; layer++)
        for (int i = 0; i < title.Length; i++)
        {
            float x = 247 + i * 90, y = 85 + (i == 1 || i == 2 ? -6 : 2);
            var letter = title[i].ToString();
            if (layer == 0) Label(letter, x, y + 7, 85, Ink, 19, Ink);
            else Label(letter, x, y, 85, i < 2 ? "128c93" : "ed8a28", 13);
        }
        Face(0, 134, 86 + 4 * Mathf.Sin(clock * 2.4f), 56);
        Sparkle(83, 42, 13);
        Sparkle(178, 27, 8);
        Button(604, 30, 90, 58, Table.Muted ? "静音" : "音效", Cream, Table.ToggleMute, 22);
        Box(133, 155, 454, 48, 24, "17505bea", "ffffffdb", 2, 5);
        Label("集齐三只相同玩具，送它们回家", 360, 179, 25, Cream);
        Anchor(bottom);
        Panel(31, 774, 658, 468, Cream, 40);
        Label("选择关卡", 360, 816, 31);
        Sparkle(268, 816, 12);
        Sparkle(452, 816, 12);
        for (int i = 0; i < Level.All.Length; i++)
        {
            int index = i;
            var l = Level.All[i];
            int y = 850 + 74 * i;
            Button(58, y, 604, 66, "", l.NewYear ? "ffafa0" : i == 0 ? Gold : i == 2 ? Lilac : Mint,
                () => Table.Start(index));
            Dot(101, y + 34, 25, "ffffffb7");
            Label($"0{i + 1}", 101, y + 34, 23);
            Label(l.Name, 222, y + 34, 29);
            Label(l.Endless ? "无限" : $"{l.Sets * 3} {(l.NewYear ? "件" : "只")}", 424, y + 34, 24);
            Box(497, y + 10, 151, 48, 24, "fffcf0e0");
            Label((Table.Cleared & (1 << i)) != 0 ? "再玩" : "开始", 558, y + 34, 23);
            Line(606, y + 26, 615, y + 34, 4);
            Line(606, y + 42, 615, y + 34, 4);
        }
    }
    void LoadingOverlay()
    {
        DrawRect(viewport, new Color("0b334baa"));
        Anchor(modal);
        Panel(96, 470, 528, 340, Cream, 42);
        Label("新春开箱", 360, 552, 46);
        Label("正在准备场景，请稍候…", 360, 616, 26);
        float a = (float)(clock * 5.5);
        DrawArc(new Vector2(360, 700), 42, a, a + Mathf.Pi * 1.55f, 32, new Color(Gold), 11, true);
        for (int i = 0; i < 3; i++)
            DrawCircle(new Vector2(316 + i * 44, 768), 8,
                new Color(Mint) { A = .35f + .65f * Mathf.Abs(Mathf.Sin(clock * 4 - i * .8f)) }, true, -1, true);
    }
    void Status(int seconds)
    {
        var g = Table.Game;
        var level = Table.LevelInfo;
        Panel(31, 27, 658, 129, Cream, 39);
        Box(59, 51, 64, 46, 23, Gold);
        Label($"0{Table.Stage + 1}", 91, 74, 25);
        Label(level.Name, 208, 73, 31);
        string timerColor = !level.Endless && seconds < 20 ? Coral : Ink;
        Dot(350, 74, 17, timerColor);
        Dot(350, 74, 13, Cream);
        Line(350, 74, 350, 65, 3, timerColor);
        Line(350, 74, 357, 78, 3, timerColor);
        Label(level.Endless ? "∞" : $"{seconds / 60:00}:{seconds % 60:00}", 448, 72, 41, timerColor);
        Button(551, 45, 108, 54, "", Gold, () => Table.Pause(true));
        Box(571, 62, 5, 20, 2, Ink);
        Box(580, 62, 5, 20, 2, Ink);
        Label("暂停", 619, 72, 22);
        if (level.Endless)
        {
            Label($"已消除 {g.Matched} 组", 360, 125, 22);
            return;
        }
        Box(64, 116, 450, 19, 10, Table.NewYear ? "f4dec1" : "ceddd6", Table.NewYear ? "e8bd92" : "bbd2ca", 2);
        if (g.Matched > 0)
        {
            float fill = 450f * g.Matched / level.Sets;
            Box(64, 116, fill, 19, 9, Table.NewYear ? "de3c34" : "25b494");
            Box(67, 118, fill - 6, 6, 3, Table.NewYear ? "ff9262" : "7ae6be");
        }
        Label($"{g.Matched} / {level.Sets} 组", 597, 125, 22);
    }
    void ToolIcon(int id, int x, int y, string ink)
    {
        void Stroke(int a, int b, int c, int d) => Line(x + a, y + b, x + c, y + d, 4.5f, ink);
        switch (id)
        {
            case 0:
                Stroke(-16, -7, -6, -16);
                Stroke(-16, -7, -6, 2);
                Stroke(-16, -7, 4, -7);
                DrawArc(new(x + 4, y + 4), 11, -Mathf.Pi / 2, Mathf.Pi / 2, 24, new Color(ink), 4.5f, true);
                Stroke(-8, 15, 4, 15);
                break;
            case 1:
                DrawArc(new(x, y), 15, .12f, Mathf.Pi - .12f, 24, new Color(ink), 4.5f, true);
                Stroke(-17, 1, 17, 1);
                Stroke(0, -19, 0, -6);
                Stroke(-7, -12, 0, -19);
                Stroke(7, -12, 0, -19);
                break;
            case 2:
                Stroke(-15, -2, -15, 14);
                Stroke(-15, 14, 15, 14);
                Stroke(15, 14, 15, -2);
                Stroke(0, 5, 0, -15);
                Stroke(-8, -7, 0, -15);
                Stroke(8, -7, 0, -15);
                break;
            case 3:
                Stroke(-16, -10, -8, -10);
                Stroke(-8, -10, 8, 10);
                Stroke(8, 10, 16, 10);
                Stroke(-16, 10, -8, 10);
                Stroke(-8, 10, -5, 6);
                Stroke(5, -6, 8, -10);
                Stroke(8, -10, 16, -10);
                Stroke(11, -15, 16, -10);
                Stroke(11, -5, 16, -10);
                Stroke(11, 5, 16, 10);
                Stroke(11, 15, 16, 10);
                break;
        }
    }
    void Tray()
    {
        var g = Table.Game;
        Panel(18, 905, 684, 140, Table.NewYear ? "931832" : Cream, 36);
        for (int i = 0; i < 7; i++)
        {
            int x = 84 + 92 * i;
            Box(x - 42, 929, 84, 95, 24, Snow);
            Box(x - 42, 928, 84, 92, 24, i == 6 ? "efb77c" : Table.NewYear ? "d79547" : "9bc5bf");
            Box(x - 42, 934, 84, 86, 24, i == 6 ? "ffe3b5" : Table.NewYear ? "fff1d5" : "d7ece5");
            if (i < g.Slots.Count && !(flight > 0 && i == flySlot))
                ItemFace(g.Slots[i], x, 978,
                    slotPop > 0 && i == landedSlot ? 35 * (1 + .25f * Mathf.Sin(slotPop / .22f * Mathf.Pi)) : 35);
            else Dot(x, 977, 5, i == 6 ? "e3a05e" : Table.NewYear ? "eac18a" : "a4cbc3");
        }
        ReadOnlySpan<int> counts = [g.Undos, (int)Math.Ceiling(Table.Cooldown), g.Returns, g.Shuffles];
        for (int i = 0; i < 4; i++)
        {
            int id = i, x = 23 + 172 * i;
            bool enabled = i == 1 ? counts[i] == 0 : counts[i] > 0 && (i == 3 || g.Slots.Count > 0);
            string color = enabled ? i == 1 ? Gold : i == 3 ? Lilac : Mint : "e1ebe5";
            string ink = enabled ? Ink : "627c7c";
            Button(x, 1084, 156, 94, "", color, () => Table.Tool(id));
            ToolIcon(i, x + 42, 1132, ink);
            Label(i == 1 && Table.NewYear ? "摇箱" : ToolNames[i], x + 104, 1132, 28, ink);
            Dot(x + 130, 1088, 22, Cream);
            Dot(x + 130, 1088, 19, ink);
            Label(i == 1 ? (enabled ? "∞" : counts[i] + "s") : counts[i].ToString(), x + 130, 1088, 21, Cream);
        }
        bool full = g.Slots.Count == 6;
        string hint = full ? "只剩一格！凑齐三件或使用道具" :
            Table.LevelInfo.Endless || Table.Underwater > 0 ?
            (Table.NewYear ? "拖动转视角，摇箱翻出底层年货" : "拖动转视角，颠盆翻出底层玩具") :
            "只剩眼前这些了  ·  拖动转视角";
        Box(57, 1207, 606, 54, 27, full ? "af402aee" : Table.NewYear ? "872c36ed" : "143e49dd", "ffffff77", 2);
        Label(hint, 360, 1234, 23, Cream);
    }
    public override void _Draw()
    {
        drawnMode = Table.Mode;
        buttons.Clear();
        Anchor(top);
        if (Table.Mode == Screen.Loading) { LoadingOverlay(); return; }
        if (Table.Mode == Screen.Menu) { Menu(); return; }
        var g = Table.Game;
        int seconds = (int)Math.Ceiling(g.Time);
        Status(seconds);
        Anchor(bottom);
        Tray();
        if (flight > 0)
        {
            float t = 1 - flight / .34f;
            float e = t * t * (3 - 2 * t);
            var p = ((from - bottom) / fit).Lerp(new Vector2(84 + 92 * flySlot, 975), e)
                - Vector2.Down * 110 * Mathf.Sin(t * Mathf.Pi);
            ItemFace(kind, p.X, p.Y, 52 - 17 * e);
        }
        if (burst > 0)
        {
            float t = 1 - burst / .56f;
            for (int i = 0; i < 18; i++)
            {
                var v = Vector2.Right.Rotated(i * 2.4f) * t * 128;
                Dot(360 + v.X, 948 + v.Y, 9 * (1 - t), i % 2 == 0 ? Gold : Mint);
            }
            Label("消除 +1", 360, 915 - 70 * t, 34, Ink, 9);
        }
        if (praiseT > 0)
        {
            float t = (float)(1 - praiseT / .95);
            float alpha = 1 - Mathf.SmoothStep(.55f, 1f, t);
            float size = 46 * (1 + .35f * Mathf.Sin(Mathf.Min(t * 2.2f, 1f) * Mathf.Pi));
            int px = Mathf.RoundToInt(size);
            float w = font.GetStringSize(praise, HorizontalAlignment.Left, -1, px).X;
            var pos = new Vector2(360 - w / 2, 866 - 74 * t).Round();
            DrawStringOutline(font, pos, praise, HorizontalAlignment.Left, -1,
                px, 9, new Color(Cream) { A = alpha });
            DrawString(font, pos, praise, HorizontalAlignment.Left, -1,
                px, new Color(praiseColor) { A = alpha });
        }
        if (Table.Mode == Screen.Play) return;
        buttons.Clear();
        DrawSetTransformMatrix(Transform2D.Identity);
        DrawRect(viewport, new Color("0b334baa"));
        Anchor(modal);
        Panel(72, 366, 576, 550, Cream, 42);
        bool pause = Table.Mode == Screen.Pause, won = g.State == Outcome.Won;
        ItemFace(won ? 0 : 4, 360, 362, 70);
        Label(pause ? "休息一下" : won ? "全部回家啦！" : g.State == Outcome.Full ? "收纳槽满了" : "时间到啦", 360, 503, 51);
        Label(Table.LevelInfo.Endless ? $"已消除 {g.Matched} 组" :
            $"已消除 {g.Matched} 组   ·   剩余 {seconds} 秒", 360, 574, 26);
        bool next = won && Table.Stage + 1 < Level.All.Length;
        Button(132, 629, 456, 79, pause ? "继续游戏" : next ? "下一关" : "再玩一次", Gold, () =>
        {
            if (pause) Table.Pause(false); else Table.Start(Table.Stage + (next ? 1 : 0));
        });
        Button(132, 744, 216, 75, "返回选关", Mint, () => Table.Start(0, true), 26);
        Button(372, 744, 216, 75, pause || next ? "重新开始" : Table.Muted ? "开启音效" : "关闭音效", Mint, () =>
        {
            if (pause || next) Table.Start(Table.Stage); else Table.ToggleMute();
        }, 26);
        Label("撤回最后一只  ·  移出末尾三只", 360, 866, 22);
    }
}
