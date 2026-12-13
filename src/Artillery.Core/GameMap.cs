namespace Artillery.Core;

/// <param name="Position">Exact base position (secret: only the server and the owner know it).</param>
/// <param name="CircleCenter">Public approximate marker, offset up to <see cref="Balance.CircleMaxOffset"/>.</param>
public sealed record Spot(int Index, Vec3 Position, Vec2 CircleCenter);

public sealed class GameMap
{
    public ulong Seed { get; }
    public MapStyle Style { get; }
    public IReadOnlyList<Spot> Spots { get; }
    public Terrain Terrain { get; }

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
        var rng = new Rng(Rng.Hash(seed, 0xC1C1E));
        var spots = new List<Spot>(positions.Count);
        for (int i = 0; i < positions.Count; i++)
        {
            var p = positions[i];
            var offset = rng.InDisk(Balance.CircleMaxOffset);
            spots.Add(new Spot(i, new Vec3(p.X, terrain.HeightAt(p.X, p.Z), p.Z), p + offset));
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
