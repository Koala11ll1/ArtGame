using Artillery.Core;
using Godot;
using NightArtillery.Client.Models;
using NightArtillery.Client;
using System;

public partial class WeaponCheck : Node3D
{
    private static readonly string[] Poses = { "idle", "walk", "run", "kneel", "inspect", "mag", "bolt", "holster", "draw", "cover", "crate", "hammer", "pickup", "load", "ram", "close", "recoil", "run-mag", "run-bolt", "walk-draw" };

    private static void Set(Soldier s, int pose, float f)
    {
        float phase = f * Mathf.Tau;
        s.Armed = pose < 10 || pose >= 17;
        s.Crate = pose == 10;
        s.HoldingHammer = pose == 11;
        float time = pose switch
        {
            4 => 6 + 2*f, 5 or 17 => 13 + 1.6f*f, 6 or 18 => 14.6f + f, 7 => 18 + f, 8 or 19 => 21 + f, _ => f*3
        };
        var body = pose switch
        {
            1 or 19 => Pose.Walk(phase), 2 or 17 or 18 => Pose.Run(phase*3), 3 => Pose.Kneel, 9 => Pose.Cover,
            10 => Pose.Walk(phase).WithArms(AmmoView.HoldCrate), 11 => Pose.Hammer(phase, true),
            12 => Pose.PickUp, 13 => Pose.HoldChest, 14 or 15 => Pose.Stand with { Torso = 4, Head = 16 },
            16 => CrewView.Reaction(f*.28f), _ => Pose.Guard
        };
        if (pose is >= 12 and <= 15)
        {
            // Same side stance and insertion as the live loader, facing the breech.
            Vector3 at = new(0, 1.36f, -.85f);
            var held = pose == 12 ? new Vector3(0,.41f,-.58f) : pose == 13 ? new Vector3(0,1.12f,-.48f) : at;
            float u = pose switch { 12 => .28f, 13 => .47f, 14 => .63f+.08f*f, _ => .714f+.07f*f };
            var nose = pose < 14 ? Vector3.Right : new Vector3(.6f,0,-.8f)*Mathf.Cos(.38f) + Vector3.Up*Mathf.Sin(.38f);
            if (pose >= 14)
                held = RamPosition(at, nose, WeaponId.Howitzer152, Mathf.SmoothStep(.63f,.721f,u));
            s.WorkHands = LoadHands(held, at, nose, u, WeaponId.Howitzer152);
            if (s.GetNodeOrNull<Node3D>("Shell") is { } shell)
                shell.Transform = new Transform3D(Basis.LookingAt(nose,Vector3.Up),held);
        }
        else s.WorkHands = null;
        s.Sample(body, time);
    }

    // Isolated arm fixtures for the equipment gallery. InspectCrew samples the live sequence.
    private static float Part(float u,float a,float b) => Mathf.SmoothStep(0,1,Mathf.Clamp((u-a)/(b-a),0,1));
    private static Vector3 RamPosition(Vector3 mouth, Vector3 into, WeaponId weapon, float inside) =>
        mouth + into * (CrewView.RoundSize(weapon).Length * (1.1f * inside - .5f));

    private static (Vector3 Left, Vector3 Right) LoadHands(Vector3 shell, Vector3 mouth, Vector3 nose, float u, WeaponId weapon)
    {
        float spacing = CrewView.RoundSize(weapon).Radius + .025f;
        var left = shell + Vector3.Left * spacing - nose * .096f;
        var right = shell + Vector3.Right * spacing + nose * .105f;
        // Release the guide hand first. The rear palm pushes to the lip, then sweeps the block shut.
        float ram = Part(u, .63f, .714f);
        left = left.Lerp(mouth - nose*.16f + Vector3.Left*.24f, Part(u,.63f,.68f));
        right = right.Lerp(mouth - nose*.045f, ram);
        if (weapon == WeaponId.Howitzer152)
            right += Vector3.Right * (.21f * Mathf.Sin(Part(u,.714f,.786f)*Mathf.Pi)) + Vector3.Down * (.18f * Part(u,.75f,.79f));
        float release = Part(u, .776f, .8f);
        return (left.Lerp(new(-.31f,.8f,-.2f), release), right.Lerp(new(.31f,.8f,-.2f), release));
    }

    private Soldier Make(int weapon, int pose, int kit)
    {
        var look = new PlayerLook { Character = (CharacterStyle)(kit%4), Pack = (PackStyle)(kit%3),
            Armour = (ArmourStyle)(kit%3), Hat = HatStyle.Headset, Kit = KitStyle.Both };
        var s = Soldier.Create(Colors.CornflowerBlue, pose == 11 ? Outfit.Builder : Outfit.Gunner, 0, look);
        AddChild(s);
        s.SetProcess(false);
        s.SetWeapon(weapon);
        return s;
    }

    private async System.Threading.Tasks.Task InspectCrew(string? folder, Camera3D? camera)
    {
        foreach (var id in Enum.GetValues<WeaponId>())
        {
            var stage = new Node3D();
            AddChild(stage);
            var rig = WeaponRig.Create(id);
            var crew = CrewView.Create(Colors.CornflowerBlue);
            var ammo = AmmoView.Create(Colors.CornflowerBlue, default);
            stage.AddChild(rig);
            stage.AddChild(crew);
            stage.AddChild(ammo);
            rig.SetAim(0, id is WeaponId.Mortar82 or WeaponId.Mortar120 ? 1.05f : .38f);
            ammo.Tick(rig, 6, 0, null, .016f);
            if (camera == null)
            {
                stage.AddChild(MuzzleFlash.Create(id, rig.BarrelDirection));
                stage.AddChild(Explosion.Create(30));
            }
            rig.SetProcess(false);
            using var strip = camera == null ? null : Image.CreateEmpty(4*416,3*234,false,Image.Format.Rgba8);
            int[] frames = id switch
            {
                WeaponId.Howitzer152 => new[] {1,4,6,8,11,15,18,20,22,25,27,30},
                WeaponId.RocketLauncher => new[] {0,9,12,14,16,19,23,29,37,48,54,60},
                _ => new[] {1,5,8,10,12,14,16,19,21,22,25,30}
            };
            float duration = (float)Balance.Weapon(id).Reload;
            int samples;
            float gap = 0, slide = 0, overlap = 0, crateDepth = 0, barrelDepth = 0, roundDepth = 0;
            int worst = 0, slip = 0;
            float ramGap = 0, chargeGap = 0;
            for (int count = camera == null ? 1 : 4; count <= 4; count++)
            {
                float actual = duration * (count is 2 or 3 ? Mathf.Pow(1-(float)Balance.UpgradeReloadStep,Balance.MaxUpgradeLevel) : 1);
                samples = count == 3 ? (int)(actual * 240) : id == WeaponId.RocketLauncher ? 900 : 450;
                float dt = actual / samples;
                if (camera == null)
                    rig.SetAim(count==2 ? .72f : 0, count==2 ? 1.24f : id is WeaponId.Mortar82 or WeaponId.Mortar120 ? 1.05f : .38f);
                crew.OnShot();
                rig.Kick();
                var previous = new int[count];
                var planted = new Vector3[count];
                var toe = new Vector3[count];
                int inserted = 0;
                bool carrying = false;
                Vector3 lastTail = default, lastMouth = default;
                for (int step = 0; step <= samples; step++)
                {
                    float progress = step/(float)samples;
                    if (count == 3)
                    {
                        for (int action=1;action<=Balance.LoadSteps;action++)
                            if (progress >= Balance.LoadMarks[action-1]) progress += (float)Balance.LoadBonus;
                        progress = Mathf.Min(progress,1);
                    }
                    rig._Process(dt);
                    crew.Tick(rig,count,progress,dt,true,actual);
                    ammo.Tick(rig,Balance.Weapon(id).Rounds,crew.Taken,null,dt,crew.Feed);
                    var loader = crew.Men[0];
                    for (int i=0;i<count;i++)
                    {
                        var man = crew.Men[i];
                        int support = man.Support;
                        if (support == 0) continue;
                        var foot = man.Ankle(support<0);
                        var tip = man.Toe(support<0);
                        float drift = Mathf.Max(foot.DistanceTo(planted[i]),tip.DistanceTo(toe[i]));
                        if (support == previous[i] && drift>slide)
                        {
                            slide = drift;
                            slip = step;
                        }
                        previous[i] = support;
                        planted[i] = foot;
                        toe[i] = tip;
                    }
                    var shell = crew.Round;
                    if (shell.Visible)
                    {
                        var (mouth,into) = rig.LoadPoint;
                        if (id == WeaponId.RocketLauncher)
                            mouth += CrewView.TubeOffset(crew.Taken-1,rig.Recoil.GlobalBasis.Orthonormalized());
                        // Only cross the lip once coaxial. A successful end pose alone
                        // would miss a round brought in through the side of the tube.
                        var axis = shell.GlobalBasis.Z.Normalized();
                        if (id is WeaponId.Howitzer152 or WeaponId.RocketLauncher) axis = -axis;
                        var lead = shell.GlobalPosition + axis*(CrewView.RoundSize(id).Length/2)-mouth;
                        float lateral = lead.Slide(into).Length();
                        if (lead.Dot(into) > .001f && lateral < .31f && lateral > .012f)
                            throw new Exception($"{id} side entry at {progress:F3}, off axis {lateral:F3}");
                        lastMouth = mouth;
                        lastTail = shell.GlobalPosition-into*(CrewView.RoundSize(id).Length/2);
                    }
                    else if (carrying)
                    {
                        if (lastTail.DistanceTo(lastMouth)>.075f)
                            throw new Exception($"{id} round disappeared {lastTail.DistanceTo(lastMouth):F3} m from opening");
                        inserted++;
                    }
                    carrying = shell.Visible;
                    if (id == WeaponId.Howitzer152 && count != 3)
                    {
                        float Grip(Node3D prop, Soldier man, float start, float end, float radius)
                        {
                            float Distance(bool left)
                            {
                                var v = prop.ToLocal(man.Palm(left));
                                v.Z -= Mathf.Clamp(v.Z,start,end);
                                return v.Length()-radius-.04f;
                            }
                            return Mathf.Max(Distance(true),Distance(false));
                        }
                        if (progress is >= .682f and <= .75f)
                            for (int i=0;i<Math.Min(2,count);i++)
                                ramGap = Mathf.Max(ramGap,Grip(crew.Rod,crew.Men[i],0,1.48f,.034f));
                        if (progress is >= .57f and <= .633f)
                            chargeGap = Mathf.Max(chargeGap,Grip(crew.Charge,loader,-.23f,.23f,.126f));
                    }
                    if (crew.Gripped)
                    {
                        var (radius,length) = CrewView.RoundSize(id);
                        float Distance(bool left)
                        {
                            var local = shell.ToLocal(loader.Palm(left));
                            var nearest = new Vector3(0,0,Mathf.Clamp(local.Z,-length/2,length/2));
                            return local.DistanceTo(nearest)-radius-.04f;
                        }
                        float d = crew.BothHands ? Mathf.Max(Distance(true),Distance(false)) : Mathf.Min(Distance(true),Distance(false));
                        if (d > gap) { gap = d; worst = step; }
                    }
                    for (int i=0;i<count;i++)
                    {
                        var man = crew.Men[i];
                        var body = man.Position;
                        // Conservative head/torso spheres against the moving barrel, rack and round.
                        void Sphere(Vector3 center, float radius)
                        {
                            crateDepth = Mathf.Max(crateDepth,ammo.CrateDepth(center,radius));
                            var breech = id is WeaponId.Mortar82 or WeaponId.Mortar120
                                ? rig.Pivot.GlobalPosition : rig.LoadPoint.At;
                            var tube = Geometry3D.GetClosestPointToSegment(center,breech,rig.MuzzleGlobal);
                            barrelDepth = Mathf.Max(barrelDepth,radius+.16f-center.DistanceTo(tube));
                            if (id == WeaponId.Howitzer152)
                            {
                                void CheckProp(Node3D prop,float min,float max,float width)
                                {
                                    if (!prop.Visible) return;
                                    var offset = prop.ToLocal(center);
                                    offset.Z -= Mathf.Clamp(offset.Z,min,max);
                                    float depth = width+radius-offset.Length();
                                    if (depth>.003f) throw new Exception($"{prop.Name} at {progress:F3} hit {i} by {depth:F3}");
                                }
                                CheckProp(crew.Charge,-.23f,.23f,.126f);
                                CheckProp(crew.Spent,-.23f,.23f,.126f);
                                CheckProp(crew.Rod,0,1.48f,.034f);
                            }
                            if (!shell.Visible) return;
                            var (r,len) = CrewView.RoundSize(id);
                            var local = shell.ToLocal(center);
                            local.Z -= Mathf.Clamp(local.Z,-len/2,len/2);
                            roundDepth = Mathf.Max(roundDepth,r+radius-local.Length());
                        }
                        Sphere(man.Chest,.195f);
                        Sphere(man.HelmetCenter,.206f);
                        overlap = Mathf.Max(overlap,new Vector2(body.X,body.Z).Length()+.32f-5.22f);
                        for (int j=0;j<i;j++)
                            overlap = Mathf.Max(overlap,.64f-body.DistanceTo(crew.Men[j].Position));
                    }
                    if (camera == null || step % 15 != 0) continue;
                    bool mortar = id is WeaponId.Mortar82 or WeaponId.Mortar120;
                    camera.Size = mortar ? 2.64f : 3.14f;
                    var focus = mortar ? new Vector3(.94f,AmmoView.Station(rig).Y+.54f,-1.8f)
                        : id == WeaponId.Howitzer152 ? new Vector3(0,1.15f,2.38f) : new Vector3(0,2.18f,2.55f);
                    camera.Position = focus + (mortar ? new Vector3(-2,1.6f,8) : new Vector3(id==WeaponId.RocketLauncher ? -8 : 8,2.5f,1.3f));
                    camera.LookAt(focus);
                    await Shot($"{folder}/{id}-{step}.png",strip,Array.IndexOf(frames,step/15));
                    camera.Position = focus + (mortar ? new Vector3(3,5,-8)
                        : id == WeaponId.Howitzer152 ? new Vector3(5,8,2) : new Vector3(6,6,3));
                    camera.LookAt(focus);
                    await Shot($"{folder}/{id}-{step}-high.png");
                }
                if (inserted != CrewView.RoundsPerShot(id)) throw new Exception($"{id} inserted {inserted}");
                var rest = crew.Men[0].GlobalPosition;
                crew.OnShot();
                rig.Kick();
                crew.Tick(rig,count,0,dt,false,actual);
                if (crew.Men[0].GlobalPosition.DistanceTo(rest)>.003f)
                    throw new Exception($"{id} loader jumped at fire");
                crew.Tick(rig,count,.45f,dt,false,actual);
                if (crew.Round.Visible || crew.Taken!=0) throw new Exception("Loaded from empty crate");
            }
            GD.Print($"{id} gap {gap:F4} at {worst}, foot {slide:F4} at {slip}, overlap {overlap:F4}, crate {crateDepth:F4}, barrel {barrelDepth:F4}, round {roundDepth:F4}, rod {ramGap:F4}, charge {chargeGap:F4}");
            if (!float.IsFinite(gap+slide+overlap+crateDepth+barrelDepth+roundDepth+ramGap+chargeGap)
                || ramGap > .012f || chargeGap > .012f || gap > .012f || slide > .003f || overlap > .003f || crateDepth > .003f || barrelDepth > .003f || roundDepth > .003f)
                throw new Exception($"{id} reload contact regression");
            if (strip != null && strip.SavePng($"{folder}/strip-{id}.png") != Error.Ok)
                throw new Exception($"Could not save {id} strip");
            stage.Free();
        }
    }

    private async System.Threading.Tasks.Task Shot(string path,Image? strip=null,int cell=-1)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        if (image.SavePng(path) != Error.Ok) throw new Exception($"PNG write failed at {path}");
        if (strip != null && cell >= 0)
        {
            image.Convert(strip.GetFormat());
            image.Resize(416,234,Image.Interpolation.Lanczos);
            strip.BlitRect(image,new Rect2I(0,0,416,234),new Vector2I(416*(cell%4),234*(cell/4)));
        }
    }

    public override async void _Ready()
    {
        try
        {
            if (DisplayServer.GetName() == "headless")
            {
                await InspectCrew(null,null);
                int count = 0;
                float gap = 0, depth = 0;
                for (int w = 0; w < Soldier.Arms.Length; w++)
                for (int kit = 0; kit < 12; kit++)
                foreach (bool builder in new[] { false, true })
                {
                    if (builder && kit != 0) continue;
                    var s = Make(w, builder ? 11 : 0, kit);
                    var probe = s.Probe();
                    for (int i = 0; i < Poses.Length; i++)
                    {
                        if (builder != (i == 11)) continue;
                        for (int k = 0; k <= 24; k++)
                        {
                            Set(s, i, k/24f);
                            var (g,d) = probe();
                            if (!float.IsFinite(g+d)) throw new Exception("Invalid pose");
                            if (g > gap+.001f || d > depth+.001f) GD.Print($"{Soldier.Arms[w]} {Poses[i]} {k} kit {kit} gap {g:F4} depth {d:F4}");
                            gap = Math.Max(gap,g);
                            depth = Math.Max(depth,d);
                            count++;
                        }
                    }
                    s.Free();
                }
                GD.Print($"{count} poses, max palm gap {gap:F5} m, max penetration {depth:F5} m");
                GetTree().Quit(gap > .012f || depth > .003f ? 1 : 0);
                return;
            }

            var folder = ProjectSettings.GlobalizePath("user://weapon-poses");
            DirAccess.MakeDirRecursiveAbsolute(folder);
            GD.Print(folder);
            var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = 2.26f,
                Position = new(0,1.04f,6), KeepAspect = Camera3D.KeepAspectEnum.Height,
                Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color,
                    BackgroundColor = new("44515e"), AmbientLightSource = Godot.Environment.AmbientSource.Color,
                    AmbientLightColor = Colors.White, AmbientLightEnergy = .74f } };
            AddChild(camera);
            var viewport = GetViewport().GetVisibleRect().Size;
            camera.Size = Mathf.Max(camera.Size, 7.76f * viewport.Y / viewport.X);
            AddChild(new DirectionalLight3D { RotationDegrees = new(-42,-35,0), LightEnergy = 1.4f });
            if (!OS.GetCmdlineUserArgs().AsSpan().Contains("--crew"))
            for (int i = 0; i < Poses.Length; i++)
            {
                var row = new Node3D();
                AddChild(row);
                for (int w = 0; w < Soldier.Arms.Length; w++)
                {
                    var s = Make(w,i,2);
                    s.Reparent(row);
                    s.Position = new((w-2)*1.46f,0,0);
                    if (i == 10) { var crate = AmmoView.CrateMesh(); s.AddChild(crate); crate.Visible = true; }
                    if (i is >=12 and <=14) s.AddChild(new MeshInstance3D { Name = "Shell", Mesh = CrewView.RoundMesh(WeaponId.Howitzer152) });
                    Set(s,i,i switch { 1 or 2 => .23f, 5 or 17 => .62f, 7 => .61f, 8 or 19 => .39f, _ => .5f });
                }
                foreach (int angle in new[] { 155, 70, -20, -110 })
                {
                    camera.Position = new(i == 14 ? -.23f * Mathf.Sin(Mathf.DegToRad(angle)) : 0,1.04f,6);
                    foreach (Node3D s in row.GetChildren()) s.RotationDegrees = new(0,angle,0);
                    await Shot($"{folder}/{i:D2}-{Poses[i]}-{angle}.png");
                }
                row.Free();
            }
            await InspectCrew(folder, camera);
            GetTree().Quit();
        }
        catch (Exception e) { GD.PushError(e.ToString()); GetTree().Quit(1); }
    }
}
