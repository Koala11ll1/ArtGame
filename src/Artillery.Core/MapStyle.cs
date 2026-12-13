namespace Artillery.Core;

/// <summary>Landscape type: changes the relief (shared by server and clients) and the look.</summary>
public enum Biome : byte
{
    /// <summary>Rolling hills with forests in a valley ringed by snowy mountains.</summary>
    ForestHills,
    /// <summary>Low dunes and flat-topped mesas, rocky rim.</summary>
    Desert,
    /// <summary>High ridges; every base sits on its own summit.</summary>
    Mountains,
}

/// <summary>Lighting only; the rules do not change.</summary>
public enum DayTime : byte { Night, Day }

/// <summary>What the host picks for a match. The default is the original forest at night.</summary>
public readonly record struct MapStyle(Biome Biome, DayTime Time)
{
    public static MapStyle Default => default;

    /// <summary>Accepts the enum names and the short CLI names: forest, desert, mountains.</summary>
    public static bool TryParseBiome(string s, out Biome biome)
    {
        s = s.Trim().Replace("-", "").Replace("_", "");
        if (s.Equals("forest", StringComparison.OrdinalIgnoreCase)) { biome = Biome.ForestHills; return true; }
        return Enum.TryParse(s, true, out biome) && Enum.IsDefined(biome) && !int.TryParse(s, out _);
    }
    public static bool TryParseTime(string s, out DayTime time) => Enum.TryParse(s.Trim(), true, out time) && Enum.IsDefined(time) && !int.TryParse(s, out _);
}
