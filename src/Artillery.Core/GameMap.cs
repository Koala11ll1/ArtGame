namespace Artillery.Core;

/// <param name="Position">In <see cref="GameMap.Spots"/> the middle of the flat ground, public like <paramref name="CircleCenter"/>.
/// From <see cref="MatchState.SpotOf"/> the exact base position (secret: only the server, the owner and who hit it know it).</param>
/// <param name="CircleCenter">The public circle on the map.</param>
public sealed record Spot(int Index, Vec3 Position, Vec2 CircleCenter);

public sealed class GameMap
{
    public ulong Seed { get; }
    public MapStyle Style { get; }
    public IReadOnlyList<Spot> Spots { get; }
    public Terrain Terrain { get; }
    private PathGrid? _paths;
    /// <summary>Ways for infantry, built when the first squad marches.</summary>
    public PathGrid Paths => _paths ??= new PathGrid(this);

    private GameMap(ulong seed, MapStyle style, IReadOnlyList<Spot> spots, Terrain terrain)
    {
        Seed = seed;
        Style = style;
        Spots = spots;
        Terrain = terrain;
    }

    public static GameMap Generate(ulong seed, MapStyle style = default)
    {
        var positions = PlaceSpots(seed);
        var terrain = new Terrain(seed, positions, style.Biome);
        var spots = new List<Spot>(positions.Count);
        for (int i = 0; i < positions.Count; i++)
        {
            var p = positions[i];
            spots.Add(new Spot(i, new Vec3(p.X, terrain.HeightAt(p.X, p.Z), p.Z), p));
        }
        return new GameMap(seed, style, spots, terrain);
    }

    private static List<Vec2> PlaceSpots(ulong seed)
    {
        var rng = new Rng(Rng.Hash(seed, 0x5907));
        double lim = Balance.MapHalf - Balance.SpotMargin;
        for (int attempt = 0; attempt < 200; attempt++)
        {
            var result = new List<Vec2>();
            for (int tries = 0; tries < 5000 && result.Count < Balance.SpotCount; tries++)
            {
                var c = new Vec2(rng.Range(-lim, lim), rng.Range(-lim, lim));
                bool ok = true;
                foreach (var s in result)
                    if ((s - c).Length < Balance.MinSpotDistance) { ok = false; break; }
                if (ok) result.Add(c);
            }
            if (result.Count == Balance.SpotCount) return result;
        }
        throw new InvalidOperationException($"Could not place {Balance.SpotCount} spots for seed {seed}");
    }
}
