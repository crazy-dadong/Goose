using Godot;
using System.Collections.Generic;

namespace Goose.Items;

public partial class Toy : RigidBody3D
{
    public const int FishingRodKind = 9;
    public static readonly string[] Palette = ["ffce35", "ff91aa", "7ed96f", "fff5de", "bba0ff", "e59252", "62caff", "fffafa", "ff7940", "31c5aa"];
    public int Kind { get; private set; }
    public int ModelId { get; private set; }
    public Mesh PickMesh { get; private set; } = null!;
    public float Radius { get; private set; }
    public float RiseTime { get; set; }
    static readonly PhysicsMaterial rubber = new() { Friction = .55f, Bounce = 0 };
    public MeshInstance3D Visual { get; private set; } = null!;
    MeshInstance3D shadow = null!;
    Material highlightMaterial = null!;
    static readonly Dictionary<int, Material> highlights = new();
    bool highlight;
    public void Setup(int kind, int modelId, float radius, Dictionary<string, Mesh> shapes, Dictionary<int,ToyHull> hulls)
    {
        Kind = kind;
        ModelId = modelId;
        Radius = radius;
        AngularDamp = 2.5f;
        LinearDamp = 1.12f;
        GravityScale = 1.45f;
        PhysicsMaterialOverride = rubber;

        PickMesh = Model(modelId, shapes);
        var festival = modelId >= FestivalOffset ? FestivalModel(modelId - FestivalOffset) : null;
        Visual = new MeshInstance3D
        {
            Mesh = festival?.Body ?? PickMesh,
            Scale = Vector3.One * radius
        };
        if (!highlights.TryGetValue(modelId, out var found))
        {
            // One emissive clone per species; the highlighted toy glows while
            // the shared base material stays untouched.
            var clone = (Material)Visual.Mesh.SurfaceGetMaterial(0).Duplicate();
            if (clone is ShaderMaterial painted)
                painted.SetShaderParameter("selected", true);
            else if (clone is StandardMaterial3D standard)
            {
                standard.EmissionEnabled = true;
                standard.Emission = new Color("fff279");
                standard.EmissionEnergyMultiplier = .85f;
            }
            highlights.Add(modelId, clone);
            found = clone;
        }
        highlightMaterial = found;
        AddChild(Visual);
        if (festival != null) AddMovingParts(festival);
        if (!hulls.TryGetValue(kind, out var hull))
            hulls.Add(kind, hull = new ToyHull(PickMesh, modelId, radius));
        hull.Attach(this);
        if (festival != null) return;
        if (!shapes.TryGetValue("contact", out var disk))
        {
            disk = new PlaneMesh
            {
                Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://scenes/main/shadow.gdshader") }
            };
            shapes.Add("contact", disk);
        }
        shadow = new MeshInstance3D
        {
            Mesh = disk, Scale = Vector3.One * radius,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(shadow);
    }

    public void SetHighlight(bool highlight) { this.highlight = highlight; ApplyAppearance(); }
    void ApplyAppearance()
    {
        Visual.MaterialOverride = highlight ? highlightMaterial : null;
        foreach (var part in movingParts) part.Node.MaterialOverride = Visual.MaterialOverride;
    }

    public static Mesh Model(int kind, Dictionary<string, Mesh> shapes)
    {
        if (kind >= FestivalOffset) return FestivalModel(kind - FestivalOffset).Portrait;
        string key = $"animal_{kind}";
        if (!shapes.TryGetValue(key, out var mesh))
            shapes.Add(key, mesh = new Sculptor().Make(kind));
        return mesh;
    }

    internal sealed partial class Sculptor
    {
        readonly bool compact = RenderingServer.GetCurrentRenderingMethod() == "mobile";
        const string Ink = "2b2033", Cream = "fff2d7", Coral = "ff7877", Orange = "ff8124", Dark = "43364b";
        // Form shading stands in for ambient occlusion: downward and turned-in
        // faces sink toward ambient so stacked primitives read as solid volumes.
        internal Color Shade(Color tint, Vector3 normal)
        {
            float up = Mathf.Max(normal.Y, 0f);
            float down = Mathf.Max(-normal.Y, 0f);
            return tint * (.94f + .14f * up - .22f * down);
        }
        readonly List<Vector3> vertices = new();
        readonly List<Vector3> normals = new();
        readonly List<Color> colors = new();
        readonly List<int> triangles = new();
        // Baked occlusion proxies: one bounding sphere per primitive plus the
        // owning index per vertex, so cavity darkening skips self-occlusion.
        readonly List<(Vector3 Center, float Radius)> spheres = new();
        readonly List<int> owners = new();
        bool aoApplied;

        internal int RegisterSphere(Vector3 center, float radius)
        {
            spheres.Add((center, radius));
            return spheres.Count - 1;
        }

        // Analytic sphere occlusion per vertex: contact darkening between
        // stacked primitives without any screen-space effect (the mobile
        // renderer has no SSAO, so AO has to live in the bake).
        void ApplyCavityAO()
        {
            if (spheres.Count < 2) return;
            for (int vi = 0; vi < vertices.Count; vi++)
            {
                Vector3 p = vertices[vi], n = normals[vi];
                float occ = 0;
                int own = owners[vi];
                for (int si = 0; si < spheres.Count; si++)
                {
                    if (si == own) continue;
                    Vector3 d = spheres[si].Center - p;
                    float l2 = d.LengthSquared();
                    if (l2 < 1e-6f) continue;
                    float cos = n.Dot(d) / Mathf.Sqrt(l2);
                    if (cos <= 0) continue;
                    occ += spheres[si].Radius * spheres[si].Radius / l2 * cos;
                }
                colors[vi] *= Mathf.Clamp(1f - .5f * Mathf.Min(1f, occ), .55f, 1f);
            }
        }

        public ArrayMesh Make(int kind)
        {
            switch (kind)
            {
                case 0: RubberDuck(); break;
                case 1: PigletPlane(); break;
                case 3: PandaFloat(); break;
                case 5: BearEngine(); break;
                case 6: ReefFish(); break;
                case FishingRodKind: FishingRod(); break;
                default: Plush(kind); break;
            }

            return BakeMesh();
        }

        internal ArrayMesh BakeMesh(int? finish = null)
        {
            if (!aoApplied)
            {
                aoApplied = true;
                ApplyCavityAO();
            }
            var mesh = new ArrayMesh();
            using var data = new Godot.Collections.Array();
            data.Resize((int)Mesh.ArrayType.Max);
            data[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
            data[(int)Mesh.ArrayType.Normal] = normals.ToArray();
            data[(int)Mesh.ArrayType.Color] = colors.ToArray();
            data[(int)Mesh.ArrayType.Index] = triangles.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, data);
            if (finish.HasValue)
            {
                var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://scenes/main/festival.gdshader") };
                material.SetShaderParameter("finish", finish.Value);
                mesh.SurfaceSetMaterial(0, material);
                return mesh;
            }
            mesh.SurfaceSetMaterial(0, new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true,
                VertexColorIsSrgb = true,
                Roughness = .37f,
                MetallicSpecular = .4f
            });
            return mesh;
        }

        // A low hull and upswept tail keep the duck recognizable from the back.
        void RubberDuck()
        {
            string coat = Palette[0];
            Ball(coat, new(0, -.282f, -.068f), new(.753f, .449f, 1.004f), taper: -.115f);
            Ball("ffae21", new(0, -.585f, -.055f), new(.642f, .163f, .856f));
            Ball(coat, new(0, -.092f, -.93f), new(.373f, .472f, .232f), pitch: -42, taper: -.52f);
            Ball(coat, new(0, .312f, .396f), new(.638f, .602f, .608f), taper: -.10f);
            Ball("ffb622", new(-.077f, .879f, .33f), new(.11f, .197f, .105f), 27, pitch: -24, taper: -.36f);
            Ball(coat, new(.066f, .874f, .328f), new(.099f, .159f, .113f), -26, pitch: -37);
            for (int s = -1; s <= 1; s += 2)
            {
                Ball("ffae22", new(s * .636f, -.208f, -.237f), new(.18f, .293f, .547f), pitch: 12);
                Ball("ffe257", new(s * .664f, -.164f, -.241f), new(.168f, .262f, .503f), pitch: 12);
                Eye(new(.335f * s, .425f, .89f), .093f, s * 25);
                Ball("ff8b68", new(.467f * s, .271f, .808f), new(.116f, .06f, .042f), yaw: s * 42);
            }
            Ball("e45214", new(0, .157f, 1.042f), new(.33f, .085f, .215f));
            Ball(Orange, new(0, .25f, 1.056f), new(.369f, .110f, .239f));
        }

        void PigletPlane()
        {
            string coat = Palette[1];
            const string Berry = "da406a", Petal = "ffcbcd";
            Ball(coat, new(0, -.025f, -.16f), new(.372f, .925f, .33f), pitch: 90, taper: .19f);
            Ball(Berry, new(0, .238f, -.918f), new(.09f, .37f, .203f), pitch: -23, taper: -.1f);
            Ball(coat, new(0, .026f, -.97f), new(.587f, .069f, .235f));
            Block("fa6089", new(0, -.239f, .053f), new(1.283f, .074f, .316f), .07f);
            Block(coat, new(0, .348f, -.128f), new(1.372f, .079f, .311f), .078f);
            Ball(Petal, new(0, .01f, .482f), new(.482f, .439f, .446f));
            Ball(coat, new(0, .026f, .508f), new(.479f, .433f, .438f));
            for (int s = -1; s <= 1; s += 2)
            {
                Block(Petal, new(1.157f * s, .348f, -.128f), new(.057f, .082f, .313f), .055f);
                Ball(Berry, new(.848f * s, .43f, -.128f), new(.148f, .011f, .147f));
                Ball("ffe69b", new(.848f * s, .442f, -.128f), new(.081f, .009f, .081f));
                for (int j = -1; j <= 1; j += 2)
                {
                    Ball("ffad3f", new(.866f * s, .04f, -.04f + j * .141f),
                        new(.036f, .341f, .036f), pitch: -15);
                }
                Ball(Dark, new(.337f * s, -.437f, .254f), new(.085f, .186f, .186f));
                Ball("ffe185", new(.414f * s, -.437f, .254f), new(.036f, .092f, .092f));
                Ball(Berry, new(s * .339f, .355f, .47f), new(.133f, .214f, .115f), -s * 35, taper: -.47f);
                Ball("ffafba", new(s * .354f, .377f, .549f), new(.072f, .131f, .04f), -s * 35, taper: -.45f);
                Eye(new(.222f * s, .091f, .89f), .063f, s * 25);
                Ball(Coral, new(.31f * s, -.036f, .833f), new(.084f, .048f, .036f), yaw: s * 42);
            }
            Ball("fb4b73", new(0, -.04f, .962f), new(.194f, .142f, .115f));
            for (int s = -1; s <= 1; s += 2)
                Ball("922947", new(.078f * s, -.04f, 1.068f), new(.032f, .048f, .019f));
        }

        void PandaFloat()
        {
            string coat = Palette[3];
            // Open torus, with split vertices at color seams. The inner surface
            // is part of the pick mesh, so a ray through the hole keeps going.
            const int sectors = 8, sides = 10, rows = 16;
            for (int sector = 0; sector < sectors; sector++)
            {
                var tint = new Color(sector % 2 == 0 ? coat : Dark);
                float am = Mathf.Tau / sectors * sector;
                int id = RegisterSphere(new Vector3(Mathf.Sin(am), 0, Mathf.Cos(am)) * .85f, .45f);
                int start = vertices.Count;
                for (int j = 0; j <= rows; j++)
                {
                    float angle = Mathf.Tau * j / rows;
                    float reach = .85f + .28f * Mathf.Cos(angle);
                    for (int i = 0; i <= sides; i++)
                    {
                        float a = Mathf.Tau / sectors * (sector + i / (float)sides - .5f);
                        var radial = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                        vertices.Add(radial * reach + Vector3.Up * (-.115f + .24f * Mathf.Sin(angle)));
                        normals.Add((radial * (Mathf.Cos(angle) / .28f) + Vector3.Up * (Mathf.Sin(angle) / .24f)).Normalized());
                        colors.Add(tint);
                        owners.Add(id);
                        if (i > 0 && j > 0) Quad(start + (j - 1) * (sides + 1) + i - 1, sides + 1);
                    }
                }
            }
            Ball(coat, new(0, .215f, .825f), new(.446f, .37f, .33f), taper: -.09f);
            for (int s = -1; s <= 1; s += 2)
            {
                Ball(Dark, new(.32f * s, .47f, .808f), new(.142f, .147f, .134f));
                Ball(Dark, new(.176f * s, .237f, 1.108f), new(.132f, .156f, .054f), s * 29, yaw: s * 18);
                Eye(new(.171f * s, .253f, 1.153f), .051f, s * 10);
                Ball(Dark, new(.404f * s, .085f, .897f), new(.13f, .129f, .195f), yaw: s * 24);
                Ball("22cbb4", new(.88f * s, -.084f, 0), new(.109f, .258f, .106f), -s * 83);
            }
            Ball("fffaf1", new(0, .133f, 1.138f), new(.141f, .112f, .072f));
            Ball(Ink, new(0, .164f, 1.204f), new(.060f, .049f, .034f));
        }

        void BearEngine()
        {
            const string Wood = "a9542d", Red = "df5032", Aqua = "52cdd0", Gold = "ffca4a";
            string coat = Palette[5];
            Block(Wood, new(0, -.289f, 0), new(.513f, .14f, .973f), .075f);
            Block(Gold, new(0, -.173f, 0), new(.519f, .044f, .966f), .041f);
            Block(coat, new(0, .199f, -.512f), new(.451f, .44f, .371f), .07f);
            Block(Red, new(0, .629f, -.512f), new(.561f, .091f, .464f), .075f);
            Block(Aqua, new(0, .26f, -.88f), new(.322f, .197f, .021f), .021f);
            Ball(Wood, new(0, .051f, .313f), new(.376f, .369f, .646f));
            Block(Red, new(0, .458f, .359f), new(.154f, .254f, .139f), .062f);
            Block(Gold, new(0, .677f, .359f), new(.215f, .067f, .205f), .055f);
            Ball(coat, new(0, .034f, .788f), new(.436f, .401f, .249f), taper: -.088f);
            for (int s = -1; s <= 1; s += 2)
            {
                Block(Aqua, new(.45f * s, .26f, -.494f), new(.021f, .194f, .224f), .021f);
                Ball(coat, new(.324f * s, .31f, .754f), new(.148f, .151f, .126f));
                Ball(Wood, new(.324f * s, .31f, .857f), new(.079f, .083f, .046f));
                Eye(new(s * .185f, .082f, 1.008f), .05f, s * 9);
                for (int j = -1; j <= 1; j += 2)
                {
                    Ball(Red, new(.475f * s, -.423f, .54f * j), new(.112f, .302f, .302f));
                    Ball(Gold, new(.575f * s, -.423f, .54f * j), new(.044f, .164f, .164f));
                    Ball(Wood, new(.611f * s, -.423f, .54f * j), new(.039f, .065f, .065f));
                }
            }
            Ball(Cream, new(0, -.041f, 1.038f), new(.15f, .114f, .085f));
            Ball(Ink, new(0, .001f, 1.113f), new(.056f, .04f, .031f));
        }

        void ReefFish()
        {
            string coat = Palette[6];
            Ball(coat, new(0, 0, .122f), new(.441f, .924f, .588f), pitch: 90, taper: .21f);
            Ball("b7f3ff", new(0, -.28f, .253f), new(.36f, .322f, .659f));
            Ball("299bed", new(0, .528f, .021f), new(.081f, .294f, .311f), pitch: -37, taper: -.39f);
            for (int s = -1; s <= 1; s += 2)
            {
                Ball("268cdd", new(0, s * .214f, -.95f), new(.146f, .444f, .215f), pitch: -s * 47, taper: -.27f * s);
                Ball(coat, new(.096f * s, 0, -.706f), new(.083f, .144f, .217f));
                Ball("27a6f1", new(.442f * s, -.109f, .019f), new(.193f, .092f, .388f), yaw: -s * 29);
                Ball(Cream, new(.332f * s, .121f, .7f), new(.123f, .192f, .161f), yaw: -40 * s);
                Eye(new(.406f * s, .13f, .779f), .10f, s * 45);
                Ball("ffee89", new(.443f * s, .097f, .247f), new(.032f, .093f, .082f));
                Ball("ffee89", new(.416f * s, .126f, -.025f), new(.026f, .058f, .06f));
            }
            Ball(Orange, new(0, -.031f, 1.032f), new(.141f, .067f, .075f));
        }

        void FishingRod()
        {
            Ball(Dark, new(-1.02f, 0, 0), new(.12f, .55f, .12f), roll: 90);
            Ball(Palette[9], new(.17f, 0, 0), new(.08f, 1.39f, .08f), roll: -90, taper: -.58f);
            Ball("ffe185", new(-.61f, .06f, .09f), new(.24f, .24f, .11f));
            Ball("e59252", new(-.61f, .07f, .19f), new(.12f, .12f, .05f));
            Ball(Cream, new(1.49f, -.075f, .09f), new(.018f, .14f, .018f), pitch: -38);
            Ball("ff5e53", new(1.49f, -.17f, .17f), new(.09f, .13f, .09f));
        }

        void Plush(int kind)
        {
            string coat = Palette[kind];
            string bib = kind switch { 2 => "e7ffa3", 4 => "fbe1ff", _ => Cream };
            bool rabbit = kind == 4, bird = kind == 7;
            Ball(coat, new(0, rabbit ? -.447f : -.33f, -.10f),
                rabbit ? new(.52f, .604f, .54f) : new(.65f, .60f, .70f), taper: -.12f);
            Ball(bib, new(0, rabbit ? -.45f : -.40f, rabbit ? .288f : .42f), new(.387f, .40f, .186f));
            Ball(coat, new(0, .26f, .05f), new(.765f, .63f, .626f), taper: -.09f);

            switch (kind)
            {
                case 7:
                    for (int i = -1; i <= 1; i++)
                        Ball("fa4744", new(.14f * i, .849f, -.03f), new(.12f, i == 0 ? .23f : .17f, .14f), -i * 18);
                    Ball("f4433c", new(0, -.058f, .647f), new(.10f, .15f, .075f));
                    break;
                case 8:
                    Ball(coat, new(.666f, -.31f, -.507f), new(.278f, .603f, .275f), -39, taper: .14f);
                    Ball(Cream, new(.979f, .069f, -.507f), new(.213f, .31f, .193f), -28, taper: -.44f);
                    break;
                case 4:
                    Ball(Cream, new(0, -.627f, -.56f), new(.27f, .23f, .2f));
                    break;
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Ball(coat, new((rabbit ? .49f : .609f) * s, -.305f, .061f), new(.20f, bird ? .409f : .338f, .223f),
                    s * (bird ? 32 : 21), pitch: -22, taper: bird ? .34f : -.1f);
                Ball(bird ? Orange : kind == 8 ? Dark : coat, new(.311f * s, rabbit ? -.882f : -.675f, .328f),
                    new(.236f, bird ? .138f : .20f, .282f), -s * 9, pitch: -10, yaw: s * 14);
                switch (kind)
                {
                    case 2:
                        Ball(coat, new(.424f * s, .667f, .188f), new(.311f, .314f, .301f));
                        Ball(Cream, new(.424f * s, .687f, .4f), new(.246f, .231f, .137f));
                        break;
                    case 4:
                        Ball(bib, new(.345f * s, -.861f, .57f), new(.115f, .113f, .055f), yaw: s * 14);
                        Ball(coat, new(.341f * s, .904f, -.092f), new(.189f, .491f, .16f), -s * 19, taper: .13f);
                        Ball("ffb9ca", new(.352f * s, .939f, .042f), new(.11f, .35f, .055f), -s * 19);
                        break;
                    case 8:
                        Ball("b74429", new(.524f * s, .69f, .015f), new(.246f, .407f, .172f), -s * 26, taper: -.62f);
                        Ball("ffbe8a", new(.539f * s, .745f, .157f), new(.129f, .24f, .065f), -s * 26, taper: -.62f);
                        Ball(Cream, new(.313f * s, .05f, .50f), new(.385f, .217f, .171f), s * 19, yaw: s * 21);
                        break;
                }

                Eye(kind == 2 ? new(.42f * s, .674f, .529f) : new(.293f * s, .311f, .625f), .087f, s * 12);
                if (kind != 8)
                    Ball(Coral, new(.454f * s, .149f, .551f), new(.126f, .066f, .039f), yaw: s * 32);
            }
            if (bird)
            {
                Ball("dc4c13", new(0, .073f, .704f), new(.192f, .088f, .164f));
                Ball(Orange, new(0, .163f, .722f), new(.211f, .106f, .214f), taper: -.25f);
            }
            else if (kind == 2)
            {
                Ball(Ink, new(0, .207f, .66f), new(.316f, .139f, .041f));
                Ball(coat, new(0, .283f, .678f), new(.335f, .157f, .052f));
            }
            else
            {
                Ball(bib, new(0, .075f, .63f), new(.267f, .20f, .137f));
                Ball(rabbit ? "c84272" : Ink, new(0, .154f, .764f), new(.112f, .078f, .069f), taper: .3f);
            }
        }

        void Eye(Vector3 p, float r, float yaw)
        {
            Ball(Ink, p, new(r, r * 1.29f, r * .82f), yaw: yaw);
            var glint = new Vector3(-.19f, .41f, .68f).Rotated(Vector3.Up, Mathf.DegToRad(yaw));
            Ball("ffffff", p + glint * r, Vector3.One * (r * .324f));
        }

        void Quad(int i, int stride)
        {
            triangles.Add(i);
            triangles.Add(i + stride);
            triangles.Add(i + 1);
            triangles.Add(i + 1);
            triangles.Add(i + stride);
            triangles.Add(i + stride + 1);
        }

        // A rounded block is the Minkowski sum of the inset cuboid and a sphere.
        internal void Block(string color, Vector3 center, Vector3 half, float bevel, float yaw = 0)
        {
            var core = half - Vector3.One * bevel;
            var tint = new Color(color);
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(yaw));
            static float Cut(float h, float r, int k) => k switch
            {
                0 => -h, 1 => -h + .55f * r, 2 => -h + r,
                3 => h - r, 4 => h - .55f * r, _ => h
            };
            int id = RegisterSphere(center, half.Length() + bevel);
            for (int face = 0; face < 6; face++)
            {
                int axis = face % 3, u = (axis + 1) % 3, v = (axis + 2) % 3;
                int sign = face < 3 ? 1 : -1, start = vertices.Count;
                for (int y = 0; y < 6; y++)
                for (int x = 0; x < 6; x++)
                {
                    Vector3 p = default;
                    p[axis] = sign * half[axis];
                    p[u] = sign * Cut(half[u], bevel, x);
                    p[v] = Cut(half[v], bevel, y);
                    var q = p.Clamp(-core, core);
                    var normal = (p - q).Normalized();
                    vertices.Add(center + basis * (q + normal * bevel));
                    normals.Add(basis * normal);
                    colors.Add(Shade(tint, basis * normal));
                    owners.Add(id);
                    if (x > 0 && y > 0) Quad(start + 6 * (y - 1) + x - 1, 6);
                }
            }
        }

        // Local Y controls the taper. The normal follows the derivative of the deformed profile.
        internal void Ball(string color, Vector3 center, Vector3 radii, float roll = 0, float pitch = 0,
            float yaw = 0, float taper = 0)
        {
            var basis = new Basis(Vector3.Up, Mathf.DegToRad(yaw)) *
                new Basis(Vector3.Back, Mathf.DegToRad(roll)) *
                new Basis(Vector3.Right, Mathf.DegToRad(pitch));
            var tint = new Color(color);
            float size = Mathf.Max(radii.X, Mathf.Max(radii.Y, radii.Z));
            int sides = compact ? (size > .5f ? 20 : size > .18f ? 12 : 8) :
                (size > .5f ? 28 : size > .18f ? 16 : 10);
            int rows = sides / 2 + 1;
            int id = RegisterSphere(center, Mathf.Sqrt(
                Mathf.Pow(Mathf.Max(radii.X, radii.Z) * (1 + Mathf.Abs(taper)), 2) + radii.Y * radii.Y));
            int start = vertices.Count;
            for (int j = 0; j <= rows; j++)
            {
                float angle = Mathf.Pi * (j / (float)rows - .5f);
                float y = Mathf.Sin(angle), ring = Mathf.Cos(angle);
                float width = 1 + taper * y;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.Tau / sides;
                    float x = ring * Mathf.Sin(a), z = ring * Mathf.Cos(a);
                    var pos = new Vector3(x * width, y, z * width);
                    var normal = new Vector3(x / width, y - taper * ring * ring / width, z / width);
                    vertices.Add(center + basis * (radii * pos));
                    normals.Add(basis * (normal / radii).Normalized());
                    colors.Add(Shade(tint, basis * (normal / radii).Normalized()));
                    owners.Add(id);
                    if (j == 0) continue;
                    int left = start + (j - 1) * sides + i;
                    int right = start + (j - 1) * sides + (i + 1) % sides;
                    if (j > 1)
                    {
                        triangles.Add(left);
                        triangles.Add(left + sides);
                        triangles.Add(right);
                    }
                    if (j < rows)
                    {
                        triangles.Add(right);
                        triangles.Add(left + sides);
                        triangles.Add(right + sides);
                    }
                }
            }
        }
    }
}
