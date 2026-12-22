using System;
using Godot;

namespace NightArtillery.Client;

/// <summary>
/// Photo mode: the HUD is hidden and a free camera flies from where the game camera was. Mouse looks, WASD moves,
/// Q and E go down and up, Shift is faster, F12 saves a picture, P or Esc goes back.
/// Offline the match pauses; online it goes on.
/// </summary>
public partial class PhotoCamera : Camera3D
{
    private CanvasLayer _ui = null!;
    private Camera3D _before = null!;
    private Action _closed = null!;
    private bool _pauses;

    public static PhotoCamera Create(CanvasLayer ui, Camera3D before, bool pauses, Action closed) =>
        new() { Name = "Photo", _ui = ui, _before = before, _pauses = pauses, _closed = closed, ProcessMode = ProcessModeEnum.Always };

    public override void _Ready()
    {
        GlobalTransform = _before.GlobalTransform;
        Fov = _before.Fov;
        Near = _before.Near;
        Far = _before.Far;
        MakeCurrent();
        _ui.Visible = false;
        if (_pauses) GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public void Close()
    {
        _ui.Visible = true;
        if (_pauses) GetTree().Paused = false;
        _before.MakeCurrent();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _closed();
        QueueFree();
    }

    public override void _Process(double delta)
    {
        var move = Vector3.Zero;
        if (Controls.Down(Act.Forward)) move -= Basis.Z;
        if (Controls.Down(Act.Back)) move += Basis.Z;
        if (Controls.Down(Act.Left)) move -= Basis.X;
        if (Controls.Down(Act.Right)) move += Basis.X;
        if (Input.IsPhysicalKeyPressed(Key.E)) move += Vector3.Up;
        if (Input.IsPhysicalKeyPressed(Key.Q)) move -= Vector3.Up;
        Position += move.Normalized() * (float)delta * (Controls.Down(Act.Fast) ? 80f : 15f);
    }

    // _Input, not _UnhandledInput: nothing else may act on keys or the mouse while the photo is being framed.
    public override void _Input(InputEvent e)
    {
        if (e is InputEventMouseMotion m)
            Rotation = new Vector3(Mathf.Clamp(Rotation.X - m.Relative.Y * 0.003f, -1.5f, 1.5f), Rotation.Y - m.Relative.X * 0.003f, 0);
        else if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } || Controls.Pressed(e, ActGroup.Gun) == Act.Photo) Close();
        else if (Controls.Pressed(e, ActGroup.Gun) == Act.Screenshot) Save();
        GetViewport().SetInputAsHandled();
    }

    private void Save()
    {
        DirAccess.MakeDirRecursiveAbsolute("user://screenshots");
        string path = $"user://screenshots/{DateTime.Now:yyyyMMdd-HHmmss-fff}.png";
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print($"Saved {ProjectSettings.GlobalizePath(path)}");
    }
}
