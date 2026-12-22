using Godot;

namespace NightArtillery.Client.Models;

// One opaque surface per fire, including the rising sparks on High.
internal partial class Hearth : MeshInstance3D
{
    private static ArrayMesh? _plain, _sparks, _logs;

    private static ArrayMesh? _basket;
    private static QuadMesh? _halo;

    public static void Sconce(Node3D parent, Vector3 anchor, Vector3 outward)
    {
        if (_basket == null)
        {
            var b = new MeshBuilder();
            b.Tube("metal_dark", new(0, -.7f, -.3f), new(0, -.3f, 1.1f), .12f, .09f, 6);
            b.Cylinder("metal_dark", new(0, -.38f, 1.1f), .25f, .55f, .43f, 8);
            _basket = b.Build(Materials.All);
        }
        var basket = new MeshInstance3D { Mesh = _basket, Position = anchor,
            Rotation = new(0, Mathf.Atan2(outward.X, outward.Z), 0),
            VisibilityRangeEnd = 180, CastShadow = ShadowCastingSetting.Off };
        parent.AddChild(basket);
        Add(basket, new(0, .06f, 1.1f), 1.25f);
        // The shader animates these fires. Keep their broad pools static on the CPU.
        basket.AddChild(new FireLight { Position = new(0, .65f, 1.85f), OmniRange = 13,
            LightEnergy = 8, ProcessMode = ProcessModeEnum.Disabled });
    }

    public static void Add(Node3D parent, Vector3 at, float scale = 1)
    {
        _halo ??= new QuadMesh { Size = Vector2.One * 4.2f,
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/halo.gdshader") } };
        parent.AddChild(new MeshInstance3D { Mesh = _halo, Position = at + Vector3.Up * (.47f * scale),
            Scale = Vector3.One * scale, CastShadow = ShadowCastingSetting.Off, VisibilityRangeEnd = 145 });
        parent.AddChild(new Hearth
        {
            Position = at, Scale = Vector3.One * scale, Mesh = _plain ??= Flames(false),
            CastShadow = ShadowCastingSetting.Off, VisibilityRangeEnd = 170,
            CustomAabb = new Aabb(new(-1, 0, -1), new(2, 2.6f, 2)),
        });
    }

    public override void _Ready() => SetQuality(Graphics.Effects);

    public void SetQuality(GraphicsQuality quality)
    {
        Mesh = quality == GraphicsQuality.High ? _sparks ??= Flames(true) : _plain;
    }

    private static ArrayMesh Flames(bool sparks)
    {
        var b = new MeshBuilder();
        b.Cylinder("hearth", Vector3.Zero, .33f, 0, 1, 7, capTop: false);
        for (int i = 0; i < 7; i++)
        {
            var p = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / 7) * .27f;
            b.Cylinder("hearth", p, .18f, 0, .56f + .18f * Mathf.Cos(i * 2.7f), 5, capTop: false);
        }
        if (sparks)
            for (int i = 1; i <= 16; i++)
            {
                var uv = new Vector2(-i, 0);
                var side = Vector3.Right.Rotated(Vector3.Up, i * 2.4f) * .026f;
                b.Triangle("hearth", -side, side, Vector3.Up * .095f, uv, uv, uv);
            }
        return b.Build(Materials.All);
    }

    public static void Camp(Node3D parent, Vector3 at)
    {
        if (_logs == null)
        {
            var b = new MeshBuilder();
            for (int i = 0; i < 9; i++)
            {
                var dir = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Tau / 9);
                b.Sphere("stone_dark", dir * .77f, new(.24f, .22f, .24f), 4, 6);
                b.Tube("wood_dark", dir * .59f + Vector3.Up * .09f, dir * .1f + Vector3.Up * .4f, .11f, .08f, 6);
            }
            _logs = b.Build(Materials.All);
        }
        var pit = new MeshInstance3D { Mesh = _logs, Position = at, VisibilityRangeEnd = 180,
            CastShadow = ShadowCastingSetting.Off };
        parent.AddChild(pit);
        Add(pit, Vector3.Up * .22f, 1.35f);
        pit.AddChild(new FireLight { Position = Vector3.Up, OmniRange = 10, LightEnergy = 3, Accent = true });
    }
}
