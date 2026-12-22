using System;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Audio;

/// <summary>
/// Turns match events into sound: gun reports, explosions near and far (delayed by the speed of sound),
/// builders' hammers, reload and incoming-fire cues, and the night ambience.
/// Unrevealed enemy guns are heard from the centre of their map circle, never from the exact base.
/// </summary>
public partial class MatchAudio : Node3D
{
    private MatchState _m = null!;
    private Battlefield _field = null!;
    private int _me;
    private Ambience _ambience = null!;
    private bool _wasReady = true, _wasUnderFire;
    private double[] _hammerIn = Array.Empty<double>();
    private readonly Random _rng = new(5);

    public static MatchAudio Create(MatchState m, Battlefield field, int me)
    {
        var a = new MatchAudio { Name = "Audio", _m = m, _field = field, _me = me };
        a._hammerIn = new double[m.Players.Count];
        return a;
    }

    public override void _Ready()
    {
        _ambience = new Ambience();
        AddChild(_ambience);
    }

    private Vector3 Listener => GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;

    private float DelayTo(Vector3 p) => Listener.DistanceTo(p) / Sfx.SpeedOfSound;

    /// <summary>Where a player's gun is heard from: the real base once it is known, otherwise the middle of its circle.</summary>
    private Vector3 SoundPosOf(int playerId)
    {
        var spot = _m.SpotOf(_m.Player(playerId));
        if (_field.IsVisibleToLocal(playerId)) return spot.Position.ToGd() + Vector3.Up * 3;
        var c = spot.CircleCenter;
        return new Vector3((float)c.X, (float)_m.Map.Terrain.HeightAt(c.X, c.Z) + 3, (float)c.Z);
    }

    public void OnEvent(GameEvent e)
    {
        switch (e)
        {
            case ShotFired shot:
            {
                var pos = SoundPosOf(shot.ShooterId);
                float delay = DelayTo(pos);
                if (shot.Weapon == WeaponId.RocketLauncher)
                {
                    for (int i = 0; i < shot.ShellCount; i++)
                        Sfx.At(this, SoundBank.Rocket, pos, unitSize: 45, db: -2, delay: delay + (float)(i * shot.SalvoInterval), pitchJitter: 0.1f);
                }
                else
                {
                    var (name, unit) = shot.Weapon switch
                    {
                        WeaponId.Howitzer152 => (SoundBank.FireHowitzer, 110f),
                        WeaponId.Mortar120 => (SoundBank.FireHeavy, 70f),
                        _ => (SoundBank.FireMortar, 45f),
                    };
                    Sfx.At(this, name, pos, unit, db: shot.ShooterId == _me ? 4 : -2, delay: delay);
                }
                break;
            }
            case ShellIntercepted burst:
            {
                var pos = burst.Position.ToGd();
                Sfx.At(this, SoundBank.BoomNear, pos, 36, delay: DelayTo(pos) + Models.AirDefenseRig.BurstDelay, pitchJitter: .12f);
                break;
            }
            case ShellImpact hit:
            {
                var pos = hit.Position.ToGd();
                float d = Listener.DistanceTo(pos);
                float unit = 55f * (float)hit.BlastRadius / 30f;
                Sfx.At(this, d < 450 ? SoundBank.BoomNear : SoundBank.BoomFar, pos, unit, delay: d / Sfx.SpeedOfSound, pitchJitter: 0.1f);
                break;
            }
            case BaseDestroyed d:
            {
                var pos = SoundPosOf(d.TargetId);
                Sfx.At(this, SoundBank.BoomBig, pos, unitSize: 160, db: 2, delay: DelayTo(pos) + 0.1f, pitchJitter: 0.04f);
                break;
            }
            case LoadStepped l when l.PlayerId == _me:
                if (l.Stage > 0) Sfx.Ui(SoundBank.Load, -2, 0.85f + 0.12f * l.Stage);
                else Sfx.Ui(SoundBank.UiDeny, -4);
                break;
            case FireStarted f when f.PlayerId == _me:
                Sfx.Ui(SoundBank.Alarm, -5);
                break;
            case WaveStarted:
                Sfx.Ui(SoundBank.Alarm, -5);
                Sfx.Ui(SoundBank.Horn, -4);
                break;
            case MatchEnded end:
                Sfx.Ui(end.WinnerId >= 0 && _m.AreAllies(end.WinnerId, _me) ? SoundBank.Victory : SoundBank.Defeat, -3);
                break;
            case SquadSpotted s when s.PlayerId == _me:
                Sfx.Ui(SoundBank.Horn, -8, 1.3f);
                break;
            case SquadHurt { ByGuards: false } h when h.AttackerId == _me:
                Sfx.Ui(SoundBank.HitConfirm, -6);
                break;
            case BaseDamaged dmg when dmg.AttackerId == _me && dmg.TargetId != _me:
                Sfx.Ui(SoundBank.HitConfirm, -6);
                break;
        }
    }

    public override void _Process(double delta)
    {
        var me = _m.Player(_me);

        bool ready = me.Alive && me.ReloadProgress >= 1 && !_m.IsOver;
        if (ready && !_wasReady) Sfx.Ui(SoundBank.Ready, -7, 0.95f + 0.1f * (float)_rng.NextDouble());
        _wasReady = ready;

        bool underFire = _m.IsUnderFire(_me);
        if (underFire && !_wasUnderFire) Sfx.Ui(SoundBank.Alarm, -5);
        _wasUnderFire = underFire;

        var w = _m.CurrentWind;
        _ambience.Strength = (float)Math.Clamp((Math.Sqrt(w.X * w.X + w.Z * w.Z) - Balance.WindMin) / (Balance.WindMax - Balance.WindMin), 0, 1);

        // Builders hammering, only for bases close enough to hear
        var ear = Listener;
        foreach (var p in _m.Players)
        {
            var act = _m.ActivityOf(p.Id);
            if (!p.Alive || (act != BuilderActivity.Building && act != BuilderActivity.Repairing) || !_field.IsVisibleToLocal(p.Id)) continue;
            var basePos = _field.BaseOf(p.Id).GlobalPosition;
            if (basePos.DistanceTo(ear) > 220) continue;
            _hammerIn[p.Id] -= delta;
            if (_hammerIn[p.Id] > 0) continue;
            _hammerIn[p.Id] = (0.3 + 0.6 * _rng.NextDouble()) / Math.Max(1, p.Builders * 0.7);
            var off = new Vector3((float)(_rng.NextDouble() * 30 - 15), 2, (float)(_rng.NextDouble() * 30 - 15));
            Sfx.At(this, SoundBank.Hammer, basePos + off, unitSize: 5, db: -6, pitchJitter: 0.12f, maxDistance: 250);
        }
    }
}
