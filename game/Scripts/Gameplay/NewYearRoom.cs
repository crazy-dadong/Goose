using Goose.Items;
using Godot;

namespace Goose.Gameplay;

public partial class NewYearRoom : Node3D
{
    // Portrait-phone framing: the footprint is scaled up so the rim reaches the
    // screen edges and the pile reads square instead of letterboxed.
    public const float BoxScale = 1.12f;
    public const float HalfWidth = 6.65f * BoxScale, HalfDepth = 5.3f * BoxScale;
    public const float FloorY = -.6f, RimY = 3.55f;
    const uint WallLayer = 1;

    const string Gold = "edac43", DarkWood = "63232f", Brass = "ffd37a";

    readonly Node3D lid = new();
    readonly StaticBody3D walls = new() { CollisionLayer = WallLayer, CollisionMask = 0 };
    readonly SystemFont font = new()
    {
        FontNames = ["Microsoft YaHei UI", "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC"],
        FontWeight = 700
    };
    float openTime;

    public override void _Ready()
    {
        Name = "NewYearRoom";
        var room = new Toy.Sculptor();
        BuildRoom(room);
        BuildBox(room);
        AddChild(new MeshInstance3D { Mesh = room.BakeMesh(-1) });
        AddChild(walls);
        AddWall(new Vector3(-HalfWidth-.20f, 5, 0), new(.40f, 14, 2*(HalfDepth+.4f)));
        AddWall(new Vector3(HalfWidth+.20f, 5, 0), new(.40f, 14, 2*(HalfDepth+.4f)));
        AddWall(new Vector3(0, 5, -HalfDepth-.20f), new(2*HalfWidth, 14, .40f));
        AddWall(new Vector3(0, 5, HalfDepth+.20f), new(2*HalfWidth, 14, .40f));
    }

    void AddWall(Vector3 position, Vector3 size) => walls.AddChild(new CollisionShape3D
    {
        Shape = new BoxShape3D { Size = size }, Position = position
    });

    public void SetActive(bool enabled)
    {
        Visible = enabled;
        walls.CollisionLayer = enabled ? WallLayer : 0;
        if (enabled)
        {
            openTime = 0;
            lid.RotationDegrees = new(-68, 0, 0);
        }
    }

    public void Advance(float delta)
    {
        if (openTime >= .7f) return;
        openTime += delta;
        lid.RotationDegrees = new(Mathf.Lerp(-68, -117, Mathf.SmoothStep(0, 1, openTime/.7f)), 0, 0);
    }

    void Sign(Node3D parent, string words, Vector3 p, int size, float pixelSize, string color)
    {
        parent.AddChild(new Label3D
        {
            Text = words, Font = font, FontSize = size, PixelSize = pixelSize,
            Position = p, Modulate = new Color(color), OutlineSize = 0,
            DoubleSided = false
        });
    }

    static void Blossom(Toy.Sculptor mesh, Vector3 p, float r, string tint)
    {
        for (int j = 0; j < 5; j++)
        {
            float a = Mathf.Tau*j/5;
            var offset = new Vector3(Mathf.Sin(a), Mathf.Cos(a)*.82f, -Mathf.Cos(a)*.58f);
            mesh.Ball(tint, p+offset*r*.57f, Vector3.One*r*.5f);
        }
        mesh.Ball(Brass, p+new Vector3(0,.23f,.31f)*r, Vector3.One*r*.32f);
    }

    void BuildRoom(Toy.Sculptor room)
    {
        // Walnut floor and a woven carpet with a stepped double border.
        room.Block("512332",new(0,-1.72f,0),new(35,.18f,34),.05f);
        for (int i = -10; i <= 14; i++)
            room.Block(i%2 == 0 ? "ae5943" : "b86047",new(0,-1.48f,i*1.55f),new(33,.09f,.778f),.028f);
        room.Block("78162e",new(0,-1.34f,0),new(9.34f,.07f,8.13f),.064f);
        room.Block("ac1d33",new(0,-1.27f,0),new(8.74f,.033f,7.54f),.031f);
        foreach (int s in new[] { -1, 1 })
        {
            for (int i = 0; i < 3; i++)
            {
                float inset = i*.33f;
                room.Block(Gold,new(0,-1.225f,s*(8-inset)),new(9.18f-inset,.016f,.039f),.014f);
                room.Block(Gold,new(s*(9.18f-inset),-1.225f,0),new(.039f,.016f,8-inset),.014f);
            }
            for (int i = -10; i <= 10; i++)
            {
                room.Block("ed954d",new(i*.79f,-1.222f,s*7.675f),new(.126f,.02f,.126f),.017f,45);
                room.Block("731c31",new(i*.79f,-1.196f,s*7.675f),new(.056f,.013f,.056f),.011f,45);
            }
            for (int i = -8; i <= 8; i++)
                room.Block("efac60",new(s*8.85f,-1.223f,i*.81f),new(.14f,.024f,.14f),.02f,45);
        }

        room.Block("8c1c30", new(0,6,-12.33f),new(32,8,.24f),.11f);
        room.Block(DarkWood,new(0,-.48f,-11.93f),new(32,.92f,.27f),.09f);
        room.Block(Gold,new(0,.49f,-11.72f),new(32,.055f,.078f),.05f);
        room.Block(DarkWood,new(0,7.66f,-11.68f),new(32,.26f,.47f),.12f);
        room.Block(Gold,new(0,7.49f,-11.19f),new(32,.04f,.049f),.036f);
        room.Block("681528",new(0,6.52f,-9.02f),new(32,.21f,.87f),.13f);
        room.Block(Gold,new(0,6.47f,-8.15f),new(32,.044f,.049f),.035f);
        // Moon window, carved lattice, dark blue evening sky.
        var moon = new Vector3(0,2.73f,-11.62f);
        room.Ball("15304a",moon,new(3.35f,3.35f,.18f));
        room.Ball("ffe5a0",moon+new Vector3(.89f,.40f,.20f),new(1.13f,1.13f,.09f));
        for (int i = -7; i <= 7; i++)
        {
            float x = i*.368f;
            float height = .62f+.28f*Mathf.Cos(i*1.73f);
            room.Ball("22425a",moon+new Vector3(x,-1.06f,.257f),new(.53f,height,.043f));
        }
        room.Hoop(DarkWood,moon,3.38f,.24f,90);
        room.Hoop(Gold,moon+Vector3.Back*.16f,3.22f,.064f,90);
        for (int i = -3; i <= 3; i++)
        {
            float x = i*.86f;
            float span = Mathf.Sqrt(10.3f-x*x);
            room.Block("692635",moon+new Vector3(x,0,.32f),new(.041f,span,.044f),.036f);
            room.Block("692635",moon+new Vector3(0,x,.32f),new(span,.041f,.044f),.036f);
        }
        foreach (int s in new[] { -1, 1 })
        {
            for (int i = 0; i < 6; i++)
            {
                float x = s*(5.1f+i*3);
                room.Block("65172b",new(x,3,-11.78f),new(.22f,4.8f,.24f),.10f);
                room.Block("df8542",new(x,3,-11.54f),new(.025f,4.8f,.04f),.02f);
                room.Block("ac2635",new(x+s*1.49f,3,-11.93f),new(1.18f,2.43f,.14f),.126f);
            }
            for (int column = 0; column < 4; column++)
            {
                float x = s*(5.64f+column*1.02f);
                room.Block("431721",new(x,3.48f,-11.49f),new(.501f,2.77f,.098f),.05f);
                room.Block("ffdc99",new(x,3.48f,-11.372f),new(.434f,2.64f,.035f),.026f);
                room.Block("542027",new(x,3.48f,-11.315f),new(.026f,2.69f,.033f),.02f);
                for (int row = 0; row < 8; row++)
                    room.Block("62242a",new(x,1.29f+row*.645f,-11.301f),new(.471f,.029f,.04f),.018f);
            }
            room.Block("eeb35c",new(s*4.17f,2.61f,-11.27f),new(.51f,2.45f,.071f),.057f);
            room.Block("c3152b",new(s*4.17f,2.61f,-11.16f),new(.455f,2.39f,.065f),.054f);
            Sign(this,s < 0 ? "迎\n春\n接\n福" : "岁\n岁\n平\n安",new(s*4.17f,2.61f,-11.075f),68,.009f,"ffe8a9");
            Lantern(room,new(s*6.02f,3.52f,-9.55f),1.20f);
            Lantern(room,new(s*8.15f,2.82f,-8.33f),.78f);
            SideTable(room,s);
            AddChild(new OmniLight3D
            {
                Position = new(s*5.9f,3.7f,-8.45f), LightColor = new Color("ff8c43"),
                LightEnergy = 3.2f, OmniRange = 7, OmniAttenuation = 1.3f
            });
        }
    }

    static void Lantern(Toy.Sculptor room, Vector3 p, float scale)
    {
        room.Stem(Gold,p,new(p.X,6.5f,p.Z),.037f);
        room.Turn("ed2331",p,(0,-.79f*scale),(.43f*scale,-.74f*scale),(.74f*scale,-.55f*scale),
            (.91f*scale,-.255f*scale),(.938f*scale,0),(.91f*scale,.255f*scale),
            (.74f*scale,.55f*scale),(.43f*scale,.74f*scale),(0,.79f*scale));
        for (int j = -5; j <= 5; j++)
        {
            float y = j*.112f;
            float r = .94f*Mathf.Sqrt(1-y*y*1.38f);
            room.Hoop("b71b25",p+Vector3.Up*y*scale,r*scale,.015f*scale);
        }
        foreach (int s in new[] { -1,1 })
        {
            room.Hoop(Brass,p+Vector3.Up*(s*.546f*scale),.745f*scale,.027f*scale);
            var cap = p+Vector3.Up*(s*.747f*scale);
            room.Stem(Gold,cap-Vector3.Up*.085f*scale,cap+Vector3.Up*.085f*scale,.46f*scale);
            room.Hoop(Brass,cap,.465f*scale,.039f*scale);
        }
        room.Ball("45c6ae",p-Vector3.Up*.912f*scale,Vector3.One*.121f*scale);
        for (int j = -2; j <= 2; j++)
            room.Ball(j%2 == 0 ? "ff9939" : Gold,p+new Vector3(j*.053f,-1.28f,0)*scale,
                new Vector3(.053f,.286f,.065f)*scale,taper:-.42f);
    }

    static void SideTable(Toy.Sculptor room, int side)
    {
        var p = new Vector3(side*9.7f,.12f,-4.55f);
        room.Block(DarkWood,p,new(1.13f,.18f,.91f),.131f);
        room.Block(Gold,p+Vector3.Up*.07f,new(1.145f,.033f,.923f),.031f);
        foreach (int x in new[] { -1,1 })
        foreach (int z in new[] { -1,1 })
            room.Block(DarkWood,p+new Vector3(x*.82f,-.78f,z*.62f),new(.107f,.79f,.11f),.076f);
        room.Turn("238b83",p,(0,.18f),(.36f,.18f),(.51f,.56f),(.46f,.91f),(.24f,1.1f),(.275f,1.26f),(0,1.26f));
        room.Hoop(Brass,p+Vector3.Up*1.25f,.26f,.044f);
        room.Hoop(Brass,p+Vector3.Up*.39f,.46f,.029f);
        for (int i = -2; i <= 2; i++)
        {
            var tip = p+new Vector3(i*.42f,2.89f-.29f*Mathf.Abs(i),i*.15f);
            var foot = p+Vector3.Up*1.22f;
            room.Stem("6f2730",foot,tip,.037f);
            Blossom(room,tip,.24f,i%2 == 0 ? "ff8386" : "ffbdab");
            Blossom(room,foot.Lerp(tip,.66f),.16f,"fb6072");
        }
    }

    void BuildBox(Toy.Sculptor room)
    {
        const float extra = RimY - 1.47f, half = extra / 2;
        const float k = BoxScale;
        room.Block(DarkWood,new(0,-.94f,0),new(7.14f*k,.29f,5.85f*k),.18f);
        room.Block("f3cfa1",new(0,FloorY-.175f,0),new(HalfWidth,.175f,HalfDepth),.141f);
        foreach (int sign in new[] { -1,1 })
        {
            float x = sign*(HalfWidth+.25f), z = sign*(HalfDepth+.25f);
            room.Block("90172a",new(0,.22f+half,z),new(7.15f*k,1.12f+half,.25f),.126f);
            room.Block("90172a",new(x,.22f+half,0),new(.25f,1.12f+half,HalfDepth+.06f),.126f);
            room.Block("c5312e",new(0,.28f+half,z+sign*.237f),new(6.87f*k,.78f+half,.062f),.06f);
            for (int j = 0; j < 3; j++)
            {
                string color = j == 1 ? "81132a" : j == 0 ? "c78832" : "ffcf64";
                float y = RimY-.34f+j*.132f;
                room.Block(color,new(0,y,z),new(7.17f*k,.079f,.254f),.073f);
                room.Block(color,new(x,y,0),new(.254f,.079f,HalfDepth+.045f),.073f);
            }
            room.Block("b62b2a",new(0,RimY,z),new(7f*k,.028f,.133f),.026f);
            room.Block("b62b2a",new(x,RimY,0),new(.133f,.028f,HalfDepth),.026f);
            room.Block(Gold,new(0,-.61f,z+sign*.247f),new(7.09f*k,.07f,.071f),.061f);
            foreach (int s in new[] { -1,1 })
            {
                room.Block(Gold,new(s*6.77f*k,.29f+half,z+sign*.27f),new(.34f,1.04f+half,.083f),.082f);
                room.Block(Gold,new(s*6.75f*k,1.48f+extra,z),new(.413f,.079f,.28f),.068f);
                room.Ball(Brass,new(s*6.75f*k,1.557f+extra,z),new(.111f,.046f,.111f));
            }
            for (int i = -5; i <= 5; i++)
                room.Ball(Brass,new(i*1.05f*k,.81f+extra,z+sign*.32f),new(.087f,.087f,.05f));
            var clasp = new Vector3(sign*2.53f*k,.26f+half,HalfDepth+.59f);
            room.Block(Gold,clasp,new(.39f,.58f,.094f),.091f);
            room.Block("7f2826",clasp+Vector3.Back*.093f,new(.27f,.38f,.042f),.04f);
            room.Hoop(Brass,clasp+Vector3.Back*.175f,.227f,.064f,90);
            room.Ball(Gold,clasp+new Vector3(0,.23f,.175f),new(.148f,.12f,.125f));
        }
        room.Ball(Gold,new(0,.26f+half,HalfDepth+.58f),new(.77f,.77f,.15f));
        Sign(this,"福",new(0,.26f+half,HalfDepth+.75f),65,.016f,"962536");

        lid.Position = new(0,1.40f+extra,-HalfDepth-.23f);
        AddChild(lid);
        var panel = new Toy.Sculptor();
        panel.Block(DarkWood,new(0,0,1.42f*k),new(7.14f*k,.20f,1.47f*k),.185f);
        panel.Block(Gold,new(0,-.18f,1.42f*k),new(7.02f*k,.074f,1.34f*k),.071f);
        panel.Block("a51630",new(0,-.25f,1.42f*k),new(6.94f*k,.067f,1.255f*k),.065f);
        panel.Block("c32132",new(0,-.314f,1.42f*k),new(6.73f*k,.036f,1.07f*k),.034f);
        foreach (int sign in new[] { -1,1 })
        {
            panel.Block(Gold,new(0,-.36f,(1.42f+sign*1.074f)*k),new(6.74f*k,.022f,.023f),.019f);
            panel.Block(Gold,new(sign*6.72f*k,-.36f,1.42f*k),new(.025f,.022f,1.07f*k),.018f);
            var branch = new Vector3(sign*6.64f*k,-.38f,.47f*k);
            var tip = new Vector3(sign*2.22f*k,-.39f,2.17f*k);
            panel.Stem("762334",branch,tip,.049f);
            for (int i = 0; i < 6; i++)
            {
                var root = branch.Lerp(tip,.13f+i*.15f);
                var end = root+new Vector3(-sign*.25f*k,0,(i%2 == 0 ? .57f : -.34f)*k);
                panel.Stem("802233",root,end,.035f);
                float size = i%2 == 0 ? .155f : .105f;
                for (int j = 0; j < 5; j++)
                {
                    var petal = Vector3.Back.Rotated(Vector3.Up,j*Mathf.Tau/5);
                    panel.Ball(i%2 == 0 ? "ffb290" : "ffdb98",end+petal*size,Vector3.One*size*.84f);
                }
                panel.Ball(Gold,end-Vector3.Up*.072f,Vector3.One*size*.61f);
            }
        }
        panel.Hoop(Brass,new(0,-.385f,1.42f*k),.945f*k,.045f);
        panel.Hoop(Gold,new(0,-.385f,1.42f*k),.85f*k,.019f);
        lid.AddChild(new MeshInstance3D { Mesh = panel.BakeMesh(-2) });
        var seal = new Node3D { Position = new(0,-.451f,1.42f*k), RotationDegrees = new(90,0,0) };
        lid.AddChild(seal);
        Sign(seal,"福",Vector3.Zero,96,.015f,"ffda83");
    }
}
