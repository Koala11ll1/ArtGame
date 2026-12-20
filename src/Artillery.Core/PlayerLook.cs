namespace Artillery.Core;

/// <summary>None = plays alone against everyone.</summary>
public enum Team : byte { None, Blue, Red, Yellow, Green }

/// <summary>Which figure the crew and sentries are. Builders are always engineers.</summary>
public enum CharacterStyle : byte { Gunner, Scout, Medic, Commander }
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
    CamoStyle Camo, HatStyle Hat, KitStyle Kit, StoneStyle Stone, RoofStyle Roof, TowerStyle Towers, BannerStyle Banner,
    CharacterStyle Character = CharacterStyle.Gunner)
{
    public const int Size = 8;

    /// <summary>For the network and the settings file.</summary>
    public byte[] ToBytes() =>
        new[] { (byte)Camo, (byte)Hat, (byte)Kit, (byte)Stone, (byte)Roof, (byte)Towers, (byte)Banner, (byte)Character };

    /// <summary>False (and the default look) for anything <see cref="ToBytes"/> cannot have written.</summary>
    public static bool TryRead(byte[] b, out PlayerLook look)
    {
        look = default;
        if (b.Length == Size - 1) b = b.Append((byte)0).ToArray(); // saved before there was a choice of character
        if (b.Length != Size) return false;
        if (b[7] == 4) b = b.Take(Size - 1).Append((byte)0).ToArray(); // the classic soldier, removed after 0.5
        var l = new PlayerLook((CamoStyle)b[0], (HatStyle)b[1], (KitStyle)b[2], (StoneStyle)b[3], (RoofStyle)b[4], (TowerStyle)b[5], (BannerStyle)b[6], (CharacterStyle)b[7]);
        if (!Enum.IsDefined(l.Camo) || !Enum.IsDefined(l.Hat) || !Enum.IsDefined(l.Kit) || !Enum.IsDefined(l.Stone)
            || !Enum.IsDefined(l.Roof) || !Enum.IsDefined(l.Towers) || !Enum.IsDefined(l.Banner) || !Enum.IsDefined(l.Character)) return false;
        look = l;
        return true;
    }
}
