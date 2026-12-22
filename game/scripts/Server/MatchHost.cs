using System;
using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Server;

/// <summary>
/// Thin Godot wrapper around the authoritative <see cref="MatchState"/>. Offline it runs inside the
/// client process; in the online build the same node runs on the headless server.
/// </summary>
public partial class MatchHost : Node
{
    public MatchState Match { get; private set; } = null!;
    public bool AutoRun { get; set; } = true;

    /// <summary>Raised for every event produced by the match, in order.</summary>
    public event Action<GameEvent>? EventRaised;

    public static MatchHost Create(ulong seed, IReadOnlyList<PlayerSlot> slots, MapStyle style = default, BotSkill botSkill = BotSkill.Normal,
        GameMode mode = GameMode.Battle)
    {
        var host = new MatchHost { Name = "MatchHost" };
        host.Match = new MatchState(seed, slots, style, botSkill, mode);
        host.Match.Map.PreparePaths();
        return host;
    }

    /// <summary>Shows a match owned by someone else (the replica of a networked client).</summary>
    public static MatchHost Wrap(MatchState match) => new() { Name = "MatchHost", Match = match };

    public override void _PhysicsProcess(double delta)
    {
        if (AutoRun) Step();
    }

    /// <summary>Advances exactly one fixed simulation step and dispatches events.</summary>
    public void Step()
    {
        Match.Tick();
        Flush();
    }

    /// <summary>Fast-forward (screenshot tool, tests).</summary>
    public void Run(double seconds)
    {
        int steps = (int)Math.Round(seconds / Balance.Dt);
        for (int i = 0; i < steps; i++) Step();
    }

    public void Flush()
    {
        if (Match.Events.Count == 0) return;
        var copy = new List<GameEvent>(Match.Events);
        Match.ClearEvents();
        foreach (var e in copy) EventRaised?.Invoke(e);
    }
}
