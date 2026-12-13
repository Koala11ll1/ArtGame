namespace Artillery.Core;

/// <summary>None = plays alone against everyone.</summary>
public enum Team : byte { None, Blue, Red, Yellow, Green }

public enum CamoStyle : byte { Woodland, Desert, Winter, Night }
/// <summary>Mixed = every soldier picks their own.</summary>
public enum HatStyle : byte { Mixed, Goggles, Headset, Beanie, Boonie }
public enum KitStyle : byte { Mixed, Plain, Glasses, Scarf, Both }
public enum StoneStyle : byte { Grey, Sandstone, RedBrick, Basalt }
public enum RoofStyle : byte { Slate, RedTile, Copper, Blue }
public enum TowerStyle : byte { Mixed, Pointed, Flat, Spire }
public enum BannerStyle : byte { Plain, Stripe, Cross, Halves }

/// <summary>How a player's soldiers and castle look. Cosmetic only: no rule may depend on it.</summary>
public readonly record struct PlayerLook(
    CamoStyle Camo, HatStyle Hat, KitStyle Kit, StoneStyle Stone, RoofStyle Roof, TowerStyle Towers, BannerStyle Banner)
{
    public const int Size = 7;

    /// <summary>For the network and the settings file.</summary>
    public byte[] ToBytes() =>
        new[] { (byte)Camo, (byte)Hat, (byte)Kit, (byte)Stone, (byte)Roof, (byte)Towers, (byte)Banner };

    /// <summary>False (and the default look) for anything <see cref="ToBytes"/> cannot have written.</summary>
    public static bool TryRead(byte[] b, out PlayerLook look)
    {
        look = default;
        if (b.Length != Size) return false;
        var l = new PlayerLook((CamoStyle)b[0], (HatStyle)b[1], (KitStyle)b[2], (StoneStyle)b[3], (RoofStyle)b[4], (TowerStyle)b[5], (BannerStyle)b[6]);
        if (!Enum.IsDefined(l.Camo) || !Enum.IsDefined(l.Hat) || !Enum.IsDefined(l.Kit) || !Enum.IsDefined(l.Stone)
            || !Enum.IsDefined(l.Roof) || !Enum.IsDefined(l.Towers) || !Enum.IsDefined(l.Banner)) return false;
        look = l;
        return true;
    }
}
