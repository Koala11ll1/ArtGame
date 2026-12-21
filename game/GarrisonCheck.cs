using Godot;
using NightArtillery.Client;
using NightArtillery.Client.Models;
using Artillery.Core;
using System;
using System.Collections.Generic;

public partial class GarrisonCheck : Node
{
    public override async void _Ready()
    {
        try
        {
            var look = new PlayerLook(CamoStyle.Desert, HatStyle.Headset, KitStyle.Both, StoneStyle.Basalt,
                RoofStyle.Copper, TowerStyle.Spire, BannerStyle.Diagonal, Pack: PackStyle.Radio,
                Armour: ArmourStyle.Rig, Weave: WeaveStyle.Digital, Trim: TrimStyle.Snow, Patch: PatchStyle.Bars,
                Gate: GateStyle.Parade, Lamp: LampStyle.Jade, Hall: HallStyle.Chapel, Drape: DrapeStyle.Twin,
                Field: DyeStyle.Ink, Accent: DyeStyle.Blue, Crest: CrestStyle.Crown, Symbol: DyeStyle.Gold);
            var editor = ProfilePanel.Create("Test", Team.Blue, look);
            AddChild(editor);
            for (int page = 0; page < 3; page++)
            {
                editor.SelectPage(page);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var size = editor.GetCombinedMinimumSize();
                GD.Print("Profile minimum ", size);
                if (size.X > GetViewport().GetVisibleRect().Size.X || size.Y > GetViewport().GetVisibleRect().Size.Y) throw new Exception("Profile overflows canvas");
            }
            editor.QueueFree();
            foreach (var character in Enum.GetValues<CharacterStyle>())
            {
                var soldier = Soldier.Create(Colors.Blue, Outfit.Gunner, 0, look with { Character = character });
                AddChild(soldier);
                bool dressed = false;
                foreach (MeshInstance3D body in soldier.FindChildren("*", "MeshInstance3D", true, false))
                    if (body.Skin != null && body.GetSurfaceOverrideMaterial(0) is ShaderMaterial &&
                        body.GetSurfaceOverrideMaterial(1) != null) dressed = true;
                if (!dressed) throw new Exception($"Missing uniform on {character}");
                soldier.QueueFree();
            }
            var castle = CastleModel.Build(Colors.Blue, look: look);
            if (castle.FindChild("Banner", true, false) is not MeshInstance3D { MaterialOverride: ShaderMaterial cloth }
                || cloth.GetShaderParameter("design").AsGodotObject() != FlagArt.Texture(Colors.Blue, look))
                throw new Exception("Missing flag design");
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
            var guns = new List<AirDefenseRig>();
            var target = new Vector3(0, 60, 0);
            for (int level = 1; level <= Balance.MaxAirDefense; level++)
            {
                var rig = AirDefenseRig.Create(level);
                AddChild(rig);
                if (rig.Barrels.GetParent() != rig.Turret || rig.Position.Y < CastleModel.TowerH ||
                    rig.Barrels is not MeshInstance3D { Mesh: not null } || rig.Turret is not MeshInstance3D { Mesh: not null })
                    throw new Exception("Invalid air defence rig");
                guns.Add(rig);
                rig.Fire(target);
            }
            await ToSignal(GetTree().CreateTimer(.4), SceneTreeTimer.SignalName.Timeout);
            foreach (var rig in guns)
            {
                var direction = rig.Barrels.GlobalPosition.DirectionTo(target);
                if (-rig.Barrels.GlobalBasis.Z.Dot(direction) < .999f)
                    throw new Exception("Air defence missed its aim");
                rig.QueueFree();
            }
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
