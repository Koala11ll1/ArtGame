using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Siege;

/// <summary>
/// The fixed benchmark of a siege, 20 against 20 on seed 2024: in the throne room, on the whole castle, and while it falls.
/// Run: -- --siege attack --siege-map palace --benchmark FILE [--quality low|medium|high]
/// </summary>
public partial class SiegeGame
{
    private async Task Measure(string file)
    {
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        var lines = new List<string> { $"Siege: {_m.World.Id}, {_m.Fighters.Count} fighters" };
        var throne = _m.World.Throne.ToGd() + Vector3.Up * 1.7f;
        _gun.Position = Hip;

        async Task Scene(string name, double seconds, Func<double, (Vector3 From, Vector3 To)> eye, Action? start = null)
        {
            var frames = new List<double>();
            bool skip = false;
            double clock = -1.5, cpu = 0, gpu = 0, calls = 0, triangles = 0;
            while (clock < seconds)
            {
                var (from, to) = eye(Math.Max(0, clock) / seconds);
                _cam.LookAtFromPosition(_world.ToGlobal(from), _world.ToGlobal(to));
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                double dt = GetProcessDeltaTime();
                bool before = clock < 0;
                clock += dt;
                if (clock < 0) continue;
                if (skip) { skip = false; continue; }
                // Hundreds of blocks at one blow happen only here, so the frame that breaks them does not count
                if (before) { start?.Invoke(); skip = start != null; continue; }
                frames.Add(dt);
                cpu += RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu();
                gpu += RenderingServer.ViewportGetMeasuredRenderTimeGpu(view);
                calls = Math.Max(calls, Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame));
                triangles = Math.Max(triangles, Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame));
            }
            var r = Benchmark.Summary(frames);
            int n = frames.Count;
            lines.Add(FormattableString.Invariant($"{name,-9} average {r.Average:0} FPS, 1% low {r.OnePercentLow:0}, slowest {r.WorstMs:0.0} ms | graphics card {gpu / n:0.0} ms, drawing on the processor {cpu / n:0.0} ms | up to {calls:0} draw calls, {triangles / 1e6:0.00} M triangles"));
        }
        void Fall(double from, double to)
        {
            var w = _m.World;
            for (int i = 0; i < w.Blocks.Count; i++)
                if (w.Blocks[i] is { Strength: > 0 } b && b.Min.Y < 0.05 && b.Middle.Z < from && b.Middle.Z >= to && w.Stands(i)) w.Damage(i, 1e6);
        }

        (Vector3, Vector3) Around(double t) => (throne + new Vector3(0, 0, 9), throne + new Vector3(Mathf.Sin((float)t * Mathf.Tau) * 10, 1, 9 - Mathf.Cos((float)t * Mathf.Tau) * 10));
        await Scene("Hall", 8, Around);
        await Scene("Castle", 8, t => (new Vector3(38 - 76 * (float)t, 26, 90), new Vector3(0, 5, 0)));
        await Scene("Front", 5, _ => (new Vector3(14, 6, 70), new Vector3(0, 5, 15)), () => Fall(60, 8));
        await Scene("All of it", 5, _ => (new Vector3(38, 26, 70), new Vector3(0, 5, 0)), () => Fall(60, -60));
        Benchmark.Save(this, file, _app.Cli.Graphics, lines);
        GetTree().Quit();
    }
}
