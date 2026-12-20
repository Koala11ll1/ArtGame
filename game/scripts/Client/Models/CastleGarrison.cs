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
        new("well", -19, -12, 0, 1.4f, 1.4f),
        new("ammo_shed", 6.6f, -20.6f, 0, 1.85f, 1.4f),
        new("shell_shelf", 6.6f, -20.5f, 0, Floor: 0.06f),
        new("mine_case", 5.85f, -18.7f, 0, .7f, .42f),
        new("field_tent", -18.7f, -5.7f, 90, 2.05f, 2.65f),
        new("aid_post", -15.68f, -5.6f, 90, .55f, 1.18f),
        new("kitchen", -8.5f, 20.6f, 180, .92f, .56f),
        new("hoist", 20.6f, 9.5f, 180, .44f, 1.53f),
        new("wreck", 19.5f, 15.3f, 180, 1.35f, 1.4f),
        new("stone_heap", 20.6f, 6, 0, 1.39f, .88f),
        new("scaffold", -2.96f, -21.4f, 0, 1.74f, .96f),
        new("tool_stand", 19.75f, 19, -90, .41f, .96f),
        new("shell_cart", 8.6f, 13.5f, 0, .99f, 1.16f),
        new("map_table", 13.36f, -6.68f, 0, 1.13f, .6f),
        new("radio", 12.98f, -7, 0, Floor: .91f),
        new("generator", 20.1f, -2.5f, -90, .53f, .76f),
        new("reel", 19.95f, -3.88f, 0, .54f, .59f),
        new("searchlight", -17.9f, 6, 70, .83f, .83f),
        new("scope", 7.65f, -5.89f, 35, .81f, .81f),
        new("locker", 15.63f, -10.16f, 90, .46f, .65f),
        new("packs", -15.75f, -7.7f, 90, .41f, 1.09f),
        new("standard", 7.81f, 17.45f, 165, .21f, .21f),
        new("standard", -7.81f, 17.45f, 195, .21f, .21f),
        new("brazier", -7.9f, 18.93f, 0, .68f, .68f),
        new("sandwall", 9.37f, 6.6f, 0, 1.42f, .41f),
        new("casings", -5.86f, 4.03f, 25),
        new("rubble", -3.7f, -19.48f, 0, 1, .77f),
        new("broken_beams", -1.35f, -18.55f, 0, 1.25f, .77f),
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
        Place("iron_door", 9.5f, .06f, -8.07f);
        Place("torch", 8.24f, 1.47f, -8.04f);
        Place("torch", 10.77f, 1.47f, -8.04f);
        Place("lantern", 9.5f, 1.99f, -7.45f);
        Place("mess_table", 11, .2f, -11.45f);
        Place("bench", 11, .2f, -10.42f);
        Place("bench", 11, .2f, -12.48f);
        Place("hearth", 11, .2f, -13.82f);
        Place("supplies", 8.13f, .2f, -11.98f, 90);
        Place("wardrobe", 13.9f, .2f, -12.25f, -90);
        // Keep, floor heights from BuildFloors.
        Place("bunk", -12.43f, .3f, -10.45f, 90);
        Place("bunk", -8.57f, .3f, -10.45f, -90);
        Place("chest", -10.5f, .3f, -12.67f);
        Place("desk", -10.5f, 3.2f, -11.8f);
        Place("wall_chart", -10.5f, 4.35f, -13.23f);
        Place("tapestry", -13.15f, 3.35f, -10, 90);
        Place("supplies", -10.5f, 6.2f, -12.65f);
        Place("chest", -8.48f, 6.2f, -10, -90);
    }
}
