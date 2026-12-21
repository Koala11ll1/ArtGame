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
public enum BannerStyle : byte { Plain, Stripe, Cross, Halves, Diagonal, Border, Stripes }
public enum PackStyle : byte { Standard, Roll, Radio }
public enum ArmourStyle : byte { Standard, Plates, Rig }
public enum WeaveStyle : byte { Camo, Plain, Digital }
public enum TrimStyle : byte { Standard, Leather, Snow }
public enum PatchStyle : byte { Band, Bars, Diamond }
public enum HallStyle : byte { Mixed, Chapel, Lodge, Barracks }
public enum GateStyle : byte { Classic, Steel, Parade }
public enum LampStyle : byte { Amber, Ice, Jade, Rose }
public enum YardStyle : byte { Farm, Arsenal, Festival }
public enum DrapeStyle : byte { Line, Cross, Twin }
public enum DyeStyle : byte { Team, Ivory, Ink, Gold, Red, Blue, Teal, Plum, Green }
public enum CrestStyle : byte { None, Star, Moon, Peak, Crown, Bolt }

/// <summary>How a player's soldiers and castle look. Cosmetic only: no rule may depend on it.</summary>
public readonly record struct PlayerLook(
    CamoStyle Camo, HatStyle Hat, KitStyle Kit, StoneStyle Stone, RoofStyle Roof, TowerStyle Towers, BannerStyle Banner,
    CharacterStyle Character = CharacterStyle.Gunner,
    PackStyle Pack = default, ArmourStyle Armour = default, WeaveStyle Weave = default,
    TrimStyle Trim = default, PatchStyle Patch = default, HallStyle Hall = default,
    GateStyle Gate = default, LampStyle Lamp = default, DrapeStyle Drape = default,
    DyeStyle Field = default, DyeStyle Accent = default, CrestStyle Crest = default,
    DyeStyle Symbol = default, YardStyle Yard = default)
{
    public const int Size = 16;

    /// <summary>For the network and the settings file.</summary>
    public byte[] ToBytes() =>
        new[] { (byte)Camo, (byte)Hat, (byte)Kit, (byte)Stone, (byte)Roof, (byte)Towers, (byte)Banner, (byte)Character,
            (byte)((int)Pack | (int)Armour << 4), (byte)((int)Weave | (int)Trim << 4),
            (byte)((int)Patch | (int)Hall << 4), (byte)((int)Gate | (int)Lamp << 4),
            (byte)((int)Drape | (int)Field << 4), (byte)((int)Accent | (int)Yard << 4),
            (byte)Crest, (byte)Symbol };

    /// <summary>False (and the default look) for anything <see cref="ToBytes"/> cannot have written.</summary>
    public static bool TryRead(byte[] b, out PlayerLook look)
    {
        look = default;
        if (b.Length is not (7 or 8 or Size)) return false;
        if (b.Length < Size) Array.Resize(ref b, Size);

        var candidate = Read(b);
        if (candidate != candidate.Sanitized()) return false;
        look = candidate;
        return true;
    }

    internal static PlayerLook Read(byte[] b)
    {
        return new PlayerLook(
            (CamoStyle)b[0], (HatStyle)b[1], (KitStyle)b[2], (StoneStyle)b[3],
            (RoofStyle)b[4], (TowerStyle)b[5], (BannerStyle)b[6], b[7] == 4 ? CharacterStyle.Gunner : (CharacterStyle)b[7],
            (PackStyle)(b[8] & 15), (ArmourStyle)(b[8] >> 4), (WeaveStyle)(b[9] & 15),
            (TrimStyle)(b[9] >> 4), (PatchStyle)(b[10] & 15), (HallStyle)(b[10] >> 4),
            (GateStyle)(b[11] & 15), (LampStyle)(b[11] >> 4), (DrapeStyle)(b[12] & 15),
            (DyeStyle)(b[12] >> 4), (DyeStyle)(b[13] & 15), (CrestStyle)b[14], (DyeStyle)b[15],
            (YardStyle)(b[13] >> 4));
    }

    internal PlayerLook Sanitized()
    {
        static T Safe<T>(T value) where T : struct, Enum => Enum.IsDefined(value) ? value : default;
        return new(Safe(Camo), Safe(Hat), Safe(Kit), Safe(Stone), Safe(Roof), Safe(Towers), Safe(Banner),
            Safe(Character), Safe(Pack), Safe(Armour), Safe(Weave), Safe(Trim), Safe(Patch), Safe(Hall),
            Safe(Gate), Safe(Lamp), Safe(Drape), Safe(Field), Safe(Accent), Safe(Crest), Safe(Symbol), Safe(Yard));
    }
}
