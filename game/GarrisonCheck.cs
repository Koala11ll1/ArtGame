using Godot;
using NightArtillery.Client;
using NightArtillery.Client.Models;
using Artillery.Core;
using System;
using System.Collections.Generic;

public partial class GarrisonCheck : Node
{
    public override void _Ready()
    {
        try
        {
            var castle = CastleModel.Build(Colors.Blue);
            AddChild(castle);
            var assets = new HashSet<string>();
            foreach (var node in castle.FindChildren("*", "MeshInstance3D", true, false))
            {
                var mi = (MeshInstance3D)node;
                if (mi.VisibilityRangeEnd != 125) continue;
                assets.Add(mi.Name.ToString());
                if (mi.GetSurfaceOverrideMaterial(0) == null)
                    GD.Print("Native material ", mi.Name, " ", mi.Mesh.SurfaceGetMaterial(0)?.ResourceName);
            }
            GD.Print("GARRISON: ", assets.Count);
            if (assets.Count != 40 || CastleWalk.Floor(13, -5.8f) != null ||
                CastleWalk.Floor(8.5f, 14) != null || CastleWalk.Floor(7, -20) != null ||
                CastleWalk.Floor(0, 18) != 0 || CastleWalk.Floor(1, 11.2f) != 0 ||
                CastleWalk.Floor(-21.8f, 3) != 0 || CastleWalk.Floor(0, 9) != 0 || CastleWalk.Floor(-21.8f,4) != 1)
                throw new Exception("Placement error");
            var ruins = new CastleRuins();
            ruins.Add(new CastleRuins.Breach(CastlePart.Hall, 13, -5.8, 1000));
            if (CastleModel.GarrisonBlocks(13, -5.8f, ruins))
                throw new Exception("Destroyed table still blocks walking");
            foreach (var id in Enum.GetValues<WeaponId>())
            {
                var rig = WeaponRig.Create(id);
                AddChild(rig);
                var mesh = (MeshInstance3D)rig.Recoil.GetChild(0);
                GD.Print(id," ",mesh.Mesh.ResourcePath, " ",mesh.Mesh.GetSurfaceCount(), " ",mesh.GetSurfaceOverrideMaterial(0));
                if (mesh.GetSurfaceOverrideMaterial(0) == null) throw new Exception("Missing weapon mesh");
                rig.SetAim(.3f,1.05f);
                var before = rig.MuzzleGlobal;
                rig.Kick();
                rig._Process(.01);
                if (before.DistanceTo(rig.MuzzleGlobal) < .001f) throw new Exception("No recoil");
            }
            GD.Print("GARRISON OK");
            GetTree().Quit();
        }
        catch (Exception ex) { GD.PrintErr(ex); GetTree().Quit(1); }
    }
}
