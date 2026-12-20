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
                Mesh = new PlaneMesh { Size = new Vector2(1000, 1000) },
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
                bases[i] = BaseView.Create(i, team, w, seed: 2);
                bases[i].Position = new Vector3(i * 60, 0, 0);
                bases[i].Weapon.SetAim(0.3f, Mathf.DegToRad(65));
                AddChild(bases[i]);
                AddChild(new OmniLight3D { Position = new Vector3(i * 60 + 4, 5, 6), OmniRange = 16, LightEnergy = 2.5f, LightColor = new Color(1f, 0.9f, 0.8f) });
            }

            // Base works per preview base: (builders, fort level, building level, damage, activity)
            var works = new (int, int, int, double, BuilderActivity)[]
            {
                (0, 0, 0, 0, BuilderActivity.None),
                (3, 1, 0, 0.6, BuilderActivity.Repairing),
                (3, 1, 2, 0, BuilderActivity.Building),
                (2, 3, 0, 0, BuilderActivity.Idle),
            };

            // Close-ups: every outfit facing the camera, then soldier and builder poses
            var line = new (Outfit, Pose, string)[]
            {
                (Outfit.Gunner, Pose.Stand, ""), (Outfit.Sentry, Pose.Guard, ""), (Outfit.Builder, Pose.HandsOnHips, ""),
                (Outfit.Builder, Pose.Hammer(1.9f, false), "hammer"), (Outfit.Builder, Pose.Walk(0.8f).WithArms(Pose.HoldChest), "bricks"),
                (Outfit.Gunner, Pose.Kneel, ""), (Outfit.Gunner, Pose.Cover, ""), (Outfit.Gunner, Pose.LoadUp, "round"),
                (Outfit.Builder, Pose.Walk(2.0f) with { RShoulder = 165, RShoulderOut = 10, RElbow = 150 }, "plank"),
                (Outfit.Sentry, Pose.Patrol(1.0f), ""),
            };
            for (int i = 0; i < line.Length; i++)
            {
                var (outfit, pose, prop) = line[i];
                var s = Soldier.Create(team, outfit, i);
                s.Position = new Vector3(-40 + i * 1.1f, 0, 0);
                s.Rotation = new Vector3(0, Mathf.DegToRad(i < 3 ? 0 : -30), 0); // facing the camera (−Z)
                s.Snap(pose);
                s.HoldingRound = prop == "round";
                s.HoldingHammer = prop == "hammer";
                s.CarryingBricks = prop == "bricks";
                s.CarryingPlank = prop == "plank";
                s.SetProcess(false); // keep the snapped pose
                AddChild(s);
            }
            AddChild(new OmniLight3D { Position = new Vector3(-37, 2.5f, -4), OmniRange = 20, LightEnergy = 4f });

            // Variety: the same outfits with different seeds (skin, hair, headgear, scarf, glasses, sleeves)
            for (int i = 0; i < 9; i++)
            {
                var outfit = i < 5 ? Outfit.Gunner : i < 7 ? Outfit.Sentry : Outfit.Builder;
                var s = Soldier.Create(team, outfit, 0.7f + i * 1.37f);
                s.Position = new Vector3(-44.4f + i * 0.85f, 0, 20);
                s.Snap(i % 2 == 0 ? Pose.Stand : outfit == Outfit.Sentry ? Pose.Guard : Pose.HandsOnHips);
                s.SetProcess(false);
                AddChild(s);
            }
            AddChild(new OmniLight3D { Position = new Vector3(-41, 2.5f, 16), OmniRange = 20, LightEnergy = 4f });

            var cam = new Camera3D { Fov = 40 };
            AddChild(cam);
            cam.MakeCurrent();

            async System.Threading.Tasks.Task Shot(string name, Vector3 from, Vector3 at, float reload, float sinceShot, int crew = 4, int frames = 20, float fov = 40, float dt = 0.001f)
            {
                cam.LookAtFromPosition(from, at);
                cam.Fov = fov;
                for (int f = 0; f < frames; f++)
                {
                    for (int i = 0; i < bases.Length; i++)
                    {
                        var b = bases[i];
                        if (f == 0) b.Crew.OnShot();
                        b.UpdateCrew(crew, reload, 3, null, f == 0 ? sinceShot : dt);
                        var (bl, fl, bu, dmg, act) = works[i];
                        b.UpdateWorks(bl, fl, bu, dmg * Balance.BaseWallHp, act, (float)GetProcessDeltaTime());
                    }
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng($"{_dir}/{name}.png");
                GD.Print($"preview {name}");
            }

            for (int i = 0; i < 4; i++)
                await Shot($"castle_{i}", new Vector3(i * 60 + 38, 30, 52), new Vector3(i * 60, 6, -2), 1, 99, frames: 2, fov: 48);
            // The lone gunner's drill at every gun: fetch, carry, load, lay
            for (int i = 0; i < 4; i++)
                foreach (float r in i == 3 ? new[] { 0.07f, 0.12f, 0.16f, 0.18f, 1f } : new[] { 0.21f, 0.35f, 0.5f, 0.54f, 1f })
                    await Shot($"drill_{i}_{r * 100:00}", new Vector3(i * 60 - 4.5f, 3.4f, 5.2f), new Vector3(i * 60 - 0.8f, 1.1f, 0), r, 9, crew: 1, frames: 25, fov: 50, dt: 0.03f);
            await Shot("weapon_mortar82", new Vector3(2.6f, 3.0f, 3.4f), new Vector3(0, 0.9f, -0.8f), 1, 99, crew: 1, frames: 30, fov: 45);
            await Shot("weapon_mortar120", new Vector3(60 + 3.6f, 3.8f, 4.4f), new Vector3(60, 1.1f, -0.9f), 1, 99, crew: 1, frames: 30, fov: 45);
            await Shot("weapon_howitzer", new Vector3(120 + 5.5f, 6.5f, 5.5f), new Vector3(120, 1.2f, -0.5f), 1, 99, crew: 1, frames: 30, fov: 50);
            await Shot("weapon_rockets", new Vector3(180 + 5.5f, 6.5f, 5.0f), new Vector3(180, 1.6f, 0), 1, 99, crew: 1, frames: 30, fov: 50);
            await Shot("figures_front", new Vector3(-38.9f, 1.3f, -3.6f), new Vector3(-38.9f, 1.0f, 0), 1, 99, fov: 32);
            await Shot("figures_poses", new Vector3(-34.5f, 1.4f, -4.6f), new Vector3(-34.5f, 0.8f, 0), 1, 99, fov: 42);
            await Shot("figures_variety", new Vector3(-41f, 1.3f, 14.6f), new Vector3(-41f, 1.0f, 20), 1, 99, fov: 42);
            await Shot("faces_variety", new Vector3(-42.3f, 1.62f, 18.4f), new Vector3(-42.3f, 1.58f, 20), 1, 99, fov: 42);
            await Shot("face_closeup", new Vector3(-39.7f, 1.75f, -1.4f), new Vector3(-39.7f, 1.6f, 0), 1, 99, fov: 30);
            await Shot("crew_mortar_ready", new Vector3(6, 5, 9), new Vector3(0, 1, 0), 1, 99, frames: 40);
            await Shot("crew_mortar_cover", new Vector3(6, 5, 9), new Vector3(0, 1, 0), 0.05f, 0.1f, frames: 40);
            await Shot("builders_repair", new Vector3(60 + 3, 10, 6), new Vector3(60 + 1, 0.5f, -13), 1, 99, frames: 300, fov: 62);
            await Shot("builders_scaffold", new Vector3(120 + 6, 6, 11), new Vector3(120 + 16, 2.5f, 2), 1, 99, frames: 250, fov: 55);
            await Shot("fort_1", new Vector3(60 + 40, 30, 55), new Vector3(60, 4, 0), 1, 99, frames: 2, fov: 50);
            await Shot("fort_3", new Vector3(180 + 34, 40, -60), new Vector3(180 - 2, 2, 0), 1, 99, frames: 2, fov: 58);
            await Shot("fort_gabions", new Vector3(180 - 8, 8, -46), new Vector3(180 + 2, 1, -28), 1, 99, frames: 2, fov: 60);
            await Shot("fort_2_gate", new Vector3(120 + 14, 8, 45), new Vector3(120, 4, 20), 1, 99, frames: 2, fov: 60);
            GetTree().Quit();
        }
        catch (Exception e)
        {
            GD.PrintErr(e.ToString());
            GetTree().Quit(1);
        }
    }
}
