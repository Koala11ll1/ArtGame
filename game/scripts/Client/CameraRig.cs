using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

public enum CameraMode { Weapon, Shell, Free }

/// <summary>Camera behind the weapon, chase camera for the shell, or a free (scripted) camera.</summary>
public partial class CameraRig : Camera3D
{
    public CameraMode Mode = CameraMode.Weapon;
    public float LookPitch = Mathf.DegToRad(-17);
    public float Distance = 8.5f;
    public float Height = 10.5f;
    private float _shake;
    private Vector3 _smoothPos;
    private bool _init;
    private double _shellHold;
    private Vector3 _lastShellPos;
    private Vector3 _lastShellVel;
    private Transform3D _freeBase;

    /// <summary>Scripted camera placement; shake is applied around this pose instead of accumulating.</summary>
    public void SetFree(Vector3 from, Vector3 lookAt)
    {
        Mode = CameraMode.Free;
        _freeBase = new Transform3D(Basis.Identity, from).LookingAt(lookAt, Vector3.Up);
        GlobalTransform = _freeBase;
    }

    public Battlefield Field = null!;
    public System.Func<(Vector3 basePos, float azimuth)> WeaponPose = null!;

    public void Shake(float amount) => _shake = Mathf.Max(_shake, amount);

    public override void _Ready()
    {
        Fov = 62;
        Near = 0.2f;
        Far = 9000;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        Vector3 targetPos;
        Vector3 lookAt;

        switch (Mode)
        {
            case CameraMode.Shell:
            {
                var s = Field.LatestOwnShell();
                if (s != null)
                {
                    _lastShellPos = s.Sim.Position.ToGd();
                    _lastShellVel = s.Sim.Velocity.ToGd();
                    _shellHold = 2.0;
                }
                else
                {
                    _shellHold -= delta;
                    if (_shellHold <= 0) { Mode = CameraMode.Weapon; goto default; }
                }
                var dir = _lastShellVel.LengthSquared() > 1 ? _lastShellVel.Normalized() : Vector3.Forward;
                var flat = new Vector3(dir.X, 0, dir.Z).Normalized();
                targetPos = _lastShellPos - flat * 32 + Vector3.Up * 9;
                lookAt = _lastShellPos + dir * 10;
                _smoothPos = s == null ? _smoothPos : targetPos;
                break;
            }
            case CameraMode.Free:
                GlobalTransform = _freeBase;
                ApplyShake(dt);
                return;
            default:
            {
                var (basePos, az) = WeaponPose();
                var fwd = new Vector3(Mathf.Sin(az), 0, -Mathf.Cos(az));
                targetPos = basePos - fwd * Distance + Vector3.Up * Height;
                var lookDir = (fwd * Mathf.Cos(LookPitch) + Vector3.Up * Mathf.Sin(LookPitch)).Normalized();
                lookAt = targetPos + lookDir * 50;
                if (!_init) { _smoothPos = targetPos; _init = true; }
                _smoothPos = _smoothPos.Lerp(targetPos, 1 - Mathf.Exp(-dt * 12));
                break;
            }
        }

        GlobalPosition = Mode == CameraMode.Shell ? targetPos : _smoothPos;
        LookAt(lookAt, Vector3.Up);
        ApplyShake(dt);
    }

    private void ApplyShake(float dt)
    {
        if (_shake <= 0.001f) return;
        float t = Time.GetTicksMsec() / 1000f;
        var off = new Vector3(Mathf.Sin(t * 47), Mathf.Sin(t * 53 + 1), 0) * _shake * 0.35f;
        GlobalPosition += GlobalTransform.Basis * off;
        RotateObjectLocal(Vector3.Forward, Mathf.Sin(t * 41) * _shake * 0.02f);
        _shake *= Mathf.Exp(-dt * 5f);
    }
}
