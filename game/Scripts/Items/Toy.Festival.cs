using System;
using System.Collections.Generic;
using Godot;

namespace Goose.Items;

public partial class Toy
{
    public const int FestivalOffset = 10;
    public static readonly string[] FestivalNames =
    [
        "布老虎", "遥控汽车", "飞机", "年年有鱼灯笼", "玩具水枪", "泡沫玩具剑",
        "红包", "金元宝", "金条", "镂空金钱环", "圆灯笼", "醒狮灯笼", "六角宫灯", "荷花灯",
        "橘子", "八宝糖果盒", "红枣年糕", "饺子盘", "糖葫芦", "中国结", "福字牌", "折扇",
        "贺年桃花", "春联卷", "醒狮鼓", "铜锣", "拨浪鼓", "竹笛", "青瓷茶壶", "盖碗",
        "竹编果篮", "茶叶罐"
    ];

    internal sealed record MovingMesh(Mesh Mesh, Vector3 Pivot, Vector3 Axis, float Amount);
    internal sealed record FestivalMeshes(Mesh Body, Mesh Portrait, MovingMesh[] Parts);
    static readonly Dictionary<int, FestivalMeshes> festivalModels = new();
    readonly List<(MeshInstance3D Node, MovingMesh Part)> movingParts = new();
    float motionTime;

    static FestivalMeshes FestivalModel(int kind)
    {
        if (!festivalModels.TryGetValue(kind, out var model))
            festivalModels.Add(kind, model = new Sculptor().MakeFestival(kind));
        return model;
    }

    void AddMovingParts(FestivalMeshes model)
    {
        if (model.Parts.Length == 0) return;
        motionTime = GD.Randf() * 3.2f;
        foreach (var part in model.Parts)
        {
            var node = new MeshInstance3D { Mesh = part.Mesh, Position = part.Pivot };
            Visual.AddChild(node);
            movingParts.Add((node, part));
        }
    }

    public void AnimateFestival(float delta)
    {
        if (movingParts.Count == 0 || RiseTime > 0) return;
        motionTime = (motionTime + delta) % 3.2f;
        float phase = Mathf.Clamp(motionTime / 1.5f, 0, 1);
        float swing = Mathf.Sin(phase * Mathf.Tau * 2) * Mathf.Sin(phase * Mathf.Pi);
        foreach (var (node, part) in movingParts)
        {
            float angle = ModelId - FestivalOffset is 1 or 2
                ? Mathf.Tau * part.Amount * Mathf.SmoothStep(0, 1, phase)
                : swing * part.Amount;
            node.Basis = new Basis(part.Axis, angle);
        }
    }

    sealed partial class Sculptor
    {
        const string Red = "e53237", Vermilion = "ff6240", Gold = "ffc44e", LightGold = "ffe49a";
        const string Lacquer = "9e2431", Jade = "46ae96", Blue = "379be0", Biscuit = "eaa362";
        readonly List<(Sculptor Shape, MovingMesh Part)> pieces = new();

        int finish;
        int turnSides;

        public FestivalMeshes MakeFestival(int kind)
        {
            finish = kind;
            switch (kind)
            {
                case 0: Tiger(); break;
                case 1: Car(); break;
                case 2: Plane(); break;
                case 3: FishLantern(); break;
                case 4: WaterToy(); break;
                case 5: FoamSword(); break;
                case 6: Envelope(); break;
                case 7: Ingot(); break;
                case 8: GoldBar(); break;
                case 9: Coin(); break;
                case 10: RoundLantern(); break;
                case 11: LionLantern(); break;
                case 12: PalaceLantern(); break;
                case 13: Lotus(); break;
                case 14: Tangerine(); break;
                case 15: CandyBox(); break;
                case 16: RiceCake(); break;
                case 17: Dumplings(); break;
                case 18: CandySkewer(); break;
                case 19: Knot(); break;
                case 20: BlessingPlaque(); break;
                case 21: FoldingFan(); break;
                case 22: PeachBlossom(); break;
                case 23: Couplets(); break;
                case 24: Drum(); break;
                case 25: Gong(); break;
                case 26: Rattle(); break;
                case 27: BambooFlute(); break;
                case 28: Teapot(); break;
                case 29: Gaiwan(); break;
                case 30: FruitBasket(); break;
                case 31: TeaTin(); break;
                default: throw new ArgumentOutOfRangeException(nameof(kind));
            }

            var body = BakeMesh(finish);
            if (pieces.Count == 0) return new(body, body, []);
            var moving = new List<MovingMesh>(pieces.Count);
            foreach (var (shape, part) in pieces)
            {
                int start = vertices.Count;
                foreach (var point in shape.vertices) vertices.Add(part.Pivot + point);
                normals.AddRange(shape.normals);
                colors.AddRange(shape.colors);
                foreach (int triangle in shape.triangles) triangles.Add(start + triangle);
                moving.Add(part);
            }
            return new(body, BakeMesh(finish), moving.ToArray());
        }

        void Moving(Vector3 pivot, Vector3 axis, float amount, Action<Sculptor> draw)
        {
            var part = new Sculptor();
            draw(part);
            pieces.Add((part, new MovingMesh(part.BakeMesh(finish), pivot, axis, amount)));
        }

        // Revolve the cross section from bottom to top. Returning down the inside
        // forms a real opening, shared by the rendered mesh and the pick rays.
        internal void Turn(string color, Vector3 center, params (float Radius, float Y)[] profile)
        {
            int sides = turnSides != 0 ? turnSides : compact ? 24 : 36;
            float mr = 0, my = 0;
            foreach (var (pr, py) in profile) { mr = Mathf.Max(mr, pr); my = Mathf.Max(my, Mathf.Abs(py)); }
            int id = RegisterSphere(center, Mathf.Sqrt(mr * mr + my * my));
            int start = vertices.Count;
            var tint = new Color(color);
            for (int j = 0; j < profile.Length; j++)
            {
                var (radius, y) = profile[j];
                var before = profile[Math.Max(0, j-1)];
                var after = profile[Math.Min(profile.Length-1, j+1)];
                for (int i = 0; i <= sides; i++)
                {
                    float a = Mathf.Tau*i/sides;
                    var radial = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                    vertices.Add(center + radial*radius + Vector3.Up*y);
                    normals.Add((radial*(after.Y-before.Y) - Vector3.Up*(after.Radius-before.Radius)).Normalized());
                    colors.Add(Shade(tint, (radial*(after.Y-before.Y) - Vector3.Up*(after.Radius-before.Radius)).Normalized()));
                    owners.Add(id);
                    if (i > 0 && j > 0) Quad(start + (j-1)*(sides+1) + i-1, sides+1);
                }
            }
        }

        internal void Hoop(string color, Vector3 center, float radius, float tube, float pitch = 0)
        {
            var basis = new Basis(Vector3.Right, Mathf.DegToRad(pitch));
            int start = vertices.Count;
            int segments = compact ? 24 : 40;
            int id = RegisterSphere(center, radius + tube);
            var tint = new Color(color);
            for (int j = 0; j <= 10; j++)
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Tau*i/segments, b = Mathf.Tau*j/10;
                var radial = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                var normal = radial*Mathf.Cos(b) + Vector3.Up*Mathf.Sin(b);
                vertices.Add(center + basis*(radial*radius + normal*tube));
                normals.Add(basis*normal);
                colors.Add(Shade(tint, basis*normal));
                owners.Add(id);
                if (i > 0 && j > 0) Quad(start + (j-1)*(segments+1) + i-1, segments+1);
            }
        }

        internal void Stem(string color, Vector3 a, Vector3 b, float width)
        {
            var axis = b-a;
            int start = vertices.Count;
            float length = axis.Length();
            Turn(color, Vector3.Zero, (0,0), (width*.82f,0), (width,width*.16f),
                (width,length-width*.16f), (width*.82f,length), (0,length));
            var rotation = new Basis(new Quaternion(Vector3.Up, axis.Normalized()));
            for (int i = start; i < vertices.Count; i++)
            {
                vertices[i] = a + rotation*vertices[i];
                normals[i] = rotation*normals[i];
            }
            var (sc, sr) = spheres[^1];
            spheres[^1] = (a + rotation * sc, sr);
        }

        void Tassel(Vector3 p, string color = Gold)
        {
            for (int strand = -3; strand <= 3; strand++)
                Stem(strand%2 == 0 ? color : "d78427", p+new Vector3(strand*.012f,.19f,0),
                    p+new Vector3(strand*.032f,-.25f,.016f*Mathf.Cos(strand)),.021f);
            Hoop(Lacquer,p+Vector3.Up*.14f,.055f,.021f);
            Ball(LightGold, p + Vector3.Up * .22f, new(.095f, .08f, .095f));
        }

        void Rim(string color, Vector3 p, float x, float z, float bead, int count = 16)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.Tau / count;
                Ball(color, p + new Vector3(x * Mathf.Cos(a), 0, z * Mathf.Sin(a)), Vector3.One * bead);
            }
        }

        void Tiger()
        {
            Loft("ea8636",.85f,(-.92f,-.12f,.017f,.025f),(-.82f,-.102f,.341f,.291f),
                (-.593f,-.088f,.52f,.424f),(-.142f,-.11f,.55f,.455f),(.33f,-.124f,.474f,.394f),(.54f,-.09f,.044f,.07f));
            // Embroidered rosettes sit on both flanks, with piping around the paws.
            foreach (int side in new[] { -1, 1 })
            {
                var center = new Vector3(side*.542f,-.075f,-.151f);
                for (int petal = 0; petal < 6; petal++)
                {
                    float a = petal*Mathf.Tau/6;
                    var axis = new Vector3(0,Mathf.Cos(a),Mathf.Sin(a));
                    Ball("b31628",center+axis*.115f,new(.025f,.114f,.064f),pitch:petal*60);
                    Ball("ffdf94",center+axis*.122f+Vector3.Right*side*.021f,
                        new(.011f,.075f,.022f),pitch:petal*60);
                }
                Ball("136964",center+Vector3.Right*side*.025f,new(.033f,.071f,.071f));
                for (int j = 0; j < 18; j++)
                {
                    float a = j*Mathf.Tau/18;
                    var needle = new Vector3(side*.478f,.21f*Mathf.Cos(a),.271f*Mathf.Sin(a));
                    Ball(Cream,needle+new Vector3(0,-.075f,-.15f),new(.025f,.012f,.026f),pitch:-j*20);
                }
                for (int paw = -1; paw <= 1; paw += 2)
                {
                    var foot = new Vector3(side*.43f,-.39f,paw*.46f);
                    Ball("ffe0ad",foot+Vector3.Down*.149f,new(.147f,.058f,.175f));
                    for (int toe = -1; toe <= 1; toe++)
                        Ball("73312b",foot+new Vector3(toe*.066f,-.082f,.24f),new(.012f,.057f,.031f));
                }
            }
            for (int i = 0; i < 13; i++)
            {
                float z = -.64f+i*.055f;
                float y = .345f-.224f*(z+.15f)*(z+.15f);
                Ball("f9d284",new(0,y+.006f,z),new(.014f,.015f,.022f),yaw:i%2 == 0 ? 35 : -35);
            }
            Ball("ed8d2d", new(0,.18f,.52f), new(.61f,.5f,.49f));
            // Velvet stripes wrap over the back, visible even from the overhead camera.
            for (int i = 0; i < 3; i++)
            {
                float z = -.56f + i*.235f;
                Ball("632339", new(0,.185f,z), new(.445f,.164f,.048f), yaw:i*5-5);
            }
            // Plush embroidery: lighter stripe cores, a forehead king mark and a
            // stitched muzzle seam keep the cloth tiger hand-made at close range.
            for (int i = 0; i < 3; i++)
                Ball("7d3350", new(0,.245f,-.56f + i*.235f), new(.395f,.115f,.03f), yaw:i*5-5);
            Ball("401520", new(0,.54f,.87f), new(.095f,.013f,.026f));
            Ball("401520", new(0,.46f,.92f), new(.115f,.013f,.026f));
            Ball("401520", new(0,.36f,.97f), new(.085f,.013f,.026f));
            Ball("401520", new(0,.45f,.925f), new(.013f,.10f,.024f));
            for (int i = 0; i < 10; i++)
            {
                float a = i*Mathf.Tau/10;
                Ball("7b2333", new(Mathf.Cos(a)*.355f,-.05f,.88f + Mathf.Sin(a)*.178f), new(.019f,.019f,.019f));
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Ball(Cream,new(s*.26f,.355f,.845f),new(.196f,.19f,.123f));
                Ball("7b2333",new(s*.34f,.50f,.73f),new(.155f,.067f,.08f),roll:-s*18);
                Ball("f16146",new(s*.403f,.16f,.885f),new(.10f,.058f,.048f));
                Ball("6f233a",new(s*.206f,.62f,.52f),new(.058f,.071f,.202f),yaw:s*16);
            }
            Ball("6f233a",new(0,.646f,.55f),new(.063f,.062f,.245f));
            Hoop("c81b34",new(0,.012f,.142f),.483f,.079f,90);
            Ball(Cream, new(0,.01f,.88f), new(.39f,.22f,.19f));
            Ball(Ink, new(0,.10f,1.03f), new(.11f,.07f,.065f));
            for (int s = -1; s <= 1; s += 2)
            {
                for (int j = 0; j < 3; j++)
                    Ball("733222",new(s*(.146f+.042f*j),.032f-.044f*j,1.036f-.012f*j),
                        new(.014f,.013f,.019f));
                Eye(new(s*.245f,.32f,.964f), .10f, s*16);
                for (int i = 0; i < 3; i++)
                    Ball(Lacquer, new(s*(.33f + .08f*i),.54f-.09f*i,.67f), new(.055f,.10f,.061f), roll:s*40);
                for (int z = -1; z <= 1; z += 2)
                    Ball("e67b32", new(s*.43f,-.39f,z*.46f), new(.22f,.19f,.28f));
                Moving(new(s*.40f,.52f,.43f), Vector3.Back, s*.20f, part =>
                {
                    part.Ball("df6b26", new(0,.12f,0), new(.19f,.20f,.13f));
                    part.Hoop("a83023",new(0,.133f,.088f),.137f,.022f,90);
                    part.Ball("ffbc8e", new(0,.14f,.10f), new(.10f,.12f,.035f));
                });
            }
            Moving(new(0,.02f,-.75f), Vector3.Up, .36f, part =>
            {
                part.Ball("f29a3e", new(0,.22f,-.24f), new(.12f,.36f,.12f), pitch:-35);
                part.Ball(Lacquer, new(0,.47f,-.40f), new(.12f,.13f,.12f));
            });
        }

        // Cross sections along Z allow the bonnet, cabin, fuselage and fish to
        // taper independently in height and width. Use the surface tangents for shading.
        void Loft(string color, float exponent, params (float Z, float Y, float Width, float Height)[] sections)
        {
            int sides = compact ? 20 : 32;
            float zmin = sections[0].Z, zmax = zmin, ymin = zmin, ymax = zmin, wm = 0;
            foreach (var sec in sections)
            {
                zmin = Mathf.Min(zmin, sec.Z); zmax = Mathf.Max(zmax, sec.Z);
                ymin = Mathf.Min(ymin, sec.Y - sec.Height); ymax = Mathf.Max(ymax, sec.Y + sec.Height);
                wm = Mathf.Max(wm, sec.Width);
            }
            int id = RegisterSphere(new Vector3(0, (ymin + ymax) * .5f, (zmin + zmax) * .5f),
                Mathf.Sqrt(wm * wm + Mathf.Pow((ymax - ymin) * .5f, 2) + Mathf.Pow((zmax - zmin) * .5f, 2)));
            int start = vertices.Count;
            var tint = new Color(color);
            float Curve(float x) => Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x), exponent);
            Vector3 Point(int row, int side)
            {
                var section = sections[row];
                float a = side * Mathf.Tau / sides;
                return new(-section.Width*Curve(Mathf.Sin(a)), section.Y+section.Height*Curve(Mathf.Cos(a)), section.Z);
            }
            for (int row = 0; row < sections.Length; row++)
            for (int side = 0; side <= sides; side++)
            {
                var around = Point(row,side+1)-Point(row,side-1);
                var length = Point(Math.Min(row+1,sections.Length-1),side)-Point(Math.Max(row-1,0),side);
                vertices.Add(Point(row,side));
                normals.Add(around.Cross(length).Normalized());
                colors.Add(Shade(tint, around.Cross(length).Normalized()));
                owners.Add(id);
                if (row > 0 && side > 0) Quad(start+(row-1)*(sides+1)+side-1,sides+1);
            }
        }

        void Car()
        {
            const string paint = "146aa0", glass = "19334a", chrome = "c4cdda";
            Loft(paint,.36f,(-1,0,.01f,.01f),(-.99f,0,.41f,.143f),(-.91f,0,.54f,.215f),
                (-.62f,.012f,.581f,.24f),(.14f,-.01f,.55f,.201f),(.56f,-.025f,.576f,.202f),
                (.94f,-.073f,.53f,.135f),(1.05f,-.09f,.428f,.092f),(1.055f,-.09f,.01f,.01f));
            Loft(glass,.45f,(-.8f,.14f,.28f,.029f),(-.48f,.275f,.419f,.18f),
                (-.29f,.30f,.425f,.201f),(.066f,.31f,.42f,.185f),(.47f,.155f,.45f,.025f));
            Block(paint,new(0,.482f,-.135f),new(.368f,.043f,.295f),.041f);
            Block("172534",new(0,-.212f,0),new(.548f,.062f,1.018f),.055f);
            Block("141b24",new(0,-.116f,1.04f),new(.32f,.065f,.035f),.029f);
            Block(chrome,new(0,-.11f,1.08f),new(.29f,.012f,.012f),.01f);
            Hoop(Gold,new(0,.19f,.30f),.052f,.011f);
            foreach (int s in new[] { -1,1 })
                Block("0d4f7d",new(s*.585f,.06f,-.06f),new(.012f,.15f,.28f),.006f);
            Block(paint,new(0,.286f,-.92f),new(.574f,.038f,.116f),.034f);
            foreach (int s in new[] { -1,1 })
            {
                Stem(paint,new(s*.41f,.205f,-.19f),new(s*.394f,.458f,-.19f),.032f);
                Stem(paint,new(s*.415f,.202f,.37f),new(s*.347f,.459f,.088f),.03f);
                Stem(Cream,new(s*.094f,.197f,.439f),new(s*.094f,.034f,.974f),.027f);
                Block(Cream,new(s*.094f,.526f,-.135f),new(.032f,.008f,.26f),.006f);
                Block("1a2638",new(s*.32f,.193f,-.916f),new(.024f,.097f,.052f),.019f);
                Block(Red,new(s*.334f,.021f,-.994f),new(.133f,.037f,.028f),.022f);
                Ball("fff6cf",new(s*.4f,.042f,.884f),new(.098f,.057f,.157f),pitch:16,yaw:s*14);
                Ball(paint,new(s*.486f,.251f,.176f),new(.11f,.051f,.065f));
                foreach (int z in new[] { -1,1 })
                    Moving(new(s*.535f,-.158f,z*.625f),Vector3.Right,2,part =>
                    {
                        var axle = Vector3.Right*s;
                        part.Stem("151922",axle*-.114f,axle*.126f,.283f);
                        part.Stem(chrome,axle*.126f,axle*.145f,.192f);
                        part.Stem("252939",axle*.145f,axle*.151f,.154f);
                        for (int j = 0; j < 5; j++)
                            part.Stem(chrome,axle*.16f,axle*.16f+Vector3.Up.Rotated(axle,j*Mathf.Tau/5)*.154f,.021f);
                        part.Stem(Gold,axle*.158f,axle*.181f,.051f);
                    });
            }
        }

        void Plane()
        {
            const string enamel = "bd1723", steel = "a0adba";
            Loft(Cream,1,(-1.24f,.11f,.012f,.013f),(-1.04f,.09f,.093f,.106f),
                (-.34f,.035f,.203f,.205f),(.24f,0,.284f,.287f),(.67f,0,.24f,.245f),(.73f,0,.017f,.017f));
            Ball("193956",new(0,.194f,.09f),new(.164f,.18f,.338f),pitch:-9);
            Hoop(steel,new(0,.173f,.14f),.175f,.013f,90);
            Hoop("d8cfae",new(0,.05f,-.30f),.205f,.008f,90);
            foreach (int s in new[] { -1,1 })
            {
                Stem(steel,new(s*.19f,-.09f,.20f),new(s*.58f,-.13f,.14f),.008f);
                Stem(steel,new(s*.19f,-.09f,-.02f),new(s*.58f,-.13f,.02f),.008f);
            }
            Ball(enamel,new(0,.255f,-.927f),new(.046f,.361f,.19f),pitch:-26);
            Ball(enamel,new(0,.133f,-.91f),new(.53f,.051f,.23f));
            foreach (int s in new[] { -1,1 })
            {
                Ball(enamel,new(s*.629f,-.074f,.105f),new(.732f,.09f,.326f),yaw:-s*9);
                Ball("fff5dc",new(s*.956f,-.004f,.158f),new(.16f,.019f,.156f));
                Ball(enamel,new(s*.956f,.011f,.158f),new(.089f,.014f,.09f));
                Stem(steel,new(s*.19f,-.108f,.195f),new(s*.345f,-.387f,.195f),.03f);
                Stem(Ink,new(s*.306f,-.394f,.195f),new(s*.407f,-.394f,.195f),.141f);
                Stem(steel,new(s*.405f,-.394f,.195f),new(s*.423f,-.394f,.195f),.071f);
            }
            Stem(enamel,new(0,0,.597f),new(0,0,.787f),.272f);
            Hoop(steel,new(0,0,.776f),.266f,.021f,90);
            Moving(new(0,0,.85f),Vector3.Back,3,part =>
            {
                for (int i = 0; i < 3; i++)
                {
                    var axis = Vector3.Up.Rotated(Vector3.Back,i*Mathf.Tau/3);
                    part.Ball("28303b",axis*.318f,new(.068f,.299f,.033f),roll:i*120);
                    part.Ball(Gold,axis*.553f,new(.044f,.064f,.034f),roll:i*120);
                }
                part.Ball(steel,Vector3.Zero,new(.124f,.124f,.157f));
            });
        }

        void FishLantern()
        {
            Loft("e7431f",1,(-.92f,0,.025f,.025f),(-.67f,0,.135f,.182f),(-.32f,.012f,.34f,.40f),
                (.05f,.012f,.443f,.511f),(.415f,.018f,.4f,.46f),(.71f,0,.266f,.29f),(.915f,0,.061f,.055f));
            Ball("ffca73",new(0,-.254f,.144f),new(.327f,.251f,.513f));
            Ball("b91d27",new(0,.462f,-.094f),new(.058f,.187f,.345f),pitch:-17);
            for (int s = -1; s <= 1; s += 2)
            {
                Ball("ff8226",new(s*.458f,-.063f,-.02f),new(.148f,.055f,.315f),yaw:-s*36);
                Ball(LightGold,new(s*.273f,.109f,.629f),new(.114f,.149f,.139f));
                Eye(new(s*.344f,.121f,.69f),.079f,s*49);
                for (int j = 0; j < 4; j++)
                for (int k = 0; k < 4; k++)
                {
                    float z = -.408f + j*.186f + (k%2)*.068f;
                    float reach = .444f*Mathf.Sqrt(1-Mathf.Pow((z-.095f)/.846f,2));
                    float a = .186f + k*.39f;
                    var p = new Vector3(s*reach*Mathf.Sin(a),reach*1.17f*Mathf.Cos(a),z);
                    Ball((j+k)%3 == 0 ? "ff9636" : "de3c19",p,new(.085f,.037f,.113f),roll:-s*Mathf.RadToDeg(a));
                }
            }
            Hoop(Gold,new(0,.531f,.23f),.103f,.023f,90);
            // Barbels and a lateral line of lit scales catch the lantern glow.
            foreach (int s in new[] { -1, 1 })
            {
                Stem("ffca73",new(s*.30f,.16f,.62f),new(s*.52f,.34f,.86f),.016f);
                Stem("ffca73",new(s*.30f,.16f,.62f),new(s*.44f,.42f,.70f),.012f);
                for (int j = 0; j < 6; j++)
                    Ball("ffd98f",new(s*.40f,.02f,-.30f + j*.17f),new(.05f,.028f,.05f));
            }
            Ball("cc1922",new(0,0,.898f),new(.094f,.068f,.044f));
            Moving(new(0,0,-.716f), Vector3.Up,.33f,part =>
            {
                foreach (int s in new[] { -1,1 })
                    part.Ball(Red,new(s*.189f,0,-.238f),new(.135f,.132f,.394f),yaw:-s*36);
                part.Tassel(new(0,-.21f,-.238f));
            });
        }

        void WaterToy()
        {
            Stem("ffd24a",new(0,.18f,.6f),new(0,.18f,1.04f),.188f);
            Stem("ff6240",new(0,.18f,.97f),new(0,.18f,1.08f),.21f);
            Hoop(Gold,new(0,-.134f,.09f),.212f,.057f,90);
            Block("ffb321",new(0,-.49f,-.29f),new(.24f,.063f,.245f),.059f);
            Block(Blue, new(0,.18f,.10f), new(.27f,.20f,.71f), .14f);
            Ball("8ae3f1", new(0,.35f,-.17f), new(.29f,.21f,.44f));
            Ball(Vermilion, new(0,.18f,.79f), new(.25f,.23f,.19f));
            Block(Jade, new(0,-.15f,-.28f), new(.20f,.32f,.21f), .14f);
            // Grip rings, a trigger and a pump rod complete the moulded details.
            foreach (float z in new[] { -.42f, -.28f, -.14f })
                Hoop("e0891f",new(0,-.15f,z),.26f,.026f,90);
            Block("ff6240",new(0,-.05f,.55f),new(.07f,.14f,.09f),.045f);
            Stem("ffd24a",new(0,.36f,-.30f),new(0,.60f,-.42f),.05f);
            Ball("ff6240",new(0,.64f,-.45f),new(.075f,.07f,.075f));
            Ball("e8fbff", new(0,.44f,-.17f), new(.20f,.04f,.36f));
            Ball(Gold,new(0,.30f,.90f),new(.03f,.05f,.03f));
            foreach (float z in new[] { -.36f, -.28f, -.20f })
                Ball("2f8577",new(.205f,-.15f,z),new(.02f,.05f,.025f));
        }

        void FoamSword()
        {
            Block("357cc3",new(0,0,.24f),new(.205f,.073f,.73f),.061f);
            Ball("edffff",new(0,.112f,.39f),new(.044f,.032f,.67f));
            for (int s = -1; s <= 1; s += 2)
                Ball(Gold,new(s*.392f,.01f,-.32f),new(.117f,.132f,.166f),yaw:s*26);
            Ball("41cdbb",new(0,.103f,-.36f),new(.11f,.093f,.105f));
            Ball("a4d8fb", new(0,.02f,.37f), new(.24f,.77f,.105f), pitch:90, taper:-.26f);
            Block("8558a9", new(0,0,-.36f), new(.42f,.12f,.13f), .105f);
            Block("35789b", new(0,0,-.68f), new(.118f,.095f,.29f), .093f);
            Ball(Gold, new(0,0,-.98f), new(.16f,.13f,.13f));
            // Wrapped grip and a foam core seam keep the mould soft at close range.
            foreach (float z in new[] { -.62f, -.50f, -.38f })
                Hoop("6f4f8f",new(0,0,z),.135f,.03f,90);
            Ball("e8f7ff",new(0,.09f,.37f),new(.045f,.62f,.05f),pitch:90);
        }

        void Envelope()
        {
            foreach (int side in new[] { -1, 1 })
            {
                Block(Gold,new(side*.434f,0,0),new(.014f,.091f,.74f),.011f);
                Block(Gold,new(0,0,side*.734f),new(.44f,.091f,.015f),.012f);
            }
            Block(Red, Vector3.Zero, new(.50f,.09f,.83f), .075f);
            Block(Lacquer, new(0,.085f,-.45f), new(.44f,.028f,.29f), .025f);
            Ball(Gold, new(0,.12f,-.25f), new(.15f,.034f,.15f));
            Block("d8a01c",new(0,.095f,-.62f),new(.44f,.012f,.02f),.006f);
            foreach (int sx in new[] { -1,1 })
            foreach (int sz in new[] { -1,1 })
                Ball(LightGold,new(sx*.44f,.095f,sz*.78f),new(.035f,.028f,.035f));
            LuckMark(new(0,.101f,.18f), .62f);
        }

        void Ingot()
        {
            // The rolled lip rises at the narrow ends of the sycee.
            int start = vertices.Count;
            Turn(Gold,Vector3.Zero,(0,-.36f),(.38f,-.36f),(.49f,-.32f),(.61f,-.22f),
                (.82f,.03f),(.86f,.11f),(.83f,.157f),(.76f,.16f),(.64f,.051f),(.48f,-.04f),(0,-.05f));
            for (int i = start; i < vertices.Count; i++)
            {
                var point = vertices[i];
                var normal = normals[i];
                vertices[i] = new(point.X*1.12f,point.Y+.66f*point.X*point.X,point.Z*.62f);
                normals[i] = new Vector3((normal.X-1.32f*point.X*normal.Y)/1.12f,normal.Y,normal.Z/.62f).Normalized();
            }
            Ball(LightGold,new(0,.13f,0),new(.45f,.334f,.364f));
            for (int i = 0; i < 8; i++)
            {
                float a = i*Mathf.Tau/8 + .3f;
                float r = .84f, x = r*Mathf.Cos(a);
                Ball("c98a1f",new(x*1.12f,.08f + .66f*x*x,r*Mathf.Sin(a)*.62f),new(.05f,.045f,.05f));
            }
        }

        void GoldBar()
        {
            for (int digit = -1; digit <= 1; digit++)
            {
                float x = digit*.164f;
                foreach (float z in new[] { -.29f,-.19f,-.09f })
                    Block("9e5012",new(x,.259f,z),new(.059f,.009f,.014f),.008f);
                Block("9e5012",new(x+.049f,.259f,-.19f),new(.013f,.009f,.105f),.008f);
                Block("9e5012",new(x-.049f,.259f,-.24f),new(.013f,.009f,.053f),.008f);
            }
            LuckMark(new(0,.26f,.193f),.61f);
            Block("e69a2e", new(0,-.054f,0), new(.49f,.20f,.78f), .13f);
            Block(Gold, new(0,.12f,0), new(.42f,.13f,.68f), .12f);
            Block(LightGold, new(0,.237f,0), new(.28f,.021f,.47f), .019f);
            foreach (int s in new[] { -1,1 })
            {
                Block("8a4a10",new(s*.492f,.02f,-.30f),new(.012f,.09f,.16f),.006f);
                Block("8a4a10",new(s*.492f,.02f,.30f),new(.012f,.09f,.16f),.006f);
            }
        }

        void Coin()
        {
            // A lucky coin bracelet with a clear centre and four enamel settings.
            Turn("bc6925", Vector3.Zero, (.51f,-.115f),(.79f,-.115f),(.85f,-.065f),(.85f,.065f),
                (.79f,.115f),(.51f,.115f),(.46f,.065f),(.46f,-.065f),(.51f,-.115f));
            foreach (int sign in new[] { -1, 1 })
            {
                var face = Vector3.Up*(sign*.11f);
                Hoop(Gold, face, .66f, .135f);
                Hoop(LightGold, face, .80f, .042f);
                Hoop(LightGold, face, .51f, .035f);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 p = face + Vector3.Back.Rotated(Vector3.Up,i*Mathf.Pi/2)*.66f;
                    Block(Lacquer, p, new(.115f,.137f,.118f), .048f,45);
                    Block("36b798", p, new(.078f,.16f,.078f), .055f,45);
                }
            }
            // Milled edge studs so the bracelet reads as struck metal.
            for (int i = 0; i < 16; i++)
            {
                float a = i*Mathf.Tau/16;
                Ball(Gold,new(Mathf.Cos(a)*.855f,0,Mathf.Sin(a)*.855f),new(.028f,.05f,.028f),yaw:Mathf.RadToDeg(a));
            }
            for (int i = 0; i < 4; i++)
            {
                var p = Vector3.Back.Rotated(Vector3.Up,i*Mathf.Pi/2 + Mathf.Pi/4)*.66f;
                foreach (float y in new[] { -.11f, .11f })
                    Ball(LightGold,p + Vector3.Up*y,new(.05f,.02f,.05f));
            }
        }

        void RoundLantern()
        {
            Hoop(LightGold,new(0,.47f,0),.435f,.044f);
            Hoop(Gold,new(0,-.47f,0),.435f,.044f);
            Turn(Lacquer,Vector3.Zero,(0,-.69f),(.27f,-.67f),(.31f,-.54f),(.30f,.55f),(.29f,.67f),(0,.67f));
            Hoop(Gold,new(0,.77f,0),.14f,.044f,90);
            Ball("d31a21",Vector3.Zero,new(.701f,.605f,.701f));
            foreach (int side in new[] { -1,1 })
            {
                Hoop(Gold,new(0,side*.404f,0),.522f,.012f);
                Hoop(Gold,new(0,side*.429f,0),.498f,.011f);
                Turn("7d1e14",Vector3.Up*(side*.595f),(0,-.064f),(.283f,-.061f),(.301f,.048f),(0,.065f));
                Hoop(LightGold,new(0,side*.643f,0),.287f,.017f);
            }
            for (int i = 0; i < 12; i++)
            {
                float a = i*Mathf.Tau/12;
                var axis = Vector3.Back.Rotated(Vector3.Up,a);
                for (int j = -3; j <= 3; j++)
                {
                    float b = j*.188f;
                    var center = axis*(.703f*Mathf.Cos(b))+Vector3.Up*(.605f*Mathf.Sin(b));
                    Ball("8b141d",center,new(.009f,.072f,.012f),pitch:-j*12,yaw:i*30);
                }
            }
            for (int i = -6; i <= 6; i++)
            {
                float y = i*.074f;
                float radius = .701f*Mathf.Sqrt(1-y*y/(.605f*.605f));
                Hoop("991626",new(0,y,0),radius,.011f);
            }
            Ball(Gold, new(0,.60f,0), new(.27f,.13f,.27f));
            Ball(LightGold, new(0,.68f,0), new(.15f,.09f,.15f));
            Stem(Gold,new(0,.72f,0),new(0,.84f,0),.024f);
            Hoop(Gold,new(0,.90f,0),.085f,.02f,90);
            foreach (int i in new[] { 0, 2 })
            {
                float a = i*Mathf.Tau/4;
                Ball(LightGold,new(Mathf.Cos(a)*.16f,-.655f,Mathf.Sin(a)*.16f),new(.028f,.026f,.028f));
            }
            Ball("0a7466",new(0,-.712f,0),new(.079f,.085f,.079f));
            Hoop(Gold,new(0,-.645f,0),.155f,.028f);
            Tassel(new(0,-.985f,0),"da3521");
        }

        void LionLantern()
        {
            // Embroidered silk panels run around the back of the lion's head.
            for (int j = 0; j < 12; j++)
            {
                float angle = j*Mathf.Tau/12;
                var axis = new Vector3(.65f*Mathf.Cos(angle),.58f*Mathf.Sin(angle),0);
                for (int k = 1; k <= 7; k++)
                {
                    float arc = k*.166f;
                    var point = axis*Mathf.Sin(arc) + Vector3.Forward*(.13f+.53f*Mathf.Cos(arc));
                    Ball(k == 6 ? LightGold : "831731",point,new(.019f,.019f,.02f));
                }
            }
            Hoop(Gold,new(0,0,-.614f),.247f,.027f,90);
            Hoop("167165",new(0,0,-.648f),.154f,.026f,90);
            Ball(Gold,new(0,0,-.665f),new(.078f,.078f,.034f));
            for (int i = 0; i < 12; i++)
            {
                float a = i*Mathf.Tau/12;
                Ball(Cream,new(.61f*Mathf.Cos(a),.51f*Mathf.Sin(a),.18f),new(.177f,.161f,.169f));
            }
            Ball("18a68e",new(0,.57f,.19f),new(.18f,.17f,.19f));
            Ball(Gold,new(0,.69f,.18f),new(.09f,.144f,.09f));
            Ball(Red, new(0,0,-.13f), new(.65f,.58f,.53f));
            Ball(Gold, new(0,.15f,.38f), new(.67f,.45f,.31f));
            for (int s = -1; s <= 1; s += 2)
            {
                Ball(Vermilion, new(s*.54f,.43f,.0f), new(.242f,.19f,.20f));
                Ball(Cream, new(s*.30f,.23f,.59f), new(.21f,.22f,.14f));
                Hoop("8e1425",new(s*.30f,.23f,.649f),.211f,.028f,90);
                Ball("207b74",new(s*.345f,.447f,.572f),new(.20f,.05f,.061f),roll:s*21);
                Eye(new(s*.30f,.22f,.70f), .12f, s*10);
                Tassel(new(s*.32f,-.50f,.37f), "ffe799");
            }
            Ball(Jade, new(0,.43f,.61f), new(.16f,.15f,.11f));
            Ball(Lacquer, new(0,-.11f,.64f), new(.31f,.13f,.096f));
            foreach (int s in new[] { -1, 1 })
                Ball(Cream,new(s*.42f,.40f,.62f),new(.10f,.05f,.07f),roll:s*24);
            Hoop(Gold,new(0,-.30f,.52f),.075f,.022f,90);
            Ball(LightGold,new(0,-.36f,.52f),new(.05f,.055f,.05f));
        }

        void PalaceLantern()
        {
            // Closed hexagonal prism: silk panels edge to edge between corner
            // posts and rails, with a hexagonal eave roof over the top.
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.Tau / 6 + Mathf.Pi / 6;
                var panel = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                float degrees = Mathf.RadToDeg(a);
                Block("ffcf7e", panel*.45f, new(.26f,.30f,.045f), .03f, degrees);
                Block(Lacquer, panel*.47f + Vector3.Up*.335f, new(.28f,.05f,.07f), .04f, degrees);
                Block(Lacquer, panel*.47f - Vector3.Up*.335f, new(.28f,.05f,.07f), .04f, degrees);
                var vertex = new Vector3(Mathf.Sin(a - Mathf.Pi/6), 0, Mathf.Cos(a - Mathf.Pi/6)) * .52f;
                Block("6d1626", vertex, new(.05f,.36f,.05f), .04f);
            }
            int saved = turnSides;
            turnSides = 6;
            Turn(Lacquer, new(0,.40f,0), (0,.30f),(.20f,.27f),(.40f,.12f),(.54f,.02f),(.47f,-.02f),(.22f,-.02f),(0,-.02f));
            Turn(Lacquer, new(0,-.40f,0), (0,.07f),(.30f,.04f),(.46f,.0f),(.40f,-.04f),(0,-.06f));
            turnSides = saved;
            Ball(Gold, new(0,.71f,0), new(.07f,.055f,.07f));
            Stem(Gold,new(0,.75f,0),new(0,.90f,0),.026f);
            Ball(LightGold,new(0,.94f,0),new(.055f,.07f,.055f));
            Tassel(new(0,-.50f,0));
        }

        void Lotus()
        {
            for (int i = 0; i < 8; i++)
            {
                float a = (i+.5f)*Mathf.Tau/8;
                Ball("d13573",new(Mathf.Sin(a)*.47f,-.035f,Mathf.Cos(a)*.47f),
                    new(.20f,.35f,.145f),pitch:63,yaw:Mathf.RadToDeg(a),taper:-.45f);
            }
            Ball(Jade, new(0,-.18f,0), new(.64f,.16f,.64f));
            for (int i = 0; i < 8; i++)
            {
                float a = i*Mathf.Tau/8;
                Ball(i % 2 == 0 ? "ef7f9d" : "fcadbc", new(Mathf.Sin(a)*.38f,.12f,Mathf.Cos(a)*.38f),
                    new(.19f,.40f,.18f), pitch:31, yaw:Mathf.RadToDeg(a), taper:-.40f);
            }
            for (int i = 0; i < 8; i++)
            {
                float a = i*Mathf.Tau/8;
                Ball("f7c6d9",new(Mathf.Sin(a)*.52f,.16f,Mathf.Cos(a)*.52f),new(.09f,.16f,.07f),pitch:31,yaw:Mathf.RadToDeg(a),taper:-.40f);
                Ball("ffe49a",new(Mathf.Sin(a+.39f)*.20f,.30f,Mathf.Cos(a+.39f)*.20f),new(.035f,.05f,.035f));
            }
            Ball(LightGold, new(0,.26f,0), new(.25f,.29f,.25f));
        }

        void Tangerine() => OrangeAt(Vector3.Zero, .68f);
        void OrangeAt(Vector3 p, float r)
        {
            Ball("237946",p+new Vector3(-.12f,.83f,-.18f)*r,new Vector3(.21f,.089f,.43f)*r,yaw:36);
            Ball("ff8f20", p, new(r,r*.85f,r));
            Ball("4a9c57", p + new Vector3(r*.22f,r*.85f,0), new(r*.38f,r*.08f,r*.18f), roll:22);
            Ball("377746", p + Vector3.Up*r*.88f, new(r*.07f,r*.14f,r*.07f));
            Ball("2c8a4e",p+new Vector3(.16f,.80f,.10f)*r,new Vector3(.17f,.075f,.36f)*r,yaw:-52);
            Ball("8a6a30", p - Vector3.Up*r*.86f, new(r*.09f,r*.04f,r*.09f));
        }

        void CandyBox()
        {
            Turn(Lacquer,Vector3.Zero,(0,-.24f),(.54f,-.24f),(.76f,-.13f),(.81f,.146f),(.73f,.178f),(0,.178f));
            Hoop(Gold,new(0,.155f,0),.767f,.045f);
            string[] colors = ["ed3736","8dc856","fe899a","ffbc36","9065c0","f7ebe0","36afad","fd8852"];
            for (int i = 0; i < 8; i++)
            {
                float a = i*Mathf.Tau/8;
                var radial = Vector3.Back.Rotated(Vector3.Up,a);
                Ball(colors[i],radial*.50f+Vector3.Up*.225f,new(.151f,.126f,.221f),yaw:i*45);
                Block(Gold,radial.Rotated(Vector3.Up,Mathf.Pi/8)*.47f+Vector3.Up*.188f,
                    new(.018f,.079f,.266f),.015f,i*45+22.5f);
            }
            Ball(Gold,new(0,.235f,0),new(.218f,.116f,.218f));
            Block(Gold,new(0,-.02f,.80f),new(.09f,.11f,.03f),.026f);
            Block(Lacquer,new(0,-.02f,.825f),new(.05f,.07f,.012f),.012f);
            for (int i = 0; i < 12; i++)
            {
                float a = i*Mathf.Tau/12 + .26f;
                Ball(LightGold,new(Mathf.Cos(a)*.79f,.16f,Mathf.Sin(a)*.79f),new(.022f,.02f,.022f));
            }
            foreach (int s in new[] { -1, 1 })
                Hoop(Gold,new(s*.80f,-.02f,0),.10f,.022f,90);
            Hoop(LightGold,new(0,.34f,0),.075f,.016f);
        }

        void RiceCake()
        {
            Block("4b9966",new(0,-.129f,0),new(.64f,.04f,.522f),.037f);
            Block("b87649", new(0,-.20f,0), new(.69f,.075f,.56f), .07f);
            Block("ffdc91", Vector3.Zero, new(.59f,.25f,.46f), .14f);
            for (int i = -1; i <= 1; i++)
            {
                Ball(Red, new(i*.31f,.25f,.03f), new(.118f,.074f,.16f), yaw:i*28);
                Ball("fff7d9", new(i*.31f,.215f,.32f), new(.077f,.047f,.06f));
            }
            foreach (float t in new[] { -.22f, .12f, .34f })
                Block("ffe9a8",new(t,.262f,.05f - t*.3f),new(.045f,.010f,.035f),.005f,t*160);
            for (int i = 0; i < 6; i++)
                Ball("c98f4a",new(Mathf.Cos(i*2.4f)*.3f,.26f,Mathf.Sin(i*2.4f)*.22f),new(.016f,.01f,.016f));
            foreach (int s in new[] { -1, 1 })
                Ball("5cae77",new(s*.60f,-.12f,s*.34f),new(.14f,.03f,.09f),yaw:s*35);
            for (int i = -1; i <= 1; i++)
                Ball("fff7d9", new(i*.31f - .04f,.30f,.0f), new(.02f,.014f,.02f));
        }

        void Dumplings()
        {
            Turn("f3f4ef",Vector3.Zero,(0,-.31f),(.39f,-.31f),(.48f,-.26f),(.726f,-.111f),(.71f,-.068f),(.44f,-.16f),(0,-.18f));
            Hoop("225192",new(0,-.099f,0),.715f,.018f);
            for (int i = -1; i <= 1; i++)
            {
                var center = new Vector3(i*.349f,.018f,0);
                Ball("ffdfae",center,new(.191f,.19f,.327f));
                for (int j = -4; j <= 4; j++)
                {
                    float t = j/4f;
                    Ball(Cream,center+new Vector3(.103f*t*t,.151f-.103f*t*t,t*.30f),
                        new(.057f,.134f,.062f),roll:22,pitch:t*44);
                }
            }
            var extra = new Vector3(.10f,.10f,-.34f);
            Ball("ffdfae",extra,new(.16f,.16f,.28f),yaw:38);
            for (int j = -3; j <= 3; j++)
            {
                float t = j/3f;
                Ball(Cream,extra+new Vector3(.08f*t*t,.13f-.08f*t*t,t*.26f).Rotated(Vector3.Up,Mathf.DegToRad(38)),
                    new(.05f,.12f,.055f),roll:22,pitch:t*44,yaw:38);
            }
            Ball("7fb069",new(-.45f,.02f,.42f),new(.045f,.03f,.045f));
            Ball("7fb069",new(-.38f,.03f,.50f),new(.035f,.025f,.035f));
            foreach (float t in new[] { -.06f, .06f })
                Stem("8a5a3a",new(-.85f,-.10f,t-.20f),new(.85f,-.06f,t+.02f),.028f);
            Turn("3f6f8f",new(0,-.08f,.52f),(0,0),(.16f,0),(.19f,.05f),(.17f,.10f),(0,.10f));
        }

        void CandySkewer()
        {
            Stem(Biscuit,new(0,0,-1.35f),new(0,0,.97f),.058f);
            Stem("d62c39",new(0,0,-1.34f),new(0,0,-.93f),.081f);
            Ball("d32136",new(0,0,.99f),new(.19f,.195f,.209f));
            for (int i = 0; i < 4; i++)
            {
                Ball(i%2 == 0 ? "d6203b" : Vermilion, new(0,0,i*.38f-.50f), new(.245f,.25f,.224f));
                Ball("ffb68c", new(-.10f,.182f,i*.38f-.47f), new(.068f,.05f,.059f));
            }
            for (int i = 0; i < 4; i++)
                Ball("e8506b", new(.06f,.10f,i*.38f-.44f), new(.07f,.06f,.07f));
        }

        void Knot()
        {
            Hoop("a81837", Vector3.Zero, .66f,.139f);
            Hoop("ed3046", Vector3.Up*.05f,.67f,.106f);
            for (int i = 0; i < 8; i++)
            {
                var radial = Vector3.Back.Rotated(Vector3.Up, Mathf.Tau*i/8);
                Ball(Gold, radial*.66f, new(.074f,.154f,.16f), yaw:i*45);
                if (i%2 == 1) Hoop("e82542", radial*.85f, .171f,.066f);
            }
            for (int s = -1; s <= 1; s += 2)
            {
                var knot = new Vector3(s*.13f,0,.82f);
                Ball("38ae93", knot,new(.113f,.11f,.115f));
                Ball(Red,new(s*.175f,0,1.08f),new(.11f,.103f,.243f),yaw:s*12);
            }
            foreach (int s in new[] { -1, 1 })
            {
                Stem("d78427",new(s*.03f,-.10f,-.55f),new(s*.05f,-.42f,-.60f),.02f);
                Stem(Gold,new(s*.05f,-.10f,-.55f),new(s*.06f,-.40f,-.60f),.016f);
            }
            Hoop(Lacquer,new(0,-.44f,-.60f),.05f,.018f);
        }

        void LuckMark(Vector3 p, float s)
        {
            // Gold seal, laid flat on the top of the envelope.
            string[] strokes = ["010011111","001000000","111011111","001010001","010011111","111000000","010011111","010010101","010011111","010010101","010011111"];
            for (int row = 0; row < strokes.Length; row++)
            for (int col = 0; col < strokes[row].Length; col++)
            {
                if (strokes[row][col] == '0') continue;
                int end = col;
                while (end+1 < strokes[row].Length && strokes[row][end+1] == '1') end++;
                var offset = new Vector3(((end+col)*.5f-4)*.063f, .012f, (row-5)*.056f);
                Block(LightGold,p+offset*s,new Vector3((end-col+1)*.032f,.015f,.029f)*s,.008f*s);
                col = end;
            }
        }

        void BlessingPlaque()
        {
            Block(Gold, Vector3.Zero, new(.60f,.13f,.60f), .10f, 45);
            Block(Red, new(0,.12f,0), new(.53f,.10f,.53f), .082f, 45);
            LuckMark(new(0,.23f,0), 1.17f);
            Ball(Lacquer, new(0,0,.62f), new(.12f,.09f,.27f));
            Stem("b8342a",new(0,0,.62f),new(0,.10f,.95f),.03f);
            Hoop(Gold,new(0,.16f,1.02f),.09f,.022f,90);
            foreach (int s in new[] { -1, 1 })
                Ball(Gold,new(s*.78f,0,0),new(.04f,.035f,.04f));
            Ball(Gold,new(0,0,-.78f),new(.04f,.035f,.04f));
            foreach (int sx in new[] { -1, 1 })
            foreach (int sz in new[] { -1, 1 })
                Ball(LightGold,new(sx*.42f,.14f,sz*.42f),new(.024f,.02f,.024f));
            Tassel(new(0,-.02f,-.80f),"d78427");
        }

        void FoldingFan()
        {
            var pivot = new Vector3(0,0,-.58f);
            int id = RegisterSphere(pivot + Vector3.Back*.9f, .8f);
            for (int fold = 0; fold < 24; fold++)
            {
                float a = (fold-12)*.085f;
                var left = Vector3.Back.Rotated(Vector3.Up,a);
                var right = Vector3.Back.Rotated(Vector3.Up,a+.085f);
                float ridge = fold%2 == 0 ? .046f : -.046f;
                var across = right-left-Vector3.Up*(2*ridge);
                var normal = left.Cross(across).Normalized();
                for (int face = -1; face <= 1; face += 2)
                {
                    int first = vertices.Count;
                    foreach (float radius in new[] { .47f,1.14f,1.19f,1.32f })
                    {
                        var tint = new Color(radius > 1.15f ? "ad2033" : "f6d7b5");
                        vertices.Add(pivot + left*radius + Vector3.Up*(ridge+face*.015f));
                        vertices.Add(pivot + right*radius + Vector3.Up*(-ridge+face*.015f));
                        normals.Add(normal*face);
                        normals.Add(normal*face);
                        colors.Add(Shade(tint, normal*face));
                        colors.Add(Shade(tint, normal*face));
                        owners.Add(id);
                        owners.Add(id);
                    }
                    for (int row = 0; row < 3; row++)
                        Quad(first+(face < 0 ? row*2 : 6-row*2),face < 0 ? 2 : -2);
                }
                if (fold%2 == 0) Stem("8f4826",pivot,pivot+left*1.31f+Vector3.Up*.055f,.021f);
            }
            Ball(Gold,pivot,new(.095f,.088f,.095f));
            for (int i = 0; i < 5; i++)
            {
                float a = (i-2)*.30f;
                var left = Vector3.Back.Rotated(Vector3.Up,a);
                Ball("e88aa0",pivot + left*(.95f + i%2*.18f) + Vector3.Up*(i%2 == 0 ? .062f : -.062f),
                    new(.055f,.012f,.055f));
            }
        }

        void PeachBlossom()
        {
            Turn("3a968e",Vector3.Zero,(0,-.79f),(.29f,-.79f),(.34f,-.72f),(.43f,-.26f),(.403f,-.19f),(0,-.19f));
            Hoop(Gold,new(0,-.25f,0),.416f,.041f);
            Hoop(Gold,new(0,-.713f,0),.33f,.025f);
            Ball("704033", new(0,-.18f,0), new(.34f,.10f,.33f));
            for (int i = -1; i <= 1; i++)
            {
                Ball("804b3c", new(i*.22f,.20f,0), new(.06f,.51f,.065f), roll:-i*28);
                Vector3 p = new(i*.43f,.58f-Mathf.Abs(i)*.09f,.03f);
                for (int petal = 0; petal < 5; petal++)
                {
                    float a = petal*Mathf.Tau/5;
                    Ball("fb9db1", p+new Vector3(Mathf.Cos(a)*.15f,Mathf.Sin(a)*.15f,.07f), new(.118f,.11f,.10f));
                }
                Ball(Gold, p+new Vector3(0,0,.16f), new(.095f,.092f,.073f));
            }
            Ball("f7bcc9",new(.30f,.40f,.02f),new(.05f,.07f,.05f),roll:-16);
            Ball("f7bcc9",new(-.34f,.36f,.04f),new(.045f,.065f,.045f),roll:20);
            Hoop("8f4826",new(0,-.50f,0),.365f,.02f);
        }

        void Couplets()
        {
            for (int i = -1; i <= 1; i += 2)
            {
                var axis = Vector3.Back.Rotated(Vector3.Up,i*.17f);
                var center = new Vector3(i*.22f,0,0);
                Stem(Gold,center-axis*.95f,center+axis*.95f,.127f);
                Stem(i == -1 ? Red : Lacquer,center-axis*.81f,center+axis*.81f,.197f);
                Ball(Gold, new(i*.22f,.12f,0), new(.20f,.14f,.18f));
                foreach (float t in new[] { -.62f, .62f })
                    Block("7e1420",new(i*.22f,.20f,t),new(.09f,.012f,.09f),.008f,45);
                foreach (float e in new[] { -.95f, .95f })
                    Tassel(center + axis*e + Vector3.Down*.10f, "d78427");
            }
        }

        void Drum()
        {
            Turn("d02432",Vector3.Zero,(0,-.42f),(.55f,-.42f),(.657f,-.24f),(.69f,0),(.657f,.24f),(.55f,.42f),(0,.42f));
            foreach (int side in new[] { -1,1 })
                Hoop(Lacquer,new(0,side*.385f,0),.591f,.052f);
            Ball(Cream, new(0,.40f,0), new(.61f,.14f,.61f));
            Ball(Biscuit, new(0,-.43f,0), new(.57f,.12f,.57f));
            Rim(Gold, new(0,.31f,0), .59f,.59f,.078f,14);
            Rim(Gold, new(0,-.31f,0), .57f,.57f,.065f,14);
            foreach (int s in new[] { -1, 1 })
            {
                Stem("8a5a3a",new(s*.62f,.30f,-.30f),new(-s*.10f,.62f,.18f),.032f);
                Ball("d8b088",new(-s*.10f,.62f,.18f),new(.055f,.05f,.055f));
            }
        }

        void Gong()
        {
            Hoop("974923",Vector3.Zero,.72f,.08f);
            Hoop(LightGold,new(0,.19f,0),.42f,.027f);
            Turn("b77936",Vector3.Zero,(0,-.12f),(.69f,-.12f),(.76f,-.05f),(.76f,.11f),(.685f,.136f),(.31f,.20f),(.23f,.286f),(0,.302f));
            for (int i = 0; i < 5; i++) Hoop("a15b2c",new(0,.153f+i*.01f,0),.619f-i*.063f,.009f);
            Ball(Gold, new(0,.12f,0), new(.67f,.105f,.64f));
            Ball("e08d36", new(0,.22f,0), new(.29f,.12f,.28f));
            Ball(Red, new(.52f,.30f,-.30f), new(.075f,.06f,.46f), yaw:24);
            Ball(Lacquer, new(.67f,.31f,.054f), new(.13f,.10f,.12f));
            Stem("8a5a3a",new(-.45f,.10f,.55f),new(-.75f,.42f,.85f),.030f);
            Ball("d8b088",new(-.75f,.42f,.85f),new(.085f,.08f,.085f));
            foreach (int s in new[] { -1, 1 })
            {
                Stem("c22a35",new(s*.30f,-.02f,-.62f),new(s*.34f,-.30f,-.72f),.018f);
                Ball(LightGold,new(s*.34f,-.34f,-.72f),new(.035f,.04f,.035f));
            }
        }

        void Rattle()
        {
            Stem(Jade,new(0,0,-1.04f),new(0,0,.1f),.094f);
            Stem(Gold,new(0,0,-1.08f),new(0,0,-.953f),.122f);
            Hoop(Gold,new(0,.116f,.26f),.378f,.035f);
            Ball(Lacquer, new(0,.03f,.26f), new(.41f,.20f,.41f));
            Ball("ffd391", new(0,.16f,.26f), new(.37f,.095f,.37f));
            for (int s = -1; s <= 1; s += 2)
            {
                Ball(Biscuit, new(s*.43f,0,.20f), new(.20f,.037f,.038f), yaw:s*12);
                Ball(Blue, new(s*.57f,.01f,.18f), new(.10f,.10f,.105f));
            }
            for (int i = 0; i < 6; i++)
            {
                float a = i*Mathf.Tau/6;
                Ball(Lacquer,new(Mathf.Cos(a)*.20f,.155f,.26f + Mathf.Sin(a)*.20f),new(.03f,.022f,.03f));
            }
            Hoop("2f8577",new(0,0,-.62f),.10f,.02f,90);
            Hoop("2f8577",new(0,0,-.78f),.10f,.02f,90);
            Ball(Lacquer,new(0,.24f,.26f),new(.05f,.02f,.05f));
            Ball("c22a35",new(0,0,-1.13f),new(.055f,.055f,.055f));
        }

        void BambooFlute()
        {
            Stem("62aa64",new(0,0,-1.32f),new(0,0,1.32f),.148f);
            foreach (float z in new[] { -1.27f,-.80f,.80f,1.27f })
            {
                Hoop("305346",new(0,0,z),.145f,.032f,90);
                Hoop(Gold,new(0,0,z+.041f),.144f,.021f,90);
            }
            for (int i = -3; i <= 3; i++)
                Ball("426044", new(0,.133f,i*.19f), new(.05f,.026f,.052f));
            foreach (float z in new[] { -.82f, .82f })
                Ball(LightGold, new(0,0,z), new(.154f,.152f,.078f));
            Ball(Red, new(.16f,0,-.91f), new(.22f,.061f,.08f), yaw:-24);
            foreach (float t in new[] { -1, 1 })
                Stem("b8342a",new(t*.05f,-.05f,-1.30f),new(t*.08f,-.28f,-1.42f),.016f);
            Ball(LightGold,new(0,-.30f,-1.42f),new(.045f,.05f,.045f));
        }

        void Teapot()
        {
            Hoop("22746f",new(-.52f,.08f,0),.31f,.085f,90);
            Turn("3bb9a7",Vector3.Zero,(0,-.46f),(.31f,-.46f),(.52f,-.24f),(.564f,.094f),(.46f,.32f),(.29f,.41f),(0,.42f));
            Hoop(Gold,new(0,.406f,0),.31f,.03f);
            Ball("9bdec1", new(0,.48f,0), new(.40f,.095f,.40f));
            Ball(Jade, new(0,.60f,0), new(.105f,.09f,.105f));
            int spout = vertices.Count;
            Turn("2d9089",Vector3.Zero,(0,0),(.205f,.019f),(.161f,.23f),(.103f,.41f),
                (.092f,.55f),(.123f,.644f),(.083f,.65f),(.062f,.55f),(0,.49f));
            for (int i = spout; i < vertices.Count; i++)
            {
                var point = vertices[i];
                float t = point.Y/.65f;
                float angle = Mathf.Lerp(-1.39f,-.46f,t);
                var orientation = new Basis(Vector3.Back,angle);
                vertices[i] = new Vector3(.4f+.54f*t,-.096f+.51f*t*t,0)
                    + orientation*new Vector3(point.X,0,point.Z);
                normals[i] = orientation*normals[i];
            }
            Hoop("1a655d",new(0,-.437f,0),.336f,.031f);
            Ball("e88aa0",new(0,.12f,.53f),new(.09f,.07f,.02f));
            Ball("2d9089",new(-.12f,.06f,.52f),new(.05f,.03f,.018f),yaw:24);
            Ball("2d9089",new(.12f,.18f,.52f),new(.05f,.03f,.018f),yaw:-24);
        }

        void Gaiwan()
        {
            for (int i = 0; i < 12; i++)
            {
                float angle = i*Mathf.Tau/12;
                var radial = Vector3.Back.Rotated(Vector3.Up,angle);
                Ball("244b8b",radial*.352f+Vector3.Up*.297f,new(.027f,.012f,.073f),yaw:i*30+28);
                Ball("346aa3",radial*.47f+Vector3.Up*.041f,new(.052f,.083f,.024f),pitch:26,yaw:i*30);
            }
            Ball("77b8d4", new(0,-.31f,0), new(.64f,.10f,.61f));
            Turn(Cream,Vector3.Zero,(0,-.29f),(.25f,-.29f),(.43f,-.14f),(.54f,.17f),(.542f,.22f),(0,.22f));
            Hoop("2957a2",new(0,.184f,0),.534f,.024f);
            Hoop(Gold,new(0,.29f,0),.25f,.025f);
            Ball("bcdce8", new(0,.22f,0), new(.48f,.11f,.46f));
            Ball(Blue, new(0,.34f,0), new(.135f,.083f,.133f));
            Ball("b8742a",new(0,.17f,0),new(.40f,.03f,.40f));
            foreach (int s in new[] { -1, 1 })
                Ball("2957a2",new(s*.45f,-.20f,-.45f),new(.035f,.02f,.035f));
        }

        void FruitBasket()
        {
            Turn("a6552c",Vector3.Zero,(0,-.46f),(.42f,-.46f),(.64f,-.07f),(.64f,.035f),(0,.035f));
            for (int i = 0; i < 4; i++)
                Hoop(i%2 == 0 ? "e69945" : Biscuit,new(0,-.36f+i*.125f,0),.48f+i*.056f,.06f);
            Hoop(Biscuit,new(0,.08f,0),.606f,.068f,90);
            for (int i = -1; i <= 1; i++) OrangeAt(new(i*.31f,.17f,i*.15f), .257f);
            Ball("a01828",new(0,.08f,0),new(.54f,.05f,.54f));
            OrangeAt(new(0,.38f,.02f), .24f);
        }

        void TeaTin()
        {
            Turn("146c6a",Vector3.Zero,(0,-.62f),(.439f,-.62f),(.475f,-.56f),(.475f,.48f),(0,.48f));
            Turn(Gold,Vector3.Zero,(0,.39f),(.487f,.39f),(.50f,.54f),(.43f,.61f),(0,.61f));
            Hoop(LightGold,new(0,.61f,0),.324f,.022f);
            Hoop(Gold,new(0,-.54f,0),.47f,.023f);
            Block("f3e3aa", new(0,.05f,.443f), new(.25f,.31f,.055f), .051f);
            Ball(Jade, new(0,.09f,.496f), new(.09f,.17f,.022f), roll:-27);
            Block(Gold,new(0,.05f,.43f),new(.28f,.34f,.055f),.04f);
            foreach (int s in new[] { -1, 1 })
                Ball(LightGold,new(s*.22f,.615f,0),new(.03f,.02f,.03f));
            foreach (int sx in new[] { -1, 1 })
            foreach (int sy in new[] { -1, 1 })
                Ball(Gold,new(sx*.22f,.05f+sy*.28f,.46f),new(.02f,.02f,.02f));
            Ball("2d9089", new(-.10f,.02f,.492f), new(.05f,.10f,.016f), roll:24);
            for (int i = 0; i < 6; i++)
            {
                float a = i*Mathf.Tau/6;
                Ball(LightGold,new(Mathf.Cos(a)*.30f,.625f,Mathf.Sin(a)*.30f),new(.02f,.014f,.02f));
            }
        }
    }
}
