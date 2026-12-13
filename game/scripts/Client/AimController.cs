using Artillery.Core;
using Godot;
using NightArtillery.Server;

namespace NightArtillery.Client;

/// <summary>
/// Local aiming state (azimuth, distance) and its 3D feedback: trajectory arc and impact ring.
/// The arc ignores wind — compensating for it is the player's job.
/// </summary>
public partial class AimController : Node3D
{
    public double Azimuth;
    public double Distance = 600;
    public Vec3 PredictedImpact { get; private set; }
    public bool ShowGuides = true;

    private MatchHost _host = null!;
    private int _playerId;
    private MeshInstance3D _arc = null!;
    private ImmediateMesh _arcMesh = new();
    private MeshInstance3D _ring = null!;
    private MeshInstance3D _ringInner = null!;
    private double _lastAz = double.NaN, _lastDist, _lastRange;
    private int _lastSpot = -1;

    public static AimController Create(MatchHost host, int playerId)
    {
        var a = new AimController { _host = host, _playerId = playerId, Name = "Aim" };
        var arcMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://assets/shaders/trail.gdshader") };
        arcMat.SetShaderParameter("color", new Color(1f, 0.85f, 0.45f));
        arcMat.SetShaderParameter("intensity", 0.9f);
        a._arc = new MeshInstance3D { Mesh = a._arcMesh, MaterialOverride = arcMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        a.AddChild(a._arc);
        a._ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.96f, OuterRadius = 1.0f, Rings = 64, RingSegments = 4 },
            MaterialOverride = Materials.Fx(new Color(1f, 0.45f, 0.2f), 3f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        a.AddChild(a._ring);
        a._ringInner = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1.0f, Rings = 32, RingSegments = 4 },
            MaterialOverride = Materials.Fx(new Color(1f, 0.85f, 0.5f), 3f),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        a.AddChild(a._ringInner);
        return a;
    }

    private PlayerState Me => _host.Match.Player(_playerId);

    public void Clamp()
    {
        Distance = Mathf.Clamp(Distance, Balance.MinFireDistance, Me.Stats.Range);
        Azimuth %= Mathf.Tau;
        if (Azimuth < 0) Azimuth += Mathf.Tau;
    }

    public void AimAt(Vec2 point)
    {
        var spot = _host.Match.SpotOf(Me).Position;
        var from = new Vec2(spot.X, spot.Z);
        Azimuth = Ballistics.AzimuthTo(from, point);
        Distance = (point - from).Length;
        Clamp();
    }

    public FireResult Fire() => _host.Match.Fire(_playerId, Azimuth, Distance);

    public float Pitch => (float)Ballistics.PitchFor(Distance, Me.Stats.LaunchSpeed);

    public override void _Process(double delta)
    {
        Clamp();
        var me = Me;
        var camRig = GetViewport().GetCamera3D() as CameraRig;
        bool show = me.Alive && ShowGuides && (camRig == null || camRig.Mode != CameraMode.Free);
        _arc.Visible = _ring.Visible = _ringInner.Visible = show;
        if (!me.Alive) return;
        var stats = me.Stats;
        if (Azimuth == _lastAz && Distance == _lastDist && stats.Range == _lastRange && me.SpotIndex == _lastSpot) return;
        _lastAz = Azimuth; _lastDist = Distance; _lastRange = stats.Range; _lastSpot = me.SpotIndex;

        var match = _host.Match;
        double v = stats.LaunchSpeed;
        double pitch = Ballistics.PitchFor(Distance, v);
        var sim = new ShellSim(match.MuzzleOf(me), Ballistics.Direction(Azimuth, pitch) * v, new Vec2(0, 0));
        _arcMesh.ClearSurfaces();
        _arcMesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        int i = 0;
        var cam = GetViewport().GetCamera3D();
        var eye = cam?.GlobalPosition ?? Vector3.Zero;
        Vector3 prev = sim.Position.ToGd();
        while (true)
        {
            bool landed = sim.Step(match.Terrain());
            if (i++ % 3 == 0 || landed)
            {
                var p = sim.Position.ToGd();
                var dir = (p - prev).Normalized();
                var side = dir.Cross(eye - p).Normalized() * 0.35f;
                float a = 0.25f + 0.55f * Mathf.Clamp(i / 120f, 0, 1);
                _arcMesh.SurfaceSetColor(new Color(1, 1, 1, a));
                _arcMesh.SurfaceSetUV(new Vector2(0, 0));
                _arcMesh.SurfaceAddVertex(p - side);
                _arcMesh.SurfaceSetColor(new Color(1, 1, 1, a));
                _arcMesh.SurfaceSetUV(new Vector2(0, 1));
                _arcMesh.SurfaceAddVertex(p + side);
                prev = p;
            }
            if (landed) break;
        }
        _arcMesh.SurfaceEnd();

        PredictedImpact = sim.Position;
        var hp = PredictedImpact.ToGd();
        float r = (float)stats.BlastRadius;
        _ring.Position = hp + Vector3.Up * 0.6f;
        _ring.Scale = new Vector3(r, 2, r);
        _ringInner.Position = hp + Vector3.Up * 0.6f;
        _ringInner.Scale = new Vector3(3, 2, 3);
    }
}

public static class MatchExt
{
    public static ITerrain Terrain(this MatchState m) => m.Map.Terrain;
}
