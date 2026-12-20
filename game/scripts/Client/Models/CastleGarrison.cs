using System.Collections.Generic;
using Godot;

namespace NightArtillery.Client.Models;

public static partial class CastleModel
{
    // Ground props use one placement table for both visuals and CastleWalk.
    // Extents are in castle axes after yaw. Zero means walkable or already blocked.
    private readonly record struct Fixture(string Asset, float X, float Z, float Degrees,
        float HalfX = 0, float HalfZ = 0, float Floor = 0.06f);

    private static readonly Fixture[] Yard =
    {
        // Floor offsets put each mesh's lowest vertex on the 0.06 m paving.
        new("well", -19.5f, -13, 0, 1.6f, 1.16f, .0575f),
        new("ammo_shed", 7, -20.5f, 0, 1.83f, 1.38f),
        new("shell_shelf", 7, -20.15f, 0),
        new("mine_case", 5.6f, -18.1f, 0, .62f, .55f),
        new("field_tent", -20, -6, 90, 1.98f, 2.61f, .07f),
        new("aid_post", -17, -5, 90, .43f, 1.06f),
        new("packs", -17, -7.2f, 90, .33f, .96f),
        new("searchlight", -17.5f, 7, 90, .74f, .64f, .0544f),

        new("scaffold", -3.4f, -21, 0, 1.64f, .84f, .0638f),
        new("rubble", -4, -18.8f, 0, .9f, .78f, .1158f),
        new("broken_beams", -1.5f, -17.5f, 0, 1.14f, .6f, .1231f),

        new("map_table", 13, -5.8f, 0, 1, .5f),
        // The radio base fits the 35 cm strip left of the map.
        new("radio", 12.175f, -5.8f, -90, Floor: .91f),
        new("scope", 15.3f, -5.5f, 0, .64f, .74f, .0536f),
        new("locker", 20.8f, -8, -90, .4f, .52f),
        new("generator", 20.8f, -3, -90, .43f, .69f),
        new("reel", 20.8f, -4.7f, 0, .42f, .48f, .0528f),

        new("stone_heap", 20, 6, 0, 1.26f, .77f, .1189f),
        new("hoist", 20, 9.5f, 180, 2.5f, 1.39f),
        new("wreck", 20, 14.8f, 180, 1.4f, 2.39f),
        new("tool_stand", 20.5f, 17.8f, -90, .26f, .88f),
        new("shell_cart", 8.5f, 12, 0, .88f, 2.39f),
        new("sandwall", 11, 6, 0, 1.29f, .31f, .0605f),
        new("casings", 8.3f, 6.8f, 0, Floor: .068f),

        new("standard", 7.5f, 17, 180, .69f, .11f),
        new("standard", -7.5f, 17, 180, .69f, .11f),
        new("brazier", -8.8f, 18.5f, 0, .6f, .6f),
        new("kitchen", -9, 21, 180, .8f, .54f),
    };

    // Ruins leave a 0.6 m stone stump. Probe above it for ground furniture.
    private static float Anchor(float floor) => Mathf.Max(.72f, floor);

    internal static bool GarrisonBlocks(float x, float z, Artillery.Core.CastleRuins? ruins)
    {
        foreach (var f in Yard)
            if (Mathf.Abs(x - f.X) < f.HalfX && Mathf.Abs(z - f.Z) < f.HalfZ &&
                (ruins == null || ruins.TopAt(f.X, f.Z) > Anchor(f.Floor)))
                return true;
        return false;
    }

    private static void AddGarrison(RuinModel root, IReadOnlyDictionary<string, Material> mats)
    {
        void Place(string asset, float x, float y, float z, float degrees = 0)
        {
            var p = new Vector3(x, y, z);
            var mi = PropModels.Place(root.Prop(new Vector3(x, Anchor(y), z)), "garrison/" + asset, p, Mathf.DegToRad(degrees));
            mi.Name = asset;
            if (asset is "brazier" or "torch")
                mi.AddChild(new FireLight { Position = Vector3.Up * 1.4f, OmniRange = 7, LightEnergy = 1.5f });
            mi.VisibilityRangeEnd = 125;
            mi.VisibilityRangeEndMargin = 10;
            mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
                if (mi.Mesh.SurfaceGetMaterial(i) is { } slot && mats.TryGetValue(slot.ResourceName, out var mat))
                    mi.SetSurfaceOverrideMaterial(i, mat);
        }
        foreach (var f in Yard) Place(f.Asset, f.X, f.Floor, f.Z, f.Degrees);

        // Hall facade and timber floor behind it.
        Place("iron_door", 9.5f, .06f, -8.084f);
        Place("torch", 8.24f, 1.47f, -8.024f);
        Place("torch", 10.77f, 1.47f, -8.024f);
        Place("lantern", 8.35f, .06f, -7.75f);
        Place("mess_table", 11, .2f, -11.45f);
        Place("bench", 11, .2f, -10.42f);
        Place("bench", 11, .2f, -12.48f);
        Place("hearth", 11, .2f, -13.82f);
        Place("supplies", 8.13f, .2f, -11.98f, 90);
        Place("wardrobe", 13.9f, .2f, -12.25f, -90);
        // Keep, floor heights from BuildFloors.
        Place("bunk", -12.43f, .3f, -10.45f, 90);
        Place("bunk", -8.57f, .3f, -10.45f, -90);
        Place("chest", -10.5f, .2995f, -12.67f);
        Place("desk", -10.5f, 3.2f, -11.8f);
        Place("wall_chart", -10.5f, 4.35f, -13.23f);
        Place("tapestry", -13.15f, 3.35f, -10, 90);
        Place("supplies", -10.5f, 6.2f, -12.65f);
        Place("chest", -8.48f, 6.1995f, -10, -90);
    }
}
