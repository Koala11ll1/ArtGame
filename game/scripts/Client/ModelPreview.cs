using System;
using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;

namespace NightArtillery.Client;

/// <summary>
/// Dev tool (-- --preview DIR): a small scene with the castle, gun crews and soldier poses,
/// rendered to a few PNGs in seconds instead of a full match tour.
/// </summary>
public partial class ModelPreview : Node3D
{
    private string _dir = "";

    public static ModelPreview Create(string dir) => new() { Name = "Preview", _dir = dir };

    public override async void _Ready()
    {
        try
        {
            DirAccess.MakeDirRecursiveAbsolute(_dir);
            AddChild(NightEnvironment.Create(volumetricFog: false));
            var ground = new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2(400, 400) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.2f, 0.12f), Roughness = 1 },
            };
            AddChild(ground);
            // Extra light so shapes read clearly in the preview.
            AddChild(new OmniLight3D { Position = new Vector3(4, 6, 8), OmniRange = 40, LightEnergy = 3f, LightColor = new Color(1f, 0.85f, 0.7f) });

            var team = Battlefield.TeamColors[0];
            var bases = new BaseView[4];
            for (int i = 0; i < 4; i++)
            {
                var w = (WeaponId)i;
                bases[i] = BaseView.Create(i, team, w);
                bases[i].Position = new Vector3(i * 60, 0, 0);
                bases[i].Weapon.SetAim(0.3f, Mathf.DegToRad(65));
                AddChild(bases[i]);
            }

            // Soldiers in every pose, in a row at x = -30
            var poses = new (string, Pose)[]
            {
                ("stand", Pose.Stand), ("kneel", Pose.Kneel), ("cover", Pose.Cover), ("pickup", Pose.PickUp),
                ("loadup", Pose.LoadUp), ("chest", Pose.HoldChest), ("walk", Pose.Walk(1.2f)), ("guard", Pose.Guard),
            };
            for (int i = 0; i < poses.Length; i++)
            {
                var s = Soldier.Create(team, rifle: i >= 6);
                s.Position = new Vector3(-36 + i * 1.3f, 0, 0);
                s.Rotation = new Vector3(0, Mathf.DegToRad(-35), 0);
                s.Snap(poses[i].Item2);
                s.HoldingRound = poses[i].Item1 is "loadup" or "chest";
                AddChild(s);
            }
            AddChild(new OmniLight3D { Position = new Vector3(-31, 3, 5), OmniRange = 20, LightEnergy = 4f });

            var cam = new Camera3D { Fov = 40 };
            AddChild(cam);
            cam.MakeCurrent();

            async System.Threading.Tasks.Task Shot(string name, Vector3 from, Vector3 at, float reload, float sinceShot, int crew = 4)
            {
                cam.LookAtFromPosition(from, at);
                for (int f = 0; f < 20; f++)
                {
                    foreach (var b in bases)
                    {
                        if (f == 0) b.Crew.OnShot();
                        b.Crew.Tick(b.Weapon.Weapon, crew, reload, b.Weapon.Yaw.Rotation.Y, f == 0 ? sinceShot : 0.001f);
                    }
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                // let soldiers settle into their target poses
                for (int f = 0; f < 40; f++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
                GD.Print($"preview {name}");
            }

            await Shot("poses", new Vector3(-31.5f, 1.6f, 6.5f), new Vector3(-31.5f, 0.8f, 0), 1, 99);
            await Shot("crew_mortar_ready", new Vector3(6, 5, 9), new Vector3(0, 1, 0), 1, 99);
            await Shot("crew_mortar_cover", new Vector3(6, 5, 9), new Vector3(0, 1, 0), 0.05f, 0.1f);
            await Shot("crew_mortar_fetch", new Vector3(6, 5, 9), new Vector3(0, 1, 0), 0.35f, 99);
            await Shot("crew_howitzer", new Vector3(126, 6, 12), new Vector3(120, 1, 0), 0.8f, 99);
            await Shot("crew_rockets", new Vector3(186, 7, 13), new Vector3(180, 1.5f, 0), 0.8f, 99);
            await Shot("castle_sentries", new Vector3(30, 22, 45), new Vector3(0, 6, 0), 1, 99, 2);
            await Shot("wall_sentry", new Vector3(2, 13, 4), new Vector3(0, 8.5f, -19), 1, 99, 2);
            GetTree().Quit();
        }
        catch (Exception e)
        {
            GD.PrintErr(e.ToString());
            GetTree().Quit(1);
        }
    }
}
