using System;
using System.Collections.Generic;
using System.Linq;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client;

/// <summary>
/// Fixed benchmark: a match with nine bots on seed 2024, the camera turning slowly around the gun. After a warm-up
/// it measures frame times for a minute and writes average FPS, the 1% low and the slowest frame to a text file,
/// then quits. Run: NightArtillery.exe -- --benchmark [file] [--quality low|medium|high]
/// </summary>
public partial class Benchmark : Node
{
    public const double WarmUp = 5, Length = 60;

    private Main _main = null!;
    private string _file = "";
    private GraphicsOptions _graphics = null!;
    private double _clock;
    private readonly List<double> _frames = new(8000);

    public static Benchmark Create(Main main, string file, GraphicsOptions graphics) =>
        new() { Name = "Benchmark", _main = main, _file = file, _graphics = graphics };

    public override void _Process(double delta)
    {
        _clock += delta;
        // Turn the gun once around in a minute so every side of the map is drawn
        var home = _main.Host.Match.SpotOf(_main.Host.Match.Player(_main.LocalId)).Position;
        double a = _clock / Length * Math.Tau;
        _main.Aim.AimAt(new Vec2(home.X + Math.Cos(a) * 800, home.Z + Math.Sin(a) * 800));
        if (_clock < WarmUp) return;
        _frames.Add(delta);
        if (_clock < WarmUp + Length) return;
        Finish();
        SetProcess(false);
    }

    private void Finish()
    {
        var r = Summary(_frames);
        Save(this, _file, _graphics,
        [
            $"Frames: {_frames.Count} in {Length:0} s",
            $"Average FPS: {r.Average:0.0}",
            $"1% low FPS: {r.OnePercentLow:0.0}",
            $"Slowest frame: {r.WorstMs:0.0} ms",
        ]);
        GetTree().Quit();
    }

    /// <summary>Writes what was measured, under what it was measured on.</summary>
    public static void Save(Node on, string file, GraphicsOptions graphics, IEnumerable<string> lines)
    {
        var size = on.GetViewport().GetVisibleRect().Size;
        string text = string.Join('\n', new[]
        {
            $"Undershot benchmark {Updater.Current}",
            $"Quality: {graphics.Matches?.ToString() ?? "Custom"} ({graphics})",
            $"Resolution: {size.X:0} x {size.Y:0}",
            $"GPU: {RenderingServer.GetVideoAdapterName()} ({RenderingServer.GetVideoAdapterVendor()})",
            $"CPU: {OS.GetProcessorName()} ({OS.GetProcessorCount()} threads)",
            $"OS: {OS.GetName()} {OS.GetVersion()}",
        }.Concat(lines).Append(""));
        GD.Print(text);
        using (var f = FileAccess.Open(file, FileAccess.ModeFlags.Write))
        {
            if (f != null) f.StoreString(text);
            else GD.PushError($"Benchmark: could not write {file}: {FileAccess.GetOpenError()}");
        }
        GD.Print($"Benchmark written to {ProjectSettings.GlobalizePath(file)}");
    }

    /// <summary>Average FPS over all frames, FPS of the slowest 1% of frames taken together, slowest frame in ms.</summary>
    public static (double Average, double OnePercentLow, double WorstMs) Summary(IReadOnlyList<double> frames)
    {
        if (frames.Count == 0) return (0, 0, 0);
        double total = frames.Sum();
        var slow = frames.OrderByDescending(d => d).Take(Math.Max(1, frames.Count / 100)).ToList();
        return (frames.Count / total, slow.Count / slow.Sum(), slow[0] * 1000);
    }
}
